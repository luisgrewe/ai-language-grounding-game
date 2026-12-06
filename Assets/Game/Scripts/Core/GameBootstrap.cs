using System.Collections.Generic;
using System.Text;
using GroundingGame.Careful;
using GroundingGame.Companion;
using GroundingGame.Flavour;
using GroundingGame.Knowledge;
using GroundingGame.Language;
using GroundingGame.Persistence;
using GroundingGame.Player;
using GroundingGame.Stall;
using GroundingGame.Teaching;
using GroundingGame.UI;
using GroundingGame.World;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace GroundingGame.Core
{
    /// <summary>
    /// Assembles the game. Loads the profile, rebuilds the alien's memory from it, wires the stall
    /// to the companion and the UI to both, then opens the shift.
    /// </summary>
    public class GameBootstrap : MonoBehaviour
    {
        [Header("World")]
        [SerializeField] private PlayerController playerRig;
        [SerializeField] private Camera viewCamera;
        [SerializeField] private SelectionController selection;
        [SerializeField] private PlayerCarry carry;
        [SerializeField] private CompanionBrain companion;
        [SerializeField] private TargetMarker targetMarker;
        [SerializeField] private StallController stall;
        [SerializeField] private ConsequenceDriver consequences;

        [Header("Systems")]
        [SerializeField] private SaveSystem saveSystem;
        [SerializeField] private TeachController teach;
        [SerializeField] private InstructionController instruct;
        [SerializeField] private VerdictController verdict;

        [Header("Interface")]
        [SerializeField] private GameHud hud;
        [SerializeField] private SpeechBubble speechBubble;
        [SerializeField] private TextPromptPanel teachPrompt;
        [SerializeField] private TextPromptPanel instructPrompt;
        [SerializeField] private VocabularyPanel vocabularyPanel;
        [SerializeField] private DebriefScreen debrief;
        [SerializeField] private PauseMenu pauseMenu;

        [Header("Language")]
        [Tooltip("Lets the player type an order with F2 in the order prompt. T always opens the structured selector.")]
        [SerializeField] private bool useLocalLlm = true;
        [SerializeField] private string ollamaUrl = "http://localhost:11434";
        [Tooltip("Installed Ollama model for lines and typed orders. qwen3:4b is the fast funny default.")]
        [SerializeField] private string ollamaModel = "qwen3:4b";
        [Tooltip("How long a typed order may take before the selector opens with what could be parsed.")]
        [SerializeField] private float llmTimeoutSeconds = 10f;

        [Header("Phase 2 features (each logged per shift; -baseline turns all off)")]
        [Tooltip("Lines the alien says are written by the local model. Off: every line comes from BarkLibrary.")]
        [SerializeField] private bool flavour = true;
        [Tooltip("The alien speaks only with words it was taught, with an English subtitle. Needs flavour. Off so the model's own line is what he says.")]
        [SerializeField] private bool taughtWordsSpeech = false;
        [Tooltip("When a word could mean different things, the alien asks which before fetching.")]
        [SerializeField] private bool askWhenUnsure = true;
        [Tooltip("From shift 3, a cocky alien sometimes invents a meaning for a word it was never taught.")]
        [SerializeField] private bool bluffing = true;
        [Tooltip("Customers ask for fragile, dangerous or living items to be handled with care.")]
        [SerializeField] private bool beCareful = true;
        [SerializeField] private CareProposer careProposer = CareProposer.Llm;

        private GameContext ctx;
        private OllamaService ollama;
        private OllamaInterpreter llm;
        private FlavourService flavourService;

        /// <summary>Everything wired together, available once Start has run.</summary>
        public GameContext Context { get { return ctx; } }

        /// <summary>Used by the scene builder to wire the generated hierarchy from code.</summary>
        public void Configure(
            PlayerController playerRigRef,
            Camera cameraRef,
            SelectionController selectionRef,
            PlayerCarry carryRef,
            CompanionBrain companionRef,
            TargetMarker markerRef,
            StallController stallRef,
            ConsequenceDriver consequencesRef,
            SaveSystem saveRef,
            TeachController teachRef,
            InstructionController instructRef,
            VerdictController verdictRef,
            GameHud hudRef,
            SpeechBubble speechRef,
            TextPromptPanel teachPromptRef,
            TextPromptPanel instructPromptRef,
            VocabularyPanel vocabularyRef,
            DebriefScreen debriefRef,
            PauseMenu pauseRef)
        {
            playerRig = playerRigRef;
            viewCamera = cameraRef;
            selection = selectionRef;
            carry = carryRef;
            companion = companionRef;
            targetMarker = markerRef;
            stall = stallRef;
            consequences = consequencesRef;
            saveSystem = saveRef;
            teach = teachRef;
            instruct = instructRef;
            verdict = verdictRef;
            hud = hudRef;
            speechBubble = speechRef;
            teachPrompt = teachPromptRef;
            instructPrompt = instructPromptRef;
            vocabularyPanel = vocabularyRef;
            debrief = debriefRef;
            pauseMenu = pauseRef;
        }

        private void Start()
        {
            ShelfReadability.Apply();
            MarketAtmosphere.Apply();

            FeatureFlags.Apply(FeatureFlags.FromCommandLine(System.Environment.GetCommandLineArgs(), new FlagSet
            {
                flavour = flavour,
                taughtWordsSpeech = taughtWordsSpeech,
                askWhenUnsure = askWhenUnsure,
                bluffing = bluffing,
                beCareful = beCareful,
                careProposer = careProposer
            }));
            Debug.Log("[GameBootstrap] Features: " + FeatureFlags.Snapshot().Describe());

            PlayerProfile profile = saveSystem.LoadOrCreate();

            var knowledge = new KnowledgeBase(profile.knowledgeSeed);
            knowledge.DescriptorLookup = WorldRegistry.DescriptorFor;
            knowledge.Import(profile.vocabulary);

            var metrics = new SessionMetrics();

            saveSystem.Bind(knowledge);

            companion.Initialize(knowledge, metrics, profile.knowledgeSeed);
            companion.PlayerTarget = playerRig.transform;
            playerRig.Companion = companion;
            companion.DeliveryPoint = stall.CounterPoint;

            stall.Initialize(knowledge, metrics, companion, consequences, profile, saveSystem);

            teach.Initialize(knowledge, companion);
            verdict.Initialize(knowledge, metrics, companion);
            instruct.Initialize(knowledge, metrics, companion);
            instruct.Stall = stall;
            SetUpLanguage();
            SetUpFlavour();

            carry.DeliveryHandler = stall.TryPlayerDelivery;
            carry.CounterPoint = stall.CounterPoint;

            ctx = new GameContext
            {
                Knowledge = knowledge,
                Metrics = metrics,
                Profile = profile,
                Save = saveSystem,
                Companion = companion,
                Stall = stall,
                Consequences = consequences,
                Teach = teach,
                Instruct = instruct,
                Verdict = verdict,
                Selection = selection,
                Carry = carry,
                PlayerRig = playerRig,
                Interpreter = instruct.FreeText,
                Ollama = ollama,
                Flavour = flavourService
            };

            ShiftDiary diary = gameObject.GetComponent<ShiftDiary>();
            if (diary == null)
            {
                diary = gameObject.AddComponent<ShiftDiary>();
            }

            diary.Initialize(stall, verdict, companion, knowledge, flavourService, metrics);
            ctx.Diary = diary;
            stall.Diary = diary;

            CareController care = gameObject.GetComponent<CareController>();
            if (care == null)
            {
                care = gameObject.AddComponent<CareController>();
            }

            companion.Care = care;
            ctx.Care = care;

            WireInterface();
            WireGameplay();

            Greet(knowledge);

            stall.BeginShift(profile.shiftNumber);
        }

        private void SetUpLanguage()
        {
            if (!useLocalLlm)
            {
                instruct.SetFreeTextInterpreter(null);
                return;
            }

            llm = gameObject.GetComponent<OllamaInterpreter>();
            if (llm == null)
            {
                llm = gameObject.AddComponent<OllamaInterpreter>();
            }

            llm.StatusChanged += OnLlmStatusChanged;
            llm.Configure(EnsureOllama(), llmTimeoutSeconds, stall.RecipientSlotCount);
            instruct.SetFreeTextInterpreter(llm);
            ollama.Configure(ollamaUrl, ollamaModel);
        }

        private OllamaService EnsureOllama()
        {
            if (ollama != null)
            {
                return ollama;
            }

            ollama = gameObject.GetComponent<OllamaService>();
            if (ollama == null)
            {
                ollama = gameObject.AddComponent<OllamaService>();
            }

            ollama.FlavourHold = () => InputGate.PanelOpen || (instruct != null && instruct.IsInterpreting);
            return ollama;
        }

        private void SetUpFlavour()
        {
            flavourService = gameObject.GetComponent<FlavourService>();
            if (flavourService == null)
            {
                flavourService = gameObject.AddComponent<FlavourService>();
            }

            flavourService.SetBackend(new OllamaFlavourBackend(EnsureOllama()));
            stall.Flavour = flavourService;
            companion.Flavour = flavourService;
            companion.Lexicon = new AlienLexicon(companion.Knowledge);
            companion.ShiftNumber = () => ctx != null && ctx.Profile != null ? ctx.Profile.shiftNumber : 1;
            companion.CustomerSlot = c => stall != null ? stall.SlotNumberFor(c) : 0;

            FeatureFlags.Changed += ConnectFlavourIfNeeded;
            ConnectFlavourIfNeeded();
        }

        /// <summary>With typed orders off, the model is only contacted once flavour is switched on.</summary>
        private void ConnectFlavourIfNeeded()
        {
            if (FeatureFlags.Flavour && ollama != null && ollama.Status == LlmStatus.Disabled)
            {
                ollama.Configure(ollamaUrl, ollamaModel);
            }
        }

        private void OnDestroy()
        {
            FeatureFlags.Changed -= ConnectFlavourIfNeeded;
            if (verdict != null)
            {
                verdict.CorrectionApplied -= OnFeatureCorrectionApplied;
            }
        }

        private void OnLlmStatusChanged(LlmStatus status)
        {
            if (hud != null && hud.Coach != null)
            {
                hud.Coach.SetSimpleHearing(status == LlmStatus.Offline || status == LlmStatus.ModelMissing);
            }
        }

        private void WireInterface()
        {
            hud.Initialize(ctx, viewCamera);
            speechBubble.Bind(companion, viewCamera);
            vocabularyPanel.Initialize(ctx);
            debrief.Initialize(ctx);
            pauseMenu.Initialize(ctx);
            CreateBrainView();
            CreatePhaseTwoCards();

            teach.TeachPromptRequested += OpenTeachPrompt;
            teach.Taught += OnWordTaught;
            verdict.CorrectionApplied += OnFeatureCorrectionApplied;
            instruct.InstructPromptRequested += OpenInstructPrompt;
            instruct.FreeTextInterpreted += OpenStructuredPrompt;

            stall.ShiftEnded += debrief.Show;
            stall.ShiftStarted += OnShiftStarted;
            stall.DeliveryJudged += OnDeliveryJudged;
            debrief.ContinueRequested += OnContinueToNextShift;
            companion.ClarificationNeeded += OnClarificationNeeded;
            if (ctx.Care != null)
            {
                ctx.Care.ProposalReady += OnCareProposal;
            }

            pauseMenu.VocabularyRequested += vocabularyPanel.Open;
            pauseMenu.NewGameRequested += OnNewGame;
        }

        /// <summary>Built at runtime under the pause menu's layer, so the scene file stays as it is.</summary>
        private void CreateBrainView()
        {
            GameObject layer = UiFactory.Node(pauseMenu.transform.parent, "BrainView");
            UiFactory.Stretch(layer.GetComponent<RectTransform>());
            layer.transform.SetSiblingIndex(pauseMenu.transform.GetSiblingIndex());

            BrainView view = layer.AddComponent<BrainView>();
            view.Initialize(ctx);
            ctx.Brain = view;
        }

        private void CreatePhaseTwoCards()
        {
            Transform parent = pauseMenu.transform.parent;
            GameObject choicesGo = UiFactory.Node(parent, "ChoiceCard");
            UiFactory.Stretch(choicesGo.GetComponent<RectTransform>());
            choicesGo.transform.SetSiblingIndex(pauseMenu.transform.GetSiblingIndex());
            ctx.Choices = choicesGo.AddComponent<ChoiceCard>();

            GameObject contradictionGo = UiFactory.Node(hud.transform, "ContradictionCard");
            UiFactory.Stretch(contradictionGo.GetComponent<RectTransform>());
            ctx.Contradictions = contradictionGo.AddComponent<ContradictionCard>();
        }

        private void OnClarificationNeeded(ClarificationAsk ask)
        {
            if (ctx.Choices == null || ask == null)
            {
                companion.ResolveClarificationForTests(ask != null ? ask.first : GeneralizationAxis.Exact);
                return;
            }

            ctx.Choices.Show(
                "Zib is unsure",
                ask.prompt,
                LabelAxis(ask.first),
                LabelAxis(ask.second),
                () => ask.Choose(ask.first),
                () => ask.Choose(ask.second),
                () => ask.Choose(ask.first));
        }

        private static string LabelAxis(GeneralizationAxis axis)
        {
            switch (axis)
            {
                case GeneralizationAxis.Color: return "colour";
                case GeneralizationAxis.Shape: return "shape";
                case GeneralizationAxis.Size: return "size";
                case GeneralizationAxis.Category: return "kind";
                default: return "exact item";
            }
        }

        private void OnCareProposal(CareProposal proposal, CareSituation situation, System.Action<HandlingAction> continueWith)
        {
            if (ctx.Choices == null || proposal == null)
            {
                continueWith(proposal != null ? proposal.action : HandlingAction.Normal);
                return;
            }

            HandlingAction alt = proposal.action == HandlingAction.Slow ? HandlingAction.Cradle : HandlingAction.Slow;
            ctx.Choices.Show(
                "Handle with care?",
                proposal.rationale + " Suggested: " + proposal.action + " (" + proposal.confidence + ").",
                proposal.action.ToString(),
                alt.ToString(),
                () =>
                {
                    ctx.Care.Remember(situation, proposal.action, true);
                    continueWith(proposal.action);
                },
                () =>
                {
                    ctx.Care.Remember(situation, alt, true);
                    continueWith(alt);
                },
                () => continueWith(proposal.action));
        }

        private void OnDeliveryJudged(DeliveryAttempt attempt, Customer customer, bool correct, ConsequenceEvent consequence)
        {
            if (attempt == null || companion == null || companion.Bluffs == null)
            {
                return;
            }

            companion.Bluffs.MarkJudged(attempt.word, correct);
            if (!FeatureFlags.Bluffing || companion.Bluffs.Last == null ||
                !string.Equals(companion.Bluffs.Last.word, attempt.word, System.StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            string wanted = null;
            if (customer != null && customer.Order != null && customer.Order.acceptableObjectIds != null &&
                customer.Order.acceptableObjectIds.Length > 0)
            {
                InteractableObject stock = WorldRegistry.Find(customer.Order.acceptableObjectIds[0]);
                wanted = stock != null ? GuessEvidence.Phrase(stock.Descriptor) : customer.Order.acceptableObjectIds[0];
            }

            string card = companion.Bluffs.ContradictionCard(wanted);
            if (string.IsNullOrEmpty(card))
            {
                return;
            }

            if (ctx.Contradictions != null)
            {
                ctx.Contradictions.Show(card);
            }
            else
            {
                companion.Hint(card);
            }
        }

        private void WireGameplay()
        {
            stall.CorrectionRequested += verdict.Begin;

            if (targetMarker != null)
            {
                companion.TargetCommitted += targetMarker.Show;
                companion.TargetCleared += targetMarker.Hide;
            }
        }

        private void Greet(KnowledgeBase knowledge)
        {
            if (knowledge.Count == 0)
            {
                companion.SayFrom(BarkLibrary.Greeting, SpeechTone.Happy);
                return;
            }

            string remembered = null;
            foreach (string word in knowledge.Words)
            {
                remembered = word;
                break;
            }

            companion.Say(
                string.Format(
                    "I still remember \"{0}\". {1} word{2} from last time. I am basically fluent.",
                    remembered,
                    knowledge.Count,
                    knowledge.Count == 1 ? string.Empty : "s"),
                SpeechTone.Overreach);
        }

        // --- Prompts -------------------------------------------------------

        private void OpenTeachPrompt(InteractableObject target)
        {
            string required = WaitingWord();
            string featureWord = FeatureWordForPrompt(required);
            bool featureLesson = !string.IsNullOrEmpty(featureWord);
            teachPrompt.Open(
                featureLesson ? "teach a feature" : "teach a word",
                featureLesson ? "What feature is this?" : "What is this called?",
                BuildTeachSubtitle(target, required, featureWord),
                !string.IsNullOrEmpty(required) ? required : featureLesson ? featureWord : "type a word...",
                UiTheme.Cyan,
                teach.SubmitWord,
                teach.CancelPrompt);
        }

        /// <summary>
        /// Explains the stakes of the gesture: naming something new, or offering a second example
        /// of a word the alien has already over-generalised.
        /// </summary>
        private string BuildTeachSubtitle(InteractableObject target, string required, string featureWord)
        {
            string lead = string.IsNullOrEmpty(required)
                ? string.Empty
                : "Type " + required + ". That is the word the customer is using. ";

            if (target == null || ctx == null)
            {
                return lead;
            }

            if (!string.IsNullOrEmpty(featureWord))
            {
                string anchor = FeatureAnchorName(featureWord);
                if (!string.IsNullOrEmpty(anchor))
                {
                    return lead + "This is a feature lesson. Use the " + anchor +
                        " on the shelf as your example. Point at it to teach what \"" + featureWord + "\" means.";
                }
            }

            var matching = new List<VocabularyEntry>();
            foreach (VocabularyEntry entry in ctx.Knowledge.Entries)
            {
                if (ConceptMatcher.Matches(entry.hypothesis, target.ObjectId, target.Descriptor))
                {
                    matching.Add(entry);
                }
            }

            if (matching.Count == 0)
            {
                return lead + "Point at the object, type the customer's word, and your assistant will fetch that object.";
            }

            var builder = new StringBuilder(lead);
            builder.Append("It already thinks this is ");
            for (int i = 0; i < matching.Count; i++)
            {
                if (i > 0)
                {
                    builder.Append(" and ");
                }

                builder.Append('"').Append(matching[i].Word).Append('"');
            }

            builder.Append(". Teaching the same word again here confirms the pattern; a new word adds another label.");
            return builder.ToString();
        }

        private bool IsFeatureOrder(string word)
        {
            return ShiftFeatures.IsFeatureShift(stall != null ? stall.CurrentShift : null)
                && ShiftFeatures.IsFeatureWord(word);
        }

        private string FeatureWordForPrompt(string required)
        {
            return IsFeatureOrder(required) ? required : CurrentFeatureOrderWord();
        }

        private string CurrentFeatureOrderWord()
        {
            Customer present = stall != null ? stall.FindPresent() : null;
            string word = present != null && present.Order != null ? present.Order.requestedWord : null;
            return IsFeatureOrder(word) ? word : null;
        }

        private string FeatureAnchorName(string word)
        {
            Customer present = stall != null ? stall.FindPresent() : null;
            if (present == null || present.Order == null || present.Order.requestedWord != word)
            {
                return null;
            }

            string[] ids = present.Order.acceptableObjectIds;
            if (ids == null || ids.Length == 0)
            {
                return null;
            }

            InteractableObject anchor = WorldRegistry.Find(ids[0]);
            return anchor != null ? anchor.DisplayName : null;
        }

        private void OnWordTaught(TeachReport report)
        {
            StageFeatureBelief(report);
            string word = report != null && report.entry != null ? report.entry.Word : null;
            // Want-board presence (arriving or waiting), not only Phase.Waiting — otherwise teach
            // while they walk up never arms the T word prefill.
            bool present = stall != null && stall.FindPresent() != null;
            instruct.NoteTeachPrefill(word, present);
        }

        private void OnFeatureCorrectionApplied(TeachReport report)
        {
            StageFeatureBelief(report);
        }

        private void StageFeatureBelief(TeachReport report)
        {
            if (report == null || report.entry == null || ctx == null || ctx.Knowledge == null ||
                !ShiftFeatures.IsFeatureShift(stall != null ? stall.CurrentShift : null))
            {
                return;
            }

            GeneralizationAxis axis;
            if (ShiftFeatures.TryGetAxis(report.entry.Word, out axis))
            {
                ctx.Knowledge.StageBelief(report.entry.Word, axis, true);
            }
        }

        private void OpenInstructPrompt()
        {
            string word = WaitingWord();
            instruct.HintWord = word;
            ActionProposal heard = instruct.TakePendingHeard();
            if (heard != null)
            {
                OpenStructuredPrompt(heard);
                return;
            }

            // Prefer a just-taught word (customer was already present) over the unknown-order hint.
            string prefill = instruct.PendingPrefillWord;
            OpenStructuredPrompt(new ActionProposal
            {
                targetWord = !string.IsNullOrEmpty(prefill) ? prefill : word
            });
        }

        /// <summary>The optional F2 mode: type the order, then review what was understood in the selector.</summary>
        private void OpenTypedPrompt(ActionProposal draft)
        {
            string word = instruct.HintWord;
            string placeholder = string.IsNullOrEmpty(word) ? "bring the ... to customer 1" : "bring the " + word;
            instructPrompt.Open(
                "give an order",
                "Say it in your own words",
                BuildInstructSubtitle(word),
                placeholder,
                UiTheme.Amber,
                instruct.SubmitFreeText,
                instruct.CancelPrompt,
                () => OpenStructuredPrompt(draft));
        }

        private void OpenStructuredPrompt(ActionProposal draft)
        {
            bool typed = draft.source == InputSource.Typed;
            ShiftDefinition shift = stall != null ? stall.CurrentShift : null;
            bool featureShift = ShiftFeatures.IsFeatureShift(shift);
            int shiftNumber = shift != null ? shift.shiftNumber : 1;

            var targets = BuildTargetChoices(featureShift, shiftNumber);
            string[] columnLabels = featureShift
                ? new[] { "Feature", "Color", "Customer" }
                : new[] { shiftNumber <= 1 ? "Object" : "Word", "Color", "Customer" };

            var availableColors = new SortedSet<string>();
            foreach (var item in WorldRegistry.Fetchable())
            {
                if (item.Descriptor != null && item.Descriptor.color != ColorTag.None)
                {
                    availableColors.Add(item.Descriptor.color.ToString().ToUpperInvariant());
                }
            }

            var colors = new List<string> { "ANY" };
            colors.AddRange(availableColors);

            var recipients = new List<string> { "ANY" };
            var slots = new List<int> { 0 };
            int presentCount = 0;
            int firstPresentSlot = 0;
            for (int slot = 1; slot <= stall.RecipientSlotCount; slot++)
            {
                if (stall.PresentInSlot(slot) == null) continue;

                presentCount++;
                if (firstPresentSlot == 0)
                {
                    firstPresentSlot = slot;
                }

                recipients.Add("Customer " + slot);
                slots.Add(slot);
            }

            string parsedTarget = ConceptMatcher.Normalize(draft.targetWord);

            // A typed word the alien was never taught stays selectable: it will borrow a similar
            // word or go for something salient, which is the point of the lesson.
            // Also keep a taught object selectable on a feature shift when F2 named it.
            if (typed && draft.failureReason == InterpretFailure.None && !draft.anyTarget &&
                parsedTarget.Length > 0 && !targets.Contains(parsedTarget))
            {
                targets.Insert(1, parsedTarget);
            }
            else if (!typed && parsedTarget.Length > 0 && !targets.Contains(parsedTarget) &&
                     ctx.Knowledge != null && ctx.Knowledge.Knows(parsedTarget))
            {
                // Prefill after teach must land in column 1 even if the word is a feature that
                // would otherwise only appear once classified into this shift's list.
                targets.Insert(1, parsedTarget);
            }

            int targetIndex = typed && draft.anyTarget ? 0 : targets.IndexOf(parsedTarget);
            int colorIndex = colors.FindIndex(color =>
                string.Equals(color, draft.color, System.StringComparison.OrdinalIgnoreCase));
            bool heardPresentSlot = typed && draft.recipientSlot != 0 && stall.PresentInSlot(draft.recipientSlot) != null;
            int defaultRecipientSlot = heardPresentSlot
                ? draft.recipientSlot
                : presentCount == 1 ? firstPresentSlot : draft.recipientSlot;
            int slotIndex = slots.IndexOf(defaultRecipientSlot);
            int[] indices = { Mathf.Max(0, targetIndex), Mathf.Max(0, colorIndex), Mathf.Max(0, slotIndex) };
            int[] prefilled = (int[])indices.Clone();

            string subtitle = typed
                ? HeardSummary(draft, featureShift)
                : (featureShift
                    ? "Send a taught feature word. Colour is a shelf filter, not the feature itself."
                    : "Fetch an object and deliver it. Add a colour or customer to narrow the choice.");

            instructPrompt.OpenChoices(
                subtitle,
                new[] { targets.ToArray(), colors.ToArray(), recipients.ToArray() },
                indices,
                chosen => instruct.SubmitProposal(new ActionProposal
                {
                    actionType = GameActionType.Fetch,
                    targetWord = chosen[0] == 0 ? null : targets[chosen[0]],
                    anyTarget = chosen[0] == 0,
                    color = chosen[1] == 0 ? null : colors[chosen[1]],
                    recipientSlot = slots[chosen[2]],
                    source = typed ? InputSource.Typed : InputSource.Structured,
                    editedAfterParse = typed && !SameChoices(prefilled, chosen)
                }),
                instruct.CancelPrompt,
                instruct.FreeTextAvailable ? () => OpenTypedPrompt(draft) : (System.Action)null,
                columnLabels);
        }

        /// <summary>
        /// Column 1 choices: Shift 1 objects only; Shift 2 taught feature words (set + Color/Size
        /// axis); later shifts keep the full vocabulary. Feature words never appear in the Shift 1
        /// object list.
        /// </summary>
        private List<string> BuildTargetChoices(bool featureShift, int shiftNumber)
        {
            var objects = new List<string>();
            var features = new List<string>();
            if (ctx != null && ctx.Knowledge != null)
            {
                foreach (VocabularyEntry entry in ctx.Knowledge.Entries)
                {
                    if (entry == null || string.IsNullOrEmpty(entry.Word))
                    {
                        continue;
                    }

                    if (ShiftFeatures.IsFeatureConcept(entry.Word, entry, featureShift))
                    {
                        features.Add(entry.Word);
                    }
                    else
                    {
                        objects.Add(entry.Word);
                    }
                }
            }

            objects.Sort(System.StringComparer.OrdinalIgnoreCase);
            features.Sort(System.StringComparer.OrdinalIgnoreCase);

            var targets = new List<string> { "ANY" };
            if (featureShift)
            {
                targets.AddRange(features);
            }
            else if (shiftNumber <= 1)
            {
                targets.AddRange(objects);
            }
            else
            {
                targets.AddRange(objects);
                targets.AddRange(features);
            }

            return targets;
        }

        private static bool SameChoices(int[] a, int[] b)
        {
            for (int i = 0; i < a.Length; i++)
            {
                if (a[i] != b[i])
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>
        /// Shows the player what the model took from their sentence, separately from what the alien
        /// will then decide the words mean.
        /// </summary>
        private string HeardSummary(ActionProposal heard, bool featureShift)
        {
            switch (heard.failureReason)
            {
                case InterpretFailure.TimedOut:
                    return "It took too long to think, so choose the order here. ENTER sends.";
                case InterpretFailure.BackendUnavailable:
                    return "The local helper is offline, so choose the order here. ENTER sends.";
                case InterpretFailure.None:
                    break;
                default:
                    return "It did not hear an order in \"" + heard.rawText + "\". Choose it here.";
            }

            string anyLabel = featureShift ? "ANY feature" : "ANY object";
            string target = heard.anyTarget || string.IsNullOrEmpty(heard.targetWord) ? anyLabel : heard.targetWord;
            string color = string.IsNullOrEmpty(heard.color) ? "ANY color" : heard.color.ToUpperInvariant();
            string customer = heard.recipientSlot == 0 ? "ANY customer" : "Customer " + heard.recipientSlot;
            string line = "It heard: " + target + "  ·  " + color + "  ·  " + customer + ". ENTER sends, 1–3 adjusts.";

            if (heard.recipientSlot != 0 && stall.PresentInSlot(heard.recipientSlot) == null)
            {
                line += " Customer " + heard.recipientSlot + " is not waiting.";
            }

            return line;
        }

        private string BuildInstructSubtitle(string word)
        {
            if (!string.IsNullOrEmpty(word))
            {
                return "The customer asked for \"" + word + "\". Include a color or customer number when it matters.";
            }

            if (ctx == null || ctx.Knowledge.Count == 0)
            {
                return "It knows no words at all. Ask it for something anyway and see what it decides you meant.";
            }

            var words = new List<string>(ctx.Knowledge.Words);
            words.Sort();

            int shown = Mathf.Min(words.Count, 8);
            var builder = new StringBuilder("It knows: ");

            for (int i = 0; i < shown; i++)
            {
                if (i > 0)
                {
                    builder.Append(", ");
                }

                builder.Append(words[i]);
            }

            if (words.Count > shown)
            {
                builder.Append(" and ").Append(words.Count - shown).Append(" more");
            }

            builder.Append(".  You can ask for anything, taught or not.");
            return builder.ToString();
        }

        private string WaitingWord()
        {
            if (stall == null || ctx == null || ctx.Knowledge == null)
            {
                return null;
            }

            Customer present = stall.FindPresent();
            if (present == null || present.Order == null)
            {
                return null;
            }

            return ctx.Knowledge.Knows(present.Order.requestedWord) ? null : present.Order.requestedWord;
        }

        private void OnShiftStarted(ShiftDefinition shift)
        {
            if (llm != null)
            {
                llm.KeepWarm();
            }
        }

        // --- Flow ----------------------------------------------------------

        private void OnContinueToNextShift()
        {
            saveSystem.SaveNow();
            stall.BeginShift(ctx.Profile.shiftNumber);
        }

        private void OnNewGame()
        {
            saveSystem.ResetSlot();
            SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
        }
    }
}
