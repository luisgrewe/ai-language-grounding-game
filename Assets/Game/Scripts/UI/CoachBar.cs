using GroundingGame.Core;
using GroundingGame.Knowledge;
using GroundingGame.Stall;
using GroundingGame.Teaching;
using GroundingGame.World;
using TMPro;
using UnityEngine;

namespace GroundingGame.UI
{
    /// <summary>
    /// The line at the bottom of the screen that says what to do and which key does it.
    /// Large through the easy level and the first wrong grab, then one quiet line.
    /// </summary>
    public class CoachBar : MonoBehaviour
    {
        private GameContext ctx;
        private RectTransform card;
        private TextMeshProUGUI keyLabel;
        private TextMeshProUGUI actionLabel;
        private TextMeshProUGUI detailLabel;
        private string shown;
        private bool large = true;
        private bool awaitingRetry;
        private bool quiet;
        private bool simpleHearing;

        public void Build(Transform parent)
        {
            card = UiFactory.Card(
                parent,
                "Coach",
                UiTheme.RadiusLarge,
                UiTheme.GlassDeep,
                UiTheme.Cyan,
                UiTheme.Cyan.Translucent(0.22f),
                18f);

            PlaceLarge();

            RectTransform keyChip = UiFactory.Card(
                card,
                "Key",
                UiTheme.RadiusMedium,
                UiTheme.Cyan.Translucent(0.18f),
                UiTheme.Cyan,
                new Color(0f, 0f, 0f, 0f),
                0f);

            UiFactory.Place(keyChip, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(16f, -36f), new Vector2(168f, 36f));

            keyLabel = UiFactory.Label(keyChip, "KeyLabel", "E", UiTheme.SizeHeading, TextAlignmentOptions.Center, UiTheme.Cyan, FontStyles.Bold, 1f, false);
            UiFactory.Stretch(keyLabel.rectTransform);

            actionLabel = UiFactory.Label(card, "Action", string.Empty, UiTheme.SizeHeading, TextAlignmentOptions.TopLeft, UiTheme.Ink, FontStyles.Bold, 0f, true);
            UiFactory.Place(actionLabel.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(184f, -52f), new Vector2(-20f, -12f));

            detailLabel = UiFactory.Label(card, "Detail", string.Empty, UiTheme.SizeSmall, TextAlignmentOptions.TopLeft, UiTheme.Dim, FontStyles.Normal, 0f, true);
            UiFactory.Place(detailLabel.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(184f, 14f), new Vector2(-20f, -52f));

            UiFactory.FitOneLine(keyLabel, UiTheme.SizeSmall);
            UiFactory.FitOneLine(actionLabel, UiTheme.SizeSmall);
            UiFactory.FitWrapped(detailLabel, 11f);
        }

        public RectTransform Card { get { return card; } }

        public TextMeshProUGUI ActionLabel { get { return actionLabel; } }

        public TextMeshProUGUI DetailLabel { get { return detailLabel; } }

        public void Bind(GameContext context)
        {
            ctx = context;
            if (ctx == null)
            {
                return;
            }

            ctx.Stall.ShiftStarted += OnShiftStarted;
            ctx.Stall.CustomerResolved += OnCustomerResolved;
            ctx.Verdict.CorrectionApplied += OnCorrected;
        }

        public void SetSimpleHearing(bool offline)
        {
            simpleHearing = offline;
        }

        private void OnDestroy()
        {
            if (ctx == null)
            {
                return;
            }

            ctx.Stall.ShiftStarted -= OnShiftStarted;
            ctx.Stall.CustomerResolved -= OnCustomerResolved;
            ctx.Verdict.CorrectionApplied -= OnCorrected;
        }

        private void OnShiftStarted(ShiftDefinition shift)
        {
            if (shift != null && shift.shiftNumber <= 1)
            {
                quiet = false;
                awaitingRetry = false;
            }
            else if (shift != null && shift.shiftNumber >= 3)
            {
                quiet = true;
            }
        }

        private void OnCorrected(TeachReport report)
        {
            awaitingRetry = true;
            quiet = false;
        }

        private void OnCustomerResolved(Customer customer, bool success)
        {
            if (success && awaitingRetry)
            {
                awaitingRetry = false;
                quiet = true;
            }
        }

        private void Update()
        {
            if (ctx == null || card == null)
            {
                return;
            }

            if (keyLabel != null)
            {
                float pulse = 0.55f + 0.45f * Mathf.Sin(Time.unscaledTime * 2.6f);
                keyLabel.color = Color.Lerp(UiTheme.Cyan, Color.white, pulse);
            }

            bool wantLarge = !quiet || awaitingRetry;
            if (wantLarge != large)
            {
                large = wantLarge;
                if (large)
                {
                    PlaceLarge();
                }
                else
                {
                    PlaceSmall();
                }
            }

            string key;
            string action;
            string detail;
            BuildCue(out key, out action, out detail);

            if (simpleHearing && string.IsNullOrEmpty(detail))
            {
                detail = "Simple hearing today. The local helper is offline.";
            }
            else if (simpleHearing && large)
            {
                detail += " Simple hearing today.";
            }

            string signature = key + "|" + action + "|" + detail + "|" + large;
            if (signature == shown)
            {
                return;
            }

            shown = signature;
            keyLabel.text = string.IsNullOrEmpty(key) ? "..." : key;
            actionLabel.text = action;
            detailLabel.text = detail;
            detailLabel.gameObject.SetActive(large && !string.IsNullOrEmpty(detail));
        }

