using System;
using System.Collections;
using UnityEngine;

namespace GroundingGame.UI
{
    /// <summary>
    /// Small animation helpers. Nothing here is load-bearing for the simulation, but a HUD that
    /// springs, ticks and shakes is the difference between readable and enjoyable.
    /// </summary>
    public static class UiTween
    {
        private class Runner : MonoBehaviour { }

        private static Runner runner;

        private static Runner Host
        {
            get
            {
                if (runner == null)
                {
                    var go = new GameObject("~UiTween");
                    go.hideFlags = HideFlags.HideAndDontSave;
                    UnityEngine.Object.DontDestroyOnLoad(go);
                    runner = go.AddComponent<Runner>();
                }

                return runner;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetOnPlay()
        {
            runner = null;
        }

        public static Coroutine Run(IEnumerator routine)
        {
            return Host.StartCoroutine(routine);
        }

        public static void Stop(Coroutine handle)
        {
            if (handle != null && runner != null)
            {
                runner.StopCoroutine(handle);
            }
        }

        // --- Easing -------------------------------------------------------

        public static float EaseOutCubic(float t)
        {
            float inv = 1f - t;
            return 1f - inv * inv * inv;
        }

        public static float EaseOutBack(float t)
        {
            const float c1 = 1.9f;
            const float c3 = c1 + 1f;
            float inv = t - 1f;
            return 1f + c3 * inv * inv * inv + c1 * inv * inv;
        }

        public static float EaseInOutCubic(float t)
        {
            return t < 0.5f
                ? 4f * t * t * t
                : 1f - Mathf.Pow(-2f * t + 2f, 3f) / 2f;
        }

        // --- Tweens -------------------------------------------------------

        /// <summary>Springy pop-in used whenever a panel or ticket appears.</summary>
        public static Coroutine PopIn(Transform target, float duration = 0.28f, float from = 0.82f)
        {
            if (target == null)
            {
                return null;
            }

            return Run(ScaleRoutine(target, from, 1f, duration, EaseOutBack));
        }

        public static Coroutine Punch(Transform target, float strength = 1.14f, float duration = 0.22f)
        {
            if (target == null)
            {
                return null;
            }

            return Run(PunchRoutine(target, strength, duration));
        }

        public static Coroutine Fade(CanvasGroup group, float from, float to, float duration = 0.22f)
        {
            if (group == null)
            {
                return null;
            }

            return Run(FadeRoutine(group, from, to, duration));
        }

        public static Coroutine Shake(RectTransform target, float amplitude = 14f, float duration = 0.35f)
        {
            if (target == null)
            {
                return null;
            }

            return Run(ShakeRoutine(target, amplitude, duration));
        }

        /// <summary>Counts a number up or down so earnings feel earned.</summary>
        public static Coroutine CountTo(int from, int to, float duration, Action<int> apply)
        {
            if (apply == null)
            {
                return null;
            }

            return Run(CountRoutine(from, to, duration, apply));
        }

        public static Coroutine Lerp(float from, float to, float duration, Action<float> apply, Func<float, float> ease = null)
        {
            if (apply == null)
            {
                return null;
            }

            return Run(LerpRoutine(from, to, duration, apply, ease ?? EaseOutCubic));
        }

        // --- Routines -----------------------------------------------------

        private static IEnumerator ScaleRoutine(Transform target, float from, float to, float duration, Func<float, float> ease)
        {
            float elapsed = 0f;
            target.localScale = Vector3.one * from;

            while (elapsed < duration && target != null)
            {
                elapsed += Time.unscaledDeltaTime;
                float k = ease(Mathf.Clamp01(elapsed / duration));
                target.localScale = Vector3.one * Mathf.LerpUnclamped(from, to, k);
                yield return null;
            }

            if (target != null)
            {
                target.localScale = Vector3.one * to;
            }
        }

        private static IEnumerator PunchRoutine(Transform target, float strength, float duration)
        {
            float elapsed = 0f;

            while (elapsed < duration && target != null)
            {
                elapsed += Time.unscaledDeltaTime;
                float k = Mathf.Clamp01(elapsed / duration);
                float curve = Mathf.Sin(k * Mathf.PI);
                target.localScale = Vector3.one * Mathf.Lerp(1f, strength, curve);
                yield return null;
            }

            if (target != null)
            {
                target.localScale = Vector3.one;
            }
        }

        private static IEnumerator FadeRoutine(CanvasGroup group, float from, float to, float duration)
        {
            float elapsed = 0f;
            group.alpha = from;

            while (elapsed < duration && group != null)
            {
                elapsed += Time.unscaledDeltaTime;
                group.alpha = Mathf.Lerp(from, to, EaseOutCubic(Mathf.Clamp01(elapsed / duration)));
                yield return null;
            }

            if (group != null)
            {
                group.alpha = to;
            }
        }

        private static IEnumerator ShakeRoutine(RectTransform target, float amplitude, float duration)
        {
            Vector2 origin = target.anchoredPosition;
            float elapsed = 0f;

            while (elapsed < duration && target != null)
            {
                elapsed += Time.unscaledDeltaTime;
                float decay = 1f - Mathf.Clamp01(elapsed / duration);
                float offset = Mathf.Sin(elapsed * 58f) * amplitude * decay;
                target.anchoredPosition = origin + new Vector2(offset, 0f);
                yield return null;
            }

            if (target != null)
            {
                target.anchoredPosition = origin;
            }
        }

        private static IEnumerator CountRoutine(int from, int to, float duration, Action<int> apply)
        {
            float elapsed = 0f;

            while (elapsed < duration)
            {
                elapsed += Time.unscaledDeltaTime;
                float k = EaseOutCubic(Mathf.Clamp01(elapsed / duration));
                apply(Mathf.RoundToInt(Mathf.Lerp(from, to, k)));
                yield return null;
            }

            apply(to);
        }

        private static IEnumerator LerpRoutine(float from, float to, float duration, Action<float> apply, Func<float, float> ease)
        {
            float elapsed = 0f;

            while (elapsed < duration)
            {
                elapsed += Time.unscaledDeltaTime;
                apply(Mathf.Lerp(from, to, ease(Mathf.Clamp01(elapsed / duration))));
                yield return null;
            }

            apply(to);
        }
    }
}
