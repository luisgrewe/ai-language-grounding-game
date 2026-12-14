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
        private LlmHandle teachingPhraseHandle;
        private int teachingPhraseVersion;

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

#if UNITY_EDITOR
        // Script recompilation drops non-serializable runtime objects (FSM, vocabulary,
        // callbacks). Resume from the saved shift instead of running a half-wired scene.
        private bool started;

        private void OnEnable()
        {
            UnityEditor.AssemblyReloadEvents.beforeAssemblyReload += SaveBeforeReload;
            if (started && Application.isPlaying && companion != null && companion.Fsm == null)
            {
                Time.timeScale = 1f;
                SceneManager.LoadScene(gameObject.scene.buildIndex);
            }
        }

        private void OnDisable()
        {
            UnityEditor.AssemblyReloadEvents.beforeAssemblyReload -= SaveBeforeReload;
        }

        private void SaveBeforeReload()
        {
            if (started && saveSystem != null && companion != null && companion.Knowledge != null)
                saveSystem.SaveNow();
        }
#endif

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
            teach.Stall = stall;
            verdict.Initialize(knowledge, metrics, companion);
            verdict.Stall = stall;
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
            if (profile.careExamples != null)
                foreach (var example in profile.careExamples) care.Memory.Add(example);
            care.Backend = ollama;
            stall.AwaitingModel = () => instruct.IsInterpreting ||
                (teachingPhraseHandle != null && !teachingPhraseHandle.Finished) || care.IsThinking;
            ctx.Care = care;

            WireInterface();
            WireGameplay();

            Greet(knowledge);

            stall.BeginShift(profile.shiftNumber);
#if UNITY_EDITOR
            started = true;
