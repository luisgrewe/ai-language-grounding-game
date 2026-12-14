using GroundingGame.Core;
using GroundingGame.Stall;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace GroundingGame.UI
{
    /// <summary>
    /// The word the customer is asking for, kept on screen and floating over their head, so the
    /// player can shop the shelf without losing the order.
    /// </summary>
    public class WantBoard : MonoBehaviour
    {
        private const int Capacity = 3;

        private class Slot
        {
            public Customer customer;
            public TextMeshProUGUI heading;
            public RectTransform card;
            public TextMeshProUGUI word;
            public TextMeshProUGUI hint;
            public Image patience;
            public Image border;
            public Image glow;
            public RectTransform plate;
            public TextMeshProUGUI plateWord;
            public Image plateBorder;
            public CanvasGroup plateGroup;
        }

        private GameContext ctx;
        private Camera viewCamera;
        private Canvas canvas;

        private Camera UiCamera
        {
            get { return canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.worldCamera : null; }
        }

        private RectTransform column;
        private readonly Slot[] slots = new Slot[Capacity];
        private readonly Customer[] live = new Customer[Capacity];

        public void Build(Transform parent)
        {
            GameObject columnGo = UiFactory.Node(parent, "Wants");
            column = columnGo.GetComponent<RectTransform>();
            UiFactory.Place(column, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(24f, -170f), new Vector2(360f, 190f));

            for (int i = 0; i < Capacity; i++)
            {
                slots[i] = BuildSlot(parent, column, i);
            }

            canvas = GetComponentInParent<Canvas>();
        }

        public void Bind(GameContext context, Camera camera)
        {
            ctx = context;
            viewCamera = camera;
        }

        private Slot BuildSlot(Transform hud, RectTransform stack, int index)
        {
            var slot = new Slot();

            slot.card = UiFactory.Card(
                stack,
                "Want" + index,
                UiTheme.RadiusLarge,
                UiTheme.GlassDeep,
                UiTheme.Amber,
                UiTheme.Amber.Translucent(0.35f),
                22f);

            slot.card.anchorMin = new Vector2(0f, 1f);
            slot.card.anchorMax = new Vector2(1f, 1f);
            slot.card.pivot = new Vector2(0.5f, 1f);
            slot.card.sizeDelta = new Vector2(0f, 108f);
            slot.card.anchoredPosition = new Vector2(0f, -index * 116f);

            slot.border = slot.card.Find("Border").GetComponent<Image>();
            slot.glow = slot.card.Find("Glow").GetComponent<Image>();

            slot.heading = UiFactory.Eyebrow(slot.card, "Eyebrow", "customer wants", UiTheme.Amber);
            UiFactory.Place(
                slot.heading.rectTransform,
                new Vector2(0f, 1f),
                new Vector2(1f, 1f),
                new Vector2(18f, -28f),
                new Vector2(-18f, -8f));

            slot.word = UiFactory.Label(slot.card, "Word", string.Empty, 36, TextAlignmentOptions.TopLeft, UiTheme.Ink, FontStyles.Bold, 0f, false);
            UiFactory.Place(slot.word.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(18f, -72f), new Vector2(-18f, -28f));
            UiFactory.FitOneLine(slot.word, UiTheme.SizeBody);

            slot.hint = UiFactory.Label(slot.card, "Hint", string.Empty, UiTheme.SizeTiny, TextAlignmentOptions.BottomLeft, UiTheme.Dim, FontStyles.Bold, 0f, false);
            UiFactory.Place(slot.hint.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(18f, 16f), new Vector2(-18f, 36f));
            UiFactory.FitOneLine(slot.hint, 9f);

            slot.patience = UiFactory.Bar(slot.card, "Patience", UiTheme.Amber, 4);
            UiFactory.Place(slot.patience.transform.parent.GetComponent<RectTransform>(), new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(18f, 8f), new Vector2(-18f, 14f));

            slot.plate = UiFactory.Card(
                hud,
                "WantPlate" + index,
                UiTheme.RadiusMedium,
                UiTheme.GlassDeep,
                UiTheme.Amber,
                UiTheme.Amber.Translucent(0.4f),
                16f);

            slot.plate.sizeDelta = new Vector2(168f, 66f);
            slot.plateBorder = slot.plate.Find("Border").GetComponent<Image>();
            slot.plateWord = UiFactory.Label(slot.plate, "Word", string.Empty, UiTheme.SizeHeading, TextAlignmentOptions.Center, UiTheme.Ink, FontStyles.Bold, 0f, false);
            UiFactory.Stretch(slot.plateWord.rectTransform);
            UiFactory.FitOneLine(slot.plateWord, UiTheme.SizeSmall);
            slot.plateGroup = UiFactory.Group(slot.plate.gameObject);

            slot.card.gameObject.SetActive(false);
            slot.plate.gameObject.SetActive(false);
            return slot;
        }

        private void LateUpdate()
        {
            if (ctx == null || ctx.Stall == null || column == null)
            {
                return;
            }

            int count = Collect();
            column.gameObject.SetActive(count > 0);

            for (int i = 0; i < Capacity; i++)
            {
                if (i < count)
                {
                    Show(slots[i], live[i]);
                }
                else
                {
                    Hide(slots[i]);
                }
            }
        }

        private int Collect()
        {
            int count = 0;
            for (int i = 1; i <= ctx.Stall.RecipientSlotCount && count < Capacity; i++)
            {
                Customer customer = ctx.Stall.PresentInSlot(i);
                if (customer == null || customer.Order == null)
                {
                    continue;
                }

                if (customer.Phase != CustomerPhase.Waiting && customer.Phase != CustomerPhase.Arriving)
                {
                    continue;
                }

                live[count] = customer;
                count++;
            }

            return count;
        }

        private void Show(Slot slot, Customer customer)
        {
            bool arrived = slot.customer != customer;
            slot.customer = customer;

            if (!slot.card.gameObject.activeSelf)
            {
                slot.card.gameObject.SetActive(true);
                slot.plate.gameObject.SetActive(true);
                arrived = true;
            }

            if (arrived)
            {
                UiTween.PopIn(slot.card, 0.22f, 0.8f);
                UiTween.PopIn(slot.plate, 0.22f, 0.8f);
            }

            string word = customer.Order.RequestLabel;
            bool ready = customer.Phase == CustomerPhase.Waiting
                && ctx.Carry != null
                && ctx.Carry.Carried != null
                && customer.Order.IsSatisfiedBy(ctx.Carry.Carried);

            Color accent = ready ? UiTheme.Green : UiTheme.Amber;
            float pulse = ready ? 0.45f + 0.55f * Mathf.Sin(Time.unscaledTime * 5f) : 1f;

            int number = ctx.Stall.SlotNumberFor(customer);
            string customerLabel = number > 0 ? "Customer " + number : "Customer";
            bool selected = ctx.Companion != null && ctx.Companion.IsBusy && ctx.Companion.FetchRecipient == customer;
            slot.heading.text = customerLabel + (selected ? " · Zib's delivery" : " wants");
            slot.word.text = word;
            slot.word.color = ready ? Color.Lerp(UiTheme.Green, Color.white, pulse) : UiTheme.Ink;
            slot.hint.text = ready ? "Left click to give" : customer.SpokenRequest;
            slot.hint.color = ready ? UiTheme.Green : UiTheme.Dim;
            slot.border.color = accent;
            slot.glow.color = accent.Translucent(ready ? 0.28f + 0.25f * pulse : 0.28f);
            slot.patience.fillAmount = customer.PatienceFraction;
            slot.patience.color = ready ? UiTheme.Green : UiTheme.Gauge(customer.PatienceFraction);

            slot.plateWord.text = customerLabel + "\n" + word;
            slot.plateWord.color = slot.word.color;
            slot.plateBorder.color = accent;
            PlacePlate(slot, customer);
        }

        private void Hide(Slot slot)
        {
            slot.customer = null;
            if (slot.card.gameObject.activeSelf)
            {
                slot.card.gameObject.SetActive(false);
                slot.plate.gameObject.SetActive(false);
            }
        }

        private void PlacePlate(Slot slot, Customer customer)
        {
            if (viewCamera == null)
            {
                slot.plateGroup.alpha = 0f;
                return;
            }

            Vector3 screen = viewCamera.WorldToScreenPoint(customer.transform.position + Vector3.up * 2.25f);
            if (screen.z < 0f)
            {
                slot.plateGroup.alpha = 0f;
                return;
            }

            RectTransform parent = slot.plate.parent as RectTransform;
            if (parent == null)
            {
                return;
            }

            Vector2 local;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(parent, screen, UiCamera, out local))
            {
                return;
            }

            Rect bounds = parent.rect;
            float halfWidth = 100f;
            float halfHeight = 36f;
            local.x = Mathf.Clamp(local.x, bounds.xMin + halfWidth, bounds.xMax - halfWidth);
            local.y = Mathf.Clamp(local.y, bounds.yMin + halfHeight + 150f, bounds.yMax - halfHeight - 170f);

            slot.plate.anchoredPosition = local;
            slot.plateGroup.alpha = 1f;
        }
    }
}
