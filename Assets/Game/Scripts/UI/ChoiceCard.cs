using System;
using GroundingGame.Core;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace GroundingGame.UI
{
    /// <summary>A short modal with two choices (1/2 or Y/N style). Used for clarifications and care proposals.</summary>
    public class ChoiceCard : MonoBehaviour
    {
        private RectTransform backdrop;
        private CanvasGroup group;
        private RectTransform card;
        private TextMeshProUGUI titleLabel;
        private TextMeshProUGUI bodyLabel;
        private TextMeshProUGUI firstLabel;
        private TextMeshProUGUI secondLabel;
        private bool open;
        private Action onFirst;
        private Action onSecond;
        private Action onCancel;

        public bool IsOpen { get { return open; } }

        private void Awake()
        {
            Build();
            backdrop.gameObject.SetActive(false);
        }

        private void Build()
        {
            Image shade = UiFactory.Graphic(transform, "Backdrop", UiSprites.Fill(2), new Color(0.01f, 0.02f, 0.04f, 0.55f));
            backdrop = shade.rectTransform;
            UiFactory.Stretch(backdrop);
            shade.raycastTarget = true;
            group = UiFactory.Group(shade.gameObject);

            card = UiFactory.Card(backdrop, "Card", UiTheme.RadiusLarge, UiTheme.Glass, UiTheme.Cyan, UiTheme.Cyan.Translucent(0.28f), 28f);
            UiFactory.Place(card, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-320f, -110f), new Vector2(320f, 110f));

            titleLabel = UiFactory.Label(card, "Title", "Question", UiTheme.SizeHeading, TextAlignmentOptions.TopLeft, UiTheme.Ink, FontStyles.Bold, 0f, false);
            UiFactory.Place(titleLabel.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(28f, -48f), new Vector2(-28f, -20f));
            UiFactory.FitOneLine(titleLabel, UiTheme.SizeBody);

            bodyLabel = UiFactory.Label(card, "Body", string.Empty, UiTheme.SizeSmall, TextAlignmentOptions.TopLeft, UiTheme.Dim, FontStyles.Normal, 0f, true);
            UiFactory.Place(bodyLabel.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(28f, -110f), new Vector2(-28f, -56f));
            UiFactory.FitWrapped(bodyLabel, 11f);

            Button first = UiFactory.Button(card, "First", "1  option", UiTheme.Cyan.Translucent(0.16f), UiTheme.Cyan, UiTheme.Ink, UiTheme.RadiusMedium);
            UiFactory.Place(first.GetComponent<RectTransform>(), new Vector2(0f, 0f), new Vector2(0.5f, 0f), new Vector2(28f, 28f), new Vector2(-6f, 78f));
            firstLabel = first.GetComponentInChildren<TextMeshProUGUI>();
            UiFactory.FitOneLine(firstLabel, 10f);
            first.onClick.AddListener(() => Pick(true));

            Button second = UiFactory.Button(card, "Second", "2  option", UiTheme.Violet.Translucent(0.16f), UiTheme.Violet, UiTheme.Ink, UiTheme.RadiusMedium);
            UiFactory.Place(second.GetComponent<RectTransform>(), new Vector2(0.5f, 0f), new Vector2(1f, 0f), new Vector2(6f, 28f), new Vector2(-28f, 78f));
            secondLabel = second.GetComponentInChildren<TextMeshProUGUI>();
            UiFactory.FitOneLine(secondLabel, 10f);
            second.onClick.AddListener(() => Pick(false));
        }

        public void Show(string title, string body, string first, string second, Action chooseFirst, Action chooseSecond, Action cancel = null)
        {
            titleLabel.text = title;
            bodyLabel.text = body ?? string.Empty;
            firstLabel.text = "1  " + first;
            secondLabel.text = "2  " + second;
            onFirst = chooseFirst;
            onSecond = chooseSecond;
            onCancel = cancel;
            backdrop.gameObject.SetActive(true);
            if (!open)
            {
                open = true;
                InputGate.Capture();
            }

            UiTween.Fade(group, 0f, 1f, 0.14f);
            UiTween.PopIn(card, 0.24f, 0.92f);
        }

        public void Close()
        {
            if (!open)
            {
                return;
            }

            open = false;
            backdrop.gameObject.SetActive(false);
            InputGate.Release();
            onFirst = onSecond = onCancel = null;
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
                Action cancel = onCancel;
                Close();
                cancel?.Invoke();
                return;
            }

            if (keyboard.digit1Key.wasPressedThisFrame || keyboard.yKey.wasPressedThisFrame)
            {
                Pick(true);
            }
            else if (keyboard.digit2Key.wasPressedThisFrame || keyboard.nKey.wasPressedThisFrame)
            {
                Pick(false);
            }
        }

        private void Pick(bool first)
        {
            Action chosen = first ? onFirst : onSecond;
            Close();
            chosen?.Invoke();
        }
    }
}
