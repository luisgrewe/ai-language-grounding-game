using UnityEngine;
using UnityEngine.InputSystem;

namespace GroundingGame.Core
{
    /// <summary>
    /// Whether a UI panel currently owns the keyboard and mouse. Typing a word into the teach panel
    /// must not also spin the camera or strafe across the market.
    /// </summary>
    public static class InputGate
    {
        private static int captureCount;
        private static int releasedOnFrame = -1;

        /// <summary>
        /// Stays true for the rest of the frame a panel closed on, because the keypress that closed
        /// it is still "pressed this frame" for everyone polling afterwards. Without that, Enter
        /// confirming a word also triggers Attack (it is bound to both), and Escape cancelling a
        /// prompt also opens the pause menu, depending on script execution order.
        /// </summary>
        public static bool UiCaptured
        {
            get { return captureCount > 0 || releasedOnFrame == Time.frameCount; }
        }

        /// <summary>A panel is actually open, ignoring the frame-long grace after one closes.</summary>
        public static bool PanelOpen
        {
            get { return captureCount > 0; }
        }

        public static int CustomerNumberPressed(Keyboard keyboard)
        {
            if (keyboard == null) return 0;
            if (keyboard.digit1Key.wasPressedThisFrame || keyboard.numpad1Key.wasPressedThisFrame) return 1;
            if (keyboard.digit2Key.wasPressedThisFrame || keyboard.numpad2Key.wasPressedThisFrame) return 2;
            if (keyboard.digit3Key.wasPressedThisFrame || keyboard.numpad3Key.wasPressedThisFrame) return 3;
            return 0;
        }

        public static void Capture()
        {
            captureCount++;
            Apply();
        }

        public static void Release()
        {
            captureCount = Mathf.Max(0, captureCount - 1);

            if (captureCount == 0)
            {
                releasedOnFrame = Time.frameCount;
            }

            Apply();
        }

        public static void ReleaseAll()
        {
            if (captureCount > 0)
            {
                releasedOnFrame = Time.frameCount;
            }

            captureCount = 0;
            Apply();
        }

        public static void ConsumeFrame()
        {
            releasedOnFrame = Time.frameCount;
        }

        private static void Apply()
        {
            // Deliberately not UiCaptured: the cursor must follow the panels themselves, and this
            // only runs on capture and release.
            bool captured = captureCount > 0;
            Cursor.lockState = captured ? CursorLockMode.None : CursorLockMode.Locked;
            Cursor.visible = captured;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetOnPlay()
        {
            captureCount = 0;
            releasedOnFrame = -1;
        }
    }
}
