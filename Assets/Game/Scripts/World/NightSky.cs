using UnityEngine;

namespace GroundingGame.World
{
    /// <summary>
    /// A slow night show above the stall: a fat moon, drifting colour, clouds, and the odd streak.
    /// Nothing here is solid, so it never gets in the way of a grab.
    /// </summary>
    public class NightSky : MonoBehaviour
    {
        private Material sky;
        private Transform starDome;
        private Transform[] twinkles;
        private float[] twinklePhase;
        private Transform[] clouds;
        private float[] cloudAngle;
        private float[] cloudRadius;
        private float[] cloudHeight;
        private float[] cloudSpeed;
        private Transform streak;
        private Vector3 streakFrom;
        private Vector3 streakTo;
        private float streakTime = 1f;
        private float nextStreak;
        private Color skyA;
        private Color skyB;

        public void Prime(Vector3 sunDirection, Material skyMaterial)
        {
            sky = skyMaterial;
            skyA = new Color(0.22f, 0.12f, 0.42f);
            skyB = new Color(0.1f, 0.18f, 0.45f);

            BuildMoon(sunDirection.normalized);
            BuildStars();
            BuildClouds();
            BuildStreak();
            nextStreak = 4f;
        }

        private void BuildMoon(Vector3 direction)
        {
            if (direction.y < 0.2f)
            {
                direction = new Vector3(direction.x, 0.65f, direction.z).normalized;
            }

            Transform moon = Body(PrimitiveType.Sphere, "Moon", direction * 72f, Vector3.one * 7.5f, Glow(new Color(1f, 0.9f, 0.7f), 3.2f));
            moon.SetParent(transform, true);
        }

        private void BuildStars()
        {
            starDome = new GameObject("Stars").transform;
            starDome.SetParent(transform, false);

            Material white = Glow(new Color(0.85f, 0.92f, 1f), 5f);
            Material warm = Glow(new Color(1f, 0.82f, 0.45f), 4f);
            Material pink = Glow(new Color(1f, 0.55f, 0.8f), 4f);
            Material[] inks = { white, white, warm, pink };

            twinkles = new Transform[14];
            twinklePhase = new float[twinkles.Length];
            int twinkle = 0;

            for (int i = 0; i < 80; i++)
            {
                float height = Mathf.Lerp(0.28f, 1f, (i * 0.17f) % 1f);
                float ring = Mathf.Sqrt(Mathf.Max(0.02f, 1f - height * height));
                float angle = i * 2.399963f;
                Vector3 point = new Vector3(Mathf.Cos(angle) * ring, height, Mathf.Sin(angle) * ring) * 58f;
                float size = i % 9 == 0 ? 0.55f : 0.22f;
                Transform star = Body(PrimitiveType.Sphere, "Star", point, Vector3.one * size, inks[i % inks.Length]);
                star.SetParent(starDome, false);

                if (twinkle < twinkles.Length && i % 5 == 0)
                {
                    twinkles[twinkle] = star;
                    twinklePhase[twinkle] = i * 0.7f;
                    twinkle++;
                }
            }
        }

        private void BuildClouds()
        {
            Color[] colors =
            {
                new Color(1f, 0.35f, 0.62f, 0.28f),
                new Color(0.35f, 0.85f, 1f, 0.26f),
                new Color(1f, 0.72f, 0.3f, 0.24f),
                new Color(0.62f, 0.4f, 1f, 0.26f),
                new Color(0.4f, 1f, 0.75f, 0.22f)
            };

            Texture2D disc = SoftDisc();
            clouds = new Transform[colors.Length];
            cloudAngle = new float[colors.Length];
            cloudRadius = new float[colors.Length];
            cloudHeight = new float[colors.Length];
            cloudSpeed = new float[colors.Length];

            for (int i = 0; i < colors.Length; i++)
            {
                Transform cloud = GameObject.CreatePrimitive(PrimitiveType.Quad).transform;
                cloud.name = "Night Cloud";
                cloud.SetParent(transform, false);
                Strip(cloud.gameObject);
                cloud.localScale = new Vector3(16f + i * 1.4f, 5.5f, 1f);

                Renderer renderer = cloud.GetComponent<Renderer>();
                renderer.sharedMaterial = Veil(disc, colors[i]);

                clouds[i] = cloud;
                cloudAngle[i] = i * 1.25f;
                cloudRadius[i] = 16f + (i % 3) * 3f;
                cloudHeight[i] = 8.5f + (i % 2) * 2.2f;
                cloudSpeed[i] = 0.04f + i * 0.008f;
                PlaceCloud(i);
            }
        }

