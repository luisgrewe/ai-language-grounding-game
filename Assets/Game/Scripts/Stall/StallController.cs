using System;
using System.Collections.Generic;
using GroundingGame.Companion;
using GroundingGame.Knowledge;
using GroundingGame.Persistence;
using GroundingGame.World;
using UnityEngine;

namespace GroundingGame.Stall
{
    /// <summary>
    /// Runs a shift: brings customers in, judges what gets handed over the counter, and keeps the
    /// books. This is what gives teaching a deadline, which is the difference between a sandbox and
    /// a game.
    /// </summary>
    public class StallController : MonoBehaviour
    {
        [SerializeField] private GameObject customerPrefab;
        [SerializeField] private Transform spawnPoint;
        [SerializeField] private Transform exitPoint;
        [SerializeField] private Transform counterPoint;
        [SerializeField] private Transform[] queueSlots = new Transform[0];
        [SerializeField] private List<ShiftDefinition> shifts = new List<ShiftDefinition>();

        private KnowledgeBase knowledge;
        private SessionMetrics metrics;
        private CompanionBrain companion;
        private ConsequenceDriver consequences;
        private PlayerProfile profile;
        private SaveSystem saveSystem;

        private readonly List<Customer> activeCustomers = new List<Customer>();
        private readonly List<OrderDefinition> shuffleBag = new List<OrderDefinition>();
        private Customer[] slotOccupants = new Customer[0];

        private ShiftDefinition currentShift;
        private bool shiftActive;
        private int spawnedCount;
        private int resolvedCount;
        private float nextSpawnTime;
        private int wordsTaughtAtShiftStart;
        private int creditsAtShiftStart;
        private string lastRequestedWord;

        public ShiftDefinition CurrentShift { get { return currentShift; } }

        public bool ShiftActive { get { return shiftActive; } }

        public IReadOnlyList<Customer> ActiveCustomers { get { return activeCustomers; } }

        public bool LastDeliveryByCompanion { get; private set; }

        public Transform CounterPoint { get { return counterPoint; } }

        public event Action<ShiftDefinition> ShiftStarted;

        public event Action<ShiftRecord> ShiftEnded;

        public event Action<Customer> CustomerArrived;

        public event Action<Customer, bool> CustomerResolved;

        public event Action<string> Notice;

        /// <summary>Raised after a wrong hand-over so the player can re-point the word.</summary>
        public event Action<string, InteractableObject> CorrectionRequested;

        public void Initialize(
            KnowledgeBase knowledgeBase,
            SessionMetrics sessionMetrics,
            CompanionBrain brain,
            ConsequenceDriver consequenceDriver,
            PlayerProfile playerProfile,
            SaveSystem save)
        {
            knowledge = knowledgeBase;
            metrics = sessionMetrics;
            companion = brain;
            consequences = consequenceDriver;
            profile = playerProfile;
            saveSystem = save;

            slotOccupants = new Customer[Mathf.Max(1, queueSlots.Length)];

            if (companion != null)
            {
                companion.DeliveryArrived += OnCompanionDelivery;
            }

            if (knowledge != null)
            {
                knowledge.WordTaught += OnWordTaught;
            }
        }

        private void OnDestroy()
        {
            if (companion != null)
            {
                companion.DeliveryArrived -= OnCompanionDelivery;
            }

            if (knowledge != null)
            {
                knowledge.WordTaught -= OnWordTaught;
            }
        }

        private void OnWordTaught(VocabularyEntry entry)
        {
            if (metrics != null)
            {
                metrics.wordsTaught++;
            }

            // Level 1 is the easy one: a new word means the exact object the player pointed at.
            if (currentShift != null && currentShift.shiftNumber <= 1 && entry != null)
            {
                knowledge.StageBelief(entry.Word, GeneralizationAxis.Exact, true);
            }
        }

        // --- Shift lifecycle ----------------------------------------------

        public void BeginShift(int shiftNumber)
        {
            currentShift = ResolveShift(shiftNumber);

            if (currentShift == null)
            {
                Debug.LogWarning("[StallController] No shift definition available.");
                return;
            }

            shiftActive = true;
            spawnedCount = 0;
            resolvedCount = 0;
            nextSpawnTime = Time.time + currentShift.firstSpawnDelay;
            wordsTaughtAtShiftStart = knowledge != null ? knowledge.Count : 0;
            creditsAtShiftStart = profile != null ? profile.credits : 0;
            shuffleBag.Clear();
            lastRequestedWord = null;

            if (ShiftStarted != null)
            {
                ShiftStarted(currentShift);
            }
        }

