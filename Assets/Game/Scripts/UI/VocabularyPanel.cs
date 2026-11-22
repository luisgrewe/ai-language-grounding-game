using System.Collections.Generic;
using GroundingGame.Core;
using GroundingGame.Flavour;
using GroundingGame.Knowledge;
using GroundingGame.Persistence;
using GroundingGame.World;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace GroundingGame.UI
{
    /// <summary>
    /// The alien's mind, written out in its own uncertain words. Seeing "cube = anything blue? I
    /// think?" next to a mastery score is the moment the grounding lesson becomes concrete, and it
    /// doubles as the debug view for the hypothesis system.
    /// </summary>
    public class VocabularyPanel : MonoBehaviour
    {
        private GameContext ctx;

        private RectTransform backdrop;
        private CanvasGroup group;
        private RectTransform content;
        private TextMeshProUGUI summaryLabel;
        private TextMeshProUGUI speechLabel;
        private TextMeshProUGUI emptyLabel;
        private RectTransform cardRect;

        private readonly List<GameObject> rows = new List<GameObject>();
        private bool open;
        private bool dirty;

        public bool IsOpen { get { return open; } }

        /// <summary>How many word rows are currently listed.</summary>
        public int RowCount { get { return rows.Count; } }

        private void Awake()
        {
            Build();
            backdrop.gameObject.SetActive(false);
        }

        public void Initialize(GameContext context)
        {
            ctx = context;
            ctx.Knowledge.Changed += () => dirty = true;
        }

        private void Build()
        {
            Image shade = UiFactory.Graphic(transform, "Backdrop", UiSprites.Fill(2), new Color(0.01f, 0.02f, 0.04f, 0.78f));
            backdrop = shade.rectTransform;
            UiFactory.Stretch(backdrop);
            shade.raycastTarget = true;
            group = UiFactory.Group(shade.gameObject);

            RectTransform card = UiFactory.Card(
                backdrop,
                "Card",
                UiTheme.RadiusLarge,
                UiTheme.Glass,
                UiTheme.Cyan.Translucent(0.6f),
                UiTheme.Cyan.Translucent(0.2f),
                30f);

            UiFactory.Place(card, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-440f, -330f), new Vector2(440f, 330f));
            cardRect = card;

            UiFactory.Place(
                UiFactory.Eyebrow(card, "Eyebrow", "what your assistant believes", UiTheme.Cyan).rectTransform,
                new Vector2(0f, 1f),
                new Vector2(1f, 1f),
                new Vector2(34f, -42f),
                new Vector2(-34f, -22f));

            TextMeshProUGUI title = UiFactory.Label(card, "Title", "Vocabulary", UiTheme.SizeTitle, TextAlignmentOptions.TopLeft, UiTheme.Ink, FontStyles.Bold, 0f, false);
            UiFactory.Place(title.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(34f, -86f), new Vector2(-34f, -46f));

            summaryLabel = UiFactory.Label(card, "Summary", string.Empty, UiTheme.SizeSmall, TextAlignmentOptions.TopRight, UiTheme.Dim, FontStyles.Bold, 0f, false);
            UiFactory.Place(summaryLabel.rectTransform, new Vector2(0.5f, 1f), new Vector2(1f, 1f), new Vector2(0f, -86f), new Vector2(-34f, -52f));
            UiFactory.FitOneLine(summaryLabel, 11f);

            speechLabel = UiFactory.Label(card, "Speech", string.Empty, UiTheme.SizeTiny, TextAlignmentOptions.TopRight, UiTheme.Cyan, FontStyles.Normal, 0f, false);
            UiFactory.Place(speechLabel.rectTransform, new Vector2(0.4f, 1f), new Vector2(1f, 1f), new Vector2(0f, -108f), new Vector2(-34f, -90f));
            UiFactory.FitOneLine(speechLabel, 10f);
            speechLabel.gameObject.SetActive(false);

            // Scrollable list, since a well-taught alien accumulates a lot of beliefs.
            GameObject viewport = UiFactory.Node(card, "Viewport");
            RectTransform viewportRect = UiFactory.Place(
                viewport.GetComponent<RectTransform>(),
                Vector2.zero,
                Vector2.one,
                new Vector2(30f, 70f),
                new Vector2(-30f, -114f));

            viewport.AddComponent<RectMask2D>();

            GameObject listGo = UiFactory.Node(viewport.transform, "Content");
            content = listGo.GetComponent<RectTransform>();
            content.anchorMin = new Vector2(0f, 1f);
            content.anchorMax = new Vector2(1f, 1f);
            content.pivot = new Vector2(0.5f, 1f);

            // A fresh RectTransform defaults to 100x100, which on stretched anchors makes the list
            // 100 units wider than the viewport and pushes every row out past the mask.
            content.anchoredPosition = Vector2.zero;
            content.sizeDelta = Vector2.zero;

            var layout = listGo.AddComponent<VerticalLayoutGroup>();
            layout.spacing = 10f;
            layout.childControlHeight = true;
            layout.childControlWidth = true;
            layout.childForceExpandHeight = false;
            layout.childForceExpandWidth = true;

            var fitter = listGo.AddComponent<ContentSizeFitter>();
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            var scroll = viewport.AddComponent<ScrollRect>();
            scroll.content = content;
            scroll.viewport = viewportRect;
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 28f;

            emptyLabel = UiFactory.Label(
                card,
                "Empty",
                "You have not taught it anything yet.\nPoint at something and press E.",
                UiTheme.SizeBody,
                TextAlignmentOptions.Center,
                UiTheme.Faint);

            UiFactory.Place(emptyLabel.rectTransform, Vector2.zero, Vector2.one, new Vector2(60f, 90f), new Vector2(-60f, -140f));

            TextMeshProUGUI hint = UiFactory.Label(card, "Hint", "TAB  close", UiTheme.SizeTiny, TextAlignmentOptions.BottomRight, UiTheme.Faint, FontStyles.Normal, 3f, false);
            UiFactory.Place(hint.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(34f, 26f), new Vector2(-34f, 48f));
        }

        private void Update()
        {
            Keyboard keyboard = Keyboard.current;
            if (keyboard == null)
            {
                return;
            }

            if (keyboard.tabKey.wasPressedThisFrame && (open || !InputGate.UiCaptured))
            {
                Toggle();
            }

            if (open && dirty)
            {
                dirty = false;
                Rebuild();
            }
        }

        public void Toggle()
        {
            if (open)
            {
                Close();
            }
            else
            {
                Open();
            }
        }

        public void Open()
        {
            if (open)
            {
                return;
            }

            open = true;
            InputGate.Capture();

            backdrop.gameObject.SetActive(true);
            Rebuild();

            UiTween.Fade(group, 0f, 1f, 0.16f);
            UiTween.PopIn(backdrop.Find("Card"), 0.28f, 0.92f);
        }

        public void Close()
        {
            if (!open)
            {
                return;
            }

            open = false;
            InputGate.Release();
            backdrop.gameObject.SetActive(false);
        }

        private void Rebuild()
        {
            for (int i = 0; i < rows.Count; i++)
            {
                if (rows[i] != null)
                {
                    Destroy(rows[i]);
                }
            }

            rows.Clear();

            if (ctx == null || ctx.Knowledge == null)
            {
                return;
            }

            var entries = new List<VocabularyEntry>(ctx.Knowledge.Entries);
            entries.Sort((a, b) => string.Compare(a.Word, b.Word, System.StringComparison.Ordinal));

            emptyLabel.gameObject.SetActive(entries.Count == 0);

            int evaluated = 0;
            for (int i = 0; i < entries.Count; i++)
            {
                if (!entries[i].NotYetEvaluated)
                {
                    evaluated++;
                }

                AddRow(entries[i]);
            }

            summaryLabel.text = string.Format(
                "{0} {1}  ·  {2} evaluated",
                entries.Count,
                entries.Count == 1 ? "word" : "words",
                evaluated);

            AlienLexicon lexicon = ctx.Companion != null ? ctx.Companion.Lexicon : null;
            bool speaking = lexicon != null && FeatureFlags.TaughtWordsSpeech;
            speechLabel.gameObject.SetActive(speaking);
            if (speaking)
            {
                int words = lexicon.Speakable().Count;
                speechLabel.text = string.Format("Zib's speech: Tier {0} ({1} {2})", AlienLexicon.TierFor(words), words, words == 1 ? "word" : "words");
            }
        }

        public RectTransform Card { get { return cardRect; } }

        public TextMeshProUGUI SummaryLabel { get { return summaryLabel; } }

        public TextMeshProUGUI SpeechLabel { get { return speechLabel; } }

        public Transform Rows { get { return content; } }

        private void AddRow(VocabularyEntry entry)
        {
            bool locked = entry.hypothesis.axisLocked;

            RectTransform card = UiFactory.Card(
                content,
                "Row " + entry.Word,
                UiTheme.RadiusSmall,
                UiTheme.GlassLight,
                (locked ? UiTheme.Green : UiTheme.Amber).Translucent(0.3f),
                new Color(0f, 0f, 0f, 0f));

            var examples = new List<string>(entry.hypothesis.positiveExamples);
            string anchor = entry.hypothesis.anchorObjectId;
            if (!string.IsNullOrEmpty(anchor) && !examples.Contains(anchor))
            {
                examples.Insert(0, anchor);
            }

            float exampleHeight = examples.Count * 34f;
            UiFactory.SizeHint(card.gameObject, 112f + exampleHeight);
            rows.Add(card.gameObject);

            TextMeshProUGUI word = UiFactory.Label(
                card,
                "Word",
                "\u201c" + entry.Word + "\u201d",
                UiTheme.SizeHeading,
                TextAlignmentOptions.TopLeft,
                UiTheme.Ink,
                FontStyles.Bold,
                0f,
                false);

            UiFactory.Place(word.rectTransform, new Vector2(0f, 1f), new Vector2(0.55f, 1f), new Vector2(20f, -36f), new Vector2(-8f, -10f));
            UiFactory.FitOneLine(word, UiTheme.SizeSmall);

            // The belief itself, phrased the way the alien would phrase it.
            TextMeshProUGUI belief = UiFactory.Label(
                card,
                "Belief",
                entry.hypothesis.Describe(),
                UiTheme.SizeSmall,
                TextAlignmentOptions.TopLeft,
                locked ? UiTheme.Green : UiTheme.Amber,
                locked ? FontStyles.Normal : FontStyles.Italic,
                0f,
                false);

            UiFactory.Place(belief.rectTransform, new Vector2(0f, 0f), new Vector2(0.72f, 0f), new Vector2(20f, 50f + exampleHeight), new Vector2(0f, 74f + exampleHeight));
            UiFactory.FitOneLine(belief, 10f);

            string masteryText = entry.NotYetEvaluated
                ? "not yet evaluated"
                : string.Format("{0}  ·  {1}/{2} correct", entry.MasteryLabel, entry.timesCorrect, entry.timesTested);

            Color masteryColor = entry.NotYetEvaluated
                ? UiTheme.Faint
                : UiTheme.Gauge(entry.MasteryScore / 100f);

            TextMeshProUGUI mastery = UiFactory.Label(
                card,
                "Mastery",
                masteryText,
                UiTheme.SizeSmall,
                TextAlignmentOptions.TopRight,
                masteryColor,
                FontStyles.Bold,
                0f,
                false);

            UiFactory.Place(mastery.rectTransform, new Vector2(0.55f, 1f), new Vector2(1f, 1f), new Vector2(0f, -38f), new Vector2(-20f, -12f));
            UiFactory.FitOneLine(mastery, 10f);

            if (entry.corrections > 0)
            {
                TextMeshProUGUI corrections = UiFactory.Label(
                    card,
                    "Corrections",
                    string.Format("corrected {0}\u00d7", entry.corrections),
                    UiTheme.SizeTiny,
                    TextAlignmentOptions.BottomRight,
                    UiTheme.Violet,
                    FontStyles.Normal,
                    0f,
                    false);

                UiFactory.Place(corrections.rectTransform, new Vector2(0.74f, 0f), new Vector2(1f, 0f), new Vector2(0f, 52f + exampleHeight), new Vector2(-20f, 72f + exampleHeight));
                UiFactory.FitOneLine(corrections, 9f);
            }

            var forget = UiFactory.Button(card, "ForgetWord", "Forget word",
                UiTheme.GlassDeep, UiTheme.Pink, UiTheme.Ink);
            UiFactory.Place((RectTransform)forget.transform, new Vector2(1f, 0f), new Vector2(1f, 0f),
                new Vector2(-154f, 10f), new Vector2(-20f, 42f));
            forget.onClick.AddListener(() =>
            {
                if (ctx.Knowledge.Forget(entry.Word))
                {
                    SaveVocabularyChange(entry.Word);
                }
            });

            for (int i = 0; i < examples.Count; i++)
            {
                string example = examples[i];
                string name = WorldRegistry.Find(example)?.DisplayName ?? example;
                float bottom = 44f + (examples.Count - i - 1) * 34f;
                var label = UiFactory.Label(card, "Example", name, UiTheme.SizeSmall,
                    TextAlignmentOptions.Left, UiTheme.Ink);
                UiFactory.Place(label.rectTransform, Vector2.zero, Vector2.right,
                    new Vector2(20f, bottom), new Vector2(-180f, bottom + 30f));
                UiFactory.FitOneLine(label, 10f);

                var remove = UiFactory.Button(card, "ForgetExample", "Forget",
                    UiTheme.GlassDeep, UiTheme.Pink, UiTheme.Ink);
                UiFactory.Place((RectTransform)remove.transform, Vector2.right, Vector2.right,
                    new Vector2(-174f, bottom), new Vector2(-20f, bottom + 30f));
                TextMeshProUGUI removeLabel = remove.GetComponentInChildren<TextMeshProUGUI>();
                if (removeLabel != null)
                {
                    UiFactory.FitOneLine(removeLabel, 9f);
                }

                remove.onClick.AddListener(() =>
                {
                    if (ctx.Knowledge.ForgetExample(entry.Word, example))
                    {
                        SaveVocabularyChange(entry.Word);
                    }
                });
            }
        }

        private void SaveVocabularyChange(string word)
        {
            if (ctx.Verdict.PendingWord == word)
            {
                ctx.Verdict.Dismiss();
            }

            ctx.Save.SaveNow();
        }
    }
}