#endif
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
            companion.CounterCrowded = () => stall.ActiveCustomers.Count > 1;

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
            CancelTeachingPhraseRequest();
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

            stall.ShiftEnded += OnShiftEnded;
            stall.ShiftStarted += OnShiftStarted;
            stall.DeliveryJudged += OnDeliveryJudged;
            debrief.ContinueRequested += OnContinueToNextShift;
            companion.ClarificationNeeded += OnClarificationNeeded;
            if (ctx.Care != null)
            {
                ctx.Care.ProposalReady += OnCareProposal;
                ctx.Care.ProposalClosed += ctx.Choices.Close;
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
                companion.Hint("Couldn't show the clarification. No answer was saved; press T to try again.");
                companion.ReturnToFollow();
                return;
            }

            ctx.Choices.Show(
                "Zib is unsure",
                ask.prompt,
                LabelAxis(ask.first),
                LabelAxis(ask.second),
                () => ask.Choose(ask.first),
                () => ask.Choose(ask.second),
                companion.ReturnToFollow);
        }

        private static string LabelAxis(GeneralizationAxis axis)
        {
            switch (axis)
            {
                case GeneralizationAxis.Color: return "colour";
                case GeneralizationAxis.Shape: return "shape";
                case GeneralizationAxis.Category: return "kind";
                default: return "exact item";
            }
        }

        private void OnCareProposal(CareProposal proposal, CareSituation situation, System.Action<HandlingAction> continueWith)
        {
            if (ctx.Choices == null || proposal == null)
            {
                companion.Hint("Couldn't show the handling choice. Nothing was delivered.");
                companion.ReturnToFollow();
                return;
            }

            HandlingAction alt = proposal.action == HandlingAction.Slow ? HandlingAction.Cradle : HandlingAction.Slow;
            if (!CareMemory.Applicable(alt, situation)) alt = HandlingAction.Normal;
            ctx.Choices.Show(
                "How should I carry the " + (companion.Carried?.DisplayName ?? "item") + "?",
                proposal.rationale + " Suggested: " + proposal.action + " (" + proposal.confidence + "). Esc cancels the order.",
                proposal.action.ToString(),
                alt.ToString(),
                () =>
                {
                    RememberCare(situation, proposal.action);
                    continueWith(proposal.action);
                },
                () =>
                {
                    RememberCare(situation, alt);
                    continueWith(alt);
                },
                companion.ReturnToFollow);
        }

        private void RememberCare(CareSituation situation, HandlingAction action)
        {
            if (action == HandlingAction.Refuse) return;
            ctx.Care.Remember(situation, action, true);
            ctx.Profile.careExamples = new List<CareExample>(ctx.Care.Memory.Examples);
            saveSystem.MarkDirty();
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
            if (customer != null && customer.Order != null && customer.Order.HasColor)
                wanted = customer.Order.RequestLabel;
            else if (customer != null && customer.Order != null && customer.Order.acceptableObjectIds != null &&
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
            if (instruct.IsInterpreting)
            {
                instruct.CancelPrompt();
                companion.EnterListening();
            }
            CancelTeachingPhraseRequest();
            OpenTeachPrompt(target, null, null);
        }

        private void OpenTeachPrompt(InteractableObject target, string message, string prefill)
        {
            string required = WaitingWord();
            string featureWord = FeatureWordForPrompt(required);
            bool featureLesson = !string.IsNullOrEmpty(featureWord);
            string axisLabel = ShiftFeatures.AxisLabel(featureWord);
            bool phrases = ShiftFeatures.UsesPhrases(stall?.CurrentShift);
            string subtitle = phrases
                ? "Type the name or a color and name together, like green berry. Zib remembers both words."
                : BuildTeachSubtitle(target, required, featureWord);
            if (!string.IsNullOrEmpty(message))
            {
                subtitle = message + " " + subtitle;
            }

            teachPrompt.Open(
                featureLesson ? "teach a " + axisLabel : "teach a word",
                featureLesson ? "What " + axisLabel + " is this?" : "What is this called?",
                subtitle,
                phrases ? "name or color + name" : featureLesson ? "word or short phrase" : !string.IsNullOrEmpty(required) ? required : "type a word...",
                UiTheme.Cyan,
                OnTeachTextSubmitted,
                CancelTeachPrompt);

            if (!string.IsNullOrEmpty(prefill))
            {
                teachPrompt.Prefill(prefill);
            }
        }

        private void OnTeachTextSubmitted(string text)
        {
            InteractableObject target = teach != null ? teach.PendingTarget : null;
            string normalized = ConceptMatcher.Normalize(text);
            string label = normalized.TrimEnd('.', ',', '!', '?');
            if (ShiftFeatures.IsFeatureShift(stall?.CurrentShift) && ShiftFeatures.IsFeatureWord(label))
                normalized = label;
            if (target == null || string.IsNullOrEmpty(normalized))
            {
                CancelTeachPrompt();
                return;
            }

            if (ShiftFeatures.UsesPhrases(stall?.CurrentShift))
            {
                if (!ShiftFeatures.TryLesson(normalized, target.Descriptor, out _, out _, out var error))
                {
                    OpenTeachPrompt(target, error, text);
                    return;
                }
                teach.SubmitWord(normalized);
                return;
            }

            if (normalized.IndexOf(' ') < 0)
            {
                string mismatch;
                if (!CanTeachWordOnTarget(normalized, target, out mismatch))
                {
                    OpenTeachPrompt(target, mismatch, normalized);
                    return;
                }

                teach.SubmitWord(normalized);
                return;
            }

            bool featureShift = ShiftFeatures.IsFeatureShift(stall != null ? stall.CurrentShift : null);
            if (!featureShift || (CurrentFeatureOrderWord() == null && !TeachingPhraseInterpreter.ContainsFeatureWord(text)))
            {
                teach.SubmitWord(normalized);
                return;
            }

            if (text.Length > 160)
            {
                OpenTeachPrompt(target, "Please keep the teaching phrase short.", text);
                return;
            }

            if (ollama == null || !ollama.IsReady)
            {
                OpenTeachPrompt(target, "The local model isn't ready. Try entering the color word only.", text);
                return;
            }

            int version = ++teachingPhraseVersion;
            float phraseTimeout = Mathf.Min(Mathf.Max(1f, llmTimeoutSeconds), 10f);
            string body = TeachingPhraseInterpreter.BuildRequestBody(ollama, text, target.Descriptor);
            teachPrompt.Open(
                "interpreting",
                "Working out the color",
                "Checking the color in your phrase against the item you pointed at.",
                string.Empty,
                UiTheme.Cyan,
                null,
                CancelTeachPrompt);
            teachPrompt.SetBusy("ESC  cancel");

            teachingPhraseHandle = ollama.Submit(
                LlmLane.Instruction,
                "interpret teaching phrase",
                "/api/chat",
                body,
                phraseTimeout + 1f,
                result => OnTeachingPhraseInterpreted(version, target, text, result),
                phraseTimeout);
        }

        private void OnTeachingPhraseInterpreted(
            int version,
            InteractableObject target,
            string phrase,
            LlmResult result)
        {
            if (version != teachingPhraseVersion || !isActiveAndEnabled)
            {
                return;
            }

            teachingPhraseHandle = null;
            if (teach == null || target == null || teach.PendingTarget != target)
            {
                return;
            }

            string word;
            string reason;
            GeneralizationAxis axis;
            if (result == null || !result.ok)
            {
                reason = "I couldn't interpret that phrase. Try a short sentence or enter one color word.";
                OpenTeachPrompt(target, reason, phrase);
                return;
            }

            if (!TeachingPhraseInterpreter.TryParse(
                    result.content,
                    phrase,
                    target.Descriptor,
                    out word,
                    out axis,
                    out reason))
            {
                OpenTeachPrompt(target, reason, phrase);
                return;
            }

            OpenTeachInterpretationConfirmation(phrase, target, word, axis);
        }

        private void OpenTeachInterpretationConfirmation(
            string phrase,
            InteractableObject target,
            string word,
            GeneralizationAxis axis)
        {
            string dimension = "color";
            string subtitle = "I read \"" + phrase + "\" as the " + dimension + " \"" + word +
                "\" for the " + GuessEvidence.Phrase(target.Descriptor) +
                ". Confirm or edit the one-word label.";

            teachPrompt.Open(
                "confirm interpretation",
                "Teach \"" + word + "\" as a " + dimension + "?",
                subtitle,
                word,
                UiTheme.Cyan,
                ConfirmInterpretedTeachWord,
                CancelTeachPrompt);
            teachPrompt.Prefill(word);
        }

        private void ConfirmInterpretedTeachWord(string word)
        {
            InteractableObject target = teach != null ? teach.PendingTarget : null;
            string normalized = ConceptMatcher.Normalize(word);
            if (target == null || string.IsNullOrEmpty(normalized))
            {
                CancelTeachPrompt();
                return;
            }

            if (!ShiftFeatures.IsFeatureWord(normalized))
            {
                OpenTeachPrompt(target, "Confirm a color (" + string.Join(", ", ShiftFeatures.Words) + "), or edit the phrase.", word);
                return;
            }

            string mismatch;
            if (!CanTeachWordOnTarget(normalized, target, out mismatch))
            {
                OpenTeachPrompt(target, mismatch, normalized);
                return;
            }

            teach.SubmitWord(normalized);
        }

        private bool CanTeachWordOnTarget(string word, InteractableObject target, out string reason)
        {
            reason = null;
            if (target == null || !ShiftFeatures.IsFeatureShift(stall != null ? stall.CurrentShift : null))
            {
                return true;
            }

            GeneralizationAxis axis;
            if (!ShiftFeatures.TryGetAxis(word, out axis) || ShiftFeatures.Matches(word, target.Descriptor))
            {
                return true;
            }

            reason = "That item is " + GuessEvidence.Phrase(target.Descriptor) +
                ", so it doesn't match \"" + word + "\". Point at a matching item or teach its name.";
            return false;
        }

        private void CancelTeachPrompt()
        {
            CancelTeachingPhraseRequest();
            if (teach != null)
            {
                teach.CancelPrompt();
            }
        }

        private void CancelTeachingPhraseRequest()
        {
            teachingPhraseVersion++;
            LlmHandle handle = teachingPhraseHandle;
            teachingPhraseHandle = null;
            if (handle != null && ollama != null)
            {
                ollama.Cancel(handle);
            }
        }

        /// <summary>
        /// Explains the stakes of the gesture: naming something new, or offering a second example
        /// of a word the alien has already over-generalised.
        /// </summary>
        private string BuildTeachSubtitle(InteractableObject target, string required, string featureWord)
        {
            string axisLabel = ShiftFeatures.AxisLabel(featureWord);
            string lead = !string.IsNullOrEmpty(featureWord)
                ? "Type " + featureWord + " or describe the " + axisLabel + " naturally; I will ask before saving a phrase. "
                : string.IsNullOrEmpty(required) ? string.Empty : "Type " + required + ". That is the word the customer is using. ";

            if (target == null || ctx == null)
            {
                return lead;
            }

            if (!string.IsNullOrEmpty(featureWord))
            {
                return lead + "You pointed at the " + GuessEvidence.Phrase(target.Descriptor) +
                    ". Any " + featureWord + " item can be an example; Esc lets you choose another.";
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

        private void OnWordTaught(TeachReport report)
        {
            string word = report != null && report.entry != null ? report.entry.Word : null;
            // Want-board presence (arriving or waiting), not only Phase.Waiting — otherwise teach
            // while they walk up never arms the T word prefill.
            bool present = stall != null && stall.FindPresent() != null;
            instruct.NoteTeachPrefill(word, present);
            if (present && report?.entry?.hypothesis != null && ShiftFeatures.UsesPhrases(stall.CurrentShift))
            {
                var item = teach.LastExample;
                if (item != null) instruct.PendingPrefillColor = item.Descriptor.DescribeAxis(GeneralizationAxis.Color);
            }
        }

        private void OnFeatureCorrectionApplied(TeachReport report)
        {
            StageFeatureBelief(report);
        }

        private void StageFeatureBelief(TeachReport report)
        {
            if (report == null || report.entry == null || ctx == null || ctx.Knowledge == null ||
                stall?.CurrentShift == null || stall.CurrentShift.shiftNumber < 2)
            {
                return;
            }

            GeneralizationAxis axis;
            if (ShiftFeatures.TryGetAxis(report.entry.Word, out axis))
            {
                ctx.Knowledge.StageBelief(report.entry.Word, axis, true);
            }
        }

        private void OpenInstructPrompt(bool typed)
        {
            string word = WaitingWord();
            instruct.HintWord = word;
            ActionProposal heard = instruct.TakePendingHeard();
            if (typed)
            {
                OpenTypedPrompt(heard ?? new ActionProposal());
                return;
            }
            if (heard != null)
            {
                OpenStructuredPrompt(heard);
                return;
            }

            // Keep the selector aligned with a known request; use the just-taught word as a fallback.
            string prefill = instruct.PendingPrefillWord;
            var order = stall.FindPresent()?.Order;
            // Keep the modifier tied to its noun when several customers share the counter.
            if (!string.IsNullOrEmpty(prefill) && ShiftFeatures.UsesPhrases(stall.CurrentShift))
            {
                foreach (var customer in stall.ActiveCustomers)
                {
                    if (StallController.IsPresentForOrder(customer) && customer.Order?.requestedWord == prefill &&
                        (!customer.Order.HasColor || customer.Order.requiredColor == instruct.PendingPrefillColor))
                    {
                        order = customer.Order;
                        break;
                    }
                }
            }
            string requestedWord = order?.requestedWord;
            bool requestIsKnown = !string.IsNullOrEmpty(requestedWord) &&
                ctx.Knowledge != null && ctx.Knowledge.Knows(requestedWord);
            OpenStructuredPrompt(new ActionProposal
            {
                color = order != null && order.HasColor && requestIsKnown && ctx.Knowledge.KnowsColor(order.requiredColor)
                    ? order.requiredColor : null,
                targetWord = requestIsKnown
                    ? requestedWord
                    : !string.IsNullOrEmpty(prefill) ? prefill : requestedWord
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
            string parsedTarget = ConceptMatcher.Normalize(draft.targetWord);
            GeneralizationAxis parsedAxis;
            bool hasParsedAxis = ShiftFeatures.TryGetAxis(parsedTarget, out parsedAxis);
            bool colorOnly = featureShift &&
                (string.IsNullOrEmpty(parsedTarget) || hasParsedAxis);

            var targets = colorOnly ? new List<string>() : BuildTargetChoices(featureShift);
            string[] columnLabels;
            if (colorOnly)
            {
                columnLabels = new[] { "Color", "Customer" };
            }
            else if (featureShift)
            {
                columnLabels = new[] { "Learned word", "Color", "Customer" };
            }
            else
            {
                columnLabels = shiftNumber >= 4
                    ? new[] { "O · Object", "C · Color", "1–3 · Customer" }
                    : new[] { "Object", "Color", "Customer" };
            }

            var colors = colorOnly || shiftNumber >= 3
                ? BuildTaughtAxisChoices(GeneralizationAxis.Color)
                : BuildAvailableColorChoices();

            if ((colorOnly || shiftNumber >= 3) && typed)
            {
                string interpretedColor = !string.IsNullOrEmpty(draft.color)
                    ? draft.color
                    : colorOnly && hasParsedAxis ? parsedTarget : null;
                string colorChoice = string.IsNullOrEmpty(interpretedColor)
                    ? null
                    : interpretedColor.ToUpperInvariant();
                if (!string.IsNullOrEmpty(colorChoice) && !colors.Contains(colorChoice))
                {
                    colors.Insert(1, colorChoice);
                }
            }

            var recipients = new List<string> { shiftNumber >= 4 ? "Choose customer" : "ANY" };
            var slots = new List<int> { 0 };
            var occupants = new List<Customer> { null };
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

                recipients.Add("Customer " + slot + (shiftNumber >= 4
                    ? " · " + stall.PresentInSlot(slot).Order.RequestLabel : ""));
                slots.Add(slot);
                occupants.Add(stall.PresentInSlot(slot));
            }

            // A typed word the alien was never taught stays selectable: it will borrow a similar
            // word or go for something salient, which is the point of the lesson.
            if (typed && draft.IsActionable && !draft.anyTarget &&
                parsedTarget.Length > 0 && !colorOnly && !targets.Contains(parsedTarget))
            {
                targets.Insert(1, parsedTarget);
            }
            else if (!typed && !colorOnly && parsedTarget.Length > 0 && !targets.Contains(parsedTarget) &&
                     ctx.Knowledge != null && ctx.Knowledge.Knows(parsedTarget))
            {
                // Keep a just-taught word selectable if it is absent from the current shift's list.
                targets.Insert(1, parsedTarget);
            }

            int targetIndex = typed && draft.anyTarget ? 0 : targets.IndexOf(parsedTarget);
            string colorPrefill = draft.color;
            if (colorOnly && string.IsNullOrEmpty(colorPrefill) &&
                hasParsedAxis && parsedAxis == GeneralizationAxis.Color)
            {
                colorPrefill = parsedTarget;
            }

            int colorIndex = colors.FindIndex(color =>
                string.Equals(color, colorPrefill, System.StringComparison.OrdinalIgnoreCase));
            bool heardPresentSlot = typed && draft.recipientSlot != 0 && stall.PresentInSlot(draft.recipientSlot) != null;
            if (typed && draft.recipientSlot != 0 && !heardPresentSlot)
            {
                recipients.Add("Customer " + draft.recipientSlot + " (absent)");
                slots.Add(draft.recipientSlot);
                occupants.Add(null);
            }
            int defaultRecipientSlot = heardPresentSlot
                ? draft.recipientSlot
                : draft.recipientSlot == 0 && presentCount == 1 ? firstPresentSlot : draft.recipientSlot;
            int slotIndex = slots.IndexOf(defaultRecipientSlot);
            int[] indices = colorOnly
                ? new[] { Mathf.Max(0, colorIndex), Mathf.Max(0, slotIndex) }
                : new[] { Mathf.Max(0, targetIndex), Mathf.Max(0, colorIndex), Mathf.Max(0, slotIndex) };
            int[] prefilled = (int[])indices.Clone();

            string subtitle;
            if (typed)
            {
                subtitle = HeardSummary(draft, colorOnly);
            }
            else if (colorOnly)
            {
                subtitle = "Choose a learned color, then a customer.";
            }
            else if (featureShift)
            {
                subtitle = "Choose a learned word, color, and customer.";
            }
            else
            {
                subtitle = shiftNumber >= 4 ? "Press the customer number to load their request. Check the words before sending."
                    : shiftNumber == 3 ? "Combine a learned object and color. Press E at the shelf to teach a missing word."
                    : "Fetch an object and deliver it. Add a colour or customer to narrow the choice.";
            }

            // Suggestions may fill untouched fields, never overwrite explicit button or F2 choices.
            bool objectChosen = typed && draft.IsActionable && !draft.anyTarget && parsedTarget.Length > 0;
            bool colorChosen = typed && draft.IsActionable && !string.IsNullOrEmpty(draft.color);
            string ValidateRecipient(int[] selected)
            {
                if (shiftNumber < 4) return null;
                int index = selected[2];
                if (index == 0) return "Choose a waiting customer with 1, 2 or 3 before sending.";
                Customer customer = occupants[index];
                int number = slots[index];
                if (customer == null || stall.PresentInSlot(number) != customer)
                    return "That customer has left. Select another customer, or press Esc and reopen T for new arrivals.";
                var order = customer.Order;
                string want = "Customer " + number + " wants " + order.RequestLabel + ". ";
                if (selected[0] == 0 || !ctx.Knowledge.Knows(targets[selected[0]]))
                    return want + "Choose a learned object with O, or press Esc and teach it with E.";
                if (order.HasColor && !string.Equals(colors[selected[1]], order.requiredColor,
                    System.StringComparison.OrdinalIgnoreCase))
                    return want + "Change the color with C or select another customer.";
                // Keep invented names valid. Only flag a known, different menu noun.
                string noun = targets[selected[0]];
                if (noun != order.requestedWord &&
                    shift.orderPool.Exists(other => other != null && other.requestedWord == noun))
                    return want + "Change the object with O or select another customer.";
                return null;
            }

            instructPrompt.OpenChoices(
                subtitle,
                colorOnly
                    ? new[] { colors.ToArray(), recipients.ToArray() }
                    : new[] { targets.ToArray(), colors.ToArray(), recipients.ToArray() },
                indices,
                chosen =>
                {
                    int recipientChoice = chosen[chosen.Length - 1];
                    int colorChoice = chosen[chosen.Length - 2];
                    if (recipientChoice != 0 && (occupants[recipientChoice] == null ||
                        stall.PresentInSlot(slots[recipientChoice]) != occupants[recipientChoice]))
                    {
                        instruct.CancelPrompt();
                        instruct.RaiseNotice("That customer is no longer available. Press T to choose a waiting customer.");
                        return;
                    }
                    string selectedColor = colorChoice == 0 ? null : colors[colorChoice];
                    string selectedTargetWord = colorOnly
                        ? selectedColor?.ToLowerInvariant()
                        : chosen[0] == 0 ? null : targets[chosen[0]];

                    instruct.SubmitProposal(new ActionProposal
                    {
                        actionType = GameActionType.Fetch,
                        targetWord = selectedTargetWord,
                        anyTarget = colorOnly
                            ? string.IsNullOrEmpty(selectedTargetWord)
                            : chosen[0] == 0,
                        // A color-only lesson is a vocabulary test, not an omniscient shelf filter.
                        color = colorOnly ? null : selectedColor,
                        recipientSlot = slots[recipientChoice],
                        source = typed ? InputSource.Typed : InputSource.Structured,
                        editedAfterParse = typed && !SameChoices(prefilled, chosen)
                    });
                },
                instruct.CancelPrompt,
                () => OpenTypedPrompt(draft),
                columnLabels,
                (row, selected) =>
                {
                    if (shiftNumber < 4) return;
                    if (row == 0) objectChosen = true;
                    if (row == 1) colorChosen = true;
                    Customer customer = occupants[selected[2]];
                    if (customer == null || customer.Order == null)
                    {
                        instructPrompt.SubtitleLabel.text = "Choose a waiting customer with 1, 2 or 3.";
                        return;
                    }
                    var order = customer.Order;
                    if (row == 2)
                    {
                        if (!objectChosen)
                            selected[0] = ctx.Knowledge.Knows(order.requestedWord)
                                ? Mathf.Max(0, targets.IndexOf(order.requestedWord)) : 0;
                        if (!colorChosen)
                            selected[1] = order.HasColor && ctx.Knowledge.KnowsColor(order.requiredColor)
                                ? Mathf.Max(0, colors.IndexOf(order.requiredColor.ToUpperInvariant())) : 0;
                    }
                    instructPrompt.SubtitleLabel.text = ValidateRecipient(selected) ??
                        "Send " + (selected[1] == 0 ? "" : colors[selected[1]].ToLowerInvariant() + " ") +
                        targets[selected[0]] + " to Customer " + slots[selected[2]] + ". Press Enter to confirm.";
                },
                shiftNumber >= 4 ? slots.ToArray() : null,
                ValidateRecipient);
        }

        /// <summary>
        /// Target-word choices for ordinary shifts and Shift 2 entries that are not color words.
        /// </summary>
        private List<string> BuildTargetChoices(bool featureShift)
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
            else
            {
                targets.AddRange(objects);
            }

            return targets;
        }

        private List<string> BuildTaughtAxisChoices(GeneralizationAxis axis)
        {
            var learned = new SortedSet<string>(System.StringComparer.OrdinalIgnoreCase);
            if (ctx != null && ctx.Knowledge != null)
            {
                foreach (VocabularyEntry entry in ctx.Knowledge.Entries)
                {
                    if (entry == null || string.IsNullOrEmpty(entry.Word))
                    {
                        continue;
                    }

                    GeneralizationAxis wordAxis;
                    if (ShiftFeatures.TryGetAxis(entry.Word, out wordAxis) && wordAxis == axis && ctx.Knowledge.KnowsColor(entry.Word))
                    {
                        learned.Add(axis == GeneralizationAxis.Color
                            ? entry.Word.ToUpperInvariant()
                            : entry.Word);
                    }
                }
            }

            var choices = new List<string> { "ANY" };
            choices.AddRange(learned);
            return choices;
        }

        private List<string> BuildAvailableColorChoices()
        {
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
            return colors;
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
        private string HeardSummary(ActionProposal heard, bool colorOnly)
        {
            string source = "It heard: ";
            switch (heard.failureReason)
            {
                case InterpretFailure.TimedOut:
                    source = "Model timed out. Templates heard: ";
                    break;
                case InterpretFailure.BackendUnavailable:
                    source = "Model not ready. Templates heard: ";
                    break;
                case InterpretFailure.UnparseableReply:
                    source = "Invalid model reply. Templates heard: ";
                    break;
                case InterpretFailure.None:
                    break;
                default:
                    return "It did not hear an order in \"" + heard.rawText + "\". Choose it here.";
            }

            if (!heard.IsActionable)
            {
                return "No usable interpretation. Choose the order yourself; nothing was sent.";
            }
            string target;
            string color;
            if (colorOnly)
            {
                target = string.Empty;
                string colorWord = !string.IsNullOrEmpty(heard.color)
                    ? heard.color
                    : heard.targetWord;
                color = string.IsNullOrEmpty(colorWord) ? "ANY" : colorWord.ToUpperInvariant();
            }
            else
            {
                string anyLabel = "ANY object";
                target = heard.anyTarget || string.IsNullOrEmpty(heard.targetWord)
                    ? anyLabel
                    : heard.targetWord;
                color = string.IsNullOrEmpty(heard.color) ? "ANY" : heard.color.ToUpperInvariant();
            }

            string customer = heard.recipientSlot == 0 ? "ANY customer" : "Customer " + heard.recipientSlot;
            string line = source + (colorOnly ? "" : target + "  ·  ") + "Color " + color +
                "  ·  " + customer + ". Check the choices before sending.";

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
            instruct.ClearPendingPrefill();
            if (llm != null)
            {
                llm.KeepWarm();
            }
        }

        private void OnShiftEnded(ShiftRecord record)
        {
            vocabularyPanel.Close();
            instructPrompt.CloseImmediate(true);
            teachPrompt.CloseImmediate(true);
            ctx.Choices.Close();
            CancelTeachPrompt();
            instruct.CancelPrompt();
            verdict.Dismiss();
            debrief.Show(record);
        }

        // --- Flow ----------------------------------------------------------

        private void OnContinueToNextShift()
        {
            saveSystem.SaveNow();
            carry.ClearCarried();
            stall.BeginShift(ctx.Profile.shiftNumber);
        }

        private void OnNewGame()
        {
            saveSystem.ResetSlot();
            SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
        }
    }
}
