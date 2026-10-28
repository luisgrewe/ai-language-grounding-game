using System;
using GroundingGame.Core;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace GroundingGame.UI
{
    /// <summary>
    /// The modal used both for naming an object and for giving the alien an instruction. Takes the
    /// keyboard while open so typing a word does not also walk the player across the market.
    /// </summary>
    public class TextPromptPanel : MonoBehaviour
    {
        private RectTransform backdropRect;
        private CanvasGroup backdropGroup;
        private RectTransform card;
        private Image border;
        private Image glow;
        private TextMeshProUGUI eyebrowLabel;
        private TextMeshProUGUI titleLabel;
        private TextMeshProUGUI subtitleLabel;
        private TextMeshProUGUI hintLabel;
        private TMP_InputField field;

        private Action<string> onConfirm;
        private Action onCancel;
        private bool open;

        public bool IsOpen { get { return open; } }

        private void Awake()
        {
            Build();
            CloseImmediate(false);
        }

        private void Build()
        {
            Image backdrop = UiFactory.Graphic(transform, "Backdrop", UiSprites.Fill(2), new Color(0.01f, 0.02f, 0.04f, 0.72f));
            backdropRect = backdrop.rectTransform;
            UiFactory.Stretch(backdropRect);
            backdrop.raycastTarget = true;
            backdropGroup = UiFactory.Group(backdrop.gameObject);

            card = UiFactory.Card(
                backdropRect,
                "Card",
                UiTheme.RadiusLarge,
                UiTheme.Glass,
                UiTheme.Cyan,
                UiTheme.Cyan.Translucent(0.3f),
                30f);

            UiFactory.Place(
                card,
                new Vector2(0.5f, 0.5f),
                new Vector2(0.5f, 0.5f),
                new Vector2(-340f, -132f),
                new Vector2(340f, 132f));

            border = card.Find("Border").GetComponent<Image>();
            glow = card.Find("Glow").GetComponent<Image>();

            eyebrowLabel = UiFactory.Eyebrow(card, "Eyebrow", "teach", UiTheme.Cyan);
            UiFactory.Place(eyebrowLabel.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(32f, -42f), new Vector2(-32f, -22f));

            titleLabel = UiFactory.Label(card, "Title", "Name this", UiTheme.SizeTitle, TextAlignmentOptions.TopLeft, UiTheme.Ink, FontStyles.Bold, 0f, false);
            UiFactory.Place(titleLabel.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(32f, -84f), new Vector2(-32f, -44f));

            subtitleLabel = UiFactory.Label(card, "Subtitle", string.Empty, UiTheme.SizeSmall, TextAlignmentOptions.TopLeft, UiTheme.Dim);
            UiFactory.Place(subtitleLabel.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(32f, -126f), new Vector2(-32f, -84f));

            field = UiFactory.Field(card, "Field", "type a word...");
            UiFactory.Place(
                field.GetComponent<RectTransform>(),
                new Vector2(0f, 0f),
                new Vector2(1f, 0f),
                new Vector2(32f, 58f),
                new Vector2(-32f, 118f));

            hintLabel = UiFactory.Label(card, "Hint", string.Empty, UiTheme.SizeTiny, TextAlignmentOptions.BottomLeft, UiTheme.Faint, FontStyles.Normal, 3f, false);
            UiFactory.Place(hintLabel.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(32f, 24f), new Vector2(-32f, 48f));
        }

        public void Open(
            string eyebrow,
            string title,
            string subtitle,
            string placeholder,
            Color accent,
            Action<string> confirm,
            Action cancel)
        {
            onConfirm = confirm;
            onCancel = cancel;

            eyebrowLabel.text = eyebrow.ToUpperInvariant();
            eyebrowLabel.color = accent;
            border.color = accent;
            glow.color = accent.Translucent(0.3f);

            titleLabel.text = title;
            subtitleLabel.text = subtitle;
            hintLabel.text = "ENTER  confirm        ESC  cancel";

            if (field.placeholder != null)
            {
                var placeholderText = field.placeholder as TextMeshProUGUI;
                if (placeholderText != null)
                {
                    placeholderText.text = placeholder;
                }
            }

            field.text = string.Empty;

            backdropRect.gameObject.SetActive(true);

            if (!open)
            {
                open = true;
                InputGate.Capture();
            }

            UiTween.Fade(backdropGroup, 0f, 1f, 0.14f);
            UiTween.PopIn(card, 0.26f, 0.9f);

            field.ActivateInputField();
            field.Select();
        }

        private void Update()
        {
            if (!open)
            {
                return;
            }

            Keyboard keyboard = Keyboard.current;
            if (keyboard == null)
            {
                return;
            }

            if (keyboard.escapeKey.wasPressedThisFrame)
            {
                Cancel();
                return;
            }

            if (keyboard.enterKey.wasPressedThisFrame || keyboard.numpadEnterKey.wasPressedThisFrame)
            {
                Confirm();
            }
        }

        private void Confirm()
        {
            string value = field.text;

            if (string.IsNullOrWhiteSpace(value))
            {
                UiTween.Shake(card, 12f, 0.3f);
                return;
            }

            Action<string> callback = onConfirm;
            CloseImmediate(true);

            if (callback != null)
            {
                callback(value);
            }
        }

        private void Cancel()
        {
            Action callback = onCancel;
            CloseImmediate(true);

            if (callback != null)
            {
                callback();
            }
        }

        public void CloseImmediate(bool releaseGate)
        {
            if (backdropRect != null)
            {
                backdropRect.gameObject.SetActive(false);
            }

            if (field != null)
            {
                field.DeactivateInputField();
            }

            onConfirm = null;
            onCancel = null;

            if (open && releaseGate)
            {
                InputGate.Release();
            }

            open = false;
        }
    }
}
