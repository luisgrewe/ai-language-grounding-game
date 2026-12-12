using System.Collections.Generic;
using System.Text;
using GroundingGame.Companion;
using GroundingGame.Core;
using GroundingGame.Language;
using GroundingGame.Persistence;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;

namespace GroundingGame.UI
{
    /// <summary>
    /// F3: a look inside. Shows what the local model was last asked, what it answered and what Unity
    /// then did with that answer, next to what the alien itself decided. It never takes the keyboard,
    /// so it can stay open while playing. The point is to make the split visible: the model only
    /// proposes words, the game decides what happens.
    /// </summary>
    public class BrainView : MonoBehaviour
    {
        private const int ListedTraces = 8;
        private const int ExcerptChars = 260;

        private GameContext ctx;
        private RectTransform panel;
        private CanvasGroup group;
        private TextMeshProUGUI statusLabel;
        private TextMeshProUGUI exchangeLabel;
        private TextMeshProUGUI decisionLabel;
        private TextMeshProUGUI recentLabel;
        private TextMeshProUGUI statsLabel;
        private bool open;
        private bool dirty;
        private float nextRefresh;

        public bool IsOpen { get { return open; } }

        private void Awake()
        {
            Build();
            panel.gameObject.SetActive(false);
        }

        public void Initialize(GameContext context)
        {
            ctx = context;
            if (ctx.Ollama != null)
            {
                ctx.Ollama.Traced += OnTraced;
            }
        }

        private void OnDestroy()
        {
            if (ctx != null && ctx.Ollama != null)
            {
                ctx.Ollama.Traced -= OnTraced;
            }
        }

        private void Build()
        {
            panel = UiFactory.Card(
                transform,
                "BrainPanel",
                UiTheme.RadiusLarge,
                UiTheme.GlassDeep,
                UiTheme.Violet.Translucent(0.5f),
                UiTheme.Violet.Translucent(0.12f),
                18f);

            UiFactory.Place(panel, new Vector2(0.5f, 0f), new Vector2(0.5f, 1f), new Vector2(-189f, 120f), new Vector2(271f, -96f));
            group = UiFactory.Group(panel.gameObject);
            group.blocksRaycasts = false;
            group.interactable = false;

            UiFactory.Place(
                UiFactory.Eyebrow(panel, "Eyebrow", "its mind  ·  F3 closes", UiTheme.Violet).rectTransform,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(22f, -38f), new Vector2(-22f, -18f));

            statusLabel = Section(panel, "Status", -44f, -84f, UiTheme.Dim, UiTheme.SizeTiny);

            Heading(panel, "AskedHeading", "last exchange with the model", -92f);
            exchangeLabel = Section(panel, "Exchange", -114f, -330f, UiTheme.Ink, UiTheme.SizeTiny);

            Heading(panel, "DecidedHeading", "what unity decided", -338f);
            decisionLabel = Section(panel, "Decision", -360f, -470f, UiTheme.Ink, UiTheme.SizeTiny);

            Heading(panel, "RecentHeading", "recent requests", -478f);
            recentLabel = Section(panel, "Recent", -500f, -660f, UiTheme.Dim, UiTheme.SizeTiny);
            UiFactory.Place(recentLabel.rectTransform, Vector2.zero, Vector2.one, new Vector2(22f, 84f), new Vector2(-22f, -500f));

            statsLabel = UiFactory.Label(panel, "Stats", string.Empty, UiTheme.SizeTiny, TextAlignmentOptions.BottomLeft, UiTheme.Faint);
            statsLabel.richText = false;
            statsLabel.overflowMode = TextOverflowModes.Ellipsis;
            UiFactory.Place(statsLabel.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(22f, 16f), new Vector2(-22f, 76f));
        }

        public RectTransform Panel { get { return panel; } }

        public TextMeshProUGUI[] Sections
        {
            get { return new[] { statusLabel, exchangeLabel, decisionLabel, recentLabel, statsLabel }; }
        }