        private ShiftDefinition ResolveShift(int shiftNumber)
        {
            for (int i = 0; i < shifts.Count; i++)
            {
                if (shifts[i] != null && shifts[i].shiftNumber == shiftNumber)
                {
                    return shifts[i];
                }
            }

            return shifts.Count > 0 ? shifts[shifts.Count - 1] : null;
        }

        private void Update()
        {
            if (!shiftActive || currentShift == null)
            {
                return;
            }

            TrySpawn();

            if (resolvedCount >= currentShift.customerCount && activeCustomers.Count == 0)
            {
                EndShift();
            }
        }

        private void TrySpawn()
        {
            if (spawnedCount >= currentShift.customerCount)
            {
                return;
            }

            if (activeCustomers.Count >= Mathf.Max(1, currentShift.maxSimultaneousCustomers))
            {
                return;
            }

            if (Time.time < nextSpawnTime)
            {
                return;
            }

            int slot = FreeSlotIndex();
            if (slot < 0)
            {
                return;
            }

            OrderDefinition order = PickOrder();
            if (order == null)
            {
                return;
            }

            SpawnCustomer(order, slot);
            spawnedCount++;
            nextSpawnTime = Time.time + currentShift.spawnInterval;
        }

        private OrderDefinition PickOrder()
        {
            if (currentShift.orderPool == null || currentShift.orderPool.Count == 0)
            {
                return null;
            }

            if (shuffleBag.Count == 0)
            {
                RefillShuffle();
            }

            if (shuffleBag.Count == 0)
            {
                return null;
            }

            if (shuffleBag.Count > 1 && shuffleBag[0] != null && shuffleBag[0].requestedWord == lastRequestedWord)
            {
                OrderDefinition first = shuffleBag[0];
                shuffleBag[0] = shuffleBag[shuffleBag.Count - 1];
                shuffleBag[shuffleBag.Count - 1] = first;
            }

            OrderDefinition order = shuffleBag[0];
            shuffleBag.RemoveAt(0);
            if (order != null)
            {
                lastRequestedWord = order.requestedWord;
            }

            return order;
        }

        private void RefillShuffle()
        {
            shuffleBag.Clear();
            for (int i = 0; i < currentShift.orderPool.Count; i++)
            {
                if (currentShift.orderPool[i] != null)
                {
                    shuffleBag.Add(currentShift.orderPool[i]);
                }
            }

            for (int i = shuffleBag.Count - 1; i > 0; i--)
            {
                int swap = UnityEngine.Random.Range(0, i + 1);
                OrderDefinition held = shuffleBag[i];
                shuffleBag[i] = shuffleBag[swap];
                shuffleBag[swap] = held;
            }
        }

        public Customer FindWaiting()
        {
            Customer longest = null;
            float worst = float.MaxValue;

            for (int i = 0; i < activeCustomers.Count; i++)
            {
                Customer customer = activeCustomers[i];
                if (customer.Phase != CustomerPhase.Waiting)
                {
                    continue;
                }

                if (customer.PatienceRemaining < worst)
                {
                    worst = customer.PatienceRemaining;
                    longest = customer;
                }
            }

            return longest;
        }

        public bool WaitingWants(InteractableObject item)
        {
            if (item == null)
            {
                return false;
            }

            for (int i = 0; i < activeCustomers.Count; i++)
            {
                Customer customer = activeCustomers[i];
                if (customer.Phase != CustomerPhase.Waiting || customer.Order == null)
                {
                    continue;
                }

                if (customer.Order.IsSatisfiedBy(item.ObjectId))
                {
                    return true;
                }
            }

            return false;
        }

        private int FreeSlotIndex()
        {
            for (int i = 0; i < slotOccupants.Length; i++)
            {
                if (slotOccupants[i] == null)
                {
                    return i;
                }
            }

            return -1;
        }

        private void SpawnCustomer(OrderDefinition order, int slot)
        {
            if (customerPrefab == null || spawnPoint == null)
            {
                return;
            }

            GameObject instance = Instantiate(customerPrefab, spawnPoint.position, spawnPoint.rotation);
            var customer = instance.GetComponent<Customer>();
            if (customer == null)
            {
                Destroy(instance);
                return;
            }

            Vector3 queuePosition = slot < queueSlots.Length && queueSlots[slot] != null
                ? queueSlots[slot].position
                : spawnPoint.position;

            Vector3 exit = exitPoint != null ? exitPoint.position : spawnPoint.position;

            customer.Assign(order, queuePosition, exit, currentShift.patienceMultiplier);
            customer.PatienceExpired += OnCustomerPatienceExpired;
            customer.Departed += OnCustomerDeparted;

            slotOccupants[slot] = customer;
            activeCustomers.Add(customer);

            if (CustomerArrived != null)
            {
                CustomerArrived(customer);
            }

            RaiseNotice(customer.SpokenRequest);
        }

