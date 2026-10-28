using System.Collections;
using GroundingGame.Companion;
using GroundingGame.World;
using UnityEngine;
using UnityEngine.InputSystem;

namespace GroundingGame.Core
{
    /// <summary>
    /// Plays the teaching loop without a player at the keyboard: teaches a word against a known
    /// object, then asks for it and lets the alien commit to whatever it thinks the word means.
    /// Useful for showing the mechanic hands-free, and for verifying it end to end in a build,
    /// which no amount of compiling can do.
    ///
    /// F10 during play, or -ggdemo on the command line.
    /// </summary>
    public class DevDemo : MonoBehaviour
    {
        [SerializeField] private string demoWord = "cube";
        [SerializeField] private string anchorObjectId = "crate_blue";

        private GameBootstrap bootstrap;
        private bool running;

        private void Awake()
        {
            bootstrap = GetComponent<GameBootstrap>();
        }

        private void Start()
        {
            string[] args = System.Environment.GetCommandLineArgs();

            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] == "-ggdemo")
                {
                    StartCoroutine(Run(3f));
                    return;
                }
            }
        }

        private void Update()
        {
            Keyboard keyboard = Keyboard.current;
            if (!running && keyboard != null && keyboard.f10Key.wasPressedThisFrame)
            {
                StartCoroutine(Run(0f));
            }
        }

        private IEnumerator Run(float delay)
        {
            running = true;

            if (delay > 0f)
            {
                yield return new WaitForSecondsRealtime(delay);
            }

            GameContext ctx = bootstrap != null ? bootstrap.Context : null;
            if (ctx == null || ctx.Knowledge == null || ctx.Companion == null)
            {
                Debug.LogWarning("[DevDemo] Game context is not ready.");
                running = false;
                yield break;
            }

            InteractableObject anchor = WorldRegistry.Find(anchorObjectId);
            if (anchor == null)
            {
                Debug.LogWarning("[DevDemo] No object with id " + anchorObjectId);
                running = false;
                yield break;
            }

            ctx.Knowledge.Teach(demoWord, anchorObjectId, anchor.Descriptor);
            Debug.Log("[DevDemo] Taught \"" + demoWord + "\" on " + anchorObjectId);

            yield return new WaitForSecondsRealtime(2f);

            GuessResult guess = ctx.Companion.BeginFetch(demoWord);

            Debug.Log(guess == null
                ? "[DevDemo] Fetch produced no guess."
                : string.Format(
                    "[DevDemo] Asked for \"{0}\" -> {1} ({2}), target {3}",
                    demoWord,
                    guess.kind,
                    guess.spokenReason,
                    guess.target != null ? guess.target.ObjectId : "none"));

            running = false;
        }
    }
}
