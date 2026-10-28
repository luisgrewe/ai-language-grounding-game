using System.Collections.Generic;
using UnityEngine;

namespace GroundingGame.UI
{
    /// <summary>
    /// Procedurally generated UI sprites. Rounded glass panels, neon outlines and soft glows are
    /// what separate a HUD from a stack of grey rectangles, and generating them in code keeps the
    /// project free of imported texture assets.
    ///
    /// Everything is white so it can be tinted per use through <see cref="UnityEngine.UI.Image"/>,
    /// and sliced so one texture scales to any panel size without distortion.
    /// </summary>
    public static class UiSprites
    {
        private static readonly Dictionary<string, Sprite> Cache = new Dictionary<string, Sprite>();

        /// <summary>Solid rounded rectangle for panel bodies.</summary>
        public static Sprite Fill(int radius = 22)
        {
            string key = "fill:" + radius;
            Sprite cached;
            if (Cache.TryGetValue(key, out cached) && cached != null)
            {
                return cached;
            }

            int size = radius * 2 + 8;
            var texture = NewTexture(size);
            float half = size * 0.5f;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float distance = RoundedDistance(x, y, half, half, half - 1f, half - 1f, radius);
                    texture.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Clamp01(0.5f - distance)));
                }
            }

            return Finish(key, texture, radius + 3);
        }

        /// <summary>Hollow rounded rectangle for the bright border on top of a panel.</summary>
        public static Sprite Outline(int radius = 22, int thickness = 2)
        {
            string key = "outline:" + radius + ":" + thickness;
            Sprite cached;
            if (Cache.TryGetValue(key, out cached) && cached != null)
            {
                return cached;
            }

            int size = radius * 2 + 8;
            var texture = NewTexture(size);
            float half = size * 0.5f;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float distance = RoundedDistance(x, y, half, half, half - 1f, half - 1f, radius);
                    float band = Mathf.Min(distance + thickness, -distance) + 0.5f;
                    texture.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Clamp01(band)));
                }
            }

            return Finish(key, texture, radius + 3);
        }

        /// <summary>Soft outward falloff, layered behind a panel to make the neon read as light.</summary>
        public static Sprite Glow(int radius = 22, int spread = 16)
        {
            string key = "glow:" + radius + ":" + spread;
            Sprite cached;
            if (Cache.TryGetValue(key, out cached) && cached != null)
            {
                return cached;
            }

            int size = radius * 2 + spread * 2 + 8;
            var texture = NewTexture(size);
            float half = size * 0.5f;
            float inset = spread + 1f;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float distance = RoundedDistance(x, y, half, half, half - inset, half - inset, radius);
                    float alpha = distance <= 0f
                        ? 1f
                        : Mathf.Pow(Mathf.Clamp01(1f - distance / spread), 2.2f);

                    texture.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
                }
            }

            return Finish(key, texture, radius + spread + 3);
        }

        public static Sprite Circle(int size = 48)
        {
            string key = "circle:" + size;
            Sprite cached;
            if (Cache.TryGetValue(key, out cached) && cached != null)
            {
                return cached;
            }

            var texture = NewTexture(size);
            float half = size * 0.5f;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float distance = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(half, half)) - (half - 1f);
                    texture.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Clamp01(0.5f - distance)));
                }
            }

            return Finish(key, texture, 0);
        }

        public static Sprite Ring(int size = 64, int thickness = 4)
        {
            string key = "ring:" + size + ":" + thickness;
            Sprite cached;
            if (Cache.TryGetValue(key, out cached) && cached != null)
            {
                return cached;
            }

            var texture = NewTexture(size);
            float half = size * 0.5f;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float distance = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(half, half)) - (half - 1f);
                    float band = Mathf.Min(distance + thickness, -distance) + 0.5f;
                    texture.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Clamp01(band)));
                }
            }

            return Finish(key, texture, 0);
        }

        /// <summary>A one-pixel-wide vertical gradient, stretched for sheens and fades.</summary>
        public static Sprite VerticalFade(int height = 64, float topAlpha = 1f, float bottomAlpha = 0f)
        {
            string key = "vfade:" + height + ":" + topAlpha + ":" + bottomAlpha;
            Sprite cached;
            if (Cache.TryGetValue(key, out cached) && cached != null)
            {
                return cached;
            }

            var texture = new Texture2D(1, height, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };

            for (int y = 0; y < height; y++)
            {
                float k = height <= 1 ? 1f : (float)y / (height - 1);
                texture.SetPixel(0, y, new Color(1f, 1f, 1f, Mathf.Lerp(bottomAlpha, topAlpha, k)));
            }

            texture.Apply();

            Sprite sprite = Sprite.Create(
                texture,
                new Rect(0f, 0f, 1f, height),
                new Vector2(0.5f, 0.5f),
                100f,
                0,
                SpriteMeshType.FullRect,
                new Vector4(0f, 2f, 0f, 2f));

            Cache[key] = sprite;
            return sprite;
        }

        private static Texture2D NewTexture(int size)
        {
            return new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };
        }

        private static Sprite Finish(string key, Texture2D texture, int border)
        {
            texture.Apply();

            Sprite sprite = Sprite.Create(
                texture,
                new Rect(0f, 0f, texture.width, texture.height),
                new Vector2(0.5f, 0.5f),
                100f,
                0,
                SpriteMeshType.FullRect,
                new Vector4(border, border, border, border));

            Cache[key] = sprite;
            return sprite;
        }

        /// <summary>Signed distance from a point to a rounded rectangle, used for anti-aliased edges.</summary>
        private static float RoundedDistance(int x, int y, float cx, float cy, float halfW, float halfH, float radius)
        {
            float px = x + 0.5f;
            float py = y + 0.5f;

            float dx = Mathf.Abs(px - cx) - (halfW - radius);
            float dy = Mathf.Abs(py - cy) - (halfH - radius);

            dx = Mathf.Max(dx, 0f);
            dy = Mathf.Max(dy, 0f);

            return Mathf.Sqrt(dx * dx + dy * dy) - radius;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ClearOnPlay()
        {
            Cache.Clear();
        }
    }
}
