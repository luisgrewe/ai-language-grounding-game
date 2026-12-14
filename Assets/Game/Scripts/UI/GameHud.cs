using System.Collections.Generic;
using System.Text;
using GroundingGame.Companion;
using GroundingGame.Core;
using GroundingGame.Flavour;
using GroundingGame.Knowledge;
using GroundingGame.Persistence;
using GroundingGame.Stall;
using GroundingGame.Teaching;
using GroundingGame.World;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace GroundingGame.UI
{
    /// <summary>
    /// The trader's terminal: earnings, the queue, and a live readout of what the alien believes.
    /// The confidence gauge is the centrepiece, because the gap between what it claims and what it
    /// achieves is the thing the player is really meant to walk away understanding.
    /// </summary>
    public class GameHud : MonoBehaviour
    {
        private class Ticket
        {
            public Customer customer;
            public RectTransform root;
            public TextMeshProUGUI request;
            public TextMeshProUGUI status;
            public Image statusChip;
            public Image patience;
            public bool warned;
        }

        private class Toast
        {
            public RectTransform root;
            public CanvasGroup group;
            public string message;
            public float expiresAt;
            public float height;
        }

        private const float MaxToastHeight = 132f;

        private GameContext ctx;
        private Camera viewCamera;

        // Reticle
        private Image reticle;
        private RectTransform promptChip;
        private TextMeshProUGUI promptLabel;
        private TextMeshProUGUI beliefLabel;

        // Ledger
        private TextMeshProUGUI creditsLabel;
        private TextMeshProUGUI shiftLabel;
        private Image reputationBar;
        private int displayedCredits;

        // The alien's mind
        private TextMeshProUGUI stateChipLabel;
        private UnityEngine.UI.Image guessCountdown;
        private RectTransform guessOverlay;
        private Image stateChip;
        private TextMeshProUGUI vocabLabel;
        private TextMeshProUGUI speechLabel;
        private Image claimsBar;
        private Image actualBar;
        private TextMeshProUGUI claimsValue;
        private TextMeshProUGUI actualValue;
        private TextMeshProUGUI gapLabel;

        // Queue
        private RectTransform ticketColumn;
        private readonly List<Ticket> tickets = new List<Ticket>();

        // Feed
        private RectTransform toastColumn;
        private readonly List<Toast> toasts = new List<Toast>();

        // Correction
        private RectTransform correctionBanner;
        private TextMeshProUGUI correctionLabel;

        // Carrying
        private RectTransform carryChip;
        private TextMeshProUGUI carryLabel;

        // Full-screen feedback
        private Image flash;
        private float flashFade = 1.6f;
        private CoachBar coach;
        private WantBoard wants;
        private RectTransform callout;
        private TextMeshProUGUI calloutLabel;
        private CanvasGroup calloutGroup;
        private float calloutHide;

        private void Awake()
        {
            BuildReticle();
            BuildLedger();
            BuildMindPanel();
            BuildQueue();
            BuildFeed();
            BuildCorrectionBanner();
            BuildCarryChip();
            BuildFlash();
            BuildCallout();
            coach = gameObject.AddComponent<CoachBar>();
            coach.Build(transform);
            WantBoard wants = gameObject.AddComponent<WantBoard>();
            wants.Build(transform);
            this.wants = wants;
            BuildGuessOverlay();
        }

        public void Initialize(GameContext context, Camera camera)
        {
            ctx = context;
            viewCamera = camera;

            displayedCredits = ctx.Profile != null ? ctx.Profile.credits : 0;

            ctx.Stall.Notice += PushToast;
            ctx.Stall.CustomerArrived += AddTicket;
            ctx.Stall.CustomerResolved += OnCustomerResolved;
            ctx.Stall.CorrectionRequested += ShowCorrection;
            ctx.Stall.ShiftStarted += OnShiftStarted;

            ctx.Verdict.CorrectionApplied += _ => HideCorrection();
            ctx.Verdict.CorrectionDismissed += HideCorrection;

            ctx.Teach.Notice += PushToast;
            ctx.Instruct.Notice += PushToast;

            ctx.Companion.StateChanged += SetStateChip;
            ctx.Companion.Hinted += PushToast;
            ctx.Carry.CarriedChanged += OnCarriedChanged;
            ctx.Knowledge.WordCorrected += OnWordSharpened;
            ctx.Knowledge.HypothesisNarrowed += OnWordSharpened;

            if (coach != null)
            {
                coach.Bind(ctx);
            }

            if (wants != null)
            {
                wants.Bind(ctx, camera);
            }

            MarketJuice.Shouted += ShowCallout;

            SetStateChip(ctx.Companion.Fsm != null ? ctx.Companion.Fsm.CurrentName : "Idle");
            OnCarriedChanged(null);
        }

        private void OnDestroy()
        {
            if (ctx == null)
            {
                return;
            }

            ctx.Stall.Notice -= PushToast;
            ctx.Stall.CustomerArrived -= AddTicket;
            ctx.Stall.CustomerResolved -= OnCustomerResolved;
            ctx.Stall.CorrectionRequested -= ShowCorrection;
            ctx.Stall.ShiftStarted -= OnShiftStarted;
            ctx.Teach.Notice -= PushToast;
            ctx.Instruct.Notice -= PushToast;
            ctx.Companion.StateChanged -= SetStateChip;
            ctx.Carry.CarriedChanged -= OnCarriedChanged;
            ctx.Knowledge.WordCorrected -= OnWordSharpened;
            ctx.Knowledge.HypothesisNarrowed -= OnWordSharpened;
            MarketJuice.Shouted -= ShowCallout;
        }

        // --- Construction --------------------------------------------------

        private void BuildReticle()
        {
            reticle = UiFactory.Graphic(transform, "Reticle", UiSprites.Ring(36, 3), UiTheme.Ink.Translucent(0.75f), false);
            UiFactory.Place(reticle.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-9f, -9f), new Vector2(9f, 9f));

            promptChip = UiFactory.Card(
                transform,
                "PromptChip",
                UiTheme.RadiusSmall,
                UiTheme.GlassDeep,
                UiTheme.Cyan.Translucent(0.7f),
                UiTheme.Cyan.Translucent(0.18f),
                14f);

            UiFactory.Place(promptChip, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-190f, -108f), new Vector2(190f, -44f));

            promptLabel = UiFactory.Label(promptChip, "Prompt", string.Empty, UiTheme.SizeSmall, TextAlignmentOptions.Top, UiTheme.Ink, FontStyles.Bold, 2f, false);
            UiFactory.Place(promptLabel.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(12f, -30f), new Vector2(-12f, -8f));

            beliefLabel = UiFactory.Label(promptChip, "Belief", string.Empty, UiTheme.SizeTiny, TextAlignmentOptions.Top, UiTheme.Amber, FontStyles.Normal, 0f, false);
            UiFactory.Place(beliefLabel.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(12f, 8f), new Vector2(-12f, 30f));

            promptChip.gameObject.SetActive(false);
        }

        private void BuildLedger()
        {
            RectTransform card = UiFactory.Card(
                transform,
                "Ledger",
                UiTheme.RadiusLarge,
                UiTheme.Glass,
                UiTheme.Amber.Translucent(0.85f),
                UiTheme.Amber.Translucent(0.32f),
                28f);

            UiFactory.Pin(card, new Vector2(0f, 1f), new Vector2(300f, 136f), new Vector2(28f, 24f));

            UiFactory.Place(
                UiFactory.Eyebrow(card, "Eyebrow", "stall 7 ledger", UiTheme.Amber).rectTransform,
                new Vector2(0f, 1f),
                new Vector2(1f, 1f),
                new Vector2(24f, -34f),
                new Vector2(-24f, -14f));

            creditsLabel = UiFactory.Label(card, "Credits", "0", UiTheme.SizeDisplay, TextAlignmentOptions.TopLeft, UiTheme.Ink, FontStyles.Bold, -1f, false);
            UiFactory.Place(creditsLabel.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(22f, -96f), new Vector2(-24f, -34f));
            UiFactory.FitOneLine(creditsLabel, UiTheme.SizeHeading);

            TextMeshProUGUI unit = UiFactory.Label(card, "Unit", "cr", UiTheme.SizeSmall, TextAlignmentOptions.BottomLeft, UiTheme.Amber, FontStyles.Bold, 2f, false);
            UiFactory.Place(unit.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(24f, -92f), new Vector2(-24f, -66f));
            unit.alignment = TextAlignmentOptions.BottomRight;

            shiftLabel = UiFactory.Label(card, "Shift", "Shift 1", UiTheme.SizeTiny, TextAlignmentOptions.BottomLeft, UiTheme.Dim, FontStyles.Bold, 3f, false);
            UiFactory.Place(shiftLabel.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(24f, 26f), new Vector2(-24f, 46f));
            UiFactory.FitOneLine(shiftLabel, 9f);

            reputationBar = UiFactory.Bar(card, "Reputation", UiTheme.Green, 5);
            UiFactory.Place(reputationBar.transform.parent.GetComponent<RectTransform>(), new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(24f, 14f), new Vector2(-24f, 22f));
        }

        private void BuildMindPanel()
        {
            RectTransform card = UiFactory.Card(
                transform,
                "Mind",
                UiTheme.RadiusLarge,
                UiTheme.Glass,
                UiTheme.Cyan.Translucent(0.5f),
                UiTheme.Cyan.Translucent(0.14f),
                24f);

            UiFactory.Pin(card, new Vector2(1f, 1f), new Vector2(330f, 226f), new Vector2(28f, 24f));

            UiFactory.Place(
                UiFactory.Eyebrow(card, "Eyebrow", "assistant", UiTheme.Cyan).rectTransform,
                new Vector2(0f, 1f),
                new Vector2(1f, 1f),
                new Vector2(24f, -34f),
                new Vector2(-24f, -14f));

            stateChip = UiFactory.Graphic(card, "StateChip", UiSprites.Fill(10), UiTheme.Cyan.Translucent(0.18f));
            UiFactory.Place(stateChip.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-132f, -40f), new Vector2(-22f, -14f));

            stateChipLabel = UiFactory.Label(stateChip.transform, "Label", "IDLE", UiTheme.SizeTiny, TextAlignmentOptions.Center, UiTheme.Cyan, FontStyles.Bold, 4f, false);
            UiFactory.Stretch(stateChipLabel.rectTransform);
            UiFactory.FitOneLine(stateChipLabel, 9f);

            vocabLabel = UiFactory.Label(card, "Vocab", "0 words taught", UiTheme.SizeHeading, TextAlignmentOptions.TopLeft, UiTheme.Ink, FontStyles.Bold, 0f, false);
            UiFactory.Place(vocabLabel.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(24f, -72f), new Vector2(-24f, -40f));
            UiFactory.FitOneLine(vocabLabel, UiTheme.SizeSmall);

            speechLabel = UiFactory.Label(card, "Speech", string.Empty, UiTheme.SizeTiny, TextAlignmentOptions.TopLeft, UiTheme.Dim, FontStyles.Normal, 1f, false);
            UiFactory.Place(speechLabel.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(24f, -94f), new Vector2(-24f, -76f));
            UiFactory.FitOneLine(speechLabel, 10f);
            speechLabel.gameObject.SetActive(false);

            // The signature readout: what it claims, stacked directly over what it delivers.
            claimsValue = BuildGaugeRow(card, "Claims", "it claims", UiTheme.Amber, -134f, out claimsBar);
            actualValue = BuildGaugeRow(card, "Actual", "it achieves", UiTheme.Green, -174f, out actualBar);

            gapLabel = UiFactory.Label(card, "Gap", "not yet evaluated", UiTheme.SizeSmall, TextAlignmentOptions.BottomLeft, UiTheme.Dim, FontStyles.Bold, 1f, false);
            UiFactory.Place(gapLabel.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(24f, 14f), new Vector2(-24f, 40f));
            UiFactory.FitOneLine(gapLabel, UiTheme.SizeTiny);
        }

        private TextMeshProUGUI BuildGaugeRow(RectTransform parent, string name, string caption, Color color, float top, out Image bar)
        {
            TextMeshProUGUI label = UiFactory.Label(parent, name + "Caption", caption, UiTheme.SizeTiny, TextAlignmentOptions.TopLeft, UiTheme.Dim, FontStyles.Normal, 1f, false);
            UiFactory.Place(label.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(24f, top + 6f), new Vector2(-24f, top + 24f));

            TextMeshProUGUI value = UiFactory.Label(parent, name + "Value", "--", UiTheme.SizeSmall, TextAlignmentOptions.TopRight, color, FontStyles.Bold, 0f, false);
            UiFactory.Place(value.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(24f, top + 6f), new Vector2(-24f, top + 24f));
            UiFactory.FitOneLine(value, 10f);

            bar = UiFactory.Bar(parent, name + "Bar", color, 4);
            UiFactory.Place(bar.transform.parent.GetComponent<RectTransform>(), new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(24f, top - 2f), new Vector2(-24f, top + 5f));
            bar.fillAmount = 0f;

            return value;
        }

        private void BuildQueue()
        {
            GameObject column = UiFactory.Node(transform, "Queue");
            ticketColumn = column.GetComponent<RectTransform>();
            UiFactory.Place(ticketColumn, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-366f, -620f), new Vector2(-28f, -258f));

            var layout = column.AddComponent<VerticalLayoutGroup>();
            layout.spacing = 12f;
            layout.childControlHeight = true;
            layout.childControlWidth = true;
            layout.childForceExpandHeight = false;
            layout.childForceExpandWidth = true;
            layout.childAlignment = TextAnchor.UpperRight;
        }

        private void BuildFeed()
        {
            GameObject column = UiFactory.Node(transform, "Feed");
            toastColumn = column.GetComponent<RectTransform>();
            UiFactory.Place(toastColumn, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(28f, 96f), new Vector2(448f, 330f));

            var layout = column.AddComponent<VerticalLayoutGroup>();
            layout.spacing = 8f;
            layout.childControlHeight = true;
            layout.childControlWidth = true;
            layout.childForceExpandHeight = false;
            layout.childForceExpandWidth = true;
            layout.childAlignment = TextAnchor.LowerLeft;
        }

        private void BuildCorrectionBanner()
        {
            correctionBanner = UiFactory.Card(
                transform,
                "Correction",
                UiTheme.RadiusMedium,
                UiTheme.GlassDeep,
                UiTheme.Pink,
                UiTheme.Pink.Translucent(0.34f),
                26f);

            UiFactory.Place(correctionBanner, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(-430f, 118f), new Vector2(430f, 212f));

            UiFactory.Place(
                UiFactory.Eyebrow(correctionBanner, "Eyebrow", "correction needed", UiTheme.Pink).rectTransform,
                new Vector2(0f, 1f),
                new Vector2(1f, 1f),
                new Vector2(26f, -30f),
                new Vector2(-26f, -10f));

            correctionLabel = UiFactory.Label(correctionBanner, "Body", string.Empty, UiTheme.SizeBody, TextAlignmentOptions.TopLeft, UiTheme.Ink, FontStyles.Bold);
            UiFactory.Place(correctionLabel.rectTransform, Vector2.zero, Vector2.one, new Vector2(26f, 14f), new Vector2(-26f, -32f));

            correctionBanner.gameObject.SetActive(false);
        }

        private void BuildCarryChip()
        {
            carryChip = UiFactory.Card(
                transform,
                "Carrying",
                UiTheme.RadiusSmall,
                UiTheme.GlassDeep,
                UiTheme.Violet.Translucent(0.7f),
                UiTheme.Violet.Translucent(0.2f),
                14f);

            UiFactory.Pin(carryChip, new Vector2(0f, 0f), new Vector2(300f, 48f), new Vector2(28f, 32f));

            carryLabel = UiFactory.Label(carryChip, "Label", string.Empty, UiTheme.SizeSmall, TextAlignmentOptions.Center, UiTheme.Ink, FontStyles.Bold, 1f, false);
            UiFactory.Stretch(carryLabel.rectTransform, 10f);

            carryChip.gameObject.SetActive(false);
        }

        private void BuildFlash()
        {
            flash = UiFactory.Graphic(transform, "Flash", UiSprites.Fill(2), new Color(1f, 1f, 1f, 0f));
            UiFactory.Stretch(flash.rectTransform);
            flash.transform.SetAsFirstSibling();
        }

        private void BuildCallout()
        {
            callout = UiFactory.Card(
                transform,
                "Callout",
                UiTheme.RadiusLarge,
                UiTheme.GlassDeep,
                UiTheme.Green,
                UiTheme.Green.Translucent(0.45f),
                28f);

            UiFactory.Place(callout, new Vector2(0.5f, 0.64f), new Vector2(0.5f, 0.64f), new Vector2(-340f, -42f), new Vector2(340f, 42f));
            calloutLabel = UiFactory.Label(callout, "Shout", string.Empty, 40, TextAlignmentOptions.Center, UiTheme.Green, FontStyles.Bold, 1f, false);
            UiFactory.Stretch(calloutLabel.rectTransform);
            calloutGroup = UiFactory.Group(callout.gameObject);
            callout.gameObject.SetActive(false);
        }

        private void BuildGuessOverlay()
        {
            guessOverlay = UiFactory.Card(transform, "GuessReview", UiTheme.RadiusLarge,
                UiTheme.GlassDeep, UiTheme.Amber, UiTheme.Amber.Translucent(0.45f), 28f);
            Vector2 center = Vector2.one * 0.5f;
            UiFactory.Place(guessOverlay, center, center, new Vector2(-250f, -50f), new Vector2(250f, 50f));

            var hint = UiFactory.Label(guessOverlay, "Hint", "Press R to interrupt the guess",
                UiTheme.SizeHeading, TextAlignmentOptions.Center, UiTheme.Ink, FontStyles.Bold);
            UiFactory.Place(hint.rectTransform, Vector2.zero, Vector2.one,
                new Vector2(24f, 32f), new Vector2(-24f, -12f));

            guessCountdown = UiFactory.Bar(guessOverlay, "Countdown", UiTheme.Amber, 6);
            UiFactory.Place((RectTransform)guessCountdown.transform.parent,
                Vector2.zero, Vector2.right, new Vector2(24f, 17f), new Vector2(-24f, 27f));

            var group = UiFactory.Group(guessOverlay.gameObject);
            group.blocksRaycasts = false;
            group.interactable = false;
            guessOverlay.gameObject.SetActive(false);
        }

        // --- Live updates --------------------------------------------------

        private void Update()
        {
            if (ctx == null)
            {
                return;
            }

            UpdateReticle();
            UpdateLedger();
            UpdateMind();
            float review = ctx.Companion.Fsm.Current is FetchingState fetch ? fetch.ReviewFraction : 0f;
            bool showReview = review > 0f && !InputGate.UiCaptured;
            if (guessOverlay.gameObject.activeSelf != showReview)
            {
                guessOverlay.gameObject.SetActive(showReview);
                if (showReview)
                {
                    guessOverlay.SetAsLastSibling();
                }
            }
            guessCountdown.fillAmount = review;
            UpdateTickets();
            UpdateToasts();
            FadeFlash();
            FadeCallout();
            UpdateCarryHint();
        }

        private void UpdateReticle()
        {
            InteractableObject hovered = ctx.Selection != null ? ctx.Selection.Hovered : null;

            // While a panel owns the keyboard it also owns the centre of the screen, so the hover
            // hint would be drawn straight through it.
            bool show = hovered != null && !InputGate.UiCaptured;
            if (promptChip.gameObject.activeSelf != show)
            {
                promptChip.gameObject.SetActive(show);

                if (show)
                {
                    UiTween.PopIn(promptChip, 0.18f, 0.9f);
                }
            }

            float targetSize = show ? 13f : 9f;
            Vector2 half = Vector2.one * targetSize;
            reticle.rectTransform.offsetMin = Vector2.Lerp(reticle.rectTransform.offsetMin, -half, 14f * Time.deltaTime);
            reticle.rectTransform.offsetMax = Vector2.Lerp(reticle.rectTransform.offsetMax, half, 14f * Time.deltaTime);
            reticle.color = show ? UiTheme.Cyan : UiTheme.Ink.Translucent(0.6f);

            if (!show)
            {
                return;
            }

            bool correcting = ctx.Verdict != null && ctx.Verdict.HasPending;
            promptLabel.text = correcting
                ? "E  ·  this is the one you meant"
                : "E  ·  teach a word for this";
            promptLabel.color = correcting ? UiTheme.Pink : UiTheme.Ink;

            ColorTag color = hovered.Descriptor != null ? hovered.Descriptor.color : ColorTag.None;
            string colorLabel = color == ColorTag.None ? "No color tag" : color.ToString();
            beliefLabel.text = colorLabel + "  ·  " + DescribeBeliefs(hovered);
        }

        /// <summary>
        /// What the alien currently thinks about the object under the reticle. Deliberately never
        /// shows the object's real name: the player invents the vocabulary, and the only labels in
        /// the world are the ones they taught.
        /// </summary>
        private string DescribeBeliefs(InteractableObject hovered)
        {
            if (ctx.Knowledge == null || hovered == null)
            {
                return string.Empty;
            }

            var words = new List<string>();
            foreach (VocabularyEntry entry in ctx.Knowledge.Entries)
            {
                if (ConceptMatcher.Matches(entry.hypothesis, hovered.ObjectId, hovered.Descriptor))
                {
                    words.Add(entry.Word);
                }
            }

            if (words.Count == 0)
            {
                return "your assistant has no word for this";
            }

            var builder = new StringBuilder("it would call this: ");
            for (int i = 0; i < words.Count; i++)
            {
                if (i > 0)
                {
                    builder.Append(", ");
                }

                builder.Append('"').Append(words[i]).Append('"');
            }

            return builder.ToString();
        }

        private void UpdateLedger()
        {
            if (ctx.Profile == null)
            {
                return;
            }

            if (displayedCredits != ctx.Profile.credits)
            {
                int from = displayedCredits;
                int gained = ctx.Profile.credits - displayedCredits;
                displayedCredits = ctx.Profile.credits;
                creditsLabel.color = new Color(1f, 0.92f, 0.55f);
                UiTween.CountTo(from, displayedCredits, 0.45f, value => creditsLabel.text = value.ToString());
                UiTween.Punch(creditsLabel.transform, gained > 0 ? 1.34f : 1.12f, 0.28f);
                if (gained > 0)
                {
                    FlashScreen(new Color(1f, 0.82f, 0.35f, 0.22f), 2.4f);
                }
            }

            creditsLabel.color = Color.Lerp(creditsLabel.color, UiTheme.Ink, 2.2f * Time.deltaTime);

            reputationBar.fillAmount = Mathf.Lerp(reputationBar.fillAmount, ctx.Profile.reputation, 4f * Time.deltaTime);
            reputationBar.color = UiTheme.Gauge(ctx.Profile.reputation);
        }

        private void UpdateMind()
        {
            int count = ctx.Knowledge != null ? ctx.Knowledge.Count : 0;
            vocabLabel.text = count == 1 ? "1 word taught" : count + " words taught";
            bool tiered = FeatureFlags.TaughtWordsSpeech && ctx.Companion != null && ctx.Companion.Lexicon != null;
            if (speechLabel.gameObject.activeSelf != tiered)
            {
                speechLabel.gameObject.SetActive(tiered);
            }

            if (tiered)
            {
                int tier = ctx.Companion.Lexicon.Tier;
                speechLabel.text = "Speech: T" + tier + " (" + AlienLexicon.TierName(tier) + ")";
            }

            ConfidenceModel confidence = ctx.Companion != null ? ctx.Companion.Confidence : null;
            if (confidence == null)
            {
                return;
            }

            float claims = confidence.SelfReportedOverall;
            float actual = confidence.Measured;
            bool evaluated = ctx.Metrics != null && ctx.Metrics.JudgedAttempts > 0;

            claimsBar.fillAmount = Mathf.Lerp(claimsBar.fillAmount, claims / 100f, 4f * Time.deltaTime);
            claimsValue.text = string.Format("{0:0}%", claims);

            actualBar.fillAmount = Mathf.Lerp(actualBar.fillAmount, evaluated ? actual / 100f : 0f, 4f * Time.deltaTime);
            actualValue.text = evaluated ? string.Format("{0:0}%", actual) : "--";
            actualBar.color = evaluated ? UiTheme.Gauge(actual / 100f) : UiTheme.Faint;

            gapLabel.text = confidence.GapLabel;
            gapLabel.color = !evaluated
                ? UiTheme.Dim
                : confidence.OverconfidenceGap > 15f ? UiTheme.Red : UiTheme.Green;
        }

        private void SetStateChip(string state)
        {
            bool canCorrect = (state == "Fetching" || state == "Delivering") &&
                ctx.Verdict != null && ctx.Verdict.CanCorrectActiveGuess;
            stateChipLabel.text = canCorrect ? "R  ·  CORRECT GUESS" : state.ToUpperInvariant();

            Color color;
            switch (state)
            {
                case "Fetching":
                case "Delivering":
                    color = UiTheme.Amber;
                    break;
                case "Listening":
                    color = UiTheme.Cyan;
                    break;
                case "Gloating":
                    color = UiTheme.Green;
                    break;
                case "Sulking":
                    color = UiTheme.Violet;
                    break;
                default:
                    color = UiTheme.Dim;
                    break;
            }

            stateChipLabel.color = color;
            stateChip.color = color.Translucent(0.16f);
            UiTween.Punch(stateChip.transform, 1.08f, 0.16f);
        }

        // --- Queue tickets -------------------------------------------------

        private void OnShiftStarted(ShiftDefinition shift)
        {
            shiftLabel.text = string.Format("SHIFT {0}  ·  {1}", shift.shiftNumber, shift.title.ToUpperInvariant());
            PushToast(shift.briefing);
        }

        private void AddTicket(Customer customer)
        {
            RectTransform card = UiFactory.Card(
                ticketColumn,
                "Ticket",
                UiTheme.RadiusMedium,
                UiTheme.Glass,
                UiTheme.Ink.Translucent(0.18f),
                new Color(0f, 0f, 0f, 0f));

            UiFactory.SizeHint(card.gameObject, 112f);

            var ticket = new Ticket { customer = customer, root = card };

            ticket.request = UiFactory.Label(
                card,
                "Request",
                "#" + ctx.Stall.SlotNumberFor(customer) + "  " +
                    (customer.Order != null ? customer.Order.RequestLabel : customer.SpokenRequest),
                32,
                TextAlignmentOptions.TopLeft,
                UiTheme.Amber,
                FontStyles.Bold,
                1f,
                false);

            UiFactory.Place(ticket.request.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(20f, -68f), new Vector2(-20f, -14f));

            UiFactory.FitOneLine(ticket.request, 12f);
            ticket.statusChip = UiFactory.Graphic(card, "StatusChip", UiSprites.Fill(8), UiTheme.Amber.Translucent(0.18f));
            UiFactory.Place(ticket.statusChip.rectTransform, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(20f, 28f), new Vector2(230f, 50f));

            ticket.status = UiFactory.Label(ticket.statusChip.transform, "Status", string.Empty, UiTheme.SizeTiny, TextAlignmentOptions.Center, UiTheme.Amber, FontStyles.Bold, 3f, false);
            UiFactory.Stretch(ticket.status.rectTransform);

            ticket.patience = UiFactory.Bar(card, "Patience", UiTheme.Green, 4);
            UiFactory.Place(ticket.patience.transform.parent.GetComponent<RectTransform>(), new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(20f, 14f), new Vector2(-20f, 21f));

            // Match the numbered board even when a lower slot has been reused.
            int number = ctx.Stall.SlotNumberFor(customer);
            int index = tickets.FindIndex(t => ctx.Stall.SlotNumberFor(t.customer) > number);
            if (index < 0) index = tickets.Count;
            tickets.Insert(index, ticket);
            card.SetSiblingIndex(index);
            UiTween.PopIn(card, 0.3f, 0.8f);
        }

        private void UpdateTickets()
        {
            for (int i = tickets.Count - 1; i >= 0; i--)
            {
                Ticket ticket = tickets[i];

                if (ticket.customer == null || ticket.customer.Phase == CustomerPhase.Leaving || ticket.customer.Phase == CustomerPhase.Gone)
                {
                    if (ticket.root != null)
                    {
                        Destroy(ticket.root.gameObject);
                    }

                    tickets.RemoveAt(i);
                    continue;
                }

                float fraction = ticket.customer.PatienceFraction;
                ticket.patience.fillAmount = fraction;
                ticket.patience.color = UiTheme.Gauge(fraction);

                // Whether the alien stands a chance is the single most useful thing to surface:
                // it tells the player whether to teach first or just give the order.
                ticket.status.text = CoachBar.TicketLine(ctx, ticket.customer);
                ticket.status.color = ticket.status.text.IndexOf("Teach", System.StringComparison.Ordinal) >= 0
                    ? UiTheme.Amber
                    : ticket.status.text.IndexOf("Fix", System.StringComparison.Ordinal) >= 0
                        ? UiTheme.Pink
                        : UiTheme.Green;
                ticket.statusChip.color = ticket.status.color.Translucent(0.16f);

                bool giving = ctx.Carry != null
                    && ctx.Carry.Carried != null
                    && ticket.customer.Order != null
                    && ticket.customer.Order.IsSatisfiedBy(ctx.Carry.Carried);
                ticket.request.color = giving
                    ? Color.Lerp(UiTheme.Green, Color.white, 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 5f))
                    : UiTheme.Amber;

                if (fraction < 0.25f && !ticket.warned)
                {
                    ticket.warned = true;
                    UiTween.Shake(ticket.root, 10f, 0.4f);
                }
            }
        }

        private void OnCustomerResolved(Customer customer, bool success)
        {
            FlashScreen(
                success ? new Color(0.45f, 1f, 0.62f, 0.34f) : UiTheme.Red.Translucent(0.24f),
                success ? 1.8f : 0.9f);
        }

        // --- Feed ----------------------------------------------------------

        private void PushToast(string message)
        {
            if (string.IsNullOrEmpty(message))
            {
                return;
            }

            for (int i = 0; i < toasts.Count; i++)
            {
                if (toasts[i].root != null && toasts[i].message == message)
                {
                    toasts[i].expiresAt = Time.time + 5.5f;
                    toasts[i].group.alpha = 1f;
                    return;
                }
            }

            Color border = UiTheme.Cyan.Translucent(0.45f);
            Color glow = new Color(0f, 0f, 0f, 0f);
            if (message.IndexOf("Order filled", System.StringComparison.Ordinal) >= 0)
            {
                border = UiTheme.Green;
                glow = UiTheme.Green.Translucent(0.4f);
            }
            else if (message.IndexOf("sharper", System.StringComparison.Ordinal) >= 0)
            {
                border = UiTheme.Violet;
                glow = UiTheme.Violet.Translucent(0.35f);
            }
            else if (message.IndexOf("alarm", System.StringComparison.Ordinal) >= 0
                || message.IndexOf("bolts", System.StringComparison.Ordinal) >= 0
                || message.IndexOf("didn't", System.StringComparison.Ordinal) >= 0)
            {
                border = UiTheme.Pink;
                glow = UiTheme.Pink.Translucent(0.28f);
            }

            RectTransform card = UiFactory.Card(
                toastColumn,
                "Toast",
                UiTheme.RadiusSmall,
                UiTheme.GlassDeep,
                border,
                glow,
                glow.a > 0.01f ? 16f : 0f);

            TextMeshProUGUI label = UiFactory.Label(card, "Label", message, UiTheme.SizeSmall, TextAlignmentOptions.Left, UiTheme.Ink);
            UiFactory.Stretch(label.rectTransform, 14f);

            float preferred = label.GetPreferredValues(message, toastColumn.rect.width - 28f, 0f).y;
            float height = Mathf.Clamp(preferred + 28f, 44f, MaxToastHeight);
            UiFactory.FitWrapped(label, 11f);
            UiFactory.SizeHint(card.gameObject, height);

            CanvasGroup group = UiFactory.Group(card.gameObject);

            toasts.Add(new Toast { root = card, group = group, message = message, expiresAt = Time.time + 5.5f, height = height });

            UiTween.PopIn(card, 0.22f, 0.88f);
            UiTween.Fade(group, 0f, 1f, 0.16f);

            TrimFeed();
        }

        /// <summary>
        /// Keeps the feed short so it never competes with the queue for attention, and inside its
        /// own box: a shift briefing wraps to several lines, and a stack taller than the column
        /// spills off the bottom of the screen.
        /// </summary>
        private void TrimFeed()
        {
            float budget = toastColumn.rect.height;
            float used = 0f;
            int keep = 0;

            for (int i = toasts.Count - 1; i >= 0; i--)
            {
                used += toasts[i].height + 8f;

                if (used > budget && keep > 0)
                {
                    break;
                }

                keep++;
            }

            while (toasts.Count > Mathf.Min(keep, 4))
            {
                Toast oldest = toasts[0];
                toasts.RemoveAt(0);

                if (oldest.root != null)
                {
                    Destroy(oldest.root.gameObject);
                }
            }
        }

        private void UpdateToasts()
        {
            for (int i = toasts.Count - 1; i >= 0; i--)
            {
                Toast toast = toasts[i];

                if (toast.root == null)
                {
                    toasts.RemoveAt(i);
                    continue;
                }

                float remaining = toast.expiresAt - Time.time;

                if (remaining <= 0f)
                {
                    Destroy(toast.root.gameObject);
                    toasts.RemoveAt(i);
                    continue;
                }

                if (remaining < 0.6f)
                {
                    toast.group.alpha = remaining / 0.6f;
                }
            }
        }

        // --- Correction ----------------------------------------------------

        private void ShowCorrection(string word, InteractableObject wrongItem)
        {
            correctionLabel.text = string.Format(
                "It brought the wrong thing for \u201c{0}\u201d.\nPoint at the one you meant and press E.   Escape skips.",
                word);

            correctionBanner.gameObject.SetActive(true);
            UiTween.PopIn(correctionBanner, 0.3f, 0.88f);
            FlashScreen(UiTheme.Pink.Translucent(0.18f));
        }

        private void HideCorrection()
        {
            correctionBanner.gameObject.SetActive(false);
        }

        private void UpdateCarryHint()
        {
            if (ctx == null || ctx.Carry == null || !carryChip.gameObject.activeSelf)
            {
                return;
            }

            bool ready = ctx.Stall != null && ctx.Stall.WaitingWants(ctx.Carry.Carried);
            carryLabel.text = ready
                ? "Left click  ·  give it"
                : "Left click the one they want";
        }

        // --- Feedback ------------------------------------------------------

        private void OnWordSharpened(VocabularyEntry entry)
        {
            if (entry != null && !string.IsNullOrEmpty(entry.Word))
            {
                PushToast(entry.Word + " got sharper.");
            }
        }

        public CoachBar Coach { get { return coach; } }

        // --- Carrying ------------------------------------------------------

        private void OnCarriedChanged(InteractableObject item)
        {
            bool show = item != null;
            carryChip.gameObject.SetActive(show);

            if (!show)
            {
                return;
            }

            carryLabel.text = "Left click the one they want";
            UiTween.PopIn(carryChip, 0.2f, 0.88f);
        }

        // --- Feedback ------------------------------------------------------

        public void FlashScreen(Color color, float fade = 1.6f)
        {
            if (color.a > flash.color.a)
            {
                flash.color = color;
                flashFade = fade;
            }
        }

        private void ShowCallout(string text, Color color)
        {
            if (callout == null)
            {
                return;
            }

            callout.gameObject.SetActive(true);
            calloutLabel.text = text;
            calloutLabel.color = color;
            Image border = callout.Find("Border").GetComponent<Image>();
            Image glow = callout.Find("Glow").GetComponent<Image>();
            if (border != null)
            {
                border.color = color;
            }

            if (glow != null)
            {
                glow.color = color.Translucent(0.4f);
            }

            calloutGroup.alpha = 1f;
            calloutHide = Time.unscaledTime + 0.9f;
            UiTween.PopIn(callout, 0.18f, 0.72f);
        }

        private void FadeCallout()
        {
            if (callout == null || !callout.gameObject.activeSelf)
            {
                return;
            }

            if (Time.unscaledTime < calloutHide)
            {
                return;
            }

            calloutGroup.alpha = Mathf.MoveTowards(calloutGroup.alpha, 0f, Time.unscaledDeltaTime * 3.2f);
            if (calloutGroup.alpha <= 0.02f)
            {
                callout.gameObject.SetActive(false);
            }
        }

        private void FadeFlash()
        {
            Color color = flash.color;
            if (color.a <= 0.001f)
            {
                return;
            }

            color.a = Mathf.MoveTowards(color.a, 0f, Time.deltaTime * flashFade);
            flash.color = color;
        }
    }
}
