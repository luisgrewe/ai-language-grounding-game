using System;
using System.Collections.Generic;
using GroundingGame.Core;
using GroundingGame.Flavour;
using GroundingGame.Persistence;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace GroundingGame.UI
{
    /// <summary>
    /// End of shift. Doubles as the project's evaluation readout: mission success, corrections per
    /// attempt, mastery coverage, misinterpretation rate and median response latency all land here,
    /// which is exactly the measurement set the Sprint 1 report commits to. When flavour is on it
    /// also shows the alien's diary page.
    /// </summary>
    public class DebriefScreen : MonoBehaviour
    {
        private GameContext ctx;

        private RectTransform backdrop;
        private CanvasGroup group;
        private RectTransform card;
        private TextMeshProUGUI titleLabel;
        private TextMeshProUGUI earningsLabel;
        private RectTransform statColumn;
        private RectTransform diaryColumn;
        private TextMeshProUGUI diaryMood;
        private TextMeshProUGUI diaryTitle;
        private TextMeshProUGUI diaryBody;
        private TextMeshProUGUI diaryNote;
        private Button continueButton;

        private readonly List<GameObject> statRows = new List<GameObject>();

        public event Action ContinueRequested;

        public bool IsOpen { get { return backdrop != null && backdrop.gameObject.activeSelf; } }
        public bool ShowsDiary => IsOpen && diaryColumn.gameObject.activeSelf;

        /// <summary>Same path as clicking "start next shift".</summary>
        public void Continue()
        {
            OnContinue();
        }

        private void Awake()
        {
            Build();
            backdrop.gameObject.SetActive(false);
        }

        public void Initialize(GameContext context)
        {
            ctx = context;
        }

        private void Build()
        {
            Image shade = UiFactory.Graphic(transform, "Backdrop", UiSprites.Fill(2), new Color(0.01f, 0.02f, 0.04f, 0.88f));
            backdrop = shade.rectTransform;
            UiFactory.Stretch(backdrop);
            shade.raycastTarget = true;
            group = UiFactory.Group(shade.gameObject);

            card = UiFactory.Card(
                backdrop,
                "Card",
                UiTheme.RadiusLarge,
                UiTheme.Glass,
                UiTheme.Amber.Translucent(0.65f),
                UiTheme.Amber.Translucent(0.22f),
                34f);

            UiFactory.Place(card, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-520f, -320f), new Vector2(520f, 320f));

            UiFactory.Place(
                UiFactory.Eyebrow(card, "Eyebrow", "shift complete", UiTheme.Amber).rectTransform,
                new Vector2(0f, 1f),
                new Vector2(1f, 1f),
                new Vector2(36f, -44f),
                new Vector2(-36f, -24f));

            titleLabel = UiFactory.Label(card, "Title", "Shift 1", UiTheme.SizeTitle, TextAlignmentOptions.TopLeft, UiTheme.Ink, FontStyles.Bold, 0f, false);
            UiFactory.Place(titleLabel.rectTransform, new Vector2(0f, 1f), new Vector2(0.55f, 1f), new Vector2(36f, -92f), new Vector2(-12f, -50f));
            UiFactory.FitOneLine(titleLabel, UiTheme.SizeHeading);

            earningsLabel = UiFactory.Label(card, "Earnings", "+0 cr", UiTheme.SizeDisplay, TextAlignmentOptions.TopRight, UiTheme.Amber, FontStyles.Bold, -1f, false);
            UiFactory.Place(earningsLabel.rectTransform, new Vector2(0.55f, 1f), new Vector2(1f, 1f), new Vector2(12f, -104f), new Vector2(-36f, -44f));
            UiFactory.FitOneLine(earningsLabel, UiTheme.SizeTitle);

            GameObject column = UiFactory.Node(card, "Stats");
            statColumn = column.GetComponent<RectTransform>();
            UiFactory.Place(statColumn, new Vector2(0f, 0f), new Vector2(0.5f, 1f), new Vector2(36f, 108f), new Vector2(-12f, -112f));

            var layout = column.AddComponent<VerticalLayoutGroup>();
            layout.spacing = 4f;
            layout.childControlHeight = true;
            layout.childControlWidth = true;
            layout.childForceExpandHeight = false;
            layout.childForceExpandWidth = true;

            GameObject diary = UiFactory.Node(card, "Diary");
            diaryColumn = diary.GetComponent<RectTransform>();
            UiFactory.Place(diaryColumn, new Vector2(0.5f, 0f), new Vector2(1f, 1f), new Vector2(12f, 108f), new Vector2(-36f, -112f));
            diary.SetActive(false);

            Image diaryCard = UiFactory.Graphic(diaryColumn, "Page", UiSprites.Fill(2), UiTheme.Ink.Translucent(0.06f));
            UiFactory.Stretch(diaryCard.rectTransform);

            UiFactory.Place(
                UiFactory.Eyebrow(diaryColumn, "DiaryEyebrow", "zib's diary · translated", UiTheme.Violet).rectTransform,
                new Vector2(0f, 1f),
                new Vector2(1f, 1f),
                new Vector2(18f, -26f),
                new Vector2(-18f, -8f));

            diaryMood = UiFactory.Label(diaryColumn, "DiaryMood", string.Empty, UiTheme.SizeTiny, TextAlignmentOptions.TopLeft, UiTheme.Violet, FontStyles.Italic, 0f, false);
            UiFactory.Place(diaryMood.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(18f, -44f), new Vector2(-18f, -28f));
            UiFactory.FitOneLine(diaryMood, 8f);

            diaryTitle = UiFactory.Label(diaryColumn, "DiaryTitle", string.Empty, UiTheme.SizeHeading, TextAlignmentOptions.TopLeft, UiTheme.Ink, FontStyles.Bold, 0f, false);
            UiFactory.Place(diaryTitle.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(18f, -78f), new Vector2(-18f, -46f));
            UiFactory.FitOneLine(diaryTitle, 14f);

            diaryBody = UiFactory.Label(diaryColumn, "DiaryBody", string.Empty, UiTheme.SizeSmall, TextAlignmentOptions.TopLeft, UiTheme.Dim, FontStyles.Normal, 0f, true);
            UiFactory.Place(diaryBody.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(18f, 36f), new Vector2(-18f, -88f));
            UiFactory.FitWrapped(diaryBody, 10f);

            diaryNote = UiFactory.Label(diaryColumn, "DiaryNote", string.Empty, UiTheme.SizeTiny, TextAlignmentOptions.BottomLeft, UiTheme.Dim.Translucent(0.85f), FontStyles.Italic, 0f, false);
            UiFactory.Place(diaryNote.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(18f, 12f), new Vector2(-18f, 30f));
            UiFactory.FitOneLine(diaryNote, 8f);

            continueButton = UiFactory.Button(card, "Continue", "start next shift", UiTheme.Amber.Translucent(0.18f), UiTheme.Amber, UiTheme.Ink, UiTheme.RadiusMedium);
            UiFactory.Place(continueButton.GetComponent<RectTransform>(), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(-150f, 34f), new Vector2(150f, 88f));
            continueButton.onClick.AddListener(OnContinue);
        }

        public void Show(ShiftRecord record)
        {
            if (record == null)
            {
                return;
            }

            continueButton.GetComponentInChildren<TMP_Text>(true).text =
                record.shiftNumber >= 5 ? "REPLAY SHIFT 5" : "START NEXT SHIFT";
            titleLabel.text = string.Format("Shift {0} wrapped", record.shiftNumber);
            earningsLabel.text = string.Format("{0:+0;-0} cr", record.creditsEarned);
            earningsLabel.color = record.creditsEarned >= 0 ? UiTheme.Amber : UiTheme.Red;

            ClearStats();

            AddStat("Orders filled", string.Format("{0} of {1}", record.ordersServed, record.ordersServed + record.ordersFailed), UiTheme.Ink);
            AddStat("Words taught this shift", record.wordsTaughtDuringShift.ToString(), UiTheme.Cyan);
            AddStat("Vocabulary size", record.vocabularySizeAtEnd.ToString(), UiTheme.Cyan);

            AddSeparator();

            AddStat(
                "Instruction accuracy",
                record.judgedAttempts > 0 ? string.Format("{0:0}%", record.accuracy) : "not yet evaluated",
                UiTheme.Gauge(record.accuracy / 100f));

            AddStat("Misinterpretation rate", record.judgedAttempts > 0 ? string.Format("{0:0}%", record.errorRate) : "--", record.errorRate > 30f ? UiTheme.Red : UiTheme.Green);
            AddStat("Corrections per instruction", string.Format("{0:0.00}", record.correctionsPerAttempt), UiTheme.Violet);
            AddStat("Median time to mark item", record.medianLatency > 0f ? string.Format("{0:0.0}s", record.medianLatency) : "--", UiTheme.Dim);
            if (record.typedRequests > 0)
                AddStat("Typed order to review", string.Format("{0:0.00}s median", record.medianInterpretSeconds), UiTheme.Dim);

            AddSeparator();

            AddStat("It claimed it was right", string.Format("{0:0}%", record.selfReportedConfidence), UiTheme.Amber);
            AddStat(
                "Overconfidence gap",
                record.judgedAttempts > 0 ? string.Format("{0:+0;-0;0} points", record.overconfidenceGap) : "--",
                record.overconfidenceGap > 15f ? UiTheme.Red : UiTheme.Green);

            if (record.mistakes > 0)
            {
                AddStat("Mistakes in the diary", record.mistakes.ToString(), UiTheme.Violet);
            }

            if (record.clarificationsAsked > 0)
            {
                AddStat("Clarifications asked", record.clarificationsAsked.ToString(), UiTheme.Cyan);
            }

            if (record.bluffs > 0)
            {
                AddStat("Bluffs", string.Format("{0} ({1} caught)", record.bluffs, record.bluffsCaught), UiTheme.Amber);
            }

            if (ctx.Metrics != null && ctx.Metrics.objectsBroken > 0)
            {
                AddStat("Stock destroyed", ctx.Metrics.objectsBroken.ToString(), UiTheme.Red);
            }

            ShowDiary(record);

            backdrop.gameObject.SetActive(true);
            InputGate.Capture();

            UiTween.Fade(group, 0f, 1f, 0.22f);
            UiTween.PopIn(card, 0.36f, 0.9f);
            UiTween.CountTo(0, record.creditsEarned, 0.7f, value => earningsLabel.text = string.Format("{0:+0;-0} cr", value));
        }

        private void ShowDiary(ShiftRecord record)
        {
            ShiftDiary diary = ctx != null ? ctx.Diary : null;
            bool show = diary != null && FeatureFlags.Flavour && diary.HasPage;
            diaryColumn.gameObject.SetActive(show);
            if (!show)
            {
                UiFactory.Place(statColumn, Vector2.zero, Vector2.one, new Vector2(36f, 108f), new Vector2(-36f, -112f));
                return;
            }

            UiFactory.Place(statColumn, new Vector2(0f, 0f), new Vector2(0.5f, 1f), new Vector2(36f, 108f), new Vector2(-12f, -112f));
            RenderDiary(diary.Page);
            diary.WhenReady(() =>
            {
                if (IsOpen && diary.Page != null)
                {
                    RenderDiary(diary.Page);
                }
            });
        }

        private void RenderDiary(DiaryPage page)
        {
            if (page == null)
            {
                return;
            }

            bool hasMood = !string.IsNullOrEmpty(page.mood);
            diaryMood.gameObject.SetActive(hasMood);
            diaryMood.text = hasMood ? page.mood : string.Empty;
            diaryTitle.text = page.title ?? string.Empty;

            var builder = new System.Text.StringBuilder();
            int shown = 0;
            for (int i = 0; i < page.entries.Count && shown < 3; i++)
            {
                if (string.IsNullOrEmpty(page.entries[i]))
                {
                    continue;
                }

                if (shown > 0)
                {
                    builder.Append("\n\n");
                }

                builder.Append("· ").Append(page.entries[i]);
                shown++;
            }

            diaryBody.text = builder.ToString();
            diaryNote.text = page.generating
                ? "Zib is still writing..."
                : page.generated ? "model-written · checked against shift facts" : "template fallback";
        }

        private void AddStat(string label, string value, Color valueColor)
        {
            GameObject row = UiFactory.Node(statColumn, "Stat");
            UiFactory.SizeHint(row, 24f);
            statRows.Add(row);

            TextMeshProUGUI name = UiFactory.Label(row.transform, "Name", label, UiTheme.SizeBody, TextAlignmentOptions.Left, UiTheme.Dim, FontStyles.Normal, 0f, false);
            UiFactory.Place(name.rectTransform, Vector2.zero, new Vector2(0.65f, 1f), Vector2.zero, Vector2.zero);
            UiFactory.FitOneLine(name, 10f);

            TextMeshProUGUI amount = UiFactory.Label(row.transform, "Value", value, UiTheme.SizeBody, TextAlignmentOptions.Right, valueColor, FontStyles.Bold, 0f, false);
            UiFactory.Place(amount.rectTransform, new Vector2(0.55f, 0f), Vector2.one, Vector2.zero, Vector2.zero);
            UiFactory.FitOneLine(amount, 10f);
        }

        private void AddSeparator()
        {
            Image line = UiFactory.Graphic(statColumn, "Separator", UiSprites.Fill(2), UiTheme.Ink.Translucent(0.1f));
            UiFactory.SizeHint(line.gameObject, 9f);
            statRows.Add(line.gameObject);
        }

        private void ClearStats()
        {
            for (int i = 0; i < statRows.Count; i++)
            {
                if (statRows[i] != null)
                {
                    Destroy(statRows[i]);
                }
            }

            statRows.Clear();
        }

        internal void Hide()
        {
            if (!IsOpen) return;
            backdrop.gameObject.SetActive(false);
            InputGate.Release();
        }

        private void OnContinue()
        {
            if (!IsOpen) return;
            Hide();
            if (ContinueRequested != null)
            {
                ContinueRequested();
            }
        }
    }
}
