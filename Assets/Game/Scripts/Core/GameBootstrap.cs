using System.Collections.Generic;
using System.Text;
using GroundingGame.Companion;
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
        [Tooltip("Route free-form instructions through a local Ollama model instead of the template parser.")]
        [SerializeField] private bool useLocalLlm = true;
        [SerializeField] private string ollamaModel = "deepseek-r1:14b";

        private GameContext ctx;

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
            instruct.Initialize(knowledge, metrics, companion, ResolveInterpreter());
            instruct.Stall = stall;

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
                Interpreter = instruct.Interpreter
            };

            WireInterface();
            WireGameplay();

            Greet(knowledge);

            stall.BeginShift(profile.shiftNumber);
        }

        private IInstructionInterpreter ResolveInterpreter()
        {
            if (!useLocalLlm)
            {
                return new RuleBasedInterpreter();
            }

            var ollama = gameObject.GetComponent<OllamaInterpreter>();
            if (ollama == null)
            {
                ollama = gameObject.AddComponent<OllamaInterpreter>();
            }

            ollama.Configure("http://localhost:11434/api/generate", ollamaModel);
            return ollama;
        }

        private void WireInterface()
        {
            hud.Initialize(ctx, viewCamera);
            speechBubble.Bind(companion, viewCamera);
            vocabularyPanel.Initialize(ctx);
            debrief.Initialize(ctx);
            pauseMenu.Initialize(ctx);

            teach.TeachPromptRequested += OpenTeachPrompt;
            instruct.InstructPromptRequested += OpenInstructPrompt;
            instruct.StructuredInputRequested += OpenStructuredPrompt;

            stall.ShiftEnded += debrief.Show;
            stall.ShiftStarted += OnShiftStarted;
            debrief.ContinueRequested += OnContinueToNextShift;

            pauseMenu.VocabularyRequested += vocabularyPanel.Open;
            pauseMenu.NewGameRequested += OnNewGame;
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
            teachPrompt.Open(
                "teach a word",
                "What is this called?",
                BuildTeachSubtitle(target, required),
                string.IsNullOrEmpty(required) ? "type a word..." : required,
                UiTheme.Cyan,
                teach.SubmitWord,
                teach.CancelPrompt);
        }

        /// <summary>
        /// Explains the stakes of the gesture: naming something new, or offering a second example
        /// of a word the alien has already over-generalised.
        /// </summary>
        private string BuildTeachSubtitle(InteractableObject target, string required)
        {
            string lead = string.IsNullOrEmpty(required)
                ? string.Empty
                : "Type " + required + ". That is the word the customer is using. ";

            if (target == null || ctx == null)
            {
                return lead;
            }

            if (IsFeatureOrder(required))
            {
                string anchor = FeatureAnchorName(required);
                if (!string.IsNullOrEmpty(anchor))
                {
                    return lead + "This is a feature lesson. Use the " + anchor +
                        " on the shelf as your example. Point at it to teach what \"" + required + "\" means.";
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
            return stall != null
                && stall.CurrentShift != null
                && stall.CurrentShift.shiftNumber == 2
                && (word == "red" || word == "blue" || word == "small" || word == "large");
        }

        private string FeatureAnchorName(string word)
        {
            Customer waiting = stall != null ? stall.FindWaiting() : null;
            if (waiting == null || waiting.Order == null || waiting.Order.requestedWord != word)
            {
                return null;
            }

            string[] ids = waiting.Order.acceptableObjectIds;
            if (ids == null || ids.Length == 0)
            {
                return null;
            }

            InteractableObject anchor = WorldRegistry.Find(ids[0]);
            return anchor != null ? anchor.DisplayName : null;
        }

        private void OpenInstructPrompt()
        {
            string word = WaitingWord();
            instruct.HintWord = word;
            if (!(instruct.Interpreter is OllamaInterpreter))
            {
                OpenStructuredPrompt(new ActionProposal { targetWord = word });
                return;
            }
            string placeholder = string.IsNullOrEmpty(word) ? "fetch the ..." : "fetch the " + word;
            instructPrompt.Open(
                "give an order",
                "What should it deliver?",
                BuildInstructSubtitle(word),
                placeholder,
                UiTheme.Amber,
                instruct.SubmitInstruction,
                instruct.CancelPrompt,
                () => OpenStructuredPrompt(new ActionProposal { targetWord = word }));
        }

        private void OpenStructuredPrompt(ActionProposal draft)
        {
            var targets = new List<string>(ctx.Knowledge.Words);
            targets.Sort(System.StringComparer.OrdinalIgnoreCase);
            targets.Insert(0, "ANY");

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
            int waitingCount = 0;
            int firstWaitingSlot = 0;
            for (int slot = 1; slot <= stall.RecipientSlotCount; slot++)
            {
                if (stall.WaitingInSlot(slot) == null) continue;

                waitingCount++;
                if (firstWaitingSlot == 0)
                {
                    firstWaitingSlot = slot;
                }

                recipients.Add("Customer " + slot);
                slots.Add(slot);
            }

            int targetIndex = targets.IndexOf(ConceptMatcher.Normalize(draft.targetWord));
            int colorIndex = colors.FindIndex(color =>
                string.Equals(color, draft.color, System.StringComparison.OrdinalIgnoreCase));
            int defaultRecipientSlot = waitingCount == 1 ? firstWaitingSlot : draft.recipientSlot;
            int slotIndex = slots.IndexOf(defaultRecipientSlot);
            instructPrompt.OpenChoices("Fetch an item and deliver it. Add details to narrow the choice.",
                new[] { targets.ToArray(), colors.ToArray(), recipients.ToArray() },
                new[] { Mathf.Max(0, targetIndex), Mathf.Max(0, colorIndex), Mathf.Max(0, slotIndex) },
                indices => instruct.SubmitProposal(new ActionProposal
                {
                    actionType = GameActionType.Fetch,
                    targetWord = indices[0] == 0 ? null : targets[indices[0]],
                    anyTarget = indices[0] == 0,
                    color = indices[1] == 0 ? null : colors[indices[1]],
                    recipientSlot = slots[indices[2]]
                }),
                instruct.CancelPrompt);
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

            Customer waiting = stall.FindWaiting();
            if (waiting == null || waiting.Order == null)
            {
                return null;
            }

            return ctx.Knowledge.Knows(waiting.Order.requestedWord) ? null : waiting.Order.requestedWord;
        }

        private bool hearingHooked;

        private void OnShiftStarted(ShiftDefinition shift)
        {
            if (!useLocalLlm)
            {
                instruct.SetInterpreter(new RuleBasedInterpreter());
                return;
            }

            var ollama = gameObject.GetComponent<OllamaInterpreter>();
            if (ollama == null)
            {
                ollama = gameObject.AddComponent<OllamaInterpreter>();
            }

            ollama.Configure("http://localhost:11434/api/generate", ollamaModel);
            if (!hearingHooked)
            {
                ollama.FellBack += OnSimpleHearing;
                hearingHooked = true;
            }

            instruct.SetInterpreter(ollama);
        }

        private void OnSimpleHearing()
        {
            if (hud != null && hud.Coach != null)
            {
                hud.Coach.NoteSimpleHearing();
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
