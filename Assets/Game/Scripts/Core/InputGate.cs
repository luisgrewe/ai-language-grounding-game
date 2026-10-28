using UnityEngine;

namespace GroundingGame.Core
{
    /// <summary>
    /// Whether a UI panel currently owns the keyboard and mouse. Typing a word into the teach panel
    /// must not also spin the camera or strafe across the market.
    /// </summary>
    public static class InputGate
    {
        private static int captureCount;

        public static bool UiCaptured { get { return captureCount > 0; } }

        public static void Capture()
        {
            captureCount++;
            Apply();
        }

        public static void Release()
        {
            captureCount = Mathf.Max(0, captureCount - 1);
            Apply();
        }

        public static void ReleaseAll()
        {
            captureCount = 0;
            Apply();
        }

        private static void Apply()
        {
            bool captured = UiCaptured;
            Cursor.lockState = captured ? CursorLockMode.None : CursorLockMode.Locked;
            Cursor.visible = captured;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetOnPlay()
        {
            captureCount = 0;
        }
    }
}
