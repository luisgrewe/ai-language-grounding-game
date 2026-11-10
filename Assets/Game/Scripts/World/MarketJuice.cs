using System;
using UnityEngine;

namespace GroundingGame.World
{
    /// <summary>
    /// The hit of a sale: a chime, a burst, a camera punch, and a shout. Nothing here decides
    /// whether an order was right. It only celebrates the verdict the stall already made.
    /// </summary>
    public static class MarketJuice
    {
        public static event Action<string, Color> Shouted;

        public static int Streak { get; private set; }

        private static JuiceHost host;
        private static AudioClip grabClip;
        private static AudioClip saleClip;
        private static AudioClip streakClip;
        private static AudioClip missClip;
        private static AudioClip slowClip;
        private static Material[] sparkMaterials;
        private static CameraKick kick;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset()
        {
            Shouted = null;
            Streak = 0;
            host = null;
            grabClip = null;
            saleClip = null;
            streakClip = null;
            missClip = null;
            slowClip = null;
            sparkMaterials = null;
            kick = null;
        }

        public static void Grab()
        {
            Ensure();
            host.Play(grabClip, 0.28f);
            Punch(1.4f);
        }

        public static void Celebrate(Vector3 at, int reward, bool forStreak)
        {
            Ensure();
            if (!forStreak)
            {
                host.Play(saleClip, 0.22f);
                return;
            }

            Streak++;

            string shout;
            Color color;
            if (Streak >= 4)
            {
                shout = "UNSTOPPABLE";
                color = new Color(1f, 0.82f, 0.3f);
            }
            else if (Streak == 3)
            {
                shout = "ON A ROLL";
                color = new Color(0.55f, 1f, 0.7f);
            }
            else if (Streak == 2)
            {
                shout = "DOUBLE";
                color = new Color(0.45f, 0.95f, 1f);
            }
            else
            {
                shout = "IT STUCK";
                color = new Color(0.5f, 1f, 0.65f);
            }

            if (reward > 0)
            {
                shout = shout + "   +" + reward;
            }

            host.Play(Streak >= 3 ? streakClip : saleClip, 0.5f);
            Burst(at + Vector3.up * 1.1f, Streak >= 3 ? 18 : 12, color);
            Punch(Mathf.Min(8f, 3.5f + Streak));
            Raise(shout, color);
        }

        public static void Miss(Vector3 at)
        {
            Ensure();
            Streak = 0;
            host.Play(missClip, 0.4f);
            Burst(at + Vector3.up * 1f, 7, new Color(1f, 0.35f, 0.45f));
            Punch(3.2f);
            Raise("NOPE", new Color(1f, 0.45f, 0.55f));
        }

        public static void WalkOff(Vector3 at)
        {
            Ensure();
            Streak = 0;
            host.Play(slowClip, 0.35f);
            Burst(at + Vector3.up * 1f, 6, new Color(1f, 0.45f, 0.2f));
            Punch(2.2f);
            Raise("TOO SLOW", new Color(1f, 0.55f, 0.3f));
        }

        private static void Raise(string text, Color color)
        {
            if (Shouted != null)
            {
                Shouted(text, color);
            }
        }

        private static void Punch(float fov)
        {
            if (kick == null)
            {
                Camera camera = Camera.main;
                if (camera == null)
                {
                    return;
                }

                kick = camera.GetComponent<CameraKick>();
                if (kick == null)
                {
                    kick = camera.gameObject.AddComponent<CameraKick>();
                }
            }

            kick.Punch(fov);
        }

        private static void Burst(Vector3 origin, int count, Color color)
        {
            Material material = SparkMaterial(color);
            for (int i = 0; i < count; i++)
            {
                GameObject go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                go.name = "Spark";
                Collider collider = go.GetComponent<Collider>();
                if (collider != null)
                {
                    UnityEngine.Object.DestroyImmediate(collider);
                }

                go.transform.position = origin;
                go.transform.localScale = Vector3.one * 0.12f;
                Renderer renderer = go.GetComponent<Renderer>();
                if (renderer != null)
                {
                    renderer.sharedMaterial = material;
                }

                Vector3 direction = UnityEngine.Random.onUnitSphere;
                direction.y = Mathf.Abs(direction.y) + 0.35f;
                JuiceSpark spark = go.AddComponent<JuiceSpark>();
                spark.Prime(direction.normalized * UnityEngine.Random.Range(2.4f, 5.2f));
            }
        }