        private void OnCustomerPatienceExpired(Customer customer)
        {
            if (metrics != null)
            {
                metrics.ordersFailed++;
            }

            AdjustReputation(-0.15f);
            RaiseNotice("A customer gave up waiting and left.");
            MarketJuice.WalkOff(customer != null ? customer.transform.position : transform.position);

            if (CustomerResolved != null)
            {
                CustomerResolved(customer, false);
            }
        }

        private void OnCustomerDeparted(Customer customer)
        {
            customer.PatienceExpired -= OnCustomerPatienceExpired;
            customer.Departed -= OnCustomerDeparted;

            activeCustomers.Remove(customer);

            for (int i = 0; i < slotOccupants.Length; i++)
            {
                if (slotOccupants[i] == customer)
                {
                    slotOccupants[i] = null;
                }
            }

            resolvedCount++;
        }

        // --- Hand-over judging --------------------------------------------

        private void OnCompanionDelivery(DeliveryAttempt attempt)
        {
            if (attempt == null || attempt.item == null)
            {
                return;
            }

            if (metrics != null)
            {
                metrics.RecordLatency(attempt.latencySeconds);
            }

            Customer customer = FindCustomerFor(attempt.word);

            if (customer == null)
            {
                RaiseNotice("Nobody at the counter ordered that.");
                companion.ReturnCarriedHome();
                companion.ReturnToFollow();
                return;
            }

            bool correct = customer.Order != null && customer.Order.IsSatisfiedBy(attempt.item.ObjectId);

            if (correct)
            {
                AcceptDelivery(customer, attempt.item, attempt.word, true);
            }
            else
            {
                RejectDelivery(customer, attempt);
            }
        }

        private void AcceptDelivery(Customer customer, InteractableObject item, string word, bool byCompanion)
        {
            LastDeliveryByCompanion = byCompanion;
            int reward = customer.Order != null ? customer.Order.reward : 10;

            if (profile != null)
            {
                profile.credits += reward;
            }

            if (metrics != null)
            {
                metrics.ordersServed++;
            }

            AdjustReputation(0.08f);

            if (!string.IsNullOrEmpty(word) && knowledge != null)
            {
                knowledge.RecordTest(word, true);
            }

            if (item.Carryable != null)
            {
                item.Carryable.Consume();
            }
            else
            {
                item.gameObject.SetActive(false);
            }

            if (byCompanion && companion != null)
            {
                companion.ClearCarried();
                companion.Gloat();
                if (currentShift != null && currentShift.shiftNumber <= 1)
                {
                    companion.Say(BarkLibrary.Pick(BarkLibrary.FirstSuccess), SpeechTone.Happy);
                }
            }

            RaiseNotice(string.Format("Order filled. +{0} credits.", reward));
            MarketJuice.Celebrate(customer.transform.position, reward);

            if (CustomerResolved != null)
            {
                CustomerResolved(customer, true);
            }

            customer.Serve();
            RequestSave();
        }

        private void RejectDelivery(Customer customer, DeliveryAttempt attempt)
        {
            InteractableObject item = attempt.item;

            if (metrics != null)
            {
                metrics.misinterpretations++;
            }

            if (knowledge != null && !string.IsNullOrEmpty(attempt.word))
            {
                knowledge.RecordTest(attempt.word, false);
            }

            ConsequenceEvent consequence = consequences != null ? consequences.ResolveMishandling(item) : null;

            if (consequence != null)
            {
                if (profile != null)
                {
                    profile.credits = Mathf.Max(0, profile.credits - consequence.creditCost);
                }

                AdjustReputation(-consequence.reputationCost);

                if (consequence.kind == ConsequenceKind.Shattered && metrics != null)
                {
                    metrics.objectsBroken++;
                }

                RaiseNotice(consequence.headline);
            }

            if (companion != null)
            {
                if (consequence != null && consequence.kind == ConsequenceKind.Shattered)
                {
                    companion.ClearCarried();
                }
                else if (consequence != null && consequence.kind == ConsequenceKind.Fled)
                {
                    companion.ClearCarried();
                }
                else
                {
                    companion.ReturnCarriedHome();
                }

                if (attempt.guess != null && attempt.guess.kind == GuessKind.Overgeneralized)
                {
                    companion.Say("I thought every matching thing counted.", SpeechTone.Overreach);
                }
                else
                {
                    companion.Sulk();
                }
            }

            // The order stays open: the customer still wants their thing, so the mistake has to be
            // understood and fixed rather than waited out.
            if (CorrectionRequested != null && !string.IsNullOrEmpty(attempt.word))
            {
                CorrectionRequested(attempt.word, item);
            }

            RequestSave();
            MarketJuice.Miss(customer != null ? customer.transform.position : transform.position);
        }

