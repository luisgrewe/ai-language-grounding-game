using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;

namespace GroundingGame.Core
{
    /// <summary>
    /// Screenshot helper. F9 grabs a frame during play, which is handy for the report, and the
    /// command line switches let a build be captured unattended as a smoke test:
    ///
    ///   Stall7.app/Contents/MacOS/Stall7 -ggcapture /tmp/shots -ggcaptureat 4,10,16 -ggquitafter 18
    /// </summary>
    public class DevCapture : MonoBehaviour
    {
        [SerializeField] private string outputDirectory = "Screenshots";
        [SerializeField] private int superSize = 1;

        private int counter;

        private void Start()
        {
            string[] args = System.Environment.GetCommandLineArgs();

            string directory = ReadArg(args, "-ggcapture");
            string times = ReadArg(args, "-ggcaptureat");
            string quitAfter = ReadArg(args, "-ggquitafter");

            if (!string.IsNullOrEmpty(directory))
            {
                outputDirectory = directory;
            }

            if (!string.IsNullOrEmpty(times))
            {
                StartCoroutine(CaptureSchedule(times));
            }

            float quitSeconds;
            if (!string.IsNullOrEmpty(quitAfter) && float.TryParse(quitAfter, out quitSeconds))
            {
                StartCoroutine(QuitAfter(quitSeconds));
            }
        }

        private void Update()
        {
            Keyboard keyboard = Keyboard.current;
            if (keyboard != null && keyboard.f9Key.wasPressedThisFrame)
            {
                Capture("manual");
            }
        }

        private IEnumerator CaptureSchedule(string csv)
        {
            string[] parts = csv.Split(',');
            float previous = 0f;

            for (int i = 0; i < parts.Length; i++)
            {
                float at;
                if (!float.TryParse(parts[i].Trim(), out at))
                {
                    continue;
                }

                float wait = Mathf.Max(0f, at - previous);
                previous = at;

                yield return new WaitForSecondsRealtime(wait);
                Capture("t" + Mathf.RoundToInt(at));

                // CaptureScreenshot writes at the end of a frame, so give it a couple to land.
                yield return null;
                yield return null;
            }
        }

        private IEnumerator QuitAfter(float seconds)
        {
            yield return new WaitForSecondsRealtime(seconds);
            Debug.Log("[DevCapture] Quitting after scheduled run.");
            Application.Quit(0);
        }

        public void Capture(string label)
        {
            System.IO.Directory.CreateDirectory(outputDirectory);

            string path = System.IO.Path.Combine(
                outputDirectory,
                string.Format("stall7_{0}_{1:00}.png", label, counter++));

            ScreenCapture.CaptureScreenshot(path, superSize);
            Debug.Log("[DevCapture] Wrote " + path);
        }

        private static string ReadArg(string[] args, string key)
        {
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (args[i] == key)
                {
                    return args[i + 1];
                }
            }

            return null;
        }
    }
}
