using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace GroundingGame.UI
{
    /// <summary>
    /// Builds the HUD from code so panels construct themselves and the scene builder never has to
    /// author a UI hierarchy field by field. Everything is TextMeshPro over procedurally generated
    /// rounded sprites, so the result is crisp at any resolution with no imported art.
    /// </summary>
    public static class UiFactory
    {
        public static GameObject Node(Transform parent, string name)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            return go;
        }

        public static RectTransform Place(RectTransform rect, Vector2 anchorMin, Vector2 anchorMax, Vector2 offsetMin, Vector2 offsetMax)
        {
            rect.anchorMin = anchorMin;
            rect.anchorMax = anchorMax;
            rect.offsetMin = offsetMin;
            rect.offsetMax = offsetMax;
            return rect;
        }

        public static RectTransform Stretch(RectTransform rect, float padding = 0f)
        {
            return Place(rect, Vector2.zero, Vector2.one, new Vector2(padding, padding), new Vector2(-padding, -padding));
        }

        /// <summary>Anchors a fixed-size box to a corner or edge of its parent.</summary>
        public static RectTransform Pin(RectTransform rect, Vector2 anchor, Vector2 size, Vector2 margin)
        {
            rect.anchorMin = anchor;
            rect.anchorMax = anchor;
            rect.pivot = anchor;
            rect.sizeDelta = size;

            float x = margin.x * (anchor.x > 0.5f ? -1f : 1f);
            float y = margin.y * (anchor.y > 0.5f ? -1f : 1f);
            rect.anchoredPosition = new Vector2(x, y);

            return rect;
        }

        public static Image Graphic(Transform parent, string name, Sprite sprite, Color color, bool sliced = true)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            go.transform.SetParent(parent, false);

            var image = go.GetComponent<Image>();
            image.sprite = sprite;
            image.color = color;
            image.type = sliced ? Image.Type.Sliced : Image.Type.Simple;
            image.raycastTarget = false;

            return image;
        }

        /// <summary>
        /// A glass panel: soft outer glow, dark translucent body, bright hairline border. Content
        /// added to the returned transform draws on top of all three layers.
        /// </summary>
        public static RectTransform Card(
            Transform parent,
            string name,
            int radius,
            Color fill,
            Color border,
            Color glow,
            float glowSpread = 20f)
        {
            GameObject root = Node(parent, name);
            var rect = root.GetComponent<RectTransform>();

            if (glow.a > 0.001f)
            {
                Image glowImage = Graphic(root.transform, "Glow", UiSprites.Glow(radius, Mathf.RoundToInt(glowSpread)), glow);
                Stretch(glowImage.rectTransform, -glowSpread);
            }

            Image fillImage = Graphic(root.transform, "Fill", UiSprites.Fill(radius), fill);
            Stretch(fillImage.rectTransform);

            if (border.a > 0.001f)
            {
                Image borderImage = Graphic(root.transform, "Border", UiSprites.Outline(radius, 2), border);
                Stretch(borderImage.rectTransform);
            }

            return rect;
        }

        public static TextMeshProUGUI Label(
            Transform parent,
            string name,
            string content,
            int size,
            TextAlignmentOptions alignment,
            Color color,
            FontStyles style = FontStyles.Normal,
            float letterSpacing = 0f,
            bool wrap = true)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);

            var text = go.GetComponent<TextMeshProUGUI>();
            text.font = UiTheme.Font;
            text.fontSize = size;
            text.alignment = alignment;
            text.color = color;
            text.fontStyle = style;
            text.characterSpacing = letterSpacing;
            text.textWrappingMode = wrap ? TextWrappingModes.Normal : TextWrappingModes.NoWrap;
            text.overflowMode = TextOverflowModes.Overflow;
            text.raycastTarget = false;
            text.text = content;

            return text;
        }

        /// <summary>
        /// Keeps a label inside its rect whatever it is given: one line, shrinking down to
        /// <paramref name="minSize"/>, then cut with an ellipsis.
        /// </summary>
        public static TextMeshProUGUI FitOneLine(TextMeshProUGUI text, float minSize)
        {
            text.textWrappingMode = TextWrappingModes.NoWrap;
            text.enableAutoSizing = true;
            text.fontSizeMax = text.fontSize;
            text.fontSizeMin = Mathf.Min(minSize, text.fontSize);
            text.overflowMode = TextOverflowModes.Ellipsis;
            return text;
        }

        /// <summary>Wrapped text that shrinks to <paramref name="minSize"/> and is then cut, never spilling out of its rect.</summary>
        public static TextMeshProUGUI FitWrapped(TextMeshProUGUI text, float minSize)
        {
            text.textWrappingMode = TextWrappingModes.Normal;
            text.enableAutoSizing = true;
            text.fontSizeMax = text.fontSize;
            text.fontSizeMin = Mathf.Min(minSize, text.fontSize);
            text.overflowMode = TextOverflowModes.Ellipsis;
            return text;
        }

        /// <summary>A small all-caps label with wide tracking, used for section headers.</summary>
        public static TextMeshProUGUI Eyebrow(Transform parent, string name, string content, Color color)
        {
            return Label(
                parent,
                name,
                content.ToUpperInvariant(),
                UiTheme.SizeTiny,
                TextAlignmentOptions.TopLeft,
                color,
                FontStyles.Bold,
                9f,
                false);
        }

        public static Button Button(
            Transform parent,
            string name,
            string label,
            Color fill,
            Color border,
            Color textColor,
            int radius = UiTheme.RadiusSmall)
        {
            RectTransform card = Card(parent, name, radius, fill, border, border.Translucent(0.25f), 14f);

            var hit = card.gameObject.AddComponent<Image>();
            hit.sprite = UiSprites.Fill(radius);
            hit.type = Image.Type.Sliced;
            hit.color = new Color(1f, 1f, 1f, 0f);
            hit.raycastTarget = true;

            var button = card.gameObject.AddComponent<Button>();
            button.targetGraphic = hit;

            ColorBlock colors = button.colors;
            colors.normalColor = new Color(1f, 1f, 1f, 0f);
            colors.highlightedColor = new Color(1f, 1f, 1f, 0.10f);
            colors.pressedColor = new Color(1f, 1f, 1f, 0.2f);
            colors.selectedColor = new Color(1f, 1f, 1f, 0.05f);
            colors.fadeDuration = 0.08f;
            button.colors = colors;

            TextMeshProUGUI text = Label(
                card,
                "Label",
                label.ToUpperInvariant(),
                UiTheme.SizeSmall,
                TextAlignmentOptions.Center,
                textColor,
                FontStyles.Bold,
                6f,
                false);

            Stretch(text.rectTransform);

            return button;
        }

        public static TMP_InputField Field(Transform parent, string name, string placeholder, int size = UiTheme.SizeTitle)
        {
            RectTransform card = Card(
                parent,
                name,
                UiTheme.RadiusSmall,
                new Color32(0x0A, 0x14, 0x20, 0xFF),
                UiTheme.Cyan.Translucent(0.55f),
                UiTheme.Cyan.Translucent(0.22f),
                16f);

            var hit = card.gameObject.AddComponent<Image>();
            hit.sprite = UiSprites.Fill(UiTheme.RadiusSmall);
            hit.type = Image.Type.Sliced;
            hit.color = new Color(1f, 1f, 1f, 0f);
            hit.raycastTarget = true;

            GameObject viewport = Node(card, "TextArea");
            RectTransform viewportRect = Place(
                viewport.GetComponent<RectTransform>(),
                Vector2.zero,
                Vector2.one,
                new Vector2(18f, 6f),
                new Vector2(-18f, -6f));

            viewport.AddComponent<RectMask2D>();

            TextMeshProUGUI text = Label(viewport.transform, "Text", string.Empty, size, TextAlignmentOptions.Left, UiTheme.Ink, FontStyles.Bold, 0f, false);
            Stretch(text.rectTransform);

            TextMeshProUGUI hint = Label(viewport.transform, "Placeholder", placeholder, size, TextAlignmentOptions.Left, UiTheme.Faint, FontStyles.Italic, 0f, false);
            Stretch(hint.rectTransform);

            var field = card.gameObject.AddComponent<TMP_InputField>();
            field.textViewport = viewportRect;
            field.textComponent = text;
            field.placeholder = hint;
            field.targetGraphic = hit;
            field.characterLimit = 28;
            field.lineType = TMP_InputField.LineType.SingleLine;
            field.caretWidth = 3;
            field.customCaretColor = true;
            field.caretColor = UiTheme.Cyan;
            field.selectionColor = UiTheme.Cyan.Translucent(0.3f);
            field.restoreOriginalTextOnEscape = false;

            return field;
        }

        /// <summary>Rounded progress bar. Drive the returned image's fillAmount.</summary>
        public static Image Bar(Transform parent, string name, Color fill, int radius = 6)
        {
            Image track = Graphic(parent, name, UiSprites.Fill(radius), new Color(1f, 1f, 1f, 0.09f));

            Image bar = Graphic(track.transform, "Fill", UiSprites.Fill(radius), fill);
            Stretch(bar.rectTransform);
            bar.type = Image.Type.Filled;
            bar.fillMethod = Image.FillMethod.Horizontal;
            bar.fillOrigin = (int)Image.OriginHorizontal.Left;
            bar.fillAmount = 1f;

            return bar;
        }

        public static VerticalLayoutGroup Column(Transform parent, string name, float spacing, RectOffset padding = null)
        {
            GameObject go = Node(parent, name);
            var group = go.AddComponent<VerticalLayoutGroup>();
            group.spacing = spacing;
            group.padding = padding ?? new RectOffset(0, 0, 0, 0);
            group.childControlHeight = true;
            group.childControlWidth = true;
            group.childForceExpandHeight = false;
            group.childForceExpandWidth = true;
            group.childAlignment = TextAnchor.UpperLeft;
            return group;
        }

        public static HorizontalLayoutGroup Row(Transform parent, string name, float spacing, RectOffset padding = null)
        {
            GameObject go = Node(parent, name);
            var group = go.AddComponent<HorizontalLayoutGroup>();
            group.spacing = spacing;
            group.padding = padding ?? new RectOffset(0, 0, 0, 0);
            group.childControlHeight = true;
            group.childControlWidth = true;
            group.childForceExpandHeight = true;
            group.childForceExpandWidth = true;
            group.childAlignment = TextAnchor.MiddleLeft;
            return group;
        }

        public static LayoutElement SizeHint(GameObject go, float height, float width = -1f)
        {
            var element = go.GetComponent<LayoutElement>();
            if (element == null)
            {
                element = go.AddComponent<LayoutElement>();
            }

            element.minHeight = height;
            element.preferredHeight = height;

            if (width > 0f)
            {
                element.minWidth = width;
                element.preferredWidth = width;
            }

            return element;
        }

        public static CanvasGroup Group(GameObject go)
        {
            var group = go.GetComponent<CanvasGroup>();
            if (group == null)
            {
                group = go.AddComponent<CanvasGroup>();
            }

            return group;
        }
    }
}
