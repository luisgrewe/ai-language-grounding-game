using System;
using GroundingGame.Knowledge;
using GroundingGame.World;
using GroundingGame.Stall;
using UnityEngine;
using UnityEngine.AI;

namespace GroundingGame.Companion
{
    public class DeliveryAttempt
    {
        public string word;
        public InteractableObject item;
        public GuessResult guess;
        public float latencySeconds;
        public Customer recipient;
    }

    /// <summary>
    /// Colours the speech bubble. The player should be able to tell at a glance whether the alien
    /// is on solid ground, stretching a mapping past breaking point, or freewheeling entirely.
    /// </summary>
    public enum SpeechTone
    {
        Neutral,
        Confident,
        Overreach,
        Nonsense,
        Happy,
        Sad
    }

    /// <summary>
    /// The alien. This is the only component permitted to turn a player word into a world target,
    /// and it does so strictly through the knowledge base and the guess cascade. It physically
    /// cannot look up an object's real name, which is what keeps the grounding lesson honest.
    /// </summary>
    [RequireComponent(typeof(NavMeshAgent))]
    public class CompanionBrain : MonoBehaviour
    {
        [SerializeField] private Transform carryAnchor;
        [SerializeField] private Transform bodyVisual;
        [SerializeField] private float followDistance = 3.2f;
        [SerializeField] private float arriveThreshold = 1.45f;
        [SerializeField] private float idleDelay = 3f;
        [SerializeField] private float fetchTimeout = 20f;

        private NavMeshAgent agent;
        private float bobPhase;
        private Vector3 bodyBaseLocalPosition;

        public CompanionFsm Fsm { get; private set; }

        public KnowledgeBase Knowledge { get; private set; }

        public GuessResolver Guesser { get; private set; }

        public ConfidenceModel Confidence { get; private set; }

        public SessionMetrics Metrics { get; private set; }

        public MischiefDriver Mischief { get; private set; }

        public Transform PlayerTarget { get; set; }

        public Transform DeliveryPoint { get; set; }

        public InteractableObject Carried { get; private set; }

        public GuessResult LastGuess { get; private set; }

        public string LastFetchWord { get; private set; }

        public float FollowDistance { get { return followDistance; } }

        public float ArriveThreshold { get { return arriveThreshold; } }

        public float IdleDelay { get { return idleDelay; } }

        public float FetchTimeout { get { return fetchTimeout; } }

        public bool IsBusy
        {
            get { return Fsm.IsIn<FetchingState>() || Fsm.IsIn<DeliveringState>(); }
        }

        /// <summary>Raised whenever the alien says something, consumed by the speech bubble.</summary>
        public event Action<string, SpeechTone> Spoke;

        /// <summary>Raised when it reaches the counter holding something, for the stall to judge.</summary>
        public event Action<DeliveryAttempt> DeliveryArrived;

        public event Action<GuessResult> GuessMade;

        /// <summary>
        /// Raised the moment it decides what a word means, before it starts walking. This is what
        /// telegraphs the mistake: the player gets a beat to see it going for the wrong object.
        /// </summary>
        public event Action<InteractableObject, GuessKind> TargetCommitted;

        public event Action TargetCleared;

        public event Action<string> StateChanged;

        private void Awake()
        {
            agent = GetComponent<NavMeshAgent>();
            Mischief = GetComponent<MischiefDriver>();
            Fsm = new CompanionFsm(this);
            Fsm.StateChanged += name =>
            {
                if (StateChanged != null)
                {
                    StateChanged(name);
                }
            };

            if (bodyVisual != null)
            {
                bodyBaseLocalPosition = bodyVisual.localPosition;
            }
        }

        public void Initialize(KnowledgeBase knowledge, SessionMetrics metrics, int seed)
        {
            Knowledge = knowledge;
            Metrics = metrics;
            Guesser = new GuessResolver(knowledge, seed);
            Confidence = new ConfidenceModel(knowledge, metrics);
            Fsm.Change(new FollowState());
        }

        private void Update()
        {
            if (Knowledge == null)
            {
                return;
            }

            Fsm.Tick();
            AnimateBob();
        }