        private static Material SparkMaterial(Color color)
        {
            if (sparkMaterials == null)
            {
                sparkMaterials = new Material[4];
            }

            int slot = color.g > 0.8f ? 0 : color.b > 0.8f ? 1 : color.r > 0.9f && color.g > 0.6f ? 2 : 3;
            if (sparkMaterials[slot] != null)
            {
                return sparkMaterials[slot];
            }

            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null)
            {
                shader = Shader.Find("Standard");
            }

            var material = new Material(shader);
            material.color = color;
            if (material.HasProperty("_BaseColor"))
            {
                material.SetColor("_BaseColor", color);
            }

            if (material.HasProperty("_EmissionColor"))
            {
                material.EnableKeyword("_EMISSION");
                material.SetColor("_EmissionColor", color * 4f);
            }

            sparkMaterials[slot] = material;
            return material;
        }

        private static void Ensure()
        {
            if (host != null)
            {
                return;
            }

            var go = new GameObject("~MarketJuice");
            go.hideFlags = HideFlags.HideAndDontSave;
            UnityEngine.Object.DontDestroyOnLoad(go);
            host = go.AddComponent<JuiceHost>();

            grabClip = Tone(new[] { 740f, 1180f }, new[] { 0.04f, 0.07f }, 0.9f);
            saleClip = Tone(new[] { 523f, 659f, 784f, 1046f }, new[] { 0.07f, 0.07f, 0.08f, 0.16f }, 1.4f);
            streakClip = Tone(new[] { 659f, 880f, 1174f, 1568f }, new[] { 0.06f, 0.06f, 0.08f, 0.2f }, 1.2f);
            missClip = Tone(new[] { 320f, 180f }, new[] { 0.08f, 0.18f }, 2.2f);
            slowClip = Tone(new[] { 240f, 160f }, new[] { 0.1f, 0.22f }, 1.6f);
        }

        private static AudioClip Tone(float[] frequencies, float[] lengths, float decay)
        {
            const int rate = 44100;
            int total = 0;
            for (int i = 0; i < lengths.Length; i++)
            {
                total += Mathf.CeilToInt(lengths[i] * rate);
            }

            var data = new float[total];
            int cursor = 0;
            for (int note = 0; note < frequencies.Length; note++)
            {
                int count = Mathf.CeilToInt(lengths[note] * rate);
                for (int i = 0; i < count; i++)
                {
                    float t = i / (float)rate;
                    float envelope = Mathf.Exp(-t * decay);
                    float wave = Mathf.Sin(2f * Mathf.PI * frequencies[note] * t);
                    data[cursor + i] = wave * envelope * 0.45f;
                }

                cursor += count;
            }

            var clip = AudioClip.Create("juice", total, 1, rate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }

    public class CameraKick : MonoBehaviour
    {
        private Camera view;
        private float baseFov;
        private float kick;

        private void Awake()
        {
            view = GetComponent<Camera>();
            baseFov = view != null ? view.fieldOfView : 60f;
        }

        public void Punch(float amount)
        {
            kick = Mathf.Max(kick, amount);
        }

        private void LateUpdate()
        {
            if (view == null)
            {
                return;
            }

            kick = Mathf.Lerp(kick, 0f, 1f - Mathf.Exp(-7f * Time.deltaTime));
            view.fieldOfView = baseFov + kick;
        }
    }

    public class JuiceSpark : MonoBehaviour
    {
        private Vector3 velocity;
        private float life = 0.65f;

        public void Prime(Vector3 velocity)
        {
            this.velocity = velocity;
        }

        private void Update()
        {
            life -= Time.deltaTime;
            velocity += Vector3.down * 6f * Time.deltaTime;
            transform.position += velocity * Time.deltaTime;
            float scale = Mathf.Max(0.01f, life * 0.22f);
            transform.localScale = Vector3.one * scale;

            if (life <= 0f)
            {
                Destroy(gameObject);
            }
        }
    }

    public class JuiceHost : MonoBehaviour
    {
        private AudioSource source;

        private void Awake()
        {
            source = gameObject.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = 0f;
        }

        public void Play(AudioClip clip, float volume)
        {
            if (source != null && clip != null)
            {
                source.PlayOneShot(clip, volume);
            }
        }
    }
}
