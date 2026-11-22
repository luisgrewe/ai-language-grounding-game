using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace GroundingGame.UI
{
    /// <summary>Brief HUD proof that a bluff had no evidence behind it.</summary>
    public class ContradictionCard : MonoBehaviour
    {
        private RectTransform root;
        private CanvasGroup group;
        private TextMeshProUGUI label;
        private Coroutine hideRoutine;

        private void Awake()
        {
            Build();
            root.gameObject.SetActive(false);
        }

        private void Build()
        {
            Image panel = UiFactory.Graphic(transform, "Card", UiSprites.Fill(2), UiTheme.Red.Translucent(0.18f));
            root = panel.rectTransform;
            UiFactory.Place(root, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(-360f, -150f), new Vector2(360f, -78f));
            group = UiFactory.Group(panel.gameObject);

            Image border = UiFactory.Graphic(root, "Border", UiSprites.Fill(2), UiTheme.Red.Translucent(0.7f));
            UiFactory.Stretch(border.rectTransform);
            border.raycastTarget = false;
            var outline = border.gameObject.AddComponent<Outline>();
            outline.effectColor = UiTheme.Red;
            outline.effectDistance = new Vector2(1.5f, -1.5f);

            label = UiFactory.Label(root, "Text", string.Empty, UiTheme.SizeSmall, TextAlignmentOptions.Left, UiTheme.Ink, FontStyles.Normal, 0f, true);
            UiFactory.Place(label.rectTransform, Vector2.zero, Vector2.one, new Vector2(16f, 10f), new Vector2(-16f, -10f));
            UiFactory.FitWrapped(label, 10f);
        }

        public void Show(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return;
            }

            label.text = text;
            root.gameObject.SetActive(true);
            UiTween.Fade(group, 0f, 1f, 0.12f);
            if (hideRoutine != null)
            {
                StopCoroutine(hideRoutine);
            }

            hideRoutine = StartCoroutine(HideSoon());
        }

        private IEnumerator HideSoon()
        {
            yield return new WaitForSecondsRealtime(5.5f);
            UiTween.Fade(group, 1f, 0f, 0.2f);
            yield return new WaitForSecondsRealtime(0.22f);
            root.gameObject.SetActive(false);
            hideRoutine = null;
        }
    }
}