        private void AnimateBob()
        {
            if (bodyVisual == null)
            {
                return;
            }

            float speed = agent != null ? agent.velocity.magnitude : 0f;
            bool gloat = Fsm != null && Fsm.IsIn<GloatingState>();
            bool sulk = Fsm != null && Fsm.IsIn<SulkingState>();
            float rate = gloat ? 16f : sulk ? 1.4f : 3f + speed * 2.5f;
            float amplitude = gloat ? 0.28f : sulk ? 0.015f : 0.04f + Mathf.Min(speed, 4f) * 0.025f;
            bobPhase += Time.deltaTime * rate;
            bodyVisual.localPosition = bodyBaseLocalPosition + new Vector3(0f, Mathf.Abs(Mathf.Sin(bobPhase)) * amplitude, 0f);
        }

        // --- Speech -------------------------------------------------------

        public void Say(string line, SpeechTone tone = SpeechTone.Neutral)
        {
            if (string.IsNullOrEmpty(line))
            {
                return;
            }

            if (Spoke != null)
            {
                Spoke(line, tone);
            }
        }

        public void SayFrom(string[] pool, SpeechTone tone = SpeechTone.Neutral)
        {
            Say(BarkLibrary.Pick(pool), tone);
        }

        public void SayFormat(string[] pool, SpeechTone tone, params object[] args)
        {
            string template = BarkLibrary.Pick(pool);
            Say(args != null && args.Length > 0 ? string.Format(template, args) : template, tone);
        }

        public static SpeechTone ToneFor(GuessKind kind)
        {
            switch (kind)
            {
                case GuessKind.ExactMapping:
                    return SpeechTone.Confident;
                case GuessKind.Overgeneralized:
                    return SpeechTone.Overreach;
                case GuessKind.PhoneticNeighbour:
                case GuessKind.Salience:
                    return SpeechTone.Nonsense;
                default:
                    return SpeechTone.Neutral;
            }
        }

        // --- Commands -----------------------------------------------------

        /// <summary>
        /// The stall can swap the first guess for the lookalike it wants the player to catch.
        /// </summary>
        public System.Func<string, InteractableObject, InteractableObject> RetargetFetch { get; set; }

        /// <summary>
        /// The player gives an instruction. The alien resolves it through memory, announces its
        /// reasoning whether or not that reasoning is sound, and commits to a target.
        /// </summary>
        public GuessResult BeginFetch(string word, string color = null, Customer recipient = null, string assumption = null, bool recipientUnspecified = false)
        {
            if (Knowledge == null)
            {
                return null;
            }

            if (Knowledge.Count == 0)
            {
                SayFrom(BarkLibrary.NothingTaught, SpeechTone.Nonsense);
            }

            LastFetchWord = word;
            GuessResult guess = Guesser.Resolve(word, transform.position, color);

            if (RetargetFetch != null && guess != null && guess.target != null)
            {
                InteractableObject swapped = RetargetFetch(word, guess.target);
                if (swapped != null && swapped != guess.target &&
                    (string.IsNullOrEmpty(color) || (swapped.Descriptor != null &&
                    string.Equals(swapped.Descriptor.color.ToString(), color, StringComparison.OrdinalIgnoreCase))))
                {
                    guess.target = swapped;
                    guess.kind = GuessKind.Overgeneralized;
                    guess.matchingCandidates = Mathf.Max(2, guess.matchingCandidates);
                    string axis = "that";
                    VocabularyEntry known = Knowledge.Find(word);
                    if (known != null && known.hypothesis != null && known.hypothesis.anchorDescriptor != null)
                    {
                        axis = known.hypothesis.anchorDescriptor.DescribeAxis(known.hypothesis.axis);
                    }

                    string[] lines =
                    {
                        "You taught me \"{0}\" means anything {1}. This one counts.",
                        "\"{0}\" is {1}, so I picked one of those.",
                        "All {1} things are \"{0}\", yes? Therefore: this one."
                    };
                    guess.spokenReason = string.Format(lines[UnityEngine.Random.Range(0, lines.Length)], word, axis);
                }
            }

            LastGuess = guess;

            if (GuessMade != null)
            {
                GuessMade(guess);
            }

            Say(string.IsNullOrEmpty(assumption) ? guess.spokenReason : guess.spokenReason + " " + assumption,
                ToneFor(guess.kind));

            if (guess.target == null)
            {
                ClearTarget();
                Fsm.Change(new FollowState());
                return guess;
            }

            if (recipient != null)
            {
                var missingDetails = new System.Collections.Generic.List<string>();
                if (string.IsNullOrEmpty(word))
                {
                    missingDetails.Add("a taught item word");
                }

                if (string.IsNullOrEmpty(color))
                {
                    missingDetails.Add("a color");
                }

                if (recipientUnspecified)
                {
                    missingDetails.Add("the customer number");
                }

                if (missingDetails.Count > 0)
                {
                    guess.specificityHint = "Next time, try specifying " +
                        string.Join(", ", missingDetails) + ".";
                }
            }

            ClearTarget();
            DropCarried();
            Fsm.Change(new FetchingState(guess, word, recipient));
            return guess;
        }

