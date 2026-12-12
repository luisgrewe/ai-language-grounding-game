using TMPro;
using UnityEngine;

namespace GroundingGame.UI
{
    /// <summary>
    /// The look: a neon trader terminal. Dark glass, cyan and amber light, bright thin borders, and
    /// type big enough to read at a glance while the market gets away from you.
    /// </summary>
    public static class UiTheme
    {
        private const char EllipsisCharacter = '\u2026';

        // --- Palette ------------------------------------------------------

        public static readonly Color Void = new Color32(0x07, 0x0B, 0x12, 0xFF);
        public static readonly Color Glass = new Color32(0x0B, 0x12, 0x1E, 0xE0);
        public static readonly Color GlassLight = new Color32(0x14, 0x1E, 0x2E, 0xE8);
        public static readonly Color GlassDeep = new Color32(0x05, 0x08, 0x0E, 0xF2);

        public static readonly Color Cyan = new Color32(0x4F, 0xE3, 0xFF, 0xFF);
        public static readonly Color Amber = new Color32(0xFF, 0xB6, 0x48, 0xFF);
        public static readonly Color Pink = new Color32(0xFF, 0x5F, 0xA2, 0xFF);
        public static readonly Color Green = new Color32(0x5B, 0xF0, 0xA0, 0xFF);
        public static readonly Color Red = new Color32(0xFF, 0x5B, 0x5B, 0xFF);
        public static readonly Color Violet = new Color32(0xA9, 0x8B, 0xFF, 0xFF);

        public static readonly Color Ink = new Color32(0xEA, 0xF4, 0xFF, 0xFF);
        public static readonly Color Dim = new Color32(0x8F, 0xA3, 0xBA, 0xFF);
        public static readonly Color Faint = new Color32(0x55, 0x66, 0x7A, 0xFF);

        // --- Metrics ------------------------------------------------------

        public const int RadiusLarge = 26;
        public const int RadiusMedium = 18;
        public const int RadiusSmall = 12;

        public const int SizeDisplay = 54;
        public const int SizeTitle = 30;
        public const int SizeHeading = 22;
        public const int SizeBody = 18;
        public const int SizeSmall = 15;
        public const int SizeTiny = 13;

        // --- Type ---------------------------------------------------------

        private static TMP_FontAsset cachedFont;

        /// <summary>
        /// Preferred display families, generated into a signed distance field at runtime so the type
        /// stays crisp at any size. Only families the host actually has installed are attempted;
        /// anything else falls back to the face TMP shipped with.
        /// </summary>
        private static readonly string[] PreferredFamilies =
        {
            "Avenir Next",
            "Futura",
            "Helvetica Neue",
            "Inter",
            "Segoe UI",
            "Roboto"
        };

        public static TMP_FontAsset Font
        {
            get
            {
                if (cachedFont != null)
                {
                    return cachedFont;
                }

                string[] installed = UnityEngine.Font.GetOSInstalledFontNames();

                for (int i = 0; i < PreferredFamilies.Length; i++)
                {
                    if (!IsInstalled(installed, PreferredFamilies[i]))
                    {
                        continue;
                    }

                    cachedFont = TryCreateFamily(PreferredFamilies[i]);
                    if (cachedFont != null)
                    {
                        return cachedFont;
                    }
                }

                cachedFont = WithEllipsis(DefaultAsset());
                if (cachedFont != null)
                {
                    return cachedFont;
                }

                UnityEngine.Font builtin = Resources.GetBuiltinResource<UnityEngine.Font>("LegacyRuntime.ttf");
                if (builtin != null)
                {
                    cachedFont = WithEllipsis(TMP_FontAsset.CreateFontAsset(builtin));
                }

                return cachedFont;
            }
        }

        private static bool IsInstalled(string[] installed, string family)
        {
            if (installed == null)
            {
                return false;
            }

            for (int i = 0; i < installed.Length; i++)
            {
                if (string.Equals(installed[i], family, System.StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }

        private static TMP_FontAsset TryCreateFamily(string family)
        {
            try
            {
                return WithEllipsis(TMP_FontAsset.CreateFontAsset(family, "Regular", 90));
            }
            catch
            {
                return null;
            }
        }

        private static TMP_FontAsset WithEllipsis(TMP_FontAsset font)
        {
            if (font == null)
            {
                return null;
            }

            if (font.HasCharacter(EllipsisCharacter))
            {
                return font;
            }

            if (font.atlasPopulationMode != AtlasPopulationMode.Static &&
                font.TryAddCharacters(EllipsisCharacter.ToString(), out string missingCharacters) &&
                string.IsNullOrEmpty(missingCharacters) &&
                font.HasCharacter(EllipsisCharacter))
            {
                return font;
            }

            Debug.LogWarning("UI font [" + font.name + "] does not contain the ellipsis glyph and cannot be used.", font);
            return null;
        }

        /// <summary>
        /// Reading TMP_Settings throws rather than returning null when the essential resources were
        /// never imported, which is the state a freshly cloned project is in.
        /// </summary>
        private static TMP_FontAsset DefaultAsset()
        {
            try
            {
                return TMP_Settings.defaultFontAsset;
            }
            catch
            {
                return null;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetOnPlay()
        {
            cachedFont = null;
        }

        // --- Helpers ------------------------------------------------------

        public static Color Translucent(this Color color, float alpha)
        {
            return new Color(color.r, color.g, color.b, alpha);
        }

        /// <summary>Red through amber to green, for patience bars and reputation.</summary>
        public static Color Gauge(float fraction)
        {
            fraction = Mathf.Clamp01(fraction);
            return fraction < 0.5f
                ? Color.Lerp(Red, Amber, fraction * 2f)
                : Color.Lerp(Amber, Green, (fraction - 0.5f) * 2f);
        }
    }
}
