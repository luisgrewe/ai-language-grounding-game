using System.Collections;
using System.Text;
using GroundingGame.Player;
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
    public class DevSmokeTest : MonoBehaviour
    {
        private const string TestWord = "blork";
        private const string AnchorId = "crate_blue";

        private GameBootstrap bootstrap;
        private readonly StringBuilder report = new StringBuilder();
        private int passed;
        private int failed;

        private void Awake()
        {
            bootstrap = GetComponent<GameBootstrap>();
        }

        private void Start()
        {
            string[] args = System.Environment.GetCommandLineArgs();

            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] == "-ggsmoke")
                {
                    StartCoroutine(Run());
                    return;
                }
            }
        }

        private IEnumerator Run()
        {
            // The Input System disables the keyboard and mouse whenever the window loses focus,
            // which silently swallows every synthesised event and makes this run's result depend on
            // which window happens to be in front. Test-only: the shipped game keeps the default.
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;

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

            yield return CheckNavMesh(ctx);
            yield return CheckAimAndTeach(ctx);
            yield return CheckInstruct(ctx);
            yield return CheckEscapeDoesNotOpenPause(ctx);
            yield return CheckCarryAndHandOver(ctx);
            yield return CheckLookAndWalk(ctx);
            yield return CheckPauseMenu(ctx);
            yield return CheckPersistence(ctx);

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
            Check("teach prompt closed", !prompt.IsOpen);
            Check("keyboard handed back to the player", !InputGate.UiCaptured);

            // Enter is bound to Attack as well as to confirming the prompt.
            Check("confirming a word does not also grab an object", ctx.Carry.Carried == null);
        }

        private IEnumerator CheckInstruct(GameContext ctx)
        {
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

            field.text = "fetch the " + TestWord;
            yield return PressKey(Key.Enter);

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

        private IEnumerator CheckPersistence(GameContext ctx)
        {
            ctx.Save.SaveNow();
            yield return null;

            string path = Persistence.SaveSystem.PathForSlot(ctx.Profile != null ? ctx.Profile.slotName : "default");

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
            TextPromptPanel[] panels = Object.FindObjectsByType<TextPromptPanel>(FindObjectsSortMode.None);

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