        public void MarkTarget(GuessResult guess)
        {
            TargetCommitted?.Invoke(guess.target, guess.kind);
        }

        public void ClearTarget()
        {
            if (TargetCleared != null)
            {
                TargetCleared();
            }
        }

        public void EnterListening()
        {
            if (!Fsm.IsIn<ListeningState>())
            {
                Fsm.Change(new ListeningState());
            }
        }

        public void ReturnToFollow()
        {
            Fsm.Change(new FollowState());
        }

        public void Gloat()
        {
            Fsm.Change(new GloatingState());
        }

        public void Sulk()
        {
            Fsm.Change(new SulkingState());
        }

        // --- Movement -----------------------------------------------------

        public void SetDestination(Vector3 position)
        {
            if (agent == null || !agent.isActiveAndEnabled || !agent.isOnNavMesh)
            {
                return;
            }

            agent.isStopped = false;
            agent.SetDestination(position);
        }

        public void StopMoving()
        {
            if (agent == null || !agent.isActiveAndEnabled || !agent.isOnNavMesh)
            {
                return;
            }

            agent.isStopped = true;
            agent.velocity = Vector3.zero;
        }

        public bool HasArrivedAt(Vector3 position, float threshold)
        {
            Vector3 a = transform.position;
            Vector3 b = position;
            a.y = 0f;
            b.y = 0f;
            return Vector3.Distance(a, b) <= threshold;
        }

        public float DistanceToPlayer
        {
            get
            {
                if (PlayerTarget == null)
                {
                    return 0f;
                }

                Vector3 a = transform.position;
                Vector3 b = PlayerTarget.position;
                a.y = 0f;
                b.y = 0f;
                return Vector3.Distance(a, b);
            }
        }

        public void FaceTowards(Vector3 position)
        {
            Vector3 direction = position - transform.position;
            direction.y = 0f;
            if (direction.sqrMagnitude < 0.0004f)
            {
                return;
            }

            Quaternion target = Quaternion.LookRotation(direction);
            transform.rotation = Quaternion.Slerp(transform.rotation, target, 8f * Time.deltaTime);
        }

        /// <summary>A spot near the player, offset so the alien does not stand inside them.</summary>
        public Vector3 FollowAnchor
        {
            get
            {
                if (PlayerTarget == null)
                {
                    return transform.position;
                }

                Vector3 away = transform.position - PlayerTarget.position;
                away.y = 0f;
                if (away.sqrMagnitude < 0.01f)
                {
                    away = -PlayerTarget.forward;
                }

                return PlayerTarget.position + away.normalized * (followDistance * 0.8f);
            }
        }

        // --- Carrying -----------------------------------------------------

        public void PickUp(InteractableObject item)
        {
            if (item == null || item.Carryable == null || carryAnchor == null)
            {
                return;
            }

            Carried = item;
            item.Carryable.PickUp(carryAnchor);
        }

        public void DropCarried()
        {
            if (Carried != null && Carried.Carryable != null)
            {
                Carried.Carryable.Drop(transform.forward * 1.5f);
            }

            Carried = null;
        }

        /// <summary>Slides the carried item back to its plinth instead of throwing it on the floor.</summary>
        public void ReturnCarriedHome()
        {
            if (Carried != null && Carried.Carryable != null)
            {
                Carried.Carryable.ReturnHome();
            }

            Carried = null;
        }

        public void ReleaseIfCarrying(InteractableObject item)
        {
            if (item == null)
            {
                return;
            }

            if (Carried != null && Carried != item)
            {
                ReturnCarriedHome();
            }
            else if (Carried == item)
            {
                Carried = null;
            }

            if (Fsm.IsIn<FetchingState>() || Fsm.IsIn<DeliveringState>())
            {
                Fsm.Change(new FollowState());
            }
        }

        public void ClearCarried()
        {
            Carried = null;
        }

        public void RaiseDeliveryArrived(DeliveryAttempt attempt)
        {
            if (DeliveryArrived != null)
            {
                DeliveryArrived(attempt);
            }
        }

        /// <summary>Used by the scene builder to author the rig from code.</summary>
        public void Configure(Transform anchor, Transform visual)
        {
            carryAnchor = anchor;
            bodyVisual = visual;
        }
    }
}