        private void PlaceLarge()
        {
            UiFactory.Place(card, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(-420f, 24f), new Vector2(420f, 148f));
        }

        private void PlaceSmall()
        {
            UiFactory.Place(card, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(-340f, 24f), new Vector2(340f, 92f));
        }

        private void BuildCue(out string key, out string action, out string detail)
        {
            key = "E";
            action = "Teach a word";
            detail = "Point at the object that matches the customer's word, then press E.";

            if (ctx.Verdict != null && ctx.Verdict.HasPending)
            {
                key = "E";
                action = "This is the one you meant";
                detail = "Point at the right object for \"" + ctx.Verdict.PendingWord + "\" and press E.";
                return;
            }

            if (ctx.Companion != null && ctx.Companion.IsBusy && ctx.Companion.CurrentShift >= 4)
            {
                int slot = ctx.Stall.SlotNumberFor(ctx.Companion.FetchRecipient);
                key = "1–3";
                action = "Customer " + slot + " · Change recipient";
                detail = "Press the customer's number to redirect this item, or T to change the order.";
                return;
            }

            if (ctx.Companion?.Fsm.Current is GroundingGame.Companion.FetchingState fetch &&
                fetch.ReviewFraction > 0f)
            {
                key = "R";
                action = "Interrupt the guess";
                detail = "Check the marked item before the alien moves.";
                return;
            }

            if (ctx.Companion != null && ctx.Companion.IsBusy)
            {
                key = string.Empty;
                action = ctx.Companion.Fsm.Current is GroundingGame.Companion.FetchingState approach &&
                    approach.IsApproaching ? "Watch which stand it approaches" : "Watch what it grabs";
                string reason = ctx.Companion.LastGuess != null ? ctx.Companion.LastGuess.spokenReason : null;
                detail = string.IsNullOrEmpty(reason) ? "See which object it thinks the word means." : reason;
                return;
            }

            Customer present = ctx.Stall != null ? ctx.Stall.FindPresent() : null;
            string word = present != null && present.Order != null ? present.Order.requestedWord : null;

            if (ctx.Carry != null && ctx.Carry.Carried != null && ctx.Stall != null && ctx.Stall.WaitingWants(ctx.Carry.Carried))
            {
                key = "Left click";
                action = string.IsNullOrEmpty(word) ? "Give it" : "Give the " + word;
                bool close = ctx.PlayerRig != null && ctx.Stall.WithinHandoff(ctx.PlayerRig.transform.position);
                detail = close
                    ? "You have what they want. Left click hands it over."
                    : "You have it. Walk to the stall and left click.";
                return;
            }

            if (string.IsNullOrEmpty(word))
            {
                key = "E";
                action = "Teach a word";
                detail = "A customer is on the way. When they name something, point at that object and press E.";
                return;
            }

            if (present.Order.HasColor)
            {
                bool ready = present.Order.CanDescribe(ctx.Knowledge);
                key = ready ? "T" : "E";
                action = (ready ? "Send " : "Teach ") + present.Order.RequestLabel;
                detail = ready ? "Choose the object, color and customer number."
                    : "Point at the matching item and type both words together.";
                return;
            }

            bool known = ctx.Knowledge != null && ctx.Knowledge.Knows(word);
            if (!known)
            {
                key = "E";
                action = "Teach \"" + word + "\"";
                detail = FeatureLesson(word)
                    ? "Point at any " + word + " item and press E. Type \"" + word +
                        "\" to teach its " + ShiftFeatures.AxisLabel(word) + ", not its name."
                    : "Point at the " + word + " and press E. Type " + word + ". That is the word they are using.";
                return;
            }

            key = "T";
            action = "Send \"" + word + "\"";
            detail = awaitingRetry
                ? "Press T and retry with the corrected meaning."
                : FeatureLesson(word)
                    ? "Press T to choose a color and customer."
                    : "Press T to choose an object, a colour, and a customer.";
        }

        private bool FeatureLesson(string word)
        {
            return ShiftFeatures.IsFeatureShift(ctx.Stall != null ? ctx.Stall.CurrentShift : null)
                && ShiftFeatures.IsFeatureWord(word);
        }

        public static string TicketLine(GameContext ctx, Customer customer)
        {
            if (ctx == null || customer == null || customer.Order == null)
            {
                return string.Empty;
            }

            string word = customer.Order.requestedWord;
            if (ctx.Verdict != null && ctx.Verdict.HasPending && ctx.Verdict.PendingWord == word)
            {
                return "Fix the word  ·  E";
            }

            if (ctx.Companion != null && ctx.Companion.IsBusy && ctx.Companion.FetchRecipient == customer)
            {
                return "Watch it";
            }

            if (!customer.Order.CanDescribe(ctx.Knowledge))
            {
                return "Teach \"" + customer.Order.RequestLabel + "\"  ·  E";
            }

            if (ctx.Carry != null && customer.Order.IsSatisfiedBy(ctx.Carry.Carried))
            {
                return "Give it  ·  Left click";
            }

            return "Send it  ·  T";
        }
    }
}
