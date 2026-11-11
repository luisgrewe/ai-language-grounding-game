using System;
using System.Collections.Generic;
using GroundingGame.Core;
using GroundingGame.Knowledge;
using GroundingGame.Persistence;
using GroundingGame.World;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace GroundingGame.UI
{
    /// <summary>
    /// End of shift. Doubles as the project's evaluation readout: mission success, corrections per
    /// attempt, mastery coverage, misinterpretation rate and median response latency all land here,
    /// which is exactly the measurement set the Sprint 1 report commits to.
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
        private Button continueButton;
        private Button practiceButton;
        private RectTransform practiceCard;
        private TextMeshProUGUI practiceTarget;
        private TextMeshProUGUI practiceStatus;
        private Button practiceExitButton;
        private List<string> practiceWords = new List<string>();
        private string practiceWord;
        private InteractableObject practiceObject;
        private int practiceRound;
        private bool practiceOpen;

        private readonly List<GameObject> statRows = new List<GameObject>();

        public event Action ContinueRequested;

        public bool IsOpen { get { return backdrop != null && backdrop.gameObject.activeSelf; } }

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

            UiFactory.Place(card, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-400f, -320f), new Vector2(400f, 320f));

            UiFactory.Place(
                UiFactory.Eyebrow(card, "Eyebrow", "shift complete", UiTheme.Amber).rectTransform,
                new Vector2(0f, 1f),
                new Vector2(1f, 1f),
                new Vector2(36f, -44f),
                new Vector2(-36f, -24f));

            titleLabel = UiFactory.Label(card, "Title", "Shift 1", UiTheme.SizeTitle, TextAlignmentOptions.TopLeft, UiTheme.Ink, FontStyles.Bold, 0f, false);
            UiFactory.Place(titleLabel.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(36f, -92f), new Vector2(-36f, -50f));

            earningsLabel = UiFactory.Label(card, "Earnings", "+0 cr", UiTheme.SizeDisplay, TextAlignmentOptions.TopRight, UiTheme.Amber, FontStyles.Bold, -1f, false);
            UiFactory.Place(earningsLabel.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(36f, -104f), new Vector2(-36f, -44f));

            GameObject column = UiFactory.Node(card, "Stats");
            statColumn = column.GetComponent<RectTransform>();
            UiFactory.Place(statColumn, Vector2.zero, Vector2.one, new Vector2(36f, 108f), new Vector2(-36f, -112f));

            var layout = column.AddComponent<VerticalLayoutGroup>();
            layout.spacing = 7f;
            layout.childControlHeight = true;
            layout.childControlWidth = true;
            layout.childForceExpandHeight = false;
            layout.childForceExpandWidth = true;

            continueButton = UiFactory.Button(card, "Continue", "start next shift", UiTheme.Amber.Translucent(0.18f), UiTheme.Amber, UiTheme.Ink, UiTheme.RadiusMedium);
            UiFactory.Place(continueButton.GetComponent<RectTransform>(), new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-182f, 34f), new Vector2(-36f, 88f));
            continueButton.onClick.AddListener(OnContinue);

            practiceButton = UiFactory.Button(card, "Practice", "word hunt", UiTheme.Violet.Translucent(0.18f), UiTheme.Violet, UiTheme.Ink, UiTheme.RadiusMedium);
            UiFactory.Place(practiceButton.GetComponent<RectTransform>(), new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(36f, 34f), new Vector2(182f, 88f));
            practiceButton.onClick.AddListener(OpenPractice);

            BuildPracticeCard();
        }

        private void BuildPracticeCard()
        {
            practiceCard = UiFactory.Card(
                backdrop,
                "WordHop",
                UiTheme.RadiusLarge,
                UiTheme.Glass,
                UiTheme.Violet,
                UiTheme.Violet.Translucent(0.25f),
                28f);
            UiFactory.Place(practiceCard, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-360f, -250f), new Vector2(360f, 250f));

            UiFactory.Place(
                UiFactory.Eyebrow(practiceCard, "Eyebrow", "optional practice hunt", UiTheme.Violet).rectTransform,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(30f, -42f), new Vector2(-30f, -24f));

            UiFactory.Label(practiceCard, "Title", "WORD HUNT", UiTheme.SizeTitle, TextAlignmentOptions.TopLeft, UiTheme.Ink, FontStyles.Bold, 0f, false);
            UiFactory.Place(practiceCard.Find("Title").GetComponent<RectTransform>(), new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(30f, -92f), new Vector2(-30f, -50f));

            practiceTarget = UiFactory.Label(practiceCard, "Target", string.Empty, UiTheme.SizeDisplay, TextAlignmentOptions.Center, UiTheme.Amber, FontStyles.Bold, 0f, false);
            UiFactory.Place(practiceTarget.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(30f, -180f), new Vector2(-30f, -105f));

            practiceStatus = UiFactory.Label(practiceCard, "Status", string.Empty, UiTheme.SizeBody, TextAlignmentOptions.Center, UiTheme.Dim, FontStyles.Normal, 0f, true);
            UiFactory.Place(practiceStatus.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(30f, -220f), new Vector2(-30f, -176f));

            practiceExitButton = UiFactory.Button(practiceCard, "Exit", "return to debrief", UiTheme.Ink.Translucent(0.12f), UiTheme.Ink.Translucent(0.35f), UiTheme.Ink, UiTheme.RadiusMedium);
            UiFactory.Place(practiceExitButton.GetComponent<RectTransform>(), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(-130f, 34f), new Vector2(130f, 82f));
            practiceExitButton.onClick.AddListener(ClosePractice);

            practiceCard.gameObject.SetActive(false);
        }

        public void Show(ShiftRecord record)
        {
            if (record == null)
            {
                return;
            }

            titleLabel.text = string.Format("Shift {0} wrapped", record.shiftNumber);
            earningsLabel.text = string.Format("{0:+0;-0} cr", record.creditsEarned);
            earningsLabel.color = record.creditsEarned >= 0 ? UiTheme.Amber : UiTheme.Red;
            practiceOpen = false;
            practiceCard.gameObject.SetActive(false);

            ClearStats();

            AddStat("Orders filled", string.Format("{0} of {1}", record.ordersServed, record.ordersServed + record.ordersFailed), UiTheme.Ink);
            AddStat("Words taught this shift", record.wordsTaughtDuringShift.ToString(), UiTheme.Cyan);
            AddStat("Vocabulary size", record.vocabularySizeAtEnd.ToString(), UiTheme.Cyan);

            AddSeparator();

            AddStat(
                "Instruction accuracy",
                record.accuracy > 0f || ctx.Metrics.instructionsIssued > 0 ? string.Format("{0:0}%", record.accuracy) : "not yet evaluated",
                UiTheme.Gauge(record.accuracy / 100f));

            AddStat("Misinterpretation rate", string.Format("{0:0}%", record.errorRate), record.errorRate > 30f ? UiTheme.Red : UiTheme.Green);
            AddStat("Corrections per attempt", string.Format("{0:0.00}", ctx.Metrics.CorrectionsPerAttempt), UiTheme.Violet);
            AddStat("Median response", record.medianLatency > 0f ? string.Format("{0:0.0}s", record.medianLatency) : "--", UiTheme.Dim);

            AddSeparator();

            AddStat("It claimed it was right", string.Format("{0:0}%", record.selfReportedConfidence), UiTheme.Amber);
            AddStat(
                "Overconfidence gap",
                string.Format("{0:+0;-0} points", record.overconfidenceGap),
                record.overconfidenceGap > 15f ? UiTheme.Red : UiTheme.Green);

            if (ctx.Metrics != null && ctx.Metrics.objectsBroken > 0)
            {
                AddStat("Stock destroyed", ctx.Metrics.objectsBroken.ToString(), UiTheme.Red);
            }

            backdrop.gameObject.SetActive(true);
            InputGate.Capture();
            practiceButton.interactable = ctx != null && ctx.Knowledge != null && CountWords() >= 2;
            practiceButton.GetComponentInChildren<TextMeshProUGUI>().text =
                practiceButton.interactable ? "WORD HUNT" : "TEACH 2 WORDS TO UNLOCK";

            UiTween.Fade(group, 0f, 1f, 0.22f);
            UiTween.PopIn(card, 0.36f, 0.9f);
            UiTween.CountTo(0, record.creditsEarned, 0.7f, value => earningsLabel.text = string.Format("{0:+0;-0} cr", value));
        }

        private void AddStat(string label, string value, Color valueColor)
        {
            GameObject row = UiFactory.Node(statColumn, "Stat");
            UiFactory.SizeHint(row, 28f);
            statRows.Add(row);

            TextMeshProUGUI name = UiFactory.Label(row.transform, "Name", label, UiTheme.SizeBody, TextAlignmentOptions.Left, UiTheme.Dim, FontStyles.Normal, 0f, false);
            UiFactory.Place(name.rectTransform, Vector2.zero, new Vector2(0.65f, 1f), Vector2.zero, Vector2.zero);

            TextMeshProUGUI amount = UiFactory.Label(row.transform, "Value", value, UiTheme.SizeBody, TextAlignmentOptions.Right, valueColor, FontStyles.Bold, 0f, false);
            UiFactory.Place(amount.rectTransform, new Vector2(0.55f, 0f), Vector2.one, Vector2.zero, Vector2.zero);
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

        private void OnContinue()
        {
            if (practiceOpen)
            {
                ClosePractice();
                return;
            }

            backdrop.gameObject.SetActive(false);
            InputGate.Release();

            if (ContinueRequested != null)
            {
                ContinueRequested();
            }
        }

        private int CountWords()
        {
            int count = 0;
            foreach (string word in ctx.Knowledge.Words)
            {
                if (!string.IsNullOrEmpty(word))
                {
                    count++;
                }
            }

            return count;
        }

        private void OpenPractice()
        {
            if (ctx == null || ctx.Carry == null || ctx.Carry.Carried != null)
            {
                return;
            }

            practiceWords = new List<string>(ctx.Knowledge.Words);
            if (practiceWords.Count == 0)
            {
                return;
            }

            practiceRound = 0;
            practiceOpen = true;
            card.gameObject.SetActive(false);
            practiceCard.gameObject.SetActive(true);
            practiceExitButton.gameObject.SetActive(true);
            backdrop.GetComponent<Image>().raycastTarget = false;
            InputGate.Release();
            ctx.Carry.DeliveryHandler = TryHuntDelivery;
            NextHunt();
        }

        private void NextHunt()
        {
            if (practiceRound >= 3)
            {
                FinishHunt();
                return;
            }

            practiceObject = null;
            for (int attempt = 0; attempt < practiceWords.Count; attempt++)
            {
                practiceWord = practiceWords[UnityEngine.Random.Range(0, practiceWords.Count)];
                VocabularyEntry entry = ctx.Knowledge.Find(practiceWord);
                string objectId = entry != null && entry.hypothesis != null ? entry.hypothesis.anchorObjectId : null;
                practiceObject = WorldRegistry.Find(objectId);
                if (practiceObject != null && practiceObject.Carryable != null && practiceObject.gameObject.activeInHierarchy)
                {
                    break;
                }
            }

            if (practiceObject == null)
            {
                practiceStatus.text = "No learned object is available right now.";
                return;
            }

            practiceTarget.text = "Find \"" + practiceWord + "\"";
            practiceStatus.text = string.Format(
                "Hunt {0} / 3. Find the real object, pick it up, and bring it to the counter.",
                practiceRound + 1);
        }

        private void Update()
        {
            if (!practiceOpen || practiceObject == null || ctx == null || ctx.Carry == null)
            {
                return;
            }

            if (ctx.Carry.Carried == practiceObject)
            {
                practiceStatus.text = "You found it. Walk to the counter and click to deliver.";
            }
            else if (ctx.Carry.Carried != null)
            {
                practiceStatus.text = "That is not \"" + practiceWord + "\". Return it and search again.";
            }
        }

        private bool TryHuntDelivery(InteractableObject item)
        {
            if (item != practiceObject)
            {
                practiceStatus.text = "Wrong object. The word \"" + practiceWord + "\" still needs grounding.";
                return false;
            }

            if (item.Carryable != null)
            {
                item.Carryable.ReturnHome();
            }

            if (ctx.Profile != null)
            {
                ctx.Profile.credits += 4;
            }

            if (ctx.Save != null)
            {
                ctx.Save.SaveNow();
            }

            practiceRound++;
            practiceStatus.text = "Correct. The word held up in the real world. +4 credits.";
            NextHunt();
            return true;
        }

        private void FinishHunt()
        {
            practiceTarget.text = "Hunt complete";
            practiceStatus.text = "Three learned words found. +12 credits total.";
            practiceExitButton.gameObject.SetActive(true);
        }

        private void ClosePractice()
        {
            practiceOpen = false;
            practiceCard.gameObject.SetActive(false);
            card.gameObject.SetActive(true);
            backdrop.GetComponent<Image>().raycastTarget = true;
            InputGate.Capture();
            if (ctx != null && ctx.Carry != null && ctx.Stall != null)
            {
                ctx.Carry.DeliveryHandler = ctx.Stall.TryPlayerDelivery;
            }
        }
    }
}
