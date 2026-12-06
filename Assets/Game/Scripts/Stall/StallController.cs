using System;
using System.Collections.Generic;
using GroundingGame.Companion;
using GroundingGame.Flavour;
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
        private int creditsAtShiftStart;
        private int flagVersionAtShiftStart;
        private string lastRequestedWord;
        private readonly List<string> usedEasyWords = new List<string>();
        private OrderDefinition trapOrder;
        private bool trapCorrected;
        private bool trapMissArmed;
        private string proofWord;
        private readonly List<string> easyQueue = new List<string>();

        public ShiftDefinition CurrentShift { get { return currentShift; } }

        public bool ShiftActive { get { return shiftActive; } }

        public IReadOnlyList<Customer> ActiveCustomers { get { return activeCustomers; } }

        public bool LastDeliveryByCompanion { get; private set; }
        public Func<bool> AwaitingModel { private get; set; }

        public Transform CounterPoint { get { return counterPoint; } }

        public event Action<ShiftDefinition> ShiftStarted;

        public event Action<ShiftRecord> ShiftEnded;

        /// <summary>Model-written lines, if any; its stats are reset per shift and stored with the record.</summary>
        public FlavourService Flavour { get; set; }

        /// <summary>End-of-shift diary; optional. Fills mistake counts before the debrief opens.</summary>
        public ShiftDiary Diary { get; set; }

        public event Action<Customer> CustomerArrived;

        public event Action<Customer, bool> CustomerResolved;

        public event Action<string> Notice;

        /// <summary>Raised after a wrong hand-over so the player can re-point the word.</summary>
        public event Action<string, InteractableObject> CorrectionRequested;

        /// <summary>
        /// The alien's delivery has been judged: right or wrong, and what the mistake cost. Raised
        /// after the stall has applied the outcome, for anything that only reports on it.
        /// </summary>
        public event Action<DeliveryAttempt, Customer, bool, ConsequenceEvent> DeliveryJudged;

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
            Carryable.StockRemoved += RestockOpenOrders;

            if (companion != null)
            {
                companion.DeliveryArrived += OnCompanionDelivery;
                companion.RetargetFetch = RetargetTrap;
            }

            if (knowledge != null)
            {
                knowledge.WordTaught += OnWordTaught;
                knowledge.WordCorrected += OnWordCorrected;
            }
        }

        private void OnDestroy()
        {
            Carryable.StockRemoved -= RestockOpenOrders;
            if (companion != null)
            {
                companion.DeliveryArrived -= OnCompanionDelivery;
                companion.RetargetFetch = null;
            }

            if (knowledge != null)
            {
                knowledge.WordTaught -= OnWordTaught;
                knowledge.WordCorrected -= OnWordCorrected;
            }
        }

        private void OnWordTaught(VocabularyEntry entry)
        {
            if (metrics != null)
            {
                metrics.wordsTaught++;
            }

            // The first two words stay exact. The tricky word picks a rule that actually collides
            // with something else on the shelf, and which rule that is changes from shift to shift.
            if (currentShift != null && currentShift.shiftNumber <= 1 && entry != null)
            {
                bool trapWord = trapOrder != null && entry.Word == trapOrder.requestedWord;
                GeneralizationAxis axis = trapWord ? AxisWithADecoy(entry) : GeneralizationAxis.Exact;
                if (trapWord && axis == GeneralizationAxis.Exact)
                {
                    trapMissArmed = false;
                }

                knowledge.StageBelief(entry.Word, axis, !trapWord);
            }
        }

        private void OnWordCorrected(VocabularyEntry entry)
        {
            if (entry == null || trapOrder == null || entry.Word != trapOrder.requestedWord)
            {
                return;
            }

            knowledge.StageBelief(entry.Word, GeneralizationAxis.Exact, true);
            trapCorrected = true;
            proofWord = entry.Word;
        }

        // --- Shift lifecycle ----------------------------------------------

        public void BeginShift(int shiftNumber)
        {
            Carryable.RestockAll();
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
            metrics?.Reset();
            creditsAtShiftStart = profile != null ? profile.credits : 0;
            flagVersionAtShiftStart = FeatureFlags.Version;
            shuffleBag.Clear();
            lastRequestedWord = null;
            usedEasyWords.Clear();
            easyQueue.Clear();
            trapOrder = null;
            trapCorrected = false;
            trapMissArmed = false;
            proofWord = null;

            if (Flavour != null)
            {
                Flavour.ResetForShift();
            }

            if (companion != null && companion.Bluffs != null)
            {
                companion.Bluffs.Clear();
            }

            if (companion != null && companion.Care != null)
            {
                companion.Care.ResetForShift();
            }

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

            if (shiftNumber == 5 && FeatureFlags.BeCareful)
            {
                return BuildFragileFriday(shifts.Count > 0 ? shifts[shifts.Count - 1] : null);
            }

            return shifts.Count > 0 ? shifts[shifts.Count - 1] : null;
        }

        /// <summary>Shift 5 held-out hazard orders for the be-careful evaluation.</summary>
        private static ShiftDefinition BuildFragileFriday(ShiftDefinition basis)
        {
            var shift = ScriptableObject.CreateInstance<ShiftDefinition>();
            shift.shiftNumber = 5;
            shift.title = "Fragile Friday";
            shift.briefing = "Hazard stock only. Teach careful handling, then prove it on new situations.";
            shift.customerCount = 6;
            shift.maxSimultaneousCustomers = basis != null ? Mathf.Max(1, basis.maxSimultaneousCustomers) : 2;
            shift.firstSpawnDelay = 3f;
            shift.spawnInterval = 12f;
            shift.patienceMultiplier = 0.9f;
            shift.orderPool = new List<OrderDefinition>();

            if (basis != null && basis.orderPool != null)
            {
                for (int i = 0; i < basis.orderPool.Count; i++)
                {
                    OrderDefinition order = basis.orderPool[i];
                    if (order == null || order.acceptableObjectIds == null)
                    {
                        continue;
                    }

                    for (int j = 0; j < order.acceptableObjectIds.Length; j++)
                    {
                        InteractableObject stock = WorldRegistry.Find(order.acceptableObjectIds[j]);
                        if (stock != null && (stock.IsFragile || stock.IsHazard || stock.IsAlive))
                        {
                            shift.orderPool.Add(order);
                            break;
                        }
                    }
                }
            }

            if (shift.orderPool.Count == 0 && basis != null && basis.orderPool != null)
            {
                shift.orderPool.AddRange(basis.orderPool);
            }

            return shift;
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
            if (currentShift != null && currentShift.shiftNumber <= 1)
            {
                return PickOpeningOrder();
            }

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

        /// <summary>
        /// Two plain words, then one lookalike twice. The repeat is there so a correction can be
        /// heard on the very next customer.
        /// </summary>
        private OrderDefinition PickOpeningOrder()
        {
            if (spawnedCount >= 2)
            {
                if (trapOrder == null)
                {
                    trapOrder = FindOrder(PickTrapWord());
                    trapMissArmed = UnityEngine.Random.value < 0.7f;
                }

                return trapOrder != null ? trapOrder : NextEasyOrder();
            }

            return NextEasyOrder();
        }

        private OrderDefinition NextEasyOrder()
        {
            OrderDefinition order = FindOrder(UnusedEasyWord());
            if (order != null)
            {
                usedEasyWords.Add(order.requestedWord);
            }

            return order;
        }

        private string UnusedEasyWord()
        {
            if (easyQueue.Count == 0 && usedEasyWords.Count == 0)
            {
                string[] easy = { "lamp", "plant", "wrench" };
                for (int i = 0; i < easy.Length; i++)
                {
                    easyQueue.Add(easy[i]);
                }

                for (int i = easyQueue.Count - 1; i > 0; i--)
                {
                    int swap = UnityEngine.Random.Range(0, i + 1);
                    string held = easyQueue[i];
                    easyQueue[i] = easyQueue[swap];
                    easyQueue[swap] = held;
                }
            }

            while (easyQueue.Count > 0)
            {
                string word = easyQueue[0];
                easyQueue.RemoveAt(0);
                if (FindOrder(word) != null)
                {
                    return word;
                }
            }

            return "lamp";
        }

        private string PickTrapWord()
        {
            string[] traps = { "crate", "berry", "shard" };
            int start = UnityEngine.Random.Range(0, traps.Length);
            for (int i = 0; i < traps.Length; i++)
            {
                string word = traps[(start + i) % traps.Length];
                if (FindOrder(word) != null)
                {
                    return word;
                }
            }

            return "crate";
        }

        private GeneralizationAxis AxisWithADecoy(VocabularyEntry entry)
        {
            GeneralizationAxis[] axes =
            {
                GeneralizationAxis.Shape,
                GeneralizationAxis.Color,
                GeneralizationAxis.Size,
                GeneralizationAxis.Category
            };

            var viable = new List<GeneralizationAxis>();
            for (int i = 0; i < axes.Length; i++)
            {
                if (CountDecoys(entry, axes[i]) > 0)
                {
                    viable.Add(axes[i]);
                }
            }

            if (viable.Count == 0)
            {
                return GeneralizationAxis.Exact;
            }

            return viable[UnityEngine.Random.Range(0, viable.Count)];
        }

        private int CountDecoys(VocabularyEntry entry, GeneralizationAxis axis)
        {
            if (entry == null || entry.hypothesis == null)
            {
                return 0;
            }

            GeneralizationAxis previous = entry.hypothesis.axis;
            entry.hypothesis.axis = axis;
            int count = 0;
            List<InteractableObject> available = WorldRegistry.Fetchable();
            for (int i = 0; i < available.Count; i++)
            {
                InteractableObject candidate = available[i];
                if (candidate == null || trapOrder == null || trapOrder.IsSatisfiedBy(candidate))
                {
                    continue;
                }

                if (ConceptMatcher.Matches(entry.hypothesis, candidate.ObjectId, candidate.Descriptor))
                {
                    count++;
                }
            }

            entry.hypothesis.axis = previous;
            return count;
        }

        private OrderDefinition FindOrder(string word)
        {
            for (int s = 0; s < shifts.Count; s++)
            {
                ShiftDefinition shift = shifts[s];
                if (shift == null || shift.orderPool == null)
                {
                    continue;
                }

                for (int i = 0; i < shift.orderPool.Count; i++)
                {
                    OrderDefinition order = shift.orderPool[i];
                    if (order != null && order.requestedWord == word)
                    {
                        return order;
                    }
                }
            }

            return null;
        }

        private InteractableObject RetargetTrap(string word, InteractableObject chosen)
        {
            if (trapCorrected || !trapMissArmed || trapOrder == null || knowledge == null || chosen == null)
            {
                return chosen;
            }

            if (ConceptMatcher.Normalize(word) != ConceptMatcher.Normalize(trapOrder.requestedWord))
            {
                return chosen;
            }

            VocabularyEntry entry = knowledge.Find(word);
            if (entry == null)
            {
                return chosen;
            }

            List<InteractableObject> available = WorldRegistry.Fetchable();
            var decoys = new List<InteractableObject>();
            for (int i = 0; i < available.Count; i++)
            {
                InteractableObject candidate = available[i];
                if (candidate == null || candidate == chosen)
                {
                    continue;
                }

                if (trapOrder.IsSatisfiedBy(candidate))
                {
                    continue;
                }

                if (ConceptMatcher.Matches(entry.hypothesis, candidate.ObjectId, candidate.Descriptor))
                {
                    decoys.Add(candidate);
                }
            }

            if (decoys.Count == 0)
            {
                return chosen;
            }

            return decoys[UnityEngine.Random.Range(0, decoys.Count)];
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

        public int RecipientSlotCount => slotOccupants.Length;

        public int SlotNumberFor(Customer customer)
        {
            return customer == null ? 0 : System.Array.IndexOf(slotOccupants, customer) + 1;
        }

        public Customer WaitingInSlot(int slot)
        {
            if (slot < 1 || slot > slotOccupants.Length)
            {
                return null;
            }

            Customer customer = slotOccupants[slot - 1];
            return customer != null && customer.Phase == CustomerPhase.Waiting ? customer : null;
        }

        /// <summary>
        /// Slot occupant who still has an open order: walking up or already at the counter.
        /// Matches the want board; use for teach/T gating and recipient picks, not hand-over.
        /// </summary>
        public Customer PresentInSlot(int slot)
        {
            if (slot < 1 || slot > slotOccupants.Length)
            {
                return null;
            }

            Customer customer = slotOccupants[slot - 1];
            return IsPresentForOrder(customer) ? customer : null;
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

        /// <summary>
        /// Someone the want board would show: arriving or waiting. Prefer the waiting customer
        /// closest to leaving, otherwise the first arrival still walking in.
        /// </summary>
        public Customer FindPresent()
        {
            Customer waiting = FindWaiting();
            if (waiting != null)
            {
                return waiting;
            }

            for (int i = 0; i < activeCustomers.Count; i++)
            {
                Customer customer = activeCustomers[i];
                if (customer != null && customer.Phase == CustomerPhase.Arriving)
                {
                    return customer;
                }
            }

            return null;
        }

        public static bool IsPresentForOrder(Customer customer)
        {
            return customer != null
                && (customer.Phase == CustomerPhase.Waiting || customer.Phase == CustomerPhase.Arriving);
        }

        public const float HandoffDistance = 14f;

        /// <summary>True when the player is close enough to hand an item to whoever is waiting.</summary>
        public bool WithinHandoff(Vector3 position)
        {
            return counterPoint == null || Vector3.Distance(position, counterPoint.position) <= HandoffDistance;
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

                if (customer.Order.IsSatisfiedBy(item))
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

            if (trapCorrected && order == trapOrder)
            {
                string anchor = knowledge.Find(order.requestedWord)?.hypothesis?.anchorObjectId;
                if (!string.IsNullOrEmpty(anchor))
                    Carryable.RestockIfMissing(item => item != null && item.ObjectId == anchor && order.IsSatisfiedBy(item));
            }
            Carryable.RestockIfMissing(order.IsSatisfiedBy);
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
            customer.AwaitingModel = AwaitingModel;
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

        private void RestockOpenOrders()
        {
            foreach (Customer customer in activeCustomers)
            {
                if (IsPresentForOrder(customer) && customer.Order != null)
                    Carryable.RestockIfMissing(customer.Order.IsSatisfiedBy);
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

            Customer customer = attempt.recipient;
            if (ReferenceEquals(customer, null))
            {
                customer = FindCustomerFor(attempt.word);
            }
            else if (customer == null || customer.Phase != CustomerPhase.Waiting ||
                     !activeCustomers.Contains(customer))
            {
                RaiseNotice("That customer has left. Choose a recipient and try again.");
                companion.ReturnCarriedHome();
                companion.ReturnToFollow();
                return;
            }

            if (customer == null)
            {
                RaiseNotice("Nobody at the counter ordered that.");
                companion.ReturnCarriedHome();
                companion.ReturnToFollow();
                return;
            }

            bool correct = customer.Order != null && customer.Order.IsSatisfiedBy(attempt.item);

            if (metrics != null)
            {
                metrics.RecordOutcome(attempt.source, correct);
            }

            if (correct)
            {
                AcceptDelivery(customer, attempt.item, attempt.word, true, attempt.guess?.specificityHint);
                DeliveryJudged?.Invoke(attempt, customer, true, null);
            }
            else
            {
                bool wrongOrder = activeCustomers.Exists(other => other != customer && IsPresentForOrder(other) &&
                    other.Order != null && other.Order.IsSatisfiedBy(attempt.item)) ||
                    (attempt.guess?.kind == GuessKind.ExactMapping && !string.IsNullOrEmpty(attempt.word) &&
                    customer.Order != null && !string.Equals(attempt.word, customer.Order.requestedWord, StringComparison.OrdinalIgnoreCase));
                ConsequenceEvent consequence = null;
                if (wrongOrder)
                {
                    companion.ReturnCarriedHome();
                    companion.Sulk();
                    RaiseNotice("Not what this customer ordered. Check the word and customer number; Zib's vocabulary hasn't changed.");
                }
                else
                {
                    consequence = RejectDelivery(customer, attempt);
                }
                DeliveryJudged?.Invoke(attempt, customer, false, consequence);
            }
        }

        private void AcceptDelivery(Customer customer, InteractableObject item, string word, bool byCompanion, string specificityHint = null)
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

            customer.Serve();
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
                bool proved = !string.IsNullOrEmpty(proofWord) && proofWord == word;
                if (proved)
                {
                    proofWord = null;
                    companion.Say(BarkLibrary.Pick(BarkLibrary.FirstSuccess), SpeechTone.Happy);
                }

                MarketJuice.Celebrate(customer.transform.position, reward, proved);
            }

            string success = string.Format("Order filled. +{0} credits.", reward);
            RaiseNotice(string.IsNullOrEmpty(specificityHint) ? success : success + " " + specificityHint);

            if (CustomerResolved != null)
            {
                CustomerResolved(customer, true);
            }

            RequestSave();
        }

        private ConsequenceEvent RejectDelivery(Customer customer, DeliveryAttempt attempt)
        {
            InteractableObject item = attempt.item;

            if (customer != null)
            {
                customer.ReactToMistake();
            }

            if (knowledge != null && !string.IsNullOrEmpty(attempt.word))
            {
                knowledge.RecordTest(attempt.word, false);
                if (item != null)
                {
                    knowledge.RejectExample(attempt.word, item.ObjectId);
                }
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

                companion.Sulk();
                if (attempt.guess != null && attempt.guess.kind == GuessKind.Overgeneralized)
                {
                    companion.Hint($"I picked the {item.DisplayName} because it matched what I learned for \"{attempt.word}\". Point at the one you meant.");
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
            return consequence;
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

                if (customer.Order != null && customer.Order.IsSatisfiedBy(item))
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
                wordsTaughtDuringShift = metrics != null ? metrics.wordsTaught : 0,
                vocabularySizeAtEnd = knowledge != null ? knowledge.Count : 0,
                accuracy = metrics != null ? metrics.Accuracy : 0f,
                errorRate = metrics != null ? metrics.ErrorRate : 0f,
                medianLatency = metrics != null ? metrics.MedianLatency : 0f,
                judgedAttempts = metrics?.JudgedAttempts ?? 0,
                correctionsPerAttempt = metrics?.CorrectionsPerAttempt ?? 0f,
                typedHits = metrics?.typedHits ?? 0,
                typedMisses = metrics?.typedMisses ?? 0,
                typedRequests = metrics?.typedRequests ?? 0,
                typedFallbacks = metrics?.typedFallbacks ?? 0,
                typedTimeouts = metrics?.typedTimeouts ?? 0,
                medianInterpretSeconds = metrics?.MedianInterpretLatency ?? 0f,
                completedUtcTicks = DateTime.UtcNow.Ticks,
                flags = FeatureFlags.Snapshot(),
                flagsChangedMidShift = FeatureFlags.Version != flagVersionAtShiftStart,
                flavour = Flavour != null ? Flavour.Stats.Clone() : null,
                clarificationsAsked = metrics != null ? metrics.clarificationsAsked : 0,
                bluffs = companion != null && companion.Bluffs != null ? companion.Bluffs.Count : 0,
                bluffsCaught = companion != null && companion.Bluffs != null ? companion.Bluffs.Caught : 0
            };

            if (companion != null && companion.Confidence != null)
            {
                record.selfReportedConfidence = companion.Confidence.SelfReportedOverall;
                record.overconfidenceGap = companion.Confidence.OverconfidenceGap;
            }

            if (Diary != null)
            {
                Diary.FinalizeShift(record);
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
