using System.Collections;
using System.IO;
using System.Text;
using GroundingGame.Knowledge;
using GroundingGame.Language;
using GroundingGame.Persistence;
using GroundingGame.Player;
using GroundingGame.Stall;
using GroundingGame.UI;
using GroundingGame.World;
using TMPro;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace GroundingGame.Core
{
    /// <summary>
    /// Plays the game the way a person does: synthesises real key and mouse events so the input
    /// bindings, the crosshair raycast, the modal prompts, carrying and the correction flow are all
    /// exercised through the same code a player goes through, rather than by calling the systems
    /// underneath them.
    ///
    /// Run with -ggsmoke. Exits non-zero if any check fails, so it works as a build gate.
    /// </summary>
    public partial class DevSmokeTest : MonoBehaviour
    {
        private const string TestWord = "blork";
        private const string AnchorId = "crate_blue";

        private GameBootstrap bootstrap;
        private readonly StringBuilder report = new StringBuilder();
        private int passed;
        private int failed;
        private bool shootScreens;

        private void Awake()
        {
            bootstrap = GetComponent<GameBootstrap>();
        }

        private void Start()
        {
            string[] args = System.Environment.GetCommandLineArgs();
            string mode = null;

            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] == "-ggsmoke" || args[i] == "-ggsmokereload" || args[i] == "-gguiaudit")
                {
                    mode = args[i];
                }

                if (args[i] == "-ggshots")
                {
                    shootScreens = true;
                }

                if (args[i] == "-gglive")
                {
                    gameObject.AddComponent<DevLiveCheck>();
                }
            }

            if (mode == "-ggsmoke")
            {
                StartCoroutine(Run());
            }
            else if (mode == "-ggsmokereload")
            {
                StartCoroutine(RunReloadChecks());
            }
            else if (mode == "-gguiaudit")
            {
                StartCoroutine(RunUiAudit());
            }
        }

        /// <summary>
        /// Second launch of the same profile: the only honest way to test that progression survives
        /// quitting, since nothing in-process proves the file is read back.
        /// </summary>
        private IEnumerator RunReloadChecks()
        {
            yield return new WaitForSecondsRealtime(2f);

            GameContext ctx = bootstrap != null ? bootstrap.Context : null;
            if (!Check("game context is wired on relaunch", ctx != null && ctx.Knowledge != null && ctx.Profile != null))
            {
                Finish();
                yield break;
            }

            Check("the word taught last session is still known", ctx.Knowledge.Knows(TestWord));
            Check("credits earned last session are still there", ctx.Profile.credits > 0);
            Check("shift progression resumed past shift 1", ctx.Profile.shiftNumber > 1);
            Check("last session's shift is in the history", ctx.Profile.shiftHistory.Count > 0);
            Check("playtime accumulated across sessions", ctx.Profile.totalPlaytimeSeconds > 0f);

            VocabularyEntry entry = ctx.Knowledge.Find(TestWord);
            Check("the word's test record survived", entry != null && entry.timesTested >= 0);

            // Fresh memory: an empty-headed alien while progression is kept.
            SessionOptions.FreshMemory = true;
            PlayerProfile reloaded = ctx.Save.LoadOrCreate();

            Check("fresh memory empties the vocabulary",
                reloaded != null && reloaded.vocabulary.Count == 0);
            Check("fresh memory keeps progression",
                reloaded != null && reloaded.shiftNumber > 1 && reloaded.credits > 0);

            // Put the real profile back: the quit-save would otherwise write the emptied one.
            SessionOptions.FreshMemory = false;
            PlayerProfile restored = ctx.Save.LoadOrCreate();

            Check("the saved vocabulary is intact again after a fresh-memory peek",
                restored != null && restored.vocabulary.Count > 0);

            // "New game" last, because it deliberately throws the profile away.
            ctx.Save.ResetSlot();
            yield return null;

            PlayerProfile wiped = ctx.Save.Profile;

            Check("a new game starts back at shift 1", wiped != null && wiped.shiftNumber == 1);
            Check("a new game starts with no credits", wiped != null && wiped.credits == 0);
            Check("a new game forgets every word", ctx.Knowledge.Count == 0);
            Check("a new game clears the shift history",
                wiped != null && wiped.shiftHistory.Count == 0);

            string path = SaveSystem.PathForSlot(wiped != null ? wiped.slotName : "default");
            string onDisk = File.Exists(path) ? File.ReadAllText(path) : string.Empty;

            Check("the reset is written to disk", onDisk.Contains("\"shiftNumber\": 1"));

            Finish();
        }

        private IEnumerator Run()
        {
            // The Input System disables the keyboard and mouse whenever the window loses focus,
            // which silently swallows every synthesised event and makes this run's result depend on
            // which window happens to be in front. Test-only: the shipped game keeps the default.
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;

            // A player launched without focus has already had its devices switched off, and the
            // setting above does not switch them back on.
            foreach (InputDevice device in InputSystem.devices)
            {
                if (!device.enabled)
                {
                    InputSystem.EnableDevice(device);
                }
            }

            // Let the bootstrap, the navmesh bake and the first shift settle.
            yield return new WaitForSecondsRealtime(2f);

            GameContext ctx = bootstrap != null ? bootstrap.Context : null;

            if (!Check("game context is wired", ctx != null && ctx.Knowledge != null && ctx.Companion != null &&
                                                ctx.Selection != null && ctx.Carry != null && ctx.Teach != null &&
                                                ctx.Instruct != null && ctx.Verdict != null && ctx.Save != null))
            {
                Finish();
                yield break;
            }

            ctx.Instruct.SetFreeTextInterpreter(null);
            BeginBaseline(ctx);

            yield return CheckNavMesh(ctx);

            yield return Teleport(ctx, new Vector3(0f, 0.1f, -6.2f), new Vector3(0f, 0.7f, -2.4f));
            yield return new WaitForSecondsRealtime(0.3f);
            yield return Shoot("shelves");

            yield return Teleport(ctx, new Vector3(-5.4f, 0.1f, -5.6f), new Vector3(-2.2f, 0.55f, -3.2f));
            yield return new WaitForSecondsRealtime(0.25f);
            yield return Shoot("stock-left");

            yield return Teleport(ctx, new Vector3(5.2f, 0.1f, -5.6f), new Vector3(2.6f, 0.45f, -3.1f));
            yield return new WaitForSecondsRealtime(0.25f);
            yield return Shoot("stock-right");

            yield return CheckAimAndTeach(ctx);
            yield return CheckInstruct(ctx);
            yield return CheckEscapeDoesNotOpenPause(ctx);
            yield return CheckCarryAndHandOver(ctx);
            yield return CheckLookAndWalk(ctx);
            yield return CheckVocabularyPanel(ctx);
            yield return CheckCorrectionFlow(ctx);
            yield return CheckPauseMenu(ctx);
            yield return CheckTypedOrders(ctx);
            yield return CheckAlienServesCustomer(ctx);
            yield return CheckServingAndDebrief(ctx);
            yield return CheckFeatureShift(ctx);
            yield return CheckPersistence(ctx);
            CheckBaselineUntouched(ctx);

            yield return CheckPhaseTwo(ctx);
            yield return CheckUiBounds(ctx);

            Finish();
        }

        // --- Checks --------------------------------------------------------

        private IEnumerator CheckNavMesh(GameContext ctx)
        {
            NavMeshHit hit;
            Vector3 alien = ctx.Companion.transform.position;

            Check("navmesh is walkable under the alien", NavMesh.SamplePosition(alien, out hit, 2f, NavMesh.AllAreas));

            var agent = ctx.Companion.GetComponent<NavMeshAgent>();
            Check("alien's agent is on the navmesh", agent != null && agent.isOnNavMesh);

            yield break;
        }

        private IEnumerator CheckAimAndTeach(GameContext ctx)
        {
            InteractableObject anchor = WorldRegistry.Find(AnchorId);
            if (!Check("stock item " + AnchorId + " exists", anchor != null))
            {
                yield break;
            }

            yield return AimAt(ctx, anchor, 2.2f);

            if (!Check("crosshair picks out what the player points at", ctx.Selection.Hovered == anchor))
            {
                Diagnose(ctx, anchor);
            }

            yield return PressKey(Key.E);

            Check("E opens the teach prompt", ctx.Teach.PendingTarget == anchor);

            TextPromptPanel prompt = FindOpenPrompt();
            if (!Check("teach prompt panel is on screen", prompt != null))
            {
                yield break;
            }

            Check("prompt takes the keyboard", InputGate.UiCaptured);

            TMP_InputField field = prompt.GetComponentInChildren<TMP_InputField>(true);
            if (!Check("prompt has a text field", field != null))
            {
                yield break;
            }

            field.text = TestWord;
            yield return PressKey(Key.Enter);

            Check("Enter teaches the typed word", ctx.Knowledge.Knows(TestWord));
            Check("teach with no customer leaves T un-prefilled",
                string.IsNullOrEmpty(ctx.Instruct.PendingPrefillWord));
            Check("teach prompt closed", !prompt.IsOpen);
            Check("keyboard handed back to the player", !InputGate.UiCaptured);

            // Enter is bound to Attack as well as to confirming the prompt.
            Check("confirming a word does not also grab an object", ctx.Carry.Carried == null);
        }

        private IEnumerator CheckInstruct(GameContext ctx)
        {
            // T before anyone is at the counter only asks the player to wait, by design.
            Time.timeScale = 4f;
            float arrivalDeadline = Time.realtimeSinceStartup + 20f;
            while (FindWaitingCustomer() == null && Time.realtimeSinceStartup < arrivalDeadline)
            {
                yield return null;
            }

            Time.timeScale = 1f;

            yield return PressKey(Key.T);

            TextPromptPanel prompt = FindOpenPrompt();
            if (!Check("T opens the instruct prompt", prompt != null))
            {
                yield break;
            }

            TMP_InputField field = prompt.GetComponentInChildren<TMP_InputField>(true);
            if (field == null)
            {
                Check("instruct prompt has a text field", false);
                yield break;
            }

            if (field.gameObject.activeInHierarchy)
            {
                field.text = "fetch the " + TestWord;
                yield return PressKey(Key.Enter);
            }
            else
            {
                for (int choice = 0; choice < 64 && prompt.SelectedTarget != TestWord; choice++)
                {
                    yield return PressKey(Key.Digit1);
                }

                Check("the taught word is available in the order prompt", prompt.SelectedTarget == TestWord);
                yield return PressKey(Key.Digit2);
                Check("BLUE is visible before confirming the selector",
                    prompt.ChoiceLabels.Exists(label => label.text == "BLUE"));

                ActionProposal submitted = null;
                System.Action<ActionProposal> captureSubmission = proposal => submitted = proposal;
                ctx.Instruct.InstructionIssued += captureSubmission;
                Keyboard keyboard = Keyboard.current;
                if (keyboard == null)
                {
                    ctx.Instruct.InstructionIssued -= captureSubmission;
                    ctx.Instruct.CancelPrompt();
                    Check("a keyboard device exists for simultaneous selector input", false);
                    yield break;
                }

                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.Digit2, Key.Enter));
                yield return null;
                InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                yield return null;
                ctx.Instruct.InstructionIssued -= captureSubmission;

                Check("Enter submits the visible color when a color-cycle key arrives in the same frame",
                    submitted != null && submitted.color == "BLUE");
            }

            Check("instruct prompt closed", !prompt.IsOpen);
            Check("giving an order does not also grab an object", ctx.Carry.Carried == null);

            // The alien should commit to something and go after it.
            bool committed = false;
            for (int i = 0; i < 180 && !committed; i++)
            {
                committed = ctx.Companion.IsBusy;
                yield return null;
            }

            Check("the alien acts on the order", committed);
        }

        /// <summary>
        /// The optional typed mode, against a stand-in model so the run does not depend on Ollama:
        /// every outcome (an answer, silence, no backend, the player giving up) has to land back in
        /// the selector without sending anything on its own or leaving the keyboard captured.
        /// </summary>
        private IEnumerator CheckTypedOrders(GameContext ctx)
        {
            Time.timeScale = 4f;
            float arrivalDeadline = Time.realtimeSinceStartup + 20f;
            while (FindWaitingCustomer() == null && Time.realtimeSinceStartup < arrivalDeadline)
            {
                yield return null;
            }

            Time.timeScale = 1f;

            if (!Check("a customer is waiting for the typed-order checks", FindWaitingCustomer() != null))
            {
                yield break;
            }

            var stub = new StubInterpreter(this);
            float timeoutBefore = ctx.Instruct.InterpretTimeoutSeconds;
            ctx.Instruct.SetFreeTextInterpreter(stub);
            ctx.Instruct.InterpretTimeoutSeconds = 1f;
            ctx.Companion.ReturnToFollow();

            stub.Reply = new GroundingGame.Language.ActionProposal
            {
                actionType = GroundingGame.Language.GameActionType.Fetch,
                targetWord = TestWord,
                rawText = "bring the " + TestWord
            };
            yield return TypeOrder(ctx, "bring the " + TestWord);

            Check("sending typed text closes the box", FindOpenPrompt() == null);
            Check("the alien shows it is thinking", ctx.Instruct.IsInterpreting &&
                ctx.Companion.Fsm.IsIn<GroundingGame.Companion.ListeningState>());

            TextPromptPanel review = null;
            float replyDeadline = Time.realtimeSinceStartup + 2f;
            while (review == null && Time.realtimeSinceStartup < replyDeadline)
            {
                yield return null;
                review = FindOpenPrompt();
            }

            Check("a typed reply comes back as the selector", review != null && SelectorShowing(review));
            Check("the selector is prefilled with what was heard", review != null && review.SelectedTarget == TestWord);
            Check("nothing is sent before the player confirms", !ctx.Companion.IsBusy);
            yield return CloseAndCheckKeyboard("after reviewing a typed order");

            stub.Silent = true;
            yield return TypeOrder(ctx, "fetch the " + TestWord);
            yield return new WaitForSecondsRealtime(1.6f);
            review = FindOpenPrompt();
            Check("a model that never answers times out to the selector", review != null && SelectorShowing(review));
            Check("the timed-out order keeps what the templates could parse", review != null && review.SelectedTarget == TestWord);
            yield return CloseAndCheckKeyboard("after a timeout");

            stub.Silent = false;
            stub.Unavailable = true;
            yield return TypeOrder(ctx, "bring the " + TestWord);
            review = FindOpenPrompt();
            Check("an offline model goes straight back to the selector", review != null && SelectorShowing(review));
            yield return CloseAndCheckKeyboard("after an offline reply");

            stub.Unavailable = false;
            stub.Silent = true;
            yield return TypeOrder(ctx, "bring the " + TestWord);
            yield return PressKey(Key.T);
            Check("T while it thinks opens the selector at once", FindOpenPrompt() != null && SelectorShowing(FindOpenPrompt()));
            Check("T while it thinks stops waiting for the model", !ctx.Instruct.IsInterpreting);
            yield return new WaitForSecondsRealtime(1.6f);

            TextPromptPanel[] panels = Object.FindObjectsByType<TextPromptPanel>();
            int openPanels = 0;
            for (int i = 0; i < panels.Length; i++)
            {
                if (panels[i].IsOpen)
                {
                    openPanels++;
                }
            }

            Check("a late reply does not stack a second prompt", openPanels == 1);
            yield return CloseAndCheckKeyboard("after cancelling a typed order");

            ctx.Instruct.SetFreeTextInterpreter(null);
            ctx.Instruct.InterpretTimeoutSeconds = timeoutBefore;
            ctx.Companion.ReturnToFollow();
        }

        private IEnumerator TypeOrder(GameContext ctx, string text)
        {
            yield return PressKey(Key.T);

            TextPromptPanel prompt = FindOpenPrompt();
            if (!Check("T opens the selector when typing is available", prompt != null && SelectorShowing(prompt)))
            {
                yield break;
            }

            yield return PressKey(Key.F2);

            prompt = FindOpenPrompt();
            TMP_InputField field = prompt != null ? prompt.GetComponentInChildren<TMP_InputField>(true) : null;
            if (!Check("F2 switches the selector to typing", field != null && field.gameObject.activeInHierarchy))
            {
                yield break;
            }

            field.text = text;
            yield return PressKey(Key.Enter);
        }

        private IEnumerator CloseAndCheckKeyboard(string when)
        {
            if (FindOpenPrompt() != null)
            {
                yield return PressKey(Key.Escape);
            }

            yield return null;
            Check("keyboard handed back " + when, !InputGate.UiCaptured && !InputGate.PanelOpen);
        }

        private static bool SelectorShowing(TextPromptPanel prompt)
        {
            TMP_InputField field = prompt.GetComponentInChildren<TMP_InputField>(true);
            return prompt.IsOpen && field != null && !field.gameObject.activeInHierarchy;
        }

        /// <summary>A stand-in for the local model with scripted behaviour.</summary>
        private class StubInterpreter : GroundingGame.Language.IInstructionInterpreter
        {
            private readonly MonoBehaviour host;

            public GroundingGame.Language.ActionProposal Reply;
            public bool Silent;
            public bool Unavailable;

            public StubInterpreter(MonoBehaviour coroutineHost)
            {
                host = coroutineHost;
            }

            public string Name { get { return "Stub"; } }

            public bool IsReady { get { return true; } }

            public void Interpret(string text, System.Action<GroundingGame.Language.ActionProposal> onComplete)
            {
                if (Unavailable)
                {
                    onComplete(GroundingGame.Language.ActionProposal.Failed(text,
                        GroundingGame.Language.InterpretFailure.BackendUnavailable));
                    return;
                }

                if (!Silent)
                {
                    host.StartCoroutine(ReplyLater(onComplete));
                }
            }

            public void Cancel()
            {
            }

            private IEnumerator ReplyLater(System.Action<GroundingGame.Language.ActionProposal> onComplete)
            {
                yield return new WaitForSecondsRealtime(0.3f);
                onComplete(Reply);
            }
        }

        private IEnumerator CheckEscapeDoesNotOpenPause(GameContext ctx)
        {
            InteractableObject anchor = WorldRegistry.Find(AnchorId);
            yield return AimAt(ctx, anchor, 2.2f);
            yield return PressKey(Key.E);

            TextPromptPanel prompt = FindOpenPrompt();
            if (!Check("teach prompt reopens", prompt != null))
            {
                yield break;
            }

            yield return PressKey(Key.Escape);

            var pause = Object.FindAnyObjectByType<PauseMenu>();

            Check("Escape cancels the prompt", !prompt.IsOpen);
            Check("cancelling a prompt does not also open the pause menu", pause == null || !pause.IsOpen);

            if (pause != null && pause.IsOpen)
            {
                pause.Close();
                yield return null;
            }
        }

        private IEnumerator CheckCarryAndHandOver(GameContext ctx)
        {
            InteractableObject item = WorldRegistry.Find("berry_yellow");
            if (!Check("stock item berry_yellow exists", item != null))
            {
                yield break;
            }

            yield return AimAt(ctx, item, 1.6f);

            Check("player can see the item to pick up", ctx.Selection.Hovered == item);

            yield return PressMouseLeft();

            if (!Check("clicking picks the item up", ctx.Carry.Carried == item))
            {
                yield break;
            }

            // Holding something must not be a dead end: the crosshair cannot see the held item, so
            // the teach gesture has to fall back to it.
            yield return PressKey(Key.E);

            TextPromptPanel heldPrompt = FindOpenPrompt();
            if (Check("E names the item being carried", heldPrompt != null && ctx.Teach.PendingTarget == item))
            {
                yield return PressKey(Key.Escape);
            }

            Check("still carrying after naming it", ctx.Carry.Carried == item);

            // Reaching for a second item should swap, not dump the first on the floor.
            InteractableObject second = WorldRegistry.Find("shard_small");
            if (Check("stock item shard_small exists", second != null))
            {
                Vector3 firstHome = item.Carryable.HomePosition;

                yield return AimAt(ctx, second, 1.6f);
                yield return PressMouseLeft();

                Check("reaching for another item swaps to it", ctx.Carry.Carried == second);

                yield return new WaitForSecondsRealtime(0.5f);

                Check(
                    "the first item goes back to its shelf rather than the floor",
                    Vector3.Distance(item.transform.position, firstHome) < 0.3f);

                item = second;
            }

            Transform counter = ctx.Carry.CounterPoint;
            if (!Check("the stall told the player where the counter is", counter != null))
            {
                yield break;
            }

            yield return Teleport(ctx, counter.position - new Vector3(0f, 0f, 2f), counter.position);
            yield return PressMouseLeft();

            Check("clicking at the counter releases the carried item", ctx.Carry.Carried == null);
            Check("nothing is left stuck to the player's hands", item == null || !item.Carryable.IsHeld);
        }

        /// <summary>
        /// Mouse-look and WASD, driven by synthesised device events, with the controller back in
        /// charge of the camera.
        /// </summary>
        private IEnumerator CheckLookAndWalk(GameContext ctx)
        {
            PlayerController rig = ctx.PlayerRig;

            // Open floor in front of the stall, away from the shelves and the counter.
            yield return Teleport(ctx, new Vector3(0f, 0.1f, -8f), new Vector3(0f, 0.1f, 0f));

            rig.enabled = true;
            var body = rig.GetComponent<CharacterController>();
            if (body != null)
            {
                body.enabled = true;
            }

            yield return null;

            Camera cam = rig.CameraPivot != null ? rig.CameraPivot.GetComponentInChildren<Camera>() : null;
            if (!Check("the player has a camera", cam != null))
            {
                yield break;
            }

            Vector3 forwardBefore = cam.transform.forward;

            Mouse mouse = Mouse.current;
            if (mouse != null)
            {
                InputSystem.QueueStateEvent(mouse, new MouseState { delta = new Vector2(120f, -60f) });
                yield return null;
                yield return null;
            }

            Check("mouse-look turns the view", Vector3.Angle(forwardBefore, cam.transform.forward) > 2f);

            Vector3 positionBefore = rig.transform.position;

            Keyboard keyboard = Keyboard.current;
            InputAction moveAction = InputSystem.actions != null
                ? InputSystem.actions.FindAction("Player/Move")
                : null;

            InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.W));

            // Held for a span of real time rather than a frame count: the build runs at several
            // hundred frames a second, where a fixed number of frames is only a few milliseconds
            // of travel.
            yield return new WaitForSecondsRealtime(0.5f);

            Vector2 moveRead = moveAction != null ? moveAction.ReadValue<Vector2>() : Vector2.zero;

            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            yield return null;

            float travelled = Vector3.Distance(positionBefore, rig.transform.position);

            Check("W is seen as forward input", moveRead.y > 0.5f);

            if (!Check("W walks the player forward", travelled > 0.3f))
            {
                Debug.Log(string.Format(
                    "[Smoke] walk diagnostics: travelled {0:0.000}m in 0.5s, move {1}, grounded {2}, from {3} to {4}",
                    travelled,
                    moveRead,
                    body != null && body.isGrounded,
                    positionBefore,
                    rig.transform.position));
            }
        }

        private IEnumerator CheckPauseMenu(GameContext ctx)
        {
            var pause = Object.FindAnyObjectByType<PauseMenu>();
            if (!Check("pause menu exists", pause != null))
            {
                yield break;
            }

            yield return PressKey(Key.Escape);
            Check("Escape opens the pause menu", pause.IsOpen);
            Check("pause menu takes the keyboard", InputGate.UiCaptured);

            yield return PressKey(Key.Escape);
            Check("Escape closes the pause menu", !pause.IsOpen);
            Check("keyboard handed back after pausing", !InputGate.UiCaptured);
        }

        /// <summary>
        /// The whole point of the game: a customer asks for something, the player delegates to the
        /// alien, and the alien's own understanding decides whether the order is filled or botched.
        /// Either outcome is a pass; refusing to carry anything to the counter is not.
        /// </summary>
        private IEnumerator CheckAlienServesCustomer(GameContext ctx)
        {
            Customer customer = FindWaitingCustomer();

            // Customers arrive on a schedule measured in seconds, so wait in wall-clock time with
            // the clock sped up rather than counting frames.
            Time.timeScale = 4f;
            float arrivalDeadline = Time.realtimeSinceStartup + 20f;

            while (customer == null && Time.realtimeSinceStartup < arrivalDeadline)
            {
                yield return null;
                customer = FindWaitingCustomer();
            }

            Time.timeScale = 1f;

            if (!Check("a customer turns up and places an order", customer != null && customer.Order != null))
            {
                yield break;
            }

            Check("the customer asks for it in words", !string.IsNullOrEmpty(customer.SpokenRequest));

            yield return Shoot("customer");

            InteractableObject wanted = FindStockFor(customer.Order);
            if (!Check("the stall actually stocks what was ordered", wanted != null))
            {
                yield break;
            }

            string word = customer.Order.requestedWord;

            // Teach the word on the right object, through the real prompt.
            yield return AimAt(ctx, wanted, 2.2f);
            yield return PressKey(Key.E);

            TextPromptPanel teachPrompt = FindOpenPrompt();
            if (!Check("the player can name the ordered item", teachPrompt != null))
            {
                yield break;
            }

            TMP_InputField teachField = teachPrompt.GetComponentInChildren<TMP_InputField>(true);
            teachField.text = word;
            yield return PressKey(Key.Enter);

            if (!Check("the ordered word is taught", ctx.Knowledge.Knows(word)))
            {
                yield break;
            }

            string differentPrefill = string.Equals(word, TestWord, System.StringComparison.OrdinalIgnoreCase)
                ? "snorf"
                : TestWord;
            if (!ctx.Knowledge.Knows(differentPrefill))
            {
                ctx.Knowledge.Teach(differentPrefill, AnchorId, WorldRegistry.DescriptorFor(AnchorId));
            }

            ctx.Instruct.NoteTeachPrefill(differentPrefill, true);

            int servedBefore = ctx.Metrics != null ? ctx.Metrics.ordersServed : 0;
            int missedBefore = ctx.Metrics != null ? ctx.Metrics.misinterpretations : 0;

            bool correctionOffered = false;
            System.Action<string, InteractableObject> onCorrection = (w, o) => correctionOffered = true;
            ctx.Stall.CorrectionRequested += onCorrection;

            // A just-taught word remains available, but a known customer request is the safer default.
            Check("teach-with-customer arms a T word prefill",
                ctx.Instruct.PendingPrefillWord == differentPrefill);
            Check("stall treats the waiter as present for T",
                ctx.Stall != null && ctx.Stall.FindPresent() != null);

            yield return PressKey(Key.T);

            TextPromptPanel orderPrompt = FindOpenPrompt();
            yield return new WaitForSecondsRealtime(0.5f);
            yield return Shoot("instruct-prompt");

            if (!Check("the player can pass the order on", orderPrompt != null))
            {
                ctx.Stall.CorrectionRequested -= onCorrection;
                yield break;
            }

            TMP_InputField orderField = orderPrompt.GetComponentInChildren<TMP_InputField>(true);
            if (orderField.gameObject.activeInHierarchy)
            {
                orderField.text = "fetch the " + word;
            }
            else
            {
                Check("T defaults to the current customer's known request over a different taught word",
                    orderPrompt.SelectedTarget == word);
            }
            yield return PressKey(Key.Enter);

            Check("the alien takes the job", ctx.Companion.IsBusy || ctx.Metrics.ordersServed > servedBefore);

            Time.timeScale = 4f;

            bool judged = false;
            float deadline = Time.realtimeSinceStartup + 40f;

            while (!judged && Time.realtimeSinceStartup < deadline)
            {
                judged = ctx.Metrics.ordersServed > servedBefore ||
                         ctx.Metrics.misinterpretations > missedBefore;
                yield return null;
            }

            Time.timeScale = 1f;
            ctx.Stall.CorrectionRequested -= onCorrection;

            if (!Check("the alien carries its guess to the counter and is judged", judged))
            {
                yield break;
            }

            bool accepted = ctx.Metrics.ordersServed > servedBefore;

            if (accepted)
            {
                Check("a correct delivery is scored as a hit", ctx.Profile.credits > 0);
                Check("the served customer leaves the counter",
                    customer == null || customer.Phase != CustomerPhase.Waiting || customer.WasServed);
            }
            else
            {
                Check("a wrong delivery asks the player to correct it", correctionOffered);
                Check("a wrong delivery leaves the order open for another try",
                    ctx.Verdict.HasPending || FindWaitingCustomer() != null);
            }

            VocabularyEntry entry = ctx.Knowledge.Find(word);
            Check("the attempt is recorded against the word",
                entry != null && entry.timesTested > 0);

            // The alien must not walk off still clutching the goods.
            Check("the alien is not left holding the order",
                !ctx.Companion.IsBusy || ctx.Companion.Carried == null);

            if (ctx.Verdict.HasPending)
            {
                ctx.Verdict.Dismiss();
                yield return null;
            }
        }

        private IEnumerator CheckVocabularyPanel(GameContext ctx)
        {
            var panel = Object.FindAnyObjectByType<VocabularyPanel>();
            if (!Check("vocabulary panel exists", panel != null))
            {
                yield break;
            }

            yield return PressKey(Key.Tab);

            Check("Tab opens the vocabulary list", panel.IsOpen);
            Check("the taught word is listed", panel.RowCount > 0);

            // Let the panel finish animating, otherwise the picture only shows the tween.
            yield return new WaitForSecondsRealtime(0.8f);
            yield return Shoot("vocabulary");

            yield return PressKey(Key.Tab);

            Check("Tab closes the vocabulary list", !panel.IsOpen);
        }

        /// <summary>
        /// The correction gesture: after a wrong guess the player points at what they actually meant
        /// and presses the same key they teach with, which narrows the hypothesis instead of
        /// overwriting it.
        /// </summary>
        private IEnumerator CheckCorrectionFlow(GameContext ctx)
        {
            InteractableObject wrong = WorldRegistry.Find("wrench");
            InteractableObject intended = WorldRegistry.Find("crate_blue");

            if (!Check("objects for the correction case exist", wrong != null && intended != null))
            {
                yield break;
            }

            VocabularyEntry before = ctx.Knowledge.Find(TestWord);
            int correctionsBefore = before != null ? before.corrections : 0;

            ctx.Verdict.Begin(TestWord, wrong);
            yield return null;

            if (!Check("a wrong guess opens a correction", ctx.Verdict.HasPending))
            {
                yield break;
            }

            Check("the correction names the word at fault", ctx.Verdict.PendingWord == TestWord);

            yield return AimAt(ctx, intended, 2.2f);
            yield return PressKey(Key.E);

            Check("pointing and pressing E resolves the correction", !ctx.Verdict.HasPending);

            VocabularyEntry after = ctx.Knowledge.Find(TestWord);

            Check("the correction is recorded against the word",
                after != null && after.corrections > correctionsBefore);

            Check("the wrong object is remembered as a counterexample",
                after != null && after.hypothesis != null &&
                after.hypothesis.negativeExamples.Contains(wrong.ObjectId));

            // A correction must not leave the teach prompt hanging open.
            Check("no prompt is left open after correcting", FindOpenPrompt() == null);
        }

        /// <summary>
        /// Serves real customers until the shift ends, which is the only way to reach the debrief
        /// and the money. Time is accelerated because a shift is minutes long by design.
        /// </summary>
        private IEnumerator CheckServingAndDebrief(GameContext ctx)
        {
            var debrief = Object.FindAnyObjectByType<DebriefScreen>();
            if (!Check("debrief screen exists", debrief != null))
            {
                yield break;
            }

            int shiftBefore = ctx.Profile.shiftNumber;
            int creditsBefore = ctx.Profile.credits;
            int servedBefore = ctx.Metrics.ordersServed;

            bool shiftEnded = false;
            ShiftRecord record = null;

            System.Action<ShiftRecord> onEnded = r =>
            {
                shiftEnded = true;
                record = r;
            };

            ctx.Stall.ShiftEnded += onEnded;
            Time.timeScale = 6f;

            // Serve whoever is waiting until the shift wraps.
            float deadline = Time.realtimeSinceStartup + 90f;

            while (!shiftEnded && Time.realtimeSinceStartup < deadline)
            {
                Customer customer = FindWaitingCustomer();

                if (customer == null || customer.Order == null)
                {
                    yield return null;
                    continue;
                }

                InteractableObject wanted = FindStockFor(customer.Order);
                if (wanted == null)
                {
                    yield return null;
                    continue;
                }

                yield return ServeByHand(ctx, wanted);
            }

            Time.timeScale = 1f;
            ctx.Stall.ShiftEnded -= onEnded;

            if (!Check("the shift ends once its customers are done", shiftEnded))
            {
                yield break;
            }

            Check("serving customers by hand pays credits", ctx.Profile.credits > creditsBefore);
            Check("filled orders are counted", ctx.Metrics.ordersServed > servedBefore);
            Check("the shift record is produced", record != null && record.shiftNumber == shiftBefore);

            yield return null;

            Check("the debrief appears at the end of the shift", debrief.IsOpen);
            Check("the debrief holds the keyboard", InputGate.UiCaptured);

            yield return new WaitForSecondsRealtime(1f);
            yield return Shoot("debrief");

            debrief.Continue();
            yield return null;

            Check("continuing closes the debrief", !debrief.IsOpen);
            Check("continuing hands the keyboard back", !InputGate.UiCaptured);
            Check("the next shift is queued", ctx.Profile.shiftNumber == shiftBefore + 1);
            Check("the shift is recorded in history", ctx.Profile.shiftHistory.Count > 0);
            Check("the next shift starts fresh without erasing vocabulary or the previous result",
                ctx.Metrics.JudgedAttempts == 0 && ctx.Metrics.ordersServed == 0 && ctx.Knowledge.Knows(TestWord) &&
                ctx.Profile.shiftHistory[ctx.Profile.shiftHistory.Count - 1].ordersServed > 0);

            // The game must not dead-end after one shift: the next one has to actually open.
            Time.timeScale = 4f;
            float nextDeadline = Time.realtimeSinceStartup + 20f;
            Customer next = null;

            while (next == null && Time.realtimeSinceStartup < nextDeadline)
            {
                yield return null;
                next = FindWaitingCustomer();
            }

            Time.timeScale = 1f;

            Check("the next shift brings new customers", next != null);
        }

        /// <summary>
        /// Grabs a frame when the run was asked for pictures, so the screens can be eyeballed and
        /// not just asserted about.
        /// </summary>
        private IEnumerator Shoot(string label)
        {
            var capture = Object.FindAnyObjectByType<DevCapture>();

            if (capture == null || !shootScreens)
            {
                yield break;
            }

            capture.Capture(label);

            yield return null;
            yield return null;
        }

        private static Customer FindWaitingCustomer()
        {
            Customer[] customers = Object.FindObjectsByType<Customer>();

            for (int i = 0; i < customers.Length; i++)
            {
                if (customers[i].Phase == CustomerPhase.Waiting)
                {
                    return customers[i];
                }
            }

            return null;
        }

        private IEnumerator CheckFeatureShift(GameContext ctx)
        {
            ShiftDefinition shift = ctx.Stall.CurrentShift;
            if (!Check("feature playthrough starts in shift two", ShiftFeatures.IsFeatureShift(shift))) yield break;
            var requestedColors = new System.Collections.Generic.HashSet<string>();
            if (!Check("one customer per color", shift.customerCount == ShiftFeatures.Words.Length)) yield break;
            bool checkedMismatch = false;
            Time.timeScale = 4f;
            try
            {
                for (int i = 0; i < shift.customerCount; i++)
                {
                    float deadline = Time.realtimeSinceStartup + 12f;
                    while (FindWaitingCustomer() == null && Time.realtimeSinceStartup < deadline) yield return null;
                    Customer customer = FindWaitingCustomer();
                    if (!Check("feature customer " + (i + 1) + " has stock", customer != null && FindStockFor(customer.Order) != null))
                        yield break;
                    string word = customer.Order.requestedWord;
                    if (!Check("distinct supported color: " + word,
                        ShiftFeatures.IsFeatureWord(word) && requestedColors.Add(word))) yield break;
                    if (!ctx.Knowledge.Knows(word))
                    {
                        if (!checkedMismatch)
                        {
                            var wrong = WorldRegistry.Fetchable().Find(item => !customer.Order.IsSatisfiedBy(item));
                            if (!Check("a contrasting example is on the shelf", wrong != null)) yield break;
                            yield return AimAt(ctx, wrong, 2.2f);
                            yield return PressKey(Key.E);
                            var prompt = FindOpenPrompt();
                            if (!Check("E opens a feature lesson", prompt != null)) yield break;
                            prompt.Field.text = word;
                            yield return PressKey(Key.Enter);
                            if (!Check("wrong feature example leaves the lesson editable, without teaching",
                                !ctx.Knowledge.Knows(word) && FindOpenPrompt() != null)) yield break;
                            yield return PressKey(Key.Escape);
                            checkedMismatch = true;
                        }

                        yield return AimAt(ctx, FindStockFor(customer.Order), 2.2f);
                        yield return PressKey(Key.E);
                        var lesson = FindOpenPrompt();
                        if (!Check("the matching example can be taught", lesson != null)) yield break;
                        lesson.Field.text = word;
                        yield return PressKey(Key.Enter);
                    }
                    yield return PressKey(Key.T);
                    if (!Check("the feature can be sent with word blocks", FindOpenPrompt() != null)) yield break;
                    yield return PressKey(Key.Enter);
                    deadline = Time.realtimeSinceStartup + 18f;
                    while (ctx.Metrics.ordersServed == i && Time.realtimeSinceStartup < deadline) yield return null;
                    if (!Check("Zib delivered " + word + " to feature customer " + (i + 1),
                        ctx.Metrics.ordersServed == i + 1 && ctx.Knowledge.Find(word)?.timesCorrect > 0)) yield break;
                }

                var report = Object.FindAnyObjectByType<DebriefScreen>();
                float end = Time.realtimeSinceStartup + 8f;
                while (!report.IsOpen && Time.realtimeSinceStartup < end) yield return null;
                if (Check("all five feature orders appear in a fresh shift report", report.IsOpen &&
                    ctx.Profile.shiftHistory[ctx.Profile.shiftHistory.Count - 1].ordersServed == shift.customerCount))
                {
                    report.Continue();
                    yield return new WaitForSeconds(1f);
                    Check("shift three restores the complete shelf", ctx.Stall.CurrentShift.shiftNumber == 3 &&
                        WorldRegistry.Fetchable().Count == 12);
                    foreach (var item in WorldRegistry.Fetchable())
                    {
                        var stock = item.Carryable;
                        Check(item.ObjectId + " stays on its own stand after restocking",
                            Vector3.Distance(item.transform.position, stock.HomePosition) < 0.01f &&
                            stock.GetComponent<Rigidbody>().isKinematic);
                    }
                }
            }
            finally
            {
                Time.timeScale = 1f;
            }
        }

        private static InteractableObject FindStockFor(OrderDefinition order)
        {
            return order == null ? null : WorldRegistry.Fetchable().Find(order.IsSatisfiedBy);
        }

        private IEnumerator ServeByHand(GameContext ctx, InteractableObject item)
        {
            yield return AimAt(ctx, item, 1.6f);
            yield return PressMouseLeft();

            if (ctx.Carry.Carried != item)
            {
                yield break;
            }

            Transform counter = ctx.Carry.CounterPoint;
            if (counter == null)
            {
                yield break;
            }

            yield return Teleport(ctx, counter.position - new Vector3(0f, 0f, 2f), counter.position);
            yield return PressMouseLeft();
        }

        private IEnumerator CheckPersistence(GameContext ctx)
        {
            ctx.Save.SaveNow();
            yield return null;

            string path = SaveSystem.PathForSlot(ctx.Profile != null ? ctx.Profile.slotName : "default");

            if (!Check("a profile file was written", System.IO.File.Exists(path)))
            {
                yield break;
            }

            string json = System.IO.File.ReadAllText(path);
            Check("the taught word survives into the save file", json.Contains(TestWord));
        }

        private void Diagnose(GameContext ctx, InteractableObject target)
        {
            Camera cam = ctx.PlayerRig != null && ctx.PlayerRig.CameraPivot != null
                ? ctx.PlayerRig.CameraPivot.GetComponentInChildren<Camera>()
                : null;

            var lines = new StringBuilder();
            lines.AppendLine("[Smoke] aim diagnostics");
            lines.AppendLine("  player at      " + ctx.PlayerRig.transform.position);
            lines.AppendLine("  target at      " + target.transform.position + " (layer " + target.gameObject.layer + ")");
            lines.AppendLine("  ui captured    " + InputGate.UiCaptured);
            lines.AppendLine("  hovered        " + (ctx.Selection.Hovered != null ? ctx.Selection.Hovered.ObjectId : "none"));

            if (cam == null)
            {
                lines.AppendLine("  no camera found under the pivot");
            }
            else
            {
                lines.AppendLine("  camera at      " + cam.transform.position);
                lines.AppendLine("  camera forward " + cam.transform.forward);

                RaycastHit[] hits = Physics.RaycastAll(
                    cam.transform.position,
                    cam.transform.forward,
                    ctx.Selection.MaxDistance,
                    ~0,
                    QueryTriggerInteraction.Ignore);

                lines.AppendLine("  ray hits       " + hits.Length);
                for (int i = 0; i < hits.Length; i++)
                {
                    var owner = hits[i].collider.GetComponentInParent<InteractableObject>();
                    lines.AppendLine(string.Format(
                        "    {0:0.00}m  {1}  layer {2}  interactable: {3}",
                        hits[i].distance,
                        hits[i].collider.name,
                        hits[i].collider.gameObject.layer,
                        owner != null ? owner.ObjectId : "no"));
                }
            }

            Debug.Log(lines.ToString());
        }

        private static TextPromptPanel FindOpenPrompt()
        {
            TextPromptPanel[] panels = Object.FindObjectsByType<TextPromptPanel>();

            for (int i = 0; i < panels.Length; i++)
            {
                if (panels[i].IsOpen)
                {
                    return panels[i];
                }
            }

            return null;
        }

        // --- Input synthesis -----------------------------------------------

        private IEnumerator PressKey(Key key)
        {
            Keyboard keyboard = Keyboard.current;
            if (keyboard == null)
            {
                Check("a keyboard device exists", false);
                yield break;
            }

            InputSystem.QueueStateEvent(keyboard, new KeyboardState(key));
            yield return null;

            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            yield return null;
            yield return null;
        }

        private IEnumerator HoldKey(Key key, int frames)
        {
            Keyboard keyboard = Keyboard.current;
            if (keyboard == null)
            {
                Check("a keyboard device exists", false);
                yield break;
            }

            InputSystem.QueueStateEvent(keyboard, new KeyboardState(key));

            for (int i = 0; i < frames; i++)
            {
                yield return null;
            }

            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            yield return null;
        }

        private IEnumerator PressMouseLeft()
        {
            Mouse mouse = Mouse.current;
            if (mouse == null)
            {
                Check("a mouse device exists", false);
                yield break;
            }

            InputSystem.QueueStateEvent(mouse, new MouseState().WithButton(MouseButton.Left));
            yield return null;

            InputSystem.QueueStateEvent(mouse, new MouseState());
            yield return null;
            yield return null;
        }

        /// <summary>
        /// Stands the player a given distance from a target and points the camera at it. Yaw lives
        /// on the body and pitch on the camera pivot, matching what the look input drives, so the
        /// controller leaves both alone while there is no mouse movement.
        /// </summary>
        private IEnumerator AimAt(GameContext ctx, InteractableObject target, float distance)
        {
            if (target == null)
            {
                yield break;
            }

            Vector3 focus = target.transform.position;
            Vector3 stand = focus - new Vector3(0f, 0f, distance);
            stand.y = 0.1f;

            yield return Teleport(ctx, stand, focus);
        }

        private IEnumerator Teleport(GameContext ctx, Vector3 position, Vector3 lookAt)
        {
            PlayerController rig = ctx.PlayerRig;
            if (rig == null)
            {
                yield break;
            }

            // The controller rewrites the camera pitch from its own look state every frame, so it
            // has to be out of the way while the harness aims by hand. Mouse-look is covered on its
            // own further down.
            rig.enabled = false;

            var body = rig.GetComponent<CharacterController>();
            if (body != null)
            {
                body.enabled = false;
            }

            rig.transform.position = position;

            Vector3 flat = lookAt - position;
            flat.y = 0f;
            if (flat.sqrMagnitude > 0.001f)
            {
                rig.transform.rotation = Quaternion.LookRotation(flat.normalized, Vector3.up);
            }

            Transform pivot = rig.CameraPivot;
            if (pivot != null)
            {
                Vector3 eye = pivot.position;
                Vector3 toTarget = lookAt - eye;
                float horizontal = new Vector2(toTarget.x, toTarget.z).magnitude;
                float pitch = -Mathf.Atan2(toTarget.y, Mathf.Max(0.01f, horizontal)) * Mathf.Rad2Deg;
                pivot.localRotation = Quaternion.Euler(pitch, 0f, 0f);
            }

            if (body != null)
            {
                body.enabled = true;
            }

            // One frame to move, one for the raycast to report the new hover.
            yield return null;
            yield return null;
        }

        // --- Reporting -----------------------------------------------------

        private bool Check(string description, bool condition)
        {
            if (condition)
            {
                passed++;
                report.AppendLine("  PASS  " + description);
            }
            else
            {
                failed++;
                report.AppendLine("  FAIL  " + description);
            }

            return condition;
        }

        private void Finish()
        {
            Debug.Log(string.Format(
                "[Smoke] {0} passed, {1} failed\n{2}",
                passed,
                failed,
                report.ToString()));

            Application.Quit(failed == 0 ? 0 : 1);
        }
    }
}