        /// <summary>
        /// The player serving a customer personally. Always correct by construction, because they
        /// know what they picked up. It is simply slow, which is the whole reason to delegate.
        /// </summary>
        public bool TryPlayerDelivery(InteractableObject item)
        {
            if (item == null)
            {
                return false;
            }

            for (int i = 0; i < activeCustomers.Count; i++)
            {
                Customer customer = activeCustomers[i];
                if (customer.Phase != CustomerPhase.Waiting)
                {
                    continue;
                }

                if (customer.Order != null && customer.Order.IsSatisfiedBy(item.ObjectId))
                {
                    AcceptDelivery(customer, item, null, false);
                    return true;
                }
            }

            RaiseNotice("Nobody ordered that.");
            MarketJuice.Miss(counterPoint != null ? counterPoint.position : transform.position);
            return false;
        }

        private Customer FindCustomerFor(string word)
        {
            string normalized = ConceptMatcher.Normalize(word);

            // Prefer the customer who actually used this word.
            for (int i = 0; i < activeCustomers.Count; i++)
            {
                Customer customer = activeCustomers[i];
                if (customer.Phase != CustomerPhase.Waiting || customer.Order == null)
                {
                    continue;
                }

                if (ConceptMatcher.Normalize(customer.Order.requestedWord) == normalized)
                {
                    return customer;
                }
            }

            // Otherwise whoever has been waiting longest gets handed the surprise.
            Customer longestWaiting = null;
            float worstPatience = float.MaxValue;

            for (int i = 0; i < activeCustomers.Count; i++)
            {
                Customer customer = activeCustomers[i];
                if (customer.Phase != CustomerPhase.Waiting)
                {
                    continue;
                }

                if (customer.PatienceRemaining < worstPatience)
                {
                    worstPatience = customer.PatienceRemaining;
                    longestWaiting = customer;
                }
            }

            return longestWaiting;
        }

        // --- Bookkeeping ---------------------------------------------------

        private void AdjustReputation(float delta)
        {
            if (profile == null)
            {
                return;
            }

            profile.reputation = Mathf.Clamp(profile.reputation + delta, 0f, 1f);
        }

        private void EndShift()
        {
            shiftActive = false;

            var record = new ShiftRecord
            {
                shiftNumber = currentShift.shiftNumber,
                creditsEarned = profile != null ? profile.credits - creditsAtShiftStart : 0,
                ordersServed = metrics != null ? metrics.ordersServed : 0,
                ordersFailed = metrics != null ? metrics.ordersFailed : 0,
                wordsTaughtDuringShift = (knowledge != null ? knowledge.Count : 0) - wordsTaughtAtShiftStart,
                vocabularySizeAtEnd = knowledge != null ? knowledge.Count : 0,
                accuracy = metrics != null ? metrics.Accuracy : 0f,
                errorRate = metrics != null ? metrics.ErrorRate : 0f,
                medianLatency = metrics != null ? metrics.MedianLatency : 0f,
                completedUtcTicks = DateTime.UtcNow.Ticks
            };

            if (companion != null && companion.Confidence != null)
            {
                record.selfReportedConfidence = companion.Confidence.SelfReportedOverall;
                record.overconfidenceGap = companion.Confidence.OverconfidenceGap;
            }

            if (profile != null)
            {
                profile.shiftsCompleted++;
                profile.shiftNumber = currentShift.shiftNumber + 1;
                profile.bestShiftCredits = Mathf.Max(profile.bestShiftCredits, record.creditsEarned);
                profile.shiftHistory.Add(record);

                if (profile.lifetimeMetrics != null && metrics != null)
                {
                    profile.lifetimeMetrics.Add(metrics);
                }
            }

            RequestSave();

            if (ShiftEnded != null)
            {
                ShiftEnded(record);
            }
        }

        private void RequestSave()
        {
            if (saveSystem != null)
            {
                saveSystem.MarkDirty();
            }
        }

        private void RaiseNotice(string message)
        {
            if (Notice != null && !string.IsNullOrEmpty(message))
            {
                Notice(message);
            }
        }

        public void Configure(
            GameObject prefab,
            Transform spawn,
            Transform exit,
            Transform counter,
            Transform[] slots,
            List<ShiftDefinition> shiftDefinitions)
        {
            customerPrefab = prefab;
            spawnPoint = spawn;
            exitPoint = exit;
            counterPoint = counter;
            queueSlots = slots;
            shifts = shiftDefinitions;
        }
    }
}
