using System.Collections.Generic;
using GroundingGame.Companion;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace GroundingGame.UI
{
    /// <summary>
    /// The alien's voice on screen, typed out a character at a time and labelled with how it
    /// reached its conclusion. Narrating the reasoning is what converts a silent wrong answer into
    /// a visible piece of broken thinking, which is the whole point of the game.
    /// </summary>
    public class SpeechBubble : MonoBehaviour
    {
        private const float HoldSeconds = 4f;
        [SerializeField] private float charactersPerSecond = 46f;
        [SerializeField] private float worldHeightOffset = 2.35f;

        private RectTransform card;
        private CanvasGroup group;
        private Image border;
        private Image glow;
        private Image tail;
        private TextMeshProUGUI eyebrow;
        private TextMeshProUGUI line;

        private Transform anchor;
        private Camera viewCamera;
        private CompanionBrain bound;

        /// <summary>Null for an overlay canvas, which is what screen-point maths expects there.</summary>
        private Camera uiCamera;

        private readonly Queue<(string text, SpeechTone tone)> pending = new();
        private float holdRemaining;
        private float revealed;
        private int totalCharacters;

        private void Awake()
        {
            Build();
            card.gameObject.SetActive(false);

            Canvas canvas = GetComponentInParent<Canvas>();
            uiCamera = canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay
                ? canvas.worldCamera
                : null;
        }

        private void Build()
        {
            card = UiFactory.Card(
                transform,
                "Bubble",
                UiTheme.RadiusMedium,
                UiTheme.GlassDeep,
                UiTheme.Cyan,
                UiTheme.Cyan.Translucent(0.3f),
                22f);

            UiFactory.Place(
                card,
                new Vector2(0.5f, 0.5f),
                new Vector2(0.5f, 0.5f),
                new Vector2(-250f, -52f),
                new Vector2(250f, 52f));

            group = UiFactory.Group(card.gameObject);
            border = card.Find("Border").GetComponent<Image>();
            glow = card.Find("Glow").GetComponent<Image>();

            // A small rotated square peeking out of the bottom edge reads as a speech tail.
            tail = UiFactory.Graphic(card, "Tail", UiSprites.Fill(4), UiTheme.GlassDeep, true);
            UiFactory.Place(tail.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(-9f, -9f), new Vector2(9f, 9f));
            tail.rectTransform.localRotation = Quaternion.Euler(0f, 0f, 45f);

            eyebrow = UiFactory.Eyebrow(card, "Tone", "thinking", UiTheme.Cyan);
            UiFactory.Place(eyebrow.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(20f, -26f), new Vector2(-20f, -8f));

            line = UiFactory.Label(card, "Line", string.Empty, UiTheme.SizeBody, TextAlignmentOptions.TopLeft, UiTheme.Ink, FontStyles.Bold);
            UiFactory.Place(line.rectTransform, Vector2.zero, Vector2.one, new Vector2(20f, 12f), new Vector2(-20f, -28f));
        }

        public void Bind(CompanionBrain companion, Camera camera)
        {
            viewCamera = camera;

            if (bound != null)
            {
                bound.Spoke -= Say;
            }

            bound = companion;
            anchor = companion != null ? companion.transform : null;

            if (bound != null)
            {
                bound.Spoke += Say;
            }
        }

        private void OnDestroy()
        {
            if (bound != null)
            {
                bound.Spoke -= Say;
            }
        }

        public void Say(string text, SpeechTone tone)
        {
            if (string.IsNullOrEmpty(text) || line == null)
            {
                return;
            }

            if (card.gameObject.activeSelf)
            {
                pending.Enqueue((text, tone));
                return;
            }

            ShowLine(text, tone);
        }

        private void ShowLine(string text, SpeechTone tone)
        {
            Color accent = AccentFor(tone);

            border.color = accent;
            glow.color = accent.Translucent(0.34f);
            tail.color = UiTheme.GlassDeep;
            eyebrow.color = accent;
            eyebrow.text = LabelFor(tone);

            card.gameObject.SetActive(true);
            line.richText = false;
            line.text = text;
            line.maxVisibleCharacters = int.MaxValue;
            float width = Mathf.Min(500f, Mathf.Max(80f, ((RectTransform)card.parent).rect.width - 32f));
            float height = line.GetPreferredValues(text, width - 40f, 0f).y + 40f;
            card.sizeDelta = new Vector2(width, Mathf.Max(104f, height));
            line.ForceMeshUpdate();
            totalCharacters = line.textInfo.characterCount;
            revealed = 0f;
            holdRemaining = HoldSeconds;
            line.maxVisibleCharacters = 0;

            UiTween.PopIn(card, 0.26f, 0.84f);
            UiTween.Fade(group, 0f, 1f, 0.18f);
        }

        /// <summary>
        /// Naming the failure mode out loud is the most direct AI-literacy moment in the game: the
        /// player sees "overgeneralising" attached to a confident sentence that happens to be wrong.
        /// </summary>
        private static string LabelFor(SpeechTone tone)
        {
            switch (tone)
            {
                case SpeechTone.Confident: return "recalling";
                case SpeechTone.Overreach: return "overgeneralising";
                case SpeechTone.Nonsense: return "guessing wildly";
                case SpeechTone.Happy: return "delighted";
                case SpeechTone.Sad: return "sulking";
                default: return "thinking";
            }
        }

        private static Color AccentFor(SpeechTone tone)
        {
            switch (tone)
            {
                case SpeechTone.Confident: return UiTheme.Cyan;
                case SpeechTone.Overreach: return UiTheme.Amber;
                case SpeechTone.Nonsense: return UiTheme.Pink;
                case SpeechTone.Happy: return UiTheme.Green;
                case SpeechTone.Sad: return UiTheme.Violet;
                default: return UiTheme.Dim;
            }
        }

        private void LateUpdate()
        {
            if (card == null || !card.gameObject.activeSelf)
            {
                return;
            }

            if (revealed < totalCharacters)
            {
                revealed += Time.deltaTime * Mathf.Max(1f, charactersPerSecond);
                line.maxVisibleCharacters = Mathf.Min(totalCharacters, Mathf.FloorToInt(revealed));
            }

            else
            {
                holdRemaining -= Time.deltaTime;
                if (holdRemaining <= 0f)
                {
                    if (pending.Count > 0)
                    {
                        var next = pending.Dequeue();
                        ShowLine(next.text, next.tone);
                    }
                    else
                    {
                        card.gameObject.SetActive(false);
                        return;
                    }
                }
            }

            if (anchor == null || viewCamera == null)
            {
                return;
            }

            Vector3 worldPoint = anchor.position + Vector3.up * worldHeightOffset;
            Vector3 screenPoint = viewCamera.WorldToScreenPoint(worldPoint);

            bool behindCamera = screenPoint.z <= 0f;
            tail.enabled = !behindCamera;
            if (behindCamera)
            {
                screenPoint = new Vector3(viewCamera.pixelRect.center.x, viewCamera.pixelRect.height * 0.72f + viewCamera.pixelRect.y);
            }

            // Keep the bubble on screen even when the alien wanders to the edge of view. The clamp
            // has to happen in canvas units, not pixels: the two differ by the scaler's factor, and
            // mixing them lets a wide bubble hang off the edge on a small window.
            var parent = card.parent as RectTransform;
            if (parent == null)
            {
                return;
            }

            Vector2 local;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(parent, screenPoint, uiCamera, out local))
            {
                return;
            }

            Rect bounds = parent.rect;
            float halfWidth = card.rect.width * 0.5f + 16f;
            float halfHeight = card.rect.height * 0.5f;

            float clampedX = Mathf.Clamp(local.x, bounds.xMin + halfWidth, bounds.xMax - halfWidth);
            // The top strip belongs to the ledger and the assistant card, so the bubble stops short
            // of it instead of covering the numbers it is talking about.
            float bottom = bounds.yMin + halfHeight + 16f;
            float top = bounds.yMax - halfHeight - 16f;
            float clampedY = bottom <= top ? Mathf.Clamp(local.y, bottom, top) : bounds.center.y;

            card.anchoredPosition = new Vector2(clampedX, clampedY);

            // The tail keeps pointing at the alien even once the bubble has been pushed inwards.
            float tailOffset = Mathf.Clamp(local.x - clampedX, -card.rect.width * 0.35f, card.rect.width * 0.35f);
            tail.rectTransform.anchoredPosition = new Vector2(tailOffset, 0f);
        }
    }
}
