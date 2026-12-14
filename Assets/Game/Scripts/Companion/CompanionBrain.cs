using System;
using System.Collections.Generic;
using GroundingGame.Flavour;
using GroundingGame.Knowledge;
using GroundingGame.Language;
using GroundingGame.Persistence;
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
        public Customer recipient;
        public InputSource source;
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

        /// <summary>How the current order was given, carried through to the delivery for the metrics.</summary>
        public InputSource PendingSource { get; set; }

        /// <summary>Writes what it says when flavour is on. Never consulted for what it does.</summary>
        public FlavourService Flavour { get; set; }

        /// <summary>Counts fetches, so lines written for one fetch are never used for another.</summary>
        public int FetchSerial { get; private set; }

        /// <summary>The facts behind the current guess, for explanations and generated lines.</summary>
        public GuessEvidence LastEvidence { get; private set; }

        /// <summary>What it can say when taught-words speech is on.</summary>
        public AlienLexicon Lexicon { get; set; }

        public static readonly Color TaughtWordColor = new Color32(0x4F, 0xE3, 0xFF, 0xFF);

        private FlavourTicket gloatTicket;
        private FlavourTicket sulkTicket;
        private FlavourTicket explainTicket;
        private FlavourTicket teachTicket;
        private int teachSerial;
        private const float SpokenReplyWaitSeconds = 30f;
        private const string IdleGist = "Anything to fetch? I am ready, and magnificent.";

        private string gloatPlain;
        private string sulkPlain;
        private int speechSeed;
        private FlavourTicket idleTicket;
        private int idleSerial;
        private bool idleAwaiting;

        public float FollowDistance { get { return followDistance; } }

        public float ArriveThreshold { get { return arriveThreshold; } }

        public float IdleDelay { get { return idleDelay; } }

        public float FetchTimeout { get { return fetchTimeout; } }

        public bool IsBusy
        {
            get { return Fsm != null && (Fsm.IsIn<FetchingState>() || Fsm.IsIn<DeliveringState>()); }
        }

        /// <summary>Raised whenever the alien says something, consumed by the speech bubble.</summary>
        public event Action<string, SpeechTone> Spoke;

        /// <summary>
        /// A line in the alien's own taught words (rich text, taught words highlighted) with its
        /// plain-English gist for the translator subtitle, or null when there is none to show.
        /// </summary>
        public event Action<string, string, SpeechTone> SpokeWithGist;

        /// <summary>Brief waiting cue while an explain line is being written; no gameplay effect.</summary>
        public event Action<SpeechTone> CueThinking;

        /// <summary>Set only while a line is being raised, when it needs a bubble label other than its tone's.</summary>
        public string SpeechLabel { get; private set; }

        /// <summary>A message for the HUD rather than the speech bubble.</summary>
        public event Action<string> Hinted;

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

        /// <summary>Raised when a word is still ambiguous and the ask-when-unsure switch is on.</summary>
        public event Action<ClarificationAsk> ClarificationNeeded;

        /// <summary>Invented meanings for untaught words while bluffing is on.</summary>
        public BluffLog Bluffs { get; private set; } = new BluffLog();

        /// <summary>Careful-order proposals; null when the feature is unused.</summary>
        public Careful.CareController Care { get; set; }

        private struct PendingFetch
        {
            public string word;
            public string color;
            public Customer recipient;
            public string assumption;
            public bool recipientUnspecified;
        }

        private PendingFetch? waitingClarification;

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

        /// <summary>Whether it is limited to the words it was taught right now.</summary>
        public bool SpeaksInTaughtWords
        {
            get { return FeatureFlags.TaughtWordsSpeech && Lexicon != null; }
        }

        /// <summary>The current shift, for the translator subtitle and for when bluffing starts.</summary>
        public Func<int> ShiftNumber { get; set; }

        /// <summary>Want-board slot number for a customer (1-based), when the stall is wired.</summary>
        public Func<Customer, int> CustomerSlot { get; set; }
        public Func<bool> CounterCrowded { get; set; }

        public int CurrentShift { get { return ShiftNumber != null ? ShiftNumber() : 1; } }

        private Customer fetchRecipient;
        public Customer FetchRecipient => fetchRecipient;

        // Both travel states read the same customer reference. A reused slot cannot
        // silently take over a delivery when the original customer departs.
        public bool RedirectDelivery(Customer customer)
        {
            if (!IsBusy || !StallController.IsPresentForOrder(customer)) return false;
            fetchRecipient = customer;
            return true;
        }

        public Vector3 HandoffPosition
        {
            get
            {
                Vector3 point = DeliveryPoint.position;
                if (fetchRecipient == null) return point;
                // Stay on the staff side, directly across from this customer's queue slot.
                Vector3 along = DeliveryPoint.right;
                return point + along * Vector3.Dot(fetchRecipient.QueuePosition - point, along);
            }
        }

        public void Say(string line, SpeechTone tone = SpeechTone.Neutral)
        {
            Express(SpeechIntent.Remark(line, tone));
        }

        /// <summary>
        /// Something the player needs to understand to keep playing. With taught-words speech on it
        /// goes to the HUD in English while the alien just makes a noise; otherwise it is said as usual.
        /// </summary>
        public void SayInstruction(string line, SpeechTone tone = SpeechTone.Neutral, string word = null)
        {
            SpeechIntent intent = SpeechIntent.Instruction(line, tone);
            intent.facts = string.IsNullOrEmpty(word) ? null : new SpeechFacts { word = word };
            Express(intent);
        }

        /// <summary>
        /// Says what it means. The English is fixed by the caller; with taught-words speech off it is
        /// said exactly as given, otherwise it comes out in the alien's own words with the English as
        /// the translator subtitle, or on the HUD when the player needs it to keep playing.
        /// </summary>
        public void Express(SpeechIntent intent)
        {
            if (intent == null || string.IsNullOrEmpty(intent.plain))
            {
                return;
            }

            CancelIdleLine();

            if (!SpeaksInTaughtWords)
            {
                RaiseSpoke(intent.plain, intent.tone, intent.label);
                return;
            }

            SpeechFacts facts = intent.facts;
            string word = facts != null ? facts.word : null;
            bool question = intent.kind == SpeechKind.Question;

            if (intent.route == SpeechRoute.Hud)
            {
                Hinted?.Invoke(intent.plain);
                List<string> brief = Lexicon.IsSpeakable(word)
                    ? new List<string> { word.Trim().ToLowerInvariant(), question ? "?" : "..." }
                    : AlienLexicon.Noise(++speechSeed);
                RaiseOwnWords(brief, null, intent.tone, intent.label, question);
                return;
            }

            string itemWord = facts != null && facts.item != null
                ? Lexicon.WordFor(facts.item.ObjectId, facts.item.Descriptor)
                : facts != null && facts.evidence != null ? Lexicon.WordFor(facts.evidence.itemId, facts.evidence.item) : null;
            if (word == null && facts != null && facts.evidence != null)
            {
                word = facts.evidence.askedWord;
            }

            List<string> tokens = Lexicon.Translate(intent.plain, intent.tone, ++speechSeed, itemWord, word);
            RaiseOwnWords(tokens, intent.plain, intent.tone, intent.label, question);
        }

        /// <summary>A model-written or canned line from the flavour service.</summary>
        public void SayLine(FlavourLine line, SpeechTone tone, string label = null, SpeechFacts facts = null)
        {
            if (line == null)
            {
                return;
            }

            CancelIdleLine();

            if (line.tokens != null && SpeaksInTaughtWords)
            {
                RaiseOwnWords(line.tokens, line.subtitle, tone, label, false);
                return;
            }

            Express(new SpeechIntent { kind = SpeechKind.Remark, plain = line.text, tone = tone, label = label, facts = facts });
        }

        private void RaiseSpoke(string line, SpeechTone tone, string label)
        {
            SpeechLabel = label;
            try
            {
                Spoke?.Invoke(line, tone);
            }
            finally
            {
                SpeechLabel = null;
            }
        }

        private void RaiseOwnWords(IList<string> tokens, string plain, SpeechTone tone, string label, bool question)
        {
            string rendered = AlienLexicon.Render(tokens, tone, question);
            string shown = Lexicon.Highlight(rendered, "#" + ColorUtility.ToHtmlStringRGB(TaughtWordColor));
            string gist = !string.IsNullOrEmpty(plain) && EarthTranslator.ShownIn(CurrentShift) ? plain : null;

            SpeechLabel = label;
            try
            {
                SpokeWithGist?.Invoke(shown, gist, tone);
            }
            finally
            {
                SpeechLabel = null;
            }
        }

        /// <summary>A short note for the HUD, used when the alien's own words would not get it across.</summary>
        public void Hint(string message)
        {
            if (!string.IsNullOrEmpty(message))
            {
                Hinted?.Invoke(message);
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

            if (FeatureFlags.AskWhenUnsure && waitingClarification == null)
            {
                VocabularyEntry entry = Knowledge.Find(word);
                ClarificationAsk ask = ClarificationProbe.Build(entry, axis => AnswerClarification(axis), CurrentShift);
                if (ask != null && ClarificationNeeded != null)
                {
                    waitingClarification = new PendingFetch
                    {
                        word = word,
                        color = color,
                        recipient = recipient,
                        assumption = assumption,
                        recipientUnspecified = recipientUnspecified
                    };
                    if (Metrics != null)
                    {
                        Metrics.clarificationsAsked++;
                    }

                    Express(new SpeechIntent
                    {
                        kind = SpeechKind.Question,
                        plain = ask.prompt,
                        tone = SpeechTone.Neutral,
                        route = SpeechRoute.Hud,
                        facts = new SpeechFacts { word = word }
                    });
                    EnterListening();
                    ClarificationNeeded(ask);
                    return null;
                }
            }

            return ContinueFetch(word, color, recipient, assumption, recipientUnspecified);
        }

        private void AnswerClarification(GeneralizationAxis axis)
        {
            if (waitingClarification == null)
            {
                return;
            }

            PendingFetch pending = waitingClarification.Value;
            waitingClarification = null;
            VocabularyEntry entry = Knowledge != null ? Knowledge.Find(pending.word) : null;
            if (entry != null)
            {
                Knowledge.StageBelief(pending.word, axis, true);
            }

            ContinueFetch(pending.word, pending.color, pending.recipient, pending.assumption, pending.recipientUnspecified);
        }

        /// <summary>Resolves a pending clarification without the card, for tests.</summary>
        public void ResolveClarificationForTests(GeneralizationAxis axis)
        {
            AnswerClarification(axis);
        }

        public bool AwaitingClarification { get { return waitingClarification != null; } }

        private GuessResult ContinueFetch(string word, string color, Customer recipient, string assumption, bool recipientUnspecified)
        {
            if (Knowledge.Count == 0)
            {
                SayFrom(BarkLibrary.NothingTaught, SpeechTone.Nonsense);
            }

            LastFetchWord = word;
            fetchRecipient = recipient;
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
            FetchSerial++;
            LastEvidence = GuessEvidence.From(guess, word, Knowledge);
            DropVerdictLines();
            if (guess.target != null)
            {
                StartFetchLines();
            }

            BluffRecord bluff = null;
            if (FeatureFlags.Bluffing && CurrentShift >= 3 && Confidence != null && Confidence.Swagger >= 0.5f &&
                guess != null && guess.kind == GuessKind.Salience && !string.IsNullOrEmpty(word))
            {
                bluff = Bluffs.Invent(word, guess.target);
                guess.spokenReason = bluff.line;
            }

            if (GuessMade != null)
            {
                GuessMade(guess);
            }

            if (SpeaksInTaughtWords)
            {
                Express(new SpeechIntent
                {
                    kind = bluff != null ? SpeechKind.Bluff : SpeechKind.Reasoning,
                    plain = guess.spokenReason,
                    tone = bluff != null ? SpeechTone.Overreach : ToneFor(guess.kind),
                    route = SpeechRoute.Bubble,
                    label = bluff != null ? "bluffing?" : null,
                    facts = new SpeechFacts { word = word, item = guess.target, descriptor = guess.target != null ? guess.target.Descriptor : null, evidence = LastEvidence }
                });
                Hint(assumption);
            }
            else if (bluff != null)
            {
                SpeechLabel = "bluffing?";
                try
                {
                    Spoke?.Invoke(guess.spokenReason, SpeechTone.Overreach);
                }
                finally
                {
                    SpeechLabel = null;
                }
            }
            else
            {
                Say(string.IsNullOrEmpty(assumption) ? guess.spokenReason : guess.spokenReason + " " + assumption,
                    ToneFor(guess.kind));
            }

            if (guess.target == null)
            {
                Hint(guess.spokenReason);
                ClearTarget();
                Fsm.Change(new FollowState());
                return guess;
            }

            if (recipient != null && guess.kind != GuessKind.ExactMapping)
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
            Fsm.Change(new FetchingState(guess, word));
            return guess;
        }

        public void MarkTarget(GuessResult guess)
        {
            TargetCommitted?.Invoke(guess.target, guess.kind);

            if (FeatureFlags.Flavour && Flavour != null && guess == LastGuess && LastEvidence != null)
            {
                if (gloatTicket == null && sulkTicket == null)
                {
                    PrepareVerdictLines();
                }

                ExplainGuess(guess);
            }
        }

        /// <summary>
        /// Starts the explain line and both verdict reactions as soon as a fetch is committed, so the
        /// model can write them during the walk instead of after he is already standing there.
        /// </summary>
        private void StartFetchLines()
        {
            if (!FeatureFlags.Flavour || Flavour == null || LastEvidence == null)
            {
                return;
            }

            CancelIdleLine();
            string explainPlain = LastEvidence.Template();
            SpeechTone tone = ToneFor(LastGuess != null ? LastGuess.kind : GuessKind.Salience);
            explainTicket = Flavour.Request(Voiced(
                AlienPrompts.Explain(FetchSerial, LastEvidence, BeatFor(explainPlain)), LastEvidence, tone, explainPlain));
            PrepareVerdictLines();
        }

        /// <summary>
        /// Starts writing both possible reactions while the fetch is in progress, so whichever
        /// verdict comes is answered at once. The unused one is dropped.
        /// </summary>
        private void PrepareVerdictLines()
        {
            if (Flavour == null || LastEvidence == null)
            {
                return;
            }

            gloatPlain = BarkLibrary.Pick(BarkLibrary.Gloat);
            sulkPlain = BarkLibrary.Pick(BarkLibrary.Sulk);
            gloatTicket = Flavour.Request(Voiced(
                AlienPrompts.Gloat(FetchSerial, LastEvidence, BeatFor(gloatPlain)), LastEvidence, SpeechTone.Happy, gloatPlain));
            sulkTicket = Flavour.Request(Voiced(
                AlienPrompts.Sulk(FetchSerial, LastEvidence, BeatFor(sulkPlain)), LastEvidence, SpeechTone.Sad, sulkPlain));
        }

        /// <summary>Scene facts for the model: shift, customer mood, streak, recent words, plain gist.</summary>
        private FlavourBeat BeatFor(string plainGist)
        {
            var beat = new FlavourBeat
            {
                shiftNumber = CurrentShift,
                streak = MarketJuice.Streak,
                plainGist = plainGist,
                recentWords = RecentTaughtWords(3),
                recentLines = Flavour != null ? Flavour.RecentLines : null
            };

            if (fetchRecipient != null)
            {
                int slot = CustomerSlot != null ? CustomerSlot(fetchRecipient) : 0;
                beat.customer = slot > 0 ? "customer " + slot : "a waiting customer";
                float patience = fetchRecipient.PatienceFraction;
                beat.customerMood = patience > 0.6f ? "calm" : patience > 0.3f ? "restless" : "impatient";
            }

            return beat;
        }

        private List<string> RecentTaughtWords(int max)
        {
            var all = new List<string>();
            if (Knowledge == null)
            {
                return all;
            }

            foreach (string word in Knowledge.Words)
            {
                if (TextSafety.IsAcceptableTeachWord(word))
                {
                    all.Add(word);
                }
            }

            if (all.Count <= max)
            {
                return all;
            }

            return all.GetRange(all.Count - max, max);
        }

        /// <summary>
        /// The prompt as is, or its taught-words version when the alien may only use those;
        /// <paramref name="plain"/> is the English that version is subtitled with.
        /// </summary>
        private FlavourPrompt Voiced(FlavourPrompt prompt, GuessEvidence evidence, SpeechTone tone, string plain)
        {
            return SpeaksInTaughtWords
                ? AlienPrompts.InTaughtWords(prompt, Lexicon, evidence, tone, plain)
                : prompt;
        }

        /// <summary>
        /// Idle chatter waits briefly for a model-written remark, keeping the bubble on its thinking
        /// cue while the game remains responsive.
        /// </summary>
        public void SayIdle(string canned)
        {
            if (!FeatureFlags.Flavour || Flavour == null)
            {
                Say(canned);
                return;
            }

            if (idleAwaiting)
            {
                return;
            }

            if (idleTicket == null || (idleTicket.state != FlavourTicketState.Pending && idleTicket.state != FlavourTicketState.Ready))
            {
                idleTicket = RequestIdleLine();
            }

            if (idleTicket == null)
            {
                Say(canned);
                return;
            }

            if (idleTicket.state == FlavourTicketState.Ready)
            {
                FlavourLine line = Flavour.Take(idleTicket, () => canned);
                idleTicket = null;
                SayLine(line, SpeechTone.Neutral);
                return;
            }

            FlavourTicket ticket = idleTicket;
            int serial = idleSerial;
            idleAwaiting = true;
            CueThinking?.Invoke(SpeechTone.Neutral);
            Flavour.Await(ticket, SpokenReplyWaitSeconds, () => canned, line =>
            {
                if (serial != idleSerial || ticket != idleTicket)
                {
                    return;
                }

                idleAwaiting = false;
                idleTicket = null;
                SayLine(line, SpeechTone.Neutral);
            });
        }

        private FlavourTicket RequestIdleLine()
        {
            var known = new System.Collections.Generic.List<string>();
            foreach (string word in Knowledge.Words)
            {
                if (TextSafety.IsAcceptableTeachWord(word))
                {
                    known.Add(word);
                }
            }

            idleSerial++;
            return Flavour.Request(Voiced(
                AlienPrompts.Idle(idleSerial, known, BeatFor(IdleGist)), null, SpeechTone.Neutral, IdleGist));
        }

        private void CancelIdleLine()
        {
            idleSerial++;
            idleAwaiting = false;
            if (idleTicket != null && idleTicket.state == FlavourTicketState.Pending)
            {
                Flavour?.Cancel(idleTicket);
            }

            idleTicket = null;
        }

        private void DropVerdictLines()
        {
            if (Flavour != null)
            {
                Flavour.Cancel(explainTicket);
                Flavour.Cancel(gloatTicket);
                Flavour.Cancel(sulkTicket);
            }

            explainTicket = null;
            gloatTicket = null;
            sulkTicket = null;
            gloatPlain = null;
            sulkPlain = null;
        }

        /// <summary>Says why it picked what it picked, from the evidence only: the model's wording or the template.</summary>
        private void ExplainGuess(GuessResult guess)
        {
            int serial = FetchSerial;
            GuessEvidence evidence = LastEvidence;
            SpeechTone tone = ToneFor(guess.kind);
            string template = evidence != null ? evidence.Template() : guess.spokenReason;
            CancelIdleLine();
            CueThinking?.Invoke(tone);

            Action<FlavourLine> say = line =>
            {
                if (serial == FetchSerial && line != null && !string.IsNullOrEmpty(line.text))
                {
                    SayLine(line, tone, null, new SpeechFacts { evidence = evidence });
                }
            };

            if (explainTicket != null &&
                (explainTicket.state == FlavourTicketState.Pending || explainTicket.state == FlavourTicketState.Ready))
            {
                Flavour.Await(explainTicket, SpokenReplyWaitSeconds, () => template, say);
                return;
            }

            Flavour.Generate(Voiced(AlienPrompts.Explain(serial, evidence, BeatFor(template)), evidence, tone, template),
                SpokenReplyWaitSeconds, () => template, say);
        }

        /// <summary>
        /// Instant canned reaction, then a model line about this word if it arrives while the moment
        /// is still current. The model never changes what was learned.
        /// </summary>
        public void ReactToTeaching(string word, TeachOutcome outcome, InteractableObject pointedAt)
        {
            string canned = CannedTeachLine(word, outcome);
            SpeechTone tone = outcome == TeachOutcome.HypothesisNarrowed
                ? SpeechTone.Confident
                : outcome == TeachOutcome.AlreadyKnown ? SpeechTone.Neutral : SpeechTone.Happy;

            if (!FeatureFlags.Flavour || Flavour == null || string.IsNullOrEmpty(word) ||
                !TextSafety.IsAcceptableTeachWord(word))
            {
                Say(canned, tone);
                return;
            }

            CancelIdleLine();
            if (teachTicket != null && teachTicket.state == FlavourTicketState.Pending)
            {
                Flavour.Cancel(teachTicket);
            }

            int serial = ++teachSerial;
            teachTicket = Flavour.Request(Voiced(
                AlienPrompts.Taught(serial, word, TeachOutcomeLabel(outcome), TeachContext(word, pointedAt), BeatFor(canned)),
                null,
                tone,
                canned));

            if (teachTicket == null)
            {
                Say(canned, tone);
                return;
            }

            if (teachTicket.state != FlavourTicketState.Pending)
            {
                FlavourLine ready = Flavour.Take(teachTicket, () => canned);
                teachTicket = null;
                SayLine(ready, tone);
                return;
            }

            CueThinking?.Invoke(tone);
            Flavour.Await(teachTicket, SpokenReplyWaitSeconds, () => canned, line =>
            {
                if (serial != teachSerial)
                {
                    return;
                }

                teachTicket = null;
                SayLine(line, tone);
            });
        }

        private string CannedTeachLine(string word, TeachOutcome outcome)
        {
            GeneralizationAxis featureAxis = GeneralizationAxis.Exact;
            if (CurrentShift == 2 && ShiftFeatures.TryGetAxis(word, out featureAxis))
            {
                string dimension = "color";
                if (outcome == TeachOutcome.AlreadyKnown)
                {
                    return "Right: \"" + word + "\" describes this object's " + dimension + ". I knew that, obviously.";
                }

                if (outcome == TeachOutcome.HypothesisNarrowed)
                {
                    return "\"" + word + "\" describes this object's " + dimension + ". Much less confusing.";
                }

                return "Got it: \"" + word + "\" describes this object's " + dimension + ". Brilliant, I know.";
            }

            switch (outcome)
            {
                case TeachOutcome.HypothesisNarrowed:
                    return string.Format(BarkLibrary.Pick(BarkLibrary.Narrowed), word);
                case TeachOutcome.AlreadyKnown:
                    return string.Format("I already know that one is a \"{0}\".", word);
                default:
                    return string.Format(BarkLibrary.Pick(BarkLibrary.Taught), word);
            }
        }

        private string TeachContext(string word, InteractableObject pointedAt)
        {
            var builder = new System.Text.StringBuilder();
            if (pointedAt != null)
            {
                builder.Append("- They pointed at: a ").Append(GuessEvidence.Phrase(pointedAt.Descriptor)).Append('\n');
            }

            VocabularyEntry entry = Knowledge != null ? Knowledge.Find(word) : null;
            ConceptHypothesis belief = entry != null ? entry.hypothesis : null;
            if (belief != null)
            {
                GeneralizationAxis featureAxis = GeneralizationAxis.Exact;
                bool featureWord = CurrentShift == 2 && ShiftFeatures.TryGetAxis(word, out featureAxis);
                if (featureWord)
                {
                    builder.Append("- This is a feature word, not the object's name; it describes the object's ")
                        .Append("color").Append(".\n");
                }

                builder.Append("- You now think \"").Append(word).Append("\" means ");
                if (belief.axis == GeneralizationAxis.Exact || belief.anchorDescriptor == null)
                {
                    builder.Append("only that exact ").Append(GuessEvidence.Phrase(belief.anchorDescriptor));
                }
                else
                {
                    builder.Append("anything ").Append(belief.anchorDescriptor.DescribeAxis(belief.axis));
                }

                builder.Append(belief.axisLocked ? " (they confirmed it)" : " (your guess, and it may be too broad)").Append('\n');
            }

            return builder.ToString();
        }

        private static string TeachOutcomeLabel(TeachOutcome outcome)
        {
            switch (outcome)
            {
                case TeachOutcome.HypothesisNarrowed:
                    return "you narrowed what the word means";
                case TeachOutcome.AlreadyKnown:
                    return "you already knew this object by that word";
                default:
                    return "this is a new word";
            }
        }

        public void SayGloat()
        {
            if (!FeatureFlags.Flavour || Flavour == null)
            {
                SayFrom(BarkLibrary.Gloat, SpeechTone.Happy);
                return;
            }

            SayVerdictLine(true);
        }

        public void SaySulk()
        {
            if (!FeatureFlags.Flavour || Flavour == null)
            {
                SayFrom(BarkLibrary.Sulk, SpeechTone.Sad);
                return;
            }

            SayVerdictLine(false);
        }

        private void SayVerdictLine(bool accepted)
        {
            SpeechTone tone = accepted ? SpeechTone.Happy : SpeechTone.Sad;
            string plain = accepted
                ? gloatPlain ?? BarkLibrary.Pick(BarkLibrary.Gloat)
                : sulkPlain ?? BarkLibrary.Pick(BarkLibrary.Sulk);
            FlavourTicket ticket = accepted ? gloatTicket : sulkTicket;

            if (ticket == null || ticket.state != FlavourTicketState.Pending)
            {
                FlavourLine line = Flavour.Take(ticket, () => plain);
                if (accepted)
                {
                    gloatTicket = null;
                }
                else
                {
                    sulkTicket = null;
                }

                DropVerdictLines();
                SayLine(line, tone, null, new SpeechFacts { evidence = LastEvidence });
                return;
            }

            int serial = FetchSerial;
            CancelIdleLine();
            CueThinking?.Invoke(tone);
            Flavour.Await(ticket, SpokenReplyWaitSeconds, () => plain, line =>
            {
                if (serial != FetchSerial)
                {
                    return;
                }

                if (accepted)
                {
                    gloatTicket = null;
                }
                else
                {
                    sulkTicket = null;
                }

                DropVerdictLines();
                SayLine(line, tone, null, new SpeechFacts { evidence = LastEvidence });
            });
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
                if (IsBusy)
                {
                    Hint("Previous order interrupted. Nothing was handed over.");
                    ClearTarget();
                    ReturnCarriedHome();
                }
                Fsm.Change(new ListeningState());
            }
        }

        public void ReturnToFollow()
        {
            waitingClarification = null;
            ReturnCarriedHome();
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
            if (agent == null || !agent.isActiveAndEnabled || (!agent.isOnNavMesh && !Reseat()))
            {
                return;
            }

            agent.isStopped = false;
            agent.SetDestination(position);
        }

        /// <summary>
        /// Puts an agent that missed the startup bake back on the surface. The scene's spawn point can
        /// sit just off the baked mesh, and an agent off the mesh silently ignores every destination.
        /// </summary>
        public bool Reseat()
        {
            if (agent == null || !agent.isActiveAndEnabled)
            {
                return false;
            }

            if (agent.isOnNavMesh)
            {
                return true;
            }

            var filter = new NavMeshQueryFilter { agentTypeID = agent.agentTypeID, areaMask = agent.areaMask };
            NavMeshHit hit;
            if (!NavMesh.SamplePosition(transform.position, out hit, 8f, filter))
            {
                return false;
            }

            return agent.Warp(hit.position);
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

            if (Carried == item)
            {
                Carried = null;
            }
            else if (!IsBusy || LastGuess?.target != item)
            {
                return;
            }
            ReturnToFollow();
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