        private void PlaceCloud(int i)
        {
            float angle = cloudAngle[i];
            Vector3 position = new Vector3(Mathf.Cos(angle) * cloudRadius[i], cloudHeight[i], Mathf.Sin(angle) * cloudRadius[i]);
            clouds[i].position = position;
            clouds[i].LookAt(new Vector3(0f, 1.6f, 4f));
        }

        private void BuildStreak()
        {
            streak = Body(PrimitiveType.Cube, "Streak", new Vector3(0f, 30f, 0f), new Vector3(8f, 0.12f, 0.12f), Glow(new Color(0.8f, 0.95f, 1f), 8f));
            streak.SetParent(transform, true);
            streak.gameObject.SetActive(false);
        }

        private void Update()
        {
            if (starDome != null)
            {
                starDome.Rotate(Vector3.up, 1.1f * Time.deltaTime, Space.World);
            }

            for (int i = 0; twinkles != null && i < twinkles.Length; i++)
            {
                if (twinkles[i] == null)
                {
                    continue;
                }

                float pulse = 0.45f + 0.7f * Mathf.Abs(Mathf.Sin(Time.time * 1.7f + twinklePhase[i]));
                twinkles[i].localScale = Vector3.one * pulse;
            }

            for (int i = 0; clouds != null && i < clouds.Length; i++)
            {
                cloudAngle[i] += cloudSpeed[i] * Time.deltaTime;
                PlaceCloud(i);
            }

            if (sky != null)
            {
                float blend = 0.5f + 0.5f * Mathf.Sin(Time.time * 0.08f);
                Color tint = Color.Lerp(skyA, skyB, blend);
                if (sky.HasProperty("_SkyTint"))
                {
                    sky.SetColor("_SkyTint", tint);
                }
            }

            TickStreak();
        }

        private void TickStreak()
        {
            if (streak == null)
            {
                return;
            }

            if (!streak.gameObject.activeSelf)
            {
                nextStreak -= Time.deltaTime;
                if (nextStreak > 0f)
                {
                    return;
                }

                float angle = Random.Range(0f, Mathf.PI * 2f);
                streakFrom = new Vector3(Mathf.Cos(angle) * 30f, Random.Range(16f, 28f), Mathf.Sin(angle) * 30f);
                streakTo = streakFrom + new Vector3(Random.Range(-18f, 18f), Random.Range(-4f, 1f), Random.Range(-18f, 18f));
                streakTime = 0f;
                streak.gameObject.SetActive(true);
                nextStreak = Random.Range(7f, 13f);
            }

            streakTime += Time.deltaTime / 0.7f;
            float t = Mathf.Clamp01(streakTime);
            Vector3 position = Vector3.Lerp(streakFrom, streakTo, t);
            streak.position = position;
            streak.rotation = Quaternion.FromToRotation(Vector3.right, streakTo - streakFrom);

            if (t >= 1f)
            {
                streak.gameObject.SetActive(false);
            }
        }

        private static Transform Body(PrimitiveType type, string name, Vector3 position, Vector3 scale, Material material)
        {
            GameObject go = GameObject.CreatePrimitive(type);
            go.name = name;
            Strip(go);
            go.transform.position = position;
            go.transform.localScale = scale;
            Renderer renderer = go.GetComponent<Renderer>();
            if (renderer != null)
            {
                renderer.sharedMaterial = material;
            }

            return go.transform;
        }

        private static void Strip(GameObject go)
        {
            Collider collider = go.GetComponent<Collider>();
            if (collider != null)
            {
                DestroyImmediate(collider);
            }
        }

        private static Material Glow(Color color, float energy)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null)
            {
                shader = Shader.Find("Standard");
            }

            var material = new Material(shader);
            material.color = color;
            if (material.HasProperty("_BaseColor"))
            {
                material.SetColor("_BaseColor", color * 0.2f);
            }

            if (material.HasProperty("_EmissionColor"))
            {
                material.EnableKeyword("_EMISSION");
                material.SetColor("_EmissionColor", color * energy);
            }

            return material;
        }

        private static Material Veil(Texture2D disc, Color color)
        {
            Shader shader = Shader.Find("Sprites/Default");
            if (shader == null)
            {
                shader = Shader.Find("Universal Render Pipeline/Unlit");
            }

            var material = new Material(shader);
            material.mainTexture = disc;
            material.color = color;
            return material;
        }

        private static Texture2D SoftDisc()
        {
            const int size = 64;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
            texture.wrapMode = TextureWrapMode.Clamp;
            Vector2 center = new Vector2(size * 0.5f, size * 0.5f);

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float distance = Vector2.Distance(new Vector2(x, y), center) / (size * 0.5f);
                    float alpha = Mathf.Clamp01(1f - distance);
                    alpha = alpha * alpha;
                    texture.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
                }
            }

            texture.Apply();
            return texture;
        }
    }
}