        private static void Heading(RectTransform parent, string name, string text, float top)
        {
            UiFactory.Place(
                UiFactory.Eyebrow(parent, name, text, UiTheme.Violet.Translucent(0.8f)).rectTransform,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(22f, top - 18f), new Vector2(-22f, top));
        }

        private static TextMeshProUGUI Section(RectTransform parent, string name, float top, float bottom, Color color, int size)
        {
            TextMeshProUGUI label = UiFactory.Label(parent, name, string.Empty, size, TextAlignmentOptions.TopLeft, color);

            // Model output is shown verbatim, so it must not be able to style itself.
            label.richText = false;
            label.overflowMode = TextOverflowModes.Ellipsis;
            UiFactory.Place(label.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(22f, bottom), new Vector2(-22f, top));
            return label;
        }

        private void Update()
        {
            Keyboard keyboard = Keyboard.current;
            if (keyboard != null && keyboard.f3Key.wasPressedThisFrame)
            {
                Toggle();
            }

            if (open && (dirty || Time.unscaledTime >= nextRefresh))
            {
                Refresh();
            }
            if (open && keyboard != null && keyboard.f5Key.wasPressedThisFrame &&
                (ctx?.Ollama?.Status == LlmStatus.Offline || ctx?.Ollama?.Status == LlmStatus.ModelMissing))
            {
                ctx.Ollama.Recheck();
            }
        }

        public void Toggle()
        {
            open = !open;
            panel.gameObject.SetActive(open);

            if (open)
            {
                Refresh();
                UiTween.Fade(group, 0f, 1f, 0.14f);
            }
        }

        private void OnTraced(LlmTrace trace)
        {
            dirty = true;
        }

        private void Refresh()
        {
            dirty = false;
            nextRefresh = Time.unscaledTime + 0.5f;

            OllamaService ollama = ctx != null ? ctx.Ollama : null;
            statusLabel.text = StatusLine(ollama);

            IReadOnlyList<LlmTrace> traces = ollama != null ? ollama.Traces : null;
            LlmTrace latest = traces != null && traces.Count > 0 ? traces[traces.Count - 1] : null;

            exchangeLabel.text = latest != null ? Exchange(latest) : "Nothing asked yet. Type an order with F2, or let the alien talk.";
            decisionLabel.text = Decision(latest);
            recentLabel.text = Recent(traces);

            statsLabel.text = ctx != null && ctx.Flavour != null
                ? "model-written lines this shift\n" + ctx.Flavour.Stats.Describe()
                : string.Empty;
        }

        private static string StatusLine(OllamaService ollama)
        {
            string model = ollama == null || ollama.Status == LlmStatus.Disabled
                ? "local model not in use"
                : ollama.Model + "  ·  " + StatusName(ollama.Status);

            var builder = new StringBuilder(model);
            if (ollama != null && ollama.Preemptions > 0)
            {
                builder.Append("  ·  ").Append(ollama.Preemptions).Append(" line(s) cut off for an order");
            }

            builder.Append('\n').Append(FeatureFlags.Snapshot().Describe());
            return builder.ToString();
        }

        private static string StatusName(LlmStatus status)
        {
            switch (status)
            {
                case LlmStatus.Ready: return "ready";
                case LlmStatus.Checking: return "loading";
                case LlmStatus.Offline: return "offline - start Ollama, then F5 to retry";
                case LlmStatus.ModelMissing: return "model not installed - pull this tag, then F5";
                default: return "off";
            }
        }

