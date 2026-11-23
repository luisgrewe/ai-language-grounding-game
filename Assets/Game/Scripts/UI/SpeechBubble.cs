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
        private TextMeshProUGUI subtitle;

        private Transform anchor;
        private Camera viewCamera;
        private CompanionBrain bound;

        private Canvas canvas;

        /// <summary>Null for an overlay canvas, which is what screen-point maths expects there.</summary>
        private Camera UiCamera
        {
            get { return canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.worldCamera : null; }
        }

        private const float MaxLineHeight = 132f;
        private const float MaxTaughtLineHeight = 156f;
        private const float MaxGlossHeight = 56f;
        private const string TranslatorPrefix = "Translator: ";
        private const float TaughtLineSize = 22f;
        private const float PlainLineSize = 18f;
        private const float TaughtGlossSize = 12f;

        private readonly Queue<(string text, SpeechTone tone, string gloss, bool rich, string label)> pending = new();
        private string shownGloss;
        private float holdRemaining;
        private float revealed;
        private int totalCharacters;
        private float typeSpeed = 46f;
        private bool waiting;
        private bool pulseAccent;
        private float pulsePhase;
        private Color pulseBase;

        private void Awake()
        {
            Build();
            card.gameObject.SetActive(false);

            canvas = GetComponentInParent<Canvas>();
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
            UiFactory.FitWrapped(line, UiTheme.SizeTiny);

            subtitle = UiFactory.Label(card, "Subtitle", string.Empty, UiTheme.SizeSmall, TextAlignmentOptions.BottomLeft, UiTheme.Dim, FontStyles.Italic);
            subtitle.richText = false;
            UiFactory.Place(subtitle.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(20f, 12f), new Vector2(-20f, 12f));
            UiFactory.FitWrapped(subtitle, 11f);
            subtitle.gameObject.SetActive(false);
        }

        public void Bind(CompanionBrain companion, Camera camera)
        {
            viewCamera = camera;

            if (bound != null)
            {
                bound.Spoke -= Say;
                bound.SpokeWithGist -= SayInOwnWords;
                bound.CueThinking -= ShowThinking;
            }

            bound = companion;
            anchor = companion != null ? companion.transform : null;

            if (bound != null)
            {
                bound.Spoke += Say;
                bound.SpokeWithGist += SayInOwnWords;
                bound.CueThinking += ShowThinking;
            }
        }

        private void OnDestroy()
        {
            if (bound != null)
            {
                bound.Spoke -= Say;
                bound.SpokeWithGist -= SayInOwnWords;
                bound.CueThinking -= ShowThinking;
            }
        }

        public void Say(string text, SpeechTone tone)
        {
            Enqueue(text, tone, null, false, bound != null ? bound.SpeechLabel : null);
        }

        /// <summary>
        /// A line in taught words only. Its rich text is trusted because every word in it came from the
        /// alien's checked lexicon; the English meaning goes underneath as plain text.
        /// </summary>
        public void SayInOwnWords(string text, string gloss, SpeechTone tone)
        {
            Enqueue(text, tone, gloss, true, bound != null ? bound.SpeechLabel : null);
        }

        /// <summary>Dim waiting cue while an explain line is being written. Replaced by the next real line.</summary>
        public void ShowThinking(SpeechTone tone)
        {
            if (line == null)
            {
                return;
            }

            pending.Clear();
            waiting = true;
            pulseAccent = false;
            Color accent = AccentFor(tone).Translucent(0.55f);

            border.color = accent;
            glow.color = accent.Translucent(0.2f);
            tail.color = UiTheme.GlassDeep;
            eyebrow.color = accent;
            eyebrow.text = "thinking…";

            line.richText = false;
            line.fontSize = PlainLineSize;
            line.color = UiTheme.Dim;
            line.text = "…";
            line.maxVisibleCharacters = int.MaxValue;
            subtitle.gameObject.SetActive(false);
            shownGloss = null;

            float width = Mathf.Min(500f, Mathf.Max(80f, ((RectTransform)card.parent).rect.width - 32f));
            card.sizeDelta = new Vector2(width, 88f);
            line.rectTransform.offsetMin = new Vector2(20f, 12f);
            totalCharacters = 1;
            revealed = 1f;
            holdRemaining = 8f;
            card.gameObject.SetActive(true);
            group.alpha = 1f;
        }

        /// <summary>The line on screen and the English under it, for tests and screenshots.</summary>
        public string Showing
        {
            get { return card != null && card.gameObject.activeSelf ? line.text : null; }
        }

        public string ShowingGloss
        {
            get { return card != null && card.gameObject.activeSelf && subtitle.gameObject.activeSelf ? shownGloss : null; }
        }

        public string ShowingLabel
        {
            get { return card != null && card.gameObject.activeSelf ? eyebrow.text : null; }
        }

        public RectTransform Card { get { return card; } }

        public TextMeshProUGUI LineLabel { get { return line; } }

        public TextMeshProUGUI SubtitleLabel { get { return subtitle; } }

        /// <summary>Skips the typing effect, so a layout check sees the whole line.</summary>
        public void RevealAll()
        {
            revealed = totalCharacters;
            if (line != null)
            {
                line.maxVisibleCharacters = int.MaxValue;
            }
        }

        /// <summary>Drops the line on screen and everything still waiting.</summary>
        public void Clear()
        {
            pending.Clear();
            waiting = false;
            pulseAccent = false;
            if (card != null)
            {
                card.gameObject.SetActive(false);
            }
        }

        private void Enqueue(string text, SpeechTone tone, string gloss, bool rich, string label)
        {
            if (string.IsNullOrEmpty(text) || line == null)
            {
                return;
            }

            if (waiting)
            {
                waiting = false;
                ShowLine(text, tone, gloss, rich, label);
                return;
            }

            if (card.gameObject.activeSelf)
            {
                pending.Enqueue((text, tone, gloss, rich, label));
                return;
            }

            ShowLine(text, tone, gloss, rich, label);
        }

        private void ShowLine(string text, SpeechTone tone, string gloss, bool rich, string label)
        {
            waiting = false;
            Color accent = AccentFor(tone);

            border.color = accent;
            glow.color = accent.Translucent(0.34f);
            tail.color = UiTheme.GlassDeep;
            eyebrow.color = accent;
            eyebrow.text = string.IsNullOrEmpty(label) ? LabelFor(tone) : label;

            pulseAccent = tone == SpeechTone.Happy || tone == SpeechTone.Sad;
            pulseBase = accent;
            pulsePhase = 0f;

            card.gameObject.SetActive(true);
            line.richText = rich;
            line.color = UiTheme.Ink;
            line.fontSize = rich ? TaughtLineSize : PlainLineSize;
            line.text = text;
            line.maxVisibleCharacters = int.MaxValue;
            float width = Mathf.Min(500f, Mathf.Max(80f, ((RectTransform)card.parent).rect.width - 32f));
            float maxHeight = rich ? MaxTaughtLineHeight : MaxLineHeight;
            float height = Mathf.Min(maxHeight, line.GetPreferredValues(text, width - 40f, 0f).y) + 40f;

            bool glossed = !string.IsNullOrEmpty(gloss);
            shownGloss = glossed ? gloss : null;
            subtitle.gameObject.SetActive(glossed);
            float glossHeight = 0f;
            if (glossed)
            {
                string framed = TranslatorPrefix + gloss;
                subtitle.fontSize = TaughtGlossSize;
                subtitle.color = UiTheme.Faint;
                subtitle.text = framed;
                glossHeight = Mathf.Min(MaxGlossHeight, subtitle.GetPreferredValues(framed, width - 40f, 0f).y) + 8f;
                subtitle.rectTransform.offsetMax = new Vector2(-20f, 12f + glossHeight);
            }

            line.rectTransform.offsetMin = new Vector2(20f, 12f + glossHeight);
            card.sizeDelta = new Vector2(width, Mathf.Max(104f, height + glossHeight));
            line.ForceMeshUpdate();
            totalCharacters = line.textInfo.characterCount;
            revealed = 0f;
            holdRemaining = HoldSeconds;
            line.maxVisibleCharacters = 0;
            typeSpeed = TypeSpeedFor(totalCharacters, glossed);

            UiTween.PopIn(card, 0.26f, 0.84f);
            UiTween.Fade(group, 0f, 1f, 0.18f);
        }

        private float TypeSpeedFor(int characters, bool glossed)
        {
            float baseSpeed = Mathf.Max(1f, charactersPerSecond);
            if (characters > 0 && characters < 10)
            {
                return baseSpeed * 1.35f;
            }

            if (characters > 40 || glossed)
            {
                return baseSpeed * 0.78f;
            }

            return baseSpeed;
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

            if (pulseAccent && border != null)
            {
                pulsePhase += Time.unscaledDeltaTime * 2.4f;
                float wave = 0.72f + 0.28f * (0.5f + 0.5f * Mathf.Sin(pulsePhase));
                border.color = pulseBase.Translucent(wave);
                glow.color = pulseBase.Translucent(0.22f + 0.12f * wave);
            }

            if (!waiting && revealed < totalCharacters)
            {
                revealed += Time.deltaTime * typeSpeed;
                line.maxVisibleCharacters = Mathf.Min(totalCharacters, Mathf.FloorToInt(revealed));
            }

            else if (!waiting)
            {
                holdRemaining -= Time.deltaTime;
                if (holdRemaining <= 0f)
                {
                    if (pending.Count > 0)
                    {
                        var next = pending.Dequeue();
                        ShowLine(next.text, next.tone, next.gloss, next.rich, next.label);
                    }
                    else
                    {
                        pulseAccent = false;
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
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(parent, screenPoint, UiCamera, out local))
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
