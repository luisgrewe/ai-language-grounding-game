using System;
using System.Collections.Generic;
using GroundingGame.Core;
using GroundingGame.Voice;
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
        private Action onSwitchMode;
        private bool open;
        private RectTransform choices;
        private readonly List<Action> cycleChoice = new List<Action>();
        private Action onStructuredConfirm;
        private WhisperClient whisper;
        private Func<bool> voiceEnabled;
        private bool voiceArmed;
        private float voiceHoldStarted;
        private const float VoiceArmSeconds = 0.28f;

        public string SelectedTarget { get; private set; }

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
            UiFactory.FitOneLine(titleLabel, UiTheme.SizeHeading);
            UiFactory.FitWrapped(subtitleLabel, 11f);

            field = UiFactory.Field(card, "Field", "type a word...");
            UiFactory.Place(
                field.GetComponent<RectTransform>(),
                new Vector2(0f, 0f),
                new Vector2(1f, 0f),
                new Vector2(32f, 58f),
                new Vector2(-32f, 118f));

            hintLabel = UiFactory.Label(card, "Hint", string.Empty, UiTheme.SizeTiny, TextAlignmentOptions.BottomLeft, UiTheme.Faint, FontStyles.Normal, 3f, false);
            UiFactory.Place(hintLabel.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(32f, 24f), new Vector2(-32f, 48f));
            UiFactory.FitOneLine(hintLabel, 9f);
        }

        public RectTransform Card { get { return card; } }

        public TextMeshProUGUI TitleLabel { get { return titleLabel; } }

        public TextMeshProUGUI SubtitleLabel { get { return subtitleLabel; } }

        public TextMeshProUGUI HintLabel { get { return hintLabel; } }

        public TMP_InputField Field { get { return field; } }

        /// <summary>Hold V while the free-text order box is open to dictate into it.</summary>
        public void BindVoice(WhisperClient client, Func<bool> enabled)
        {
            if (whisper != null)
            {
                whisper.Transcribed -= OnVoiceTranscript;
                whisper.Failed -= OnVoiceFailed;
            }

            whisper = client;
            voiceEnabled = enabled;
            if (whisper != null)
            {
                whisper.Transcribed += OnVoiceTranscript;
                whisper.Failed += OnVoiceFailed;
            }
        }

        private void OnDestroy()
        {
            if (whisper == null)
            {
                return;
            }

            whisper.Transcribed -= OnVoiceTranscript;
            whisper.Failed -= OnVoiceFailed;
        }

        private void OnVoiceTranscript(string text)
        {
            if (!open || field == null || string.IsNullOrEmpty(text))
            {
                return;
            }

            field.text = text.Trim();
            field.caretPosition = field.text.Length;
            hintLabel.text = "voice → edit if needed, then ENTER";
            field.ActivateInputField();
            field.Select();
        }

        private void OnVoiceFailed(string error)
        {
            if (!open || hintLabel == null)
            {
                return;
            }

            hintLabel.text = string.IsNullOrEmpty(error)
                ? "voice failed — type instead, then ENTER"
                : "voice failed (" + error + ") — type, then ENTER";
            if (field != null)
            {
                field.ActivateInputField();
                field.Select();
            }
        }

        public void Prefill(string text)
        {
            if (field != null)
            {
                field.text = text ?? string.Empty;
            }
        }

        /// <summary>The labels of the choice buttons currently shown, for layout checks.</summary>
        public List<TextMeshProUGUI> ChoiceLabels
        {
            get
            {
                var labels = new List<TextMeshProUGUI>();
                if (choices != null && choices.gameObject.activeSelf)
                {
                    foreach (TextMeshProUGUI label in choices.GetComponentsInChildren<TextMeshProUGUI>())
                    {
                        labels.Add(label);
                    }
                }

                return labels;
            }
        }

        public void Open(
            string eyebrow,
            string title,
            string subtitle,
            string placeholder,
            Color accent,
            Action<string> confirm,
            Action cancel,
            Action switchToChoices = null)
        {
            // Reopening a live panel would keep the previous mode's buttons and Enter action.
            if (open)
            {
                CloseImmediate(true);
            }

            onConfirm = confirm;
            onCancel = cancel;
            onSwitchMode = switchToChoices;

            eyebrowLabel.text = eyebrow.ToUpperInvariant();
            eyebrowLabel.color = accent;
            border.color = accent;
            glow.color = accent.Translucent(0.3f);

            titleLabel.text = title;
            subtitleLabel.text = subtitle;
            bool showVoiceHint = voiceEnabled != null && voiceEnabled() && whisper != null;
            if (switchToChoices == null)
            {
                hintLabel.text = showVoiceHint
                    ? "ENTER  confirm        hold V  talk        ESC  cancel"
                    : "ENTER  confirm        ESC  cancel";
            }
            else
            {
                hintLabel.text = showVoiceHint
                    ? "ENTER  send        hold V  talk        F2  choices        ESC  cancel"
                    : "ENTER  send        F2  use choices        ESC  cancel";
            }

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

        public void OpenChoices(string subtitle, string[][] options, int[] indices, Action<int[]> confirm, Action cancel,
            Action switchToText = null)
        {
            Open("give an order", "Build an instruction", subtitle, "", UiTheme.Amber, null, cancel);
            onSwitchMode = switchToText;
            field.DeactivateInputField();
            field.gameObject.SetActive(false);
            hintLabel.text = switchToText == null
                ? "1–3  change choices        ENTER  send        ESC  cancel"
                : "1–3  change choices        ENTER  send        F2  type it        ESC  cancel";

            if (choices == null)
            {
                var container = new GameObject("Instruction choices", typeof(RectTransform));
                choices = container.GetComponent<RectTransform>();
                choices.SetParent(card, false);
                UiFactory.Place(choices, new Vector2(0f, 0f), new Vector2(1f, 0f),
                    new Vector2(32f, 58f), new Vector2(-32f, 118f));
            }

            choices.gameObject.SetActive(true);
            SelectedTarget = options[0][indices[0]];
            for (int i = 0; i < options.Length; i++)
            {
                int row = i;
                var button = UiFactory.Button(choices, "Choice " + (i + 1), options[i][indices[i]],
                    UiTheme.Glass, UiTheme.Amber, UiTheme.Ink);
                UiFactory.Place((RectTransform)button.transform,
                    new Vector2((float)i / options.Length, 0f),
                    new Vector2((float)(i + 1) / options.Length, 1f),
                    new Vector2(3f, 0f), new Vector2(-3f, 0f));
                var label = button.GetComponentInChildren<TextMeshProUGUI>();
                UiFactory.Stretch(label.rectTransform, 8f);
                UiFactory.FitOneLine(label, 9f);
                Action cycle = () =>
                {
                    indices[row] = (indices[row] + 1) % options[row].Length;
                    label.text = options[row][indices[row]];
                    if (row == 0) SelectedTarget = label.text;
                };
                cycleChoice.Add(cycle);
                button.onClick.AddListener(() => cycle());
            }

            onStructuredConfirm = () => confirm(indices);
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

            if (onSwitchMode != null && keyboard.f2Key.wasPressedThisFrame)
            {
                Action switchMode = onSwitchMode;
                CloseImmediate(true);
                switchMode();
                return;
            }

            if (cycleChoice.Count == 3)
            {
                if (keyboard.digit1Key.wasPressedThisFrame) cycleChoice[0]();
                if (keyboard.digit2Key.wasPressedThisFrame) cycleChoice[1]();
                if (keyboard.digit3Key.wasPressedThisFrame) cycleChoice[2]();
            }

            if (keyboard.enterKey.wasPressedThisFrame || keyboard.numpadEnterKey.wasPressedThisFrame)
            {
                Confirm();
                return;
            }

            bool voiceOn = voiceEnabled != null && voiceEnabled() && whisper != null && onConfirm != null &&
                           (choices == null || !choices.gameObject.activeSelf);
            if (voiceOn && keyboard.vKey.isPressed)
            {
                // Delay arming so typing words with a "v" (deliver, move, …) does not start the mic.
                if (!voiceArmed)
                {
                    if (voiceHoldStarted <= 0f)
                    {
                        voiceHoldStarted = Time.unscaledTime;
                    }
                    else if (Time.unscaledTime - voiceHoldStarted >= VoiceArmSeconds)
                    {
                        voiceArmed = true;
                        if (field != null)
                        {
                            field.text = (field.text ?? string.Empty).TrimEnd('v', 'V');
                            field.DeactivateInputField();
                        }

                        hintLabel.text = "listening… release V";
                        whisper.BeginHold();
                    }
                }
            }
            else
            {
                voiceHoldStarted = 0f;
                if (voiceArmed)
                {
                    voiceArmed = false;
                    hintLabel.text = "transcribing…";
                    whisper.EndHold();
                }
            }
        }

        private void Confirm()
        {
            if (onStructuredConfirm != null)
            {
                Action confirm = onStructuredConfirm;
                CloseImmediate(true);
                confirm();
                return;
            }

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
            if (voiceArmed && whisper != null)
            {
                voiceArmed = false;
                whisper.CancelHold();
            }

            voiceHoldStarted = 0f;

            if (backdropRect != null)
            {
                backdropRect.gameObject.SetActive(false);
            }

            if (field != null)
            {
                field.DeactivateInputField();
            }

            if (choices != null)
            {
                choices.gameObject.SetActive(false);
                foreach (Transform child in choices)
                {
                    child.gameObject.SetActive(false);
                    Destroy(child.gameObject);
                }

                field.gameObject.SetActive(true);
            }

            cycleChoice.Clear();
            SelectedTarget = null;
            onStructuredConfirm = null;
            onConfirm = null;
            onCancel = null;
            onSwitchMode = null;

            if (open && releaseGate)
            {
                InputGate.Release();
            }

            open = false;
        }
    }
}