        private static string Exchange(LlmTrace trace)
        {
            var builder = new StringBuilder();
            builder.Append('#').Append(trace.id).Append("  ").Append(LaneName(trace.lane)).Append("  ·  ")
                .Append(trace.label).Append("  ·  ").Append(trace.status);
            if (trace.seconds > 0f)
            {
                builder.Append("  ·  ").Append(trace.seconds.ToString("0.00")).Append('s');
            }

            List<string[]> messages = OllamaService.MessagesOf(trace.request);
            string asked = null;
            for (int i = messages.Count - 1; i >= 0; i--)
            {
                if (messages[i][0] == "user")
                {
                    asked = messages[i][1];
                    break;
                }
            }

            builder.Append("\n\nASKED  ").Append(Excerpt(asked ?? "(warm-up)"));
            builder.Append("\n\nANSWERED  ").Append(Excerpt(string.IsNullOrEmpty(trace.reply) ? "(nothing yet)" : trace.reply));
            return builder.ToString();
        }

        private string Decision(LlmTrace latest)
        {
            var builder = new StringBuilder();
            if (latest != null)
            {
                builder.Append("Model's answer: ");
                if (!string.IsNullOrEmpty(latest.verdict))
                {
                    builder.Append(latest.verdict);
                    if (!string.IsNullOrEmpty(latest.finalText))
                    {
                        builder.Append(" → \"").Append(Excerpt(latest.finalText)).Append('"');
                    }
                }
                else
                {
                    builder.Append(latest.lane == LlmLane.Instruction
                        ? "only a proposal; you confirm or change it in the selector."
                        : "not used yet.");
                }

                builder.Append('\n');
            }

            CompanionBrain alien = ctx != null ? ctx.Companion : null;
            GuessResult guess = alien != null ? alien.LastGuess : null;
            if (guess == null)
            {
                builder.Append("The alien has not fetched anything yet.");
                return builder.ToString();
            }

            builder.Append("Alien's own call: asked for \"").Append(alien.LastFetchWord ?? "anything").Append("\" → ")
                .Append(guess.target != null ? guess.target.DisplayName : "nothing").Append("  (")
                .Append(KindName(guess.kind));
            if (guess.matchingCandidates > 1)
            {
                builder.Append(", ").Append(guess.matchingCandidates).Append(" things matched");
            }

            builder.Append(", ").Append(Mathf.RoundToInt(guess.baseConfidence * 100f)).Append("% sure)");
            if (!string.IsNullOrEmpty(guess.spokenReason))
            {
                builder.Append("\nIts reason: ").Append(Excerpt(guess.spokenReason));
            }

            return builder.ToString();
        }

        private static string Recent(IReadOnlyList<LlmTrace> traces)
        {
            if (traces == null || traces.Count == 0)
            {
                return string.Empty;
            }

            var builder = new StringBuilder();
            int first = Mathf.Max(0, traces.Count - ListedTraces);
            for (int i = traces.Count - 1; i >= first; i--)
            {
                LlmTrace trace = traces[i];
                builder.Append('#').Append(trace.id).Append(' ').Append(LaneName(trace.lane)).Append(' ')
                    .Append(trace.label).Append(" · ").Append(trace.status);
                if (trace.seconds > 0f)
                {
                    builder.Append(' ').Append(trace.seconds.ToString("0.0")).Append('s');
                }

                if (!string.IsNullOrEmpty(trace.verdict))
                {
                    builder.Append(" · ").Append(trace.verdict);
                }

                builder.Append('\n');
            }

            return builder.ToString();
        }

        private static string LaneName(LlmLane lane)
        {
            switch (lane)
            {
                case LlmLane.Instruction: return "[order]";
                case LlmLane.Background: return "[upkeep]";
                default: return "[flavour]";
            }
        }

        private static string KindName(GuessKind kind)
        {
            switch (kind)
            {
                case GuessKind.ExactMapping: return "taught word";
                case GuessKind.Overgeneralized: return "taught word, stretched";
                case GuessKind.PhoneticNeighbour: return "sounds like a taught word";
                case GuessKind.MappingUnavailable: return "taught, but none left";
                default: return "pure guess";
            }
        }

        private static string Excerpt(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return string.Empty;
            }

            string flat = text.Replace('\n', ' ').Replace('\r', ' ');
            return flat.Length <= ExcerptChars ? flat : flat.Substring(0, ExcerptChars - 1) + "…";
        }
    }
}
