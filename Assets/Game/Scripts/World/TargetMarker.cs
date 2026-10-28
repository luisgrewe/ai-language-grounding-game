using GroundingGame.Companion;
using UnityEngine;

namespace GroundingGame.World
{
    /// <summary>
    /// A scanner ring that snaps onto whatever the alien has just decided a word means, the instant
    /// it decides and before it starts walking. This is the single best thing in the game to watch:
    /// the player sees it lock onto the wrong crate and gets a beat to realise what is about to
    /// happen. The ring is colour-coded by how the decision was reached.
    /// </summary>
    public class TargetMarker : MonoBehaviour
    {
        [SerializeField] private int segments = 18;
        [SerializeField] private float radius = 0.85f;
        [SerializeField] private float spinSpeed = 55f;

        private Transform ring;
        private Renderer[] shards;
        private MaterialPropertyBlock block;
        private Transform target;
        private Color tint = Color.cyan;
        private bool visible;

        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        private void Awake()
        {
            block = new MaterialPropertyBlock();
            Build();
            SetVisible(false);
        }

        private void Build()
        {
            var ringGo = new GameObject("Ring");
            ring = ringGo.transform;
            ring.SetParent(transform, false);

            Material material = BuildMaterial();
            shards = new Renderer[segments];

            for (int i = 0; i < segments; i++)
            {
                // Every other segment is shortened so the ring reads as a dashed scanner sweep.
                bool longShard = i % 2 == 0;

                var shard = GameObject.CreatePrimitive(PrimitiveType.Cube);
                shard.name = "Shard" + i;
                Object.Destroy(shard.GetComponent<Collider>());

                shard.transform.SetParent(ring, false);

                float angle = i / (float)segments * Mathf.PI * 2f;
                shard.transform.localPosition = new Vector3(Mathf.Cos(angle) * radius, 0f, Mathf.Sin(angle) * radius);
                shard.transform.localRotation = Quaternion.Euler(0f, -angle * Mathf.Rad2Deg, 0f);
                shard.transform.localScale = new Vector3(longShard ? 0.2f : 0.09f, 0.035f, 0.05f);

                var renderer = shard.GetComponent<Renderer>();
                renderer.sharedMaterial = material;
                shards[i] = renderer;
            }
        }

        private static Material BuildMaterial()
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            var material = new Material(shader) { name = "TargetMarker" };
            material.EnableKeyword("_EMISSION");
            material.SetColor(BaseColorId, Color.black);
            material.SetColor(EmissionColorId, Color.cyan);
            return material;
        }

        public void Show(InteractableObject subject, GuessKind kind)
        {
            if (subject == null)
            {
                Hide();
                return;
            }

            target = subject.transform;
            tint = TintFor(kind);
            SetVisible(true);
            transform.position = subject.ApproachPosition + Vector3.up * 0.06f;
        }

        public void Hide()
        {
            target = null;
            SetVisible(false);
        }

        private void SetVisible(bool value)
        {
            visible = value;

            if (ring != null)
            {
                ring.gameObject.SetActive(value);
            }
        }

        private static Color TintFor(GuessKind kind)
        {
            switch (kind)
            {
                case GuessKind.ExactMapping:
                    return new Color(0.3f, 1f, 0.55f);
                case GuessKind.Overgeneralized:
                    return new Color(1f, 0.72f, 0.2f);
                case GuessKind.PhoneticNeighbour:
                    return new Color(1f, 0.37f, 0.64f);
                case GuessKind.Salience:
                    return new Color(0.95f, 0.3f, 0.3f);
                default:
                    return new Color(0.35f, 0.9f, 1f);
            }
        }

        private void LateUpdate()
        {
            if (!visible)
            {
                return;
            }

            if (target == null)
            {
                Hide();
                return;
            }

            Vector3 position = target.position;
            position.y = 0.06f;
            transform.position = position;

            ring.Rotate(Vector3.up, spinSpeed * Time.deltaTime, Space.Self);

            float pulse = 1.6f + Mathf.Sin(Time.time * 7f) * 0.7f;
            Color emission = tint * pulse;

            for (int i = 0; i < shards.Length; i++)
            {
                if (shards[i] == null)
                {
                    continue;
                }

                shards[i].GetPropertyBlock(block);
                block.SetColor(EmissionColorId, emission);
                shards[i].SetPropertyBlock(block);
            }

            float breathe = 1f + Mathf.Sin(Time.time * 3.5f) * 0.045f;
            ring.localScale = new Vector3(breathe, 1f, breathe);
        }
    }
}
