using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace GroundingGame.World
{
    /// <summary>
    /// Turns the open plaza into a night market: warm stall light, a glossy floor, and glow that
    /// bloom can actually catch. Runs at play so the scene does not have to be rebuilt.
    /// </summary>
    public static class MarketAtmosphere
    {
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int EmissionId = Shader.PropertyToID("_EmissionColor");
        private static readonly int SmoothnessId = Shader.PropertyToID("_Smoothness");
        private static readonly int MetallicId = Shader.PropertyToID("_Metallic");

        public static void Apply()
        {
            if (GameObject.Find("Market Glow") != null)
            {
                return;
            }

            var root = new GameObject("Market Glow").transform;
            PaintSky();
            WarmTheSun();
            LiftTheGrade();
            PaintArchitecture();
            DressStall(root);
            LightTheShelves(root);
            HangPlazaLanterns(root);
            HangNightSky(root);
        }

        private static void PaintSky()
        {
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = new Color(0.09f, 0.05f, 0.16f);
            RenderSettings.fogDensity = 0.0045f;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.16f, 0.12f, 0.32f);
            RenderSettings.ambientEquatorColor = new Color(0.32f, 0.16f, 0.1f);
            RenderSettings.ambientGroundColor = new Color(0.03f, 0.028f, 0.04f);

            Shader skyShader = Shader.Find("Skybox/Procedural");
            if (skyShader != null)
            {
                var sky = new Material(skyShader);
                Set(sky, "_SkyTint", new Color(0.22f, 0.12f, 0.42f));
                Set(sky, "_GroundColor", new Color(0.16f, 0.07f, 0.12f));
                Set(sky, "_Exposure", 0.72f);
                Set(sky, "_AtmosphereThickness", 1.45f);
                Set(sky, "_SunSize", 0.18f);
                Set(sky, "_SunSizeConvergence", 4f);
                RenderSettings.skybox = sky;
            }

            Camera camera = Camera.main;
            if (camera != null)
            {
                camera.clearFlags = CameraClearFlags.Skybox;
                camera.backgroundColor = new Color(0.05f, 0.04f, 0.1f);
            }
        }

        private static void WarmTheSun()
        {
            Light[] lights = Object.FindObjectsByType<Light>(FindObjectsSortMode.None);
            for (int i = 0; i < lights.Length; i++)
            {
                Light light = lights[i];
                if (light.type == LightType.Directional)
                {
                    if (light.intensity >= 0.8f)
                    {
                        light.color = new Color(1f, 0.74f, 0.48f);
                        light.intensity = 0.48f;
                        light.transform.rotation = Quaternion.Euler(26f, -48f, 0f);
                    }
                    else
                    {
                        light.color = new Color(0.42f, 0.32f, 0.95f);
                        light.intensity = 0.32f;
                    }
                }
                else if (light.type == LightType.Point && light.name.StartsWith("LampHead"))
                {
                    light.color = new Color(1f, 0.72f, 0.38f);
                    light.intensity = 6.5f;
                    light.range = 18f;
                }
            }
        }

        private static void LiftTheGrade()
        {
            Volume volume = Object.FindAnyObjectByType<Volume>();
            if (volume == null || volume.sharedProfile == null)
            {
                return;
            }

            VolumeProfile profile = volume.profile;

            Bloom bloom;
            if (profile.TryGet(out bloom))
            {
                bloom.intensity.Override(1.85f);
                bloom.threshold.Override(0.62f);
                bloom.scatter.Override(0.78f);
                bloom.tint.Override(new Color(1f, 0.9f, 0.78f));
            }

            ColorAdjustments grade;
            if (profile.TryGet(out grade))
            {
                grade.postExposure.Override(0.18f);
                grade.contrast.Override(18f);
                grade.saturation.Override(24f);
                grade.colorFilter.Override(new Color(1f, 0.96f, 0.92f));
            }

            Vignette vignette;
            if (profile.TryGet(out vignette))
            {
                vignette.intensity.Override(0.34f);
                vignette.smoothness.Override(0.4f);
                vignette.color.Override(new Color(0.08f, 0.02f, 0.14f));
            }
        }

        private static void PaintArchitecture()
        {
            Renderer[] renderers = Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None);
            var block = new MaterialPropertyBlock();

            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer renderer = renderers[i];
                if (renderer == null)
                {
                    continue;
                }

                string name = renderer.gameObject.name;
                renderer.GetPropertyBlock(block);

                if (name == "Ground")
                {
                    block.SetColor(BaseColorId, new Color(0.06f, 0.075f, 0.12f));
                    block.SetFloat(SmoothnessId, 0.68f);
                    block.SetFloat(MetallicId, 0.22f);
                }
                else if (name == "Wall")
                {
                    block.SetColor(BaseColorId, new Color(0.07f, 0.06f, 0.11f));
                    block.SetFloat(SmoothnessId, 0.28f);
                    CapWall(renderer.transform);
                }
                else if (name == "Counter")
                {
                    block.SetColor(BaseColorId, new Color(0.45f, 0.24f, 0.13f));
                    block.SetFloat(SmoothnessId, 0.52f);
                }
                else if (name == "Awning")
                {
                    block.SetColor(BaseColorId, new Color(0.22f, 0.07f, 0.16f));
                    block.SetFloat(SmoothnessId, 0.35f);
                }
                else if (name.StartsWith("LightStrip"))
                {
                    block.SetColor(BaseColorId, new Color(0.02f, 0.05f, 0.08f));
                    block.SetColor(EmissionId, new Color(0.25f, 0.85f, 1f) * 5f);
                }
                else if (name.StartsWith("LampHead") || name == "SignBar")
                {
                    Color glow = name == "SignBar"
                        ? new Color(1f, 0.48f, 0.12f) * 9f
                        : new Color(1f, 0.72f, 0.35f) * 8f;
                    block.SetColor(EmissionId, glow);
                }
                else
                {
                    continue;
                }

                renderer.SetPropertyBlock(block);
            }
        }

        private static void CapWall(Transform wall)
        {
            Vector3 scale = wall.lossyScale;
            bool alongX = scale.x > scale.z;
            Vector3 strip = alongX
                ? new Vector3(scale.x, 0.08f, 0.14f)
                : new Vector3(0.14f, 0.08f, scale.z);
            Vector3 top = wall.position + Vector3.up * (scale.y * 0.5f + 0.02f);
            Decor(PrimitiveType.Cube, "Wall Neon", null, top, strip, Glow(new Color(0.35f, 0.85f, 1f), 3.2f));
        }

        private static void DressStall(Transform root)
        {
            GameObject stallGo = GameObject.Find("Stall 7");
            Transform stall = stallGo != null ? stallGo.transform : root;

            Material cloth = Lit(new Color(0.55f, 0.16f, 0.28f), 0.05f, 0.4f, new Color(0.8f, 0.15f, 0.25f) * 0.35f);
            Decor(PrimitiveType.Cube, "Canopy Cloth", stall, new Vector3(0f, 3.08f, 0.35f), new Vector3(9.1f, 0.06f, 2.35f), cloth, Quaternion.Euler(7f, 0f, 0f));

            Decor(
                PrimitiveType.Cube,
                "Counter Neon",
                stall,
                new Vector3(0f, 1.12f, 0.48f),
                new Vector3(8.7f, 0.045f, 0.05f),
                Glow(new Color(0.3f, 0.95f, 1f), 6f));

            Material amberBulb = Glow(new Color(1f, 0.72f, 0.3f), 7f);
            Material pinkBulb = Glow(new Color(1f, 0.35f, 0.62f), 6f);

            for (int i = -4; i <= 4; i++)
            {
                Decor(
                    PrimitiveType.Sphere,
                    "String Bulb",
                    stall,
                    new Vector3(i * 0.95f, 2.78f, 1.42f),
                    Vector3.one * 0.16f,
                    i % 2 == 0 ? amberBulb : pinkBulb);
            }

            Wash(stall, "Stall Wash", new Vector3(0f, 2.65f, 0.35f), new Color(1f, 0.58f, 0.24f), 9f, 11f);
            Wash(stall, "Stall Magenta", new Vector3(-3.2f, 2.2f, 1.1f), new Color(1f, 0.28f, 0.55f), 3.5f, 7f);
        }

        private static void LightTheShelves(Transform root)
        {
            IReadOnlyList<InteractableObject> all = WorldRegistry.All;
            if (all.Count == 0)
            {
                return;
            }

            Vector3 sum = Vector3.zero;
            int count = 0;
            for (int i = 0; i < all.Count; i++)
            {
                if (all[i] == null)
                {
                    continue;
                }

                sum += all[i].transform.position;
                count++;
            }

            if (count == 0)
            {
                return;
            }

            Vector3 center = sum / count;
            var anchor = new GameObject("Shelf Light").transform;
            anchor.SetParent(root, false);
            anchor.position = center + Vector3.up * 2.6f;
            Wash(anchor, "Shelf Wash", Vector3.zero, new Color(0.65f, 0.9f, 1f), 7f, 10f);
        }

        private static void HangPlazaLanterns(Transform root)
        {
            Vector3[] spots =
            {
                new Vector3(-6f, 3.4f, 8f),
                new Vector3(6f, 3.6f, 9f),
                new Vector3(-8f, 3.1f, -2f),
                new Vector3(8f, 3.3f, -1f),
                new Vector3(0f, 3.8f, 12f),
                new Vector3(-2f, 2.8f, 4f)
            };

            Color[] colors =
            {
                new Color(1f, 0.7f, 0.3f),
                new Color(1f, 0.35f, 0.6f),
                new Color(0.4f, 0.85f, 1f),
                new Color(0.7f, 0.5f, 1f),
                new Color(1f, 0.82f, 0.4f),
                new Color(0.4f, 1f, 0.75f)
            };

            for (int i = 0; i < spots.Length; i++)
            {
                Transform lantern = Decor(PrimitiveType.Sphere, "Lantern", root, spots[i], Vector3.one * 0.28f, Glow(colors[i], 6.5f));
                GlowBob bob = lantern.gameObject.AddComponent<GlowBob>();
                bob.Prime(i * 1.3f, 0.18f, 0.22f);
            }

            for (int i = 0; i < 16; i++)
            {
                float angle = i * 137.5f * Mathf.Deg2Rad;
                float radius = 6f + (i % 4) * 1.6f;
                Vector3 pos = new Vector3(Mathf.Cos(angle) * radius, 1.4f + (i % 3) * 0.55f, 4f + Mathf.Sin(angle) * radius * 0.65f);
                Transform mote = Decor(PrimitiveType.Sphere, "Mote", root, pos, Vector3.one * 0.07f, Glow(colors[i % colors.Length], 5f));
                GlowBob bob = mote.gameObject.AddComponent<GlowBob>();
                bob.Prime(i * 0.7f, 0.28f, 0.45f);
            }
        }

        private static void Wash(Transform parent, string name, Vector3 localPos, Color color, float intensity, float range)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            var light = go.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = color;
            light.intensity = intensity;
            light.range = range;
            light.shadows = LightShadows.None;
        }

        private static Material Glow(Color color, float energy)
        {
            return Lit(color * 0.15f, 0f, 0.8f, color * energy);
        }

        private static Material Lit(Color color, float metallic, float smoothness, Color emission)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null)
            {
                shader = Shader.Find("Standard");
            }

            var material = new Material(shader);
            if (material.HasProperty(BaseColorId))
            {
                material.SetColor(BaseColorId, color);
            }

            material.color = color;

            if (material.HasProperty(MetallicId))
            {
                material.SetFloat(MetallicId, metallic);
            }

            if (material.HasProperty(SmoothnessId))
            {
                material.SetFloat(SmoothnessId, smoothness);
            }

            if (material.HasProperty(EmissionId))
            {
                material.EnableKeyword("_EMISSION");
                material.SetColor(EmissionId, emission);
                material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            }

            return material;
        }

        private static Transform Decor(PrimitiveType type, string name, Transform parent, Vector3 position, Vector3 scale, Material material, Quaternion rotation)
        {
            Transform decor = Decor(type, name, parent, position, scale, material);
            if (parent != null)
            {
                decor.localRotation = rotation;
            }
            else
            {
                decor.rotation = rotation;
            }

            return decor;
        }

        private static Transform Decor(PrimitiveType type, string name, Transform parent, Vector3 position, Vector3 scale, Material material)
        {
            GameObject go = GameObject.CreatePrimitive(type);
            go.name = name;
            Collider collider = go.GetComponent<Collider>();
            if (collider != null)
            {
                Object.DestroyImmediate(collider);
            }

            go.transform.SetParent(parent, false);
            if (parent != null)
            {
                go.transform.localPosition = position;
            }
            else
            {
                go.transform.position = position;
            }

            go.transform.localScale = scale;
            Renderer renderer = go.GetComponent<Renderer>();
            if (renderer != null)
            {
                renderer.sharedMaterial = material;
            }

            return go.transform;
        }

        private static void HangNightSky(Transform root)
        {
            Vector3 fromSun = new Vector3(0.35f, 0.75f, 0.55f);
            Light[] lights = Object.FindObjectsByType<Light>(FindObjectsSortMode.None);
            for (int i = 0; i < lights.Length; i++)
            {
                Light light = lights[i];
                if (light.type != LightType.Directional || light.color.r < light.color.b)
                {
                    continue;
                }

                fromSun = -(light.transform.rotation * Vector3.forward);
                break;
            }

            var go = new GameObject("Night Sky");
            go.transform.SetParent(root, false);
            go.AddComponent<NightSky>().Prime(fromSun, RenderSettings.skybox);
        }

        private static void Set(Material material, string property, float value)
        {
            if (material.HasProperty(property))
            {
                material.SetFloat(property, value);
            }
        }

        private static void Set(Material material, string property, Color value)
        {
            if (material.HasProperty(property))
            {
                material.SetColor(property, value);
            }
        }
    }

    /// <summary>Slow float so lanterns and motes do not sit like stuck props.</summary>
    public class GlowBob : MonoBehaviour
    {
        private Vector3 origin;
        private float phase;
        private float rise;
        private float sway;

        public void Prime(float phase, float rise, float sway)
        {
            this.phase = phase;
            this.rise = rise;
            this.sway = sway;
            origin = transform.position;
        }

        private void Update()
        {
            float t = Time.time + phase;
            transform.position = origin + new Vector3(Mathf.Sin(t * 0.55f) * sway, Mathf.Sin(t * 0.9f) * rise, Mathf.Cos(t * 0.4f) * sway);
        }
    }
}
