using System;
using GroundingGame.Companion;
using GroundingGame.Core;
using GroundingGame.Persistence;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace GroundingGame.UI
{
    /// <summary>
    /// Pause, plus the two options that matter for running the project's evaluation protocol:
    /// wiping a profile outright, and starting a shift with an empty-headed alien while keeping
    /// progression, which reproduces the "memory resets each session" behaviour from the report.
    /// </summary>
    public class PauseMenu : MonoBehaviour
    {
        private GameContext ctx;

        private RectTransform backdrop;
        private CanvasGroup group;
        private RectTransform card;
        private TextMeshProUGUI profileLabel;
        private TextMeshProUGUI freshLabel;
        private Image freshChip;
        private TextMeshProUGUI flavourLabel;
        private Image flavourChip;
        private TextMeshProUGUI translatorLabel;
        private Image translatorChip;
        private TextMeshProUGUI flagsLabel;

        private bool open;
        private float resumeTimeScale;

        public bool IsOpen { get { return open; } }

        public event Action VocabularyRequested;

        public event Action NewGameRequested;

        private void Awake()
        {
            Build();
            backdrop.gameObject.SetActive(false);
        }

        public void Initialize(GameContext context)
        {
            ctx = context;
            RefreshLabels();
        }

        private void Build()
        {
            Image shade = UiFactory.Graphic(transform, "Backdrop", UiSprites.Fill(2), new Color(0.01f, 0.02f, 0.04f, 0.8f));
            backdrop = shade.rectTransform;
            UiFactory.Stretch(backdrop);
            shade.raycastTarget = true;
            group = UiFactory.Group(shade.gameObject);

            card = UiFactory.Card(
                backdrop,
                "Card",
                UiTheme.RadiusLarge,
                UiTheme.Glass,
                UiTheme.Cyan.Translucent(0.6f),
                UiTheme.Cyan.Translucent(0.2f),
                30f);

            UiFactory.Place(card, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-280f, -350f), new Vector2(280f, 350f));

            UiFactory.Place(
                UiFactory.Eyebrow(card, "Eyebrow", "stall 7", UiTheme.Cyan).rectTransform,
                new Vector2(0f, 1f),
                new Vector2(1f, 1f),
                new Vector2(32f, -42f),
                new Vector2(-32f, -22f));

            TextMeshProUGUI title = UiFactory.Label(card, "Title", "Paused", UiTheme.SizeTitle, TextAlignmentOptions.TopLeft, UiTheme.Ink, FontStyles.Bold, 0f, false);
            UiFactory.Place(title.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(32f, -88f), new Vector2(-32f, -46f));

            profileLabel = UiFactory.Label(card, "Profile", string.Empty, UiTheme.SizeSmall, TextAlignmentOptions.TopLeft, UiTheme.Dim);
            UiFactory.Place(profileLabel.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(32f, -150f), new Vector2(-32f, -92f));

            Button resume = UiFactory.Button(card, "Resume", "resume shift", UiTheme.Cyan.Translucent(0.16f), UiTheme.Cyan, UiTheme.Ink, UiTheme.RadiusMedium);
            UiFactory.Place(resume.GetComponent<RectTransform>(), new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(32f, -214f), new Vector2(-32f, -162f));
            resume.onClick.AddListener(Close);

            Button vocab = UiFactory.Button(card, "Vocabulary", "what it believes", UiTheme.Ink.Translucent(0.07f), UiTheme.Ink.Translucent(0.3f), UiTheme.Ink, UiTheme.RadiusMedium);
            UiFactory.Place(vocab.GetComponent<RectTransform>(), new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(32f, -272f), new Vector2(-32f, -220f));
            vocab.onClick.AddListener(() =>
            {
                Close();

                if (VocabularyRequested != null)
                {
                    VocabularyRequested();
                }
            });

            // Fresh-memory toggle, presented as a chip so its state is readable at a glance.
            freshChip = UiFactory.Graphic(card, "FreshChip", UiSprites.Fill(UiTheme.RadiusMedium), UiTheme.Violet.Translucent(0.12f));
            UiFactory.Place(freshChip.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(32f, -352f), new Vector2(-32f, -284f));
            freshChip.raycastTarget = true;

            var freshButton = freshChip.gameObject.AddComponent<Button>();
            freshButton.targetGraphic = freshChip;
            freshButton.onClick.AddListener(ToggleFreshMemory);

            freshLabel = UiFactory.Label(freshChip.transform, "Label", string.Empty, UiTheme.SizeSmall, TextAlignmentOptions.Center, UiTheme.Violet, FontStyles.Bold, 1f);
            UiFactory.Stretch(freshLabel.rectTransform, 12f);

            flavourChip = UiFactory.Graphic(card, "FlavourChip", UiSprites.Fill(UiTheme.RadiusMedium), UiTheme.Amber.Translucent(0.12f));
            UiFactory.Place(flavourChip.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(32f, -416f), new Vector2(-32f, -362f));
            flavourChip.raycastTarget = true;

            var flavourButton = flavourChip.gameObject.AddComponent<Button>();
            flavourButton.targetGraphic = flavourChip;
            flavourButton.onClick.AddListener(ToggleFlavour);

            flavourLabel = UiFactory.Label(flavourChip.transform, "Label", string.Empty, UiTheme.SizeSmall, TextAlignmentOptions.Center, UiTheme.Amber, FontStyles.Bold, 1f);
            UiFactory.Stretch(flavourLabel.rectTransform, 12f);
            UiFactory.FitOneLine(flavourLabel, 10f);

            translatorChip = UiFactory.Graphic(card, "TranslatorChip", UiSprites.Fill(UiTheme.RadiusMedium), UiTheme.Cyan.Translucent(0.12f));
            UiFactory.Place(translatorChip.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(32f, -468f), new Vector2(-32f, -422f));
            translatorChip.raycastTarget = true;

            var translatorButton = translatorChip.gameObject.AddComponent<Button>();
            translatorButton.targetGraphic = translatorChip;
            translatorButton.onClick.AddListener(ToggleTranslator);

            translatorLabel = UiFactory.Label(translatorChip.transform, "Label", string.Empty, UiTheme.SizeSmall, TextAlignmentOptions.Center, UiTheme.Cyan, FontStyles.Bold, 1f);
            UiFactory.Stretch(translatorLabel.rectTransform, 12f);
            UiFactory.FitOneLine(translatorLabel, 10f);

            flagsLabel = UiFactory.Label(card, "Flags", string.Empty, UiTheme.SizeTiny, TextAlignmentOptions.TopLeft, UiTheme.Faint);
            UiFactory.Place(flagsLabel.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(32f, -542f), new Vector2(-32f, -474f));
            UiFactory.FitWrapped(flagsLabel, 9f);

            Button newGame = UiFactory.Button(card, "NewGame", "wipe profile", UiTheme.Red.Translucent(0.14f), UiTheme.Red.Translucent(0.7f), UiTheme.Ink, UiTheme.RadiusMedium);
            UiFactory.Place(newGame.GetComponent<RectTransform>(), new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(32f, 90f), new Vector2(-32f, 142f));
            newGame.onClick.AddListener(OnNewGame);

            TextMeshProUGUI hint = UiFactory.Label(
                card,
                "Hint",
                "WASD move    E teach    T word blocks    F2 type    R correct\nTab beliefs    F3 its mind    Left click pick up / hand over    Esc pause",
                UiTheme.SizeTiny,
                TextAlignmentOptions.Center,
                UiTheme.Faint);

            UiFactory.Place(hint.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(32f, 26f), new Vector2(-32f, 80f));
            UiFactory.FitWrapped(hint, 9f);
            UiFactory.FitWrapped(profileLabel, 10f);
        }

        private void Update()
        {
            Keyboard keyboard = Keyboard.current;
            if (keyboard == null || !keyboard.escapeKey.wasPressedThisFrame)
            {
                return;
            }

            if (open)
            {
                Close();
                return;
            }

            // Escape belongs to the open prompt or the pending correction first.
            bool claimedElsewhere = InputGate.UiCaptured || ctx?.Verdict?.HasPending == true ||
                ctx?.Instruct?.IsInterpreting == true || ctx?.Care?.IsThinking == true;
            if (!claimedElsewhere)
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
            resumeTimeScale = Time.timeScale;
            Time.timeScale = 0f;
            InputGate.Capture();
            RefreshLabels();

            backdrop.gameObject.SetActive(true);
            UiTween.Fade(group, 0f, 1f, 0.16f);
            UiTween.PopIn(card, 0.28f, 0.92f);
        }

        public void Close()
        {
            if (!open)
            {
                return;
            }

            open = false;
            Time.timeScale = resumeTimeScale;
            InputGate.Release();
            backdrop.gameObject.SetActive(false);

            if (ctx != null && ctx.Save != null)
            {
                ctx.Save.SaveNow();
            }
        }

        private void ToggleFreshMemory()
        {
            ctx.Profile.freshMemoryNextSession = !ctx.Profile.freshMemoryNextSession;
            ctx.Save.MarkDirty();
            RefreshLabels();
            UiTween.Punch(freshChip.transform, 1.06f, 0.18f);
        }

        private void ToggleFlavour()
        {
            FeatureFlags.SetFlavour(!FeatureFlags.Flavour);
            RefreshLabels();
            UiTween.Punch(flavourChip.transform, 1.06f, 0.18f);
        }

        private void ToggleTranslator()
        {
            EarthTranslator.PlayerWantsIt = !EarthTranslator.PlayerWantsIt;
            RefreshLabels();
            UiTween.Punch(translatorChip.transform, 1.06f, 0.18f);
        }

        public RectTransform Card { get { return card; } }

        public TextMeshProUGUI FlavourLabel { get { return flavourLabel; } }

        public TextMeshProUGUI TranslatorLabel { get { return translatorLabel; } }

        public TextMeshProUGUI FlagsLabel { get { return flagsLabel; } }

        private void RefreshLabels()
        {
            if (translatorLabel != null)
            {
                int shift = ctx != null && ctx.Profile != null ? ctx.Profile.shiftNumber : 1;
                bool forced = EarthTranslator.Forced(shift);
                bool on = EarthTranslator.ShownIn(shift);
                translatorLabel.text = forced
                    ? "Earth translator under its words  [always on in shifts 1-2]"
                    : on ? "Earth translator under its words  [ON]" : "Earth translator under its words  [OFF]";

                translatorLabel.color = on ? UiTheme.Cyan : UiTheme.Dim;
                translatorChip.color = (on ? UiTheme.Cyan : UiTheme.Ink).Translucent(0.1f);
            }

            if (flavourLabel != null)
            {
                bool on = FeatureFlags.Flavour;
                bool offline = on && ctx != null && ctx.Flavour != null && !ctx.Flavour.Active;
                flavourLabel.text = !on
                    ? "alien's lines: canned  [OFF]"
                    : offline
                        ? "alien's lines: written by the local model  [ON, model not ready]"
                        : "alien's lines: written by the local model  [ON]";

                flavourLabel.color = on ? UiTheme.Amber : UiTheme.Dim;
                flavourChip.color = (on ? UiTheme.Amber : UiTheme.Ink).Translucent(0.1f);
                flagsLabel.text = FeatureFlags.Snapshot().Describe() +
                                  "\nSwitching during a shift is noted in that shift's record.";
            }

            if (freshLabel != null)
            {
                bool fresh = ctx?.Profile != null && ctx.Profile.freshMemoryNextSession;
                freshLabel.text = fresh
                    ? "next session: alien starts with no words  [ON]"
                    : "next session: alien keeps what it learned  [OFF]";

                freshLabel.color = fresh ? UiTheme.Violet : UiTheme.Dim;
                freshChip.color = (fresh ? UiTheme.Violet : UiTheme.Ink).Translucent(0.1f);
            }

            if (profileLabel == null || ctx == null || ctx.Profile == null)
            {
                return;
            }

            PlayerProfile profile = ctx.Profile;
            profileLabel.text = string.Format(
                "Shift {0}  ·  {1} cr banked  ·  {2} shifts worked\nYour assistant knows {3} word{4}. Saved automatically.",
                profile.shiftNumber,
                profile.credits,
                profile.shiftsCompleted,
                ctx.Knowledge != null ? ctx.Knowledge.Count : 0,
                ctx.Knowledge != null && ctx.Knowledge.Count == 1 ? string.Empty : "s");
        }

        private void OnNewGame()
        {
            if (NewGameRequested != null)
            {
                NewGameRequested();
            }

            Close();
        }
    }
}
