using UnityEngine;

namespace GroundingGame.Player
{
    /// <summary>
    /// Emission tint for whatever the player is pointing at. Driven through a property block so no
    /// custom shader is needed and no per-object material copies leak.
    /// </summary>
    public class HighlightDriver : MonoBehaviour
    {
        [SerializeField] private Color highlightColor = new Color(0.45f, 0.95f, 1f);
        [SerializeField] private float pulseSpeed = 3.4f;

        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        private Renderer[] renderers;
        private MaterialPropertyBlock block;
        private bool highlighted;

        private void Awake()
        {
            renderers = GetComponentsInChildren<Renderer>();
            block = new MaterialPropertyBlock();
        }

        public void SetHighlighted(bool value)
        {
            highlighted = value;

            if (!highlighted)
            {
                Apply(Color.black);
            }
        }

        private void Update()
        {
            if (!highlighted)
            {
                return;
            }

            float pulse = 0.55f + 0.45f * Mathf.Sin(Time.time * pulseSpeed);
            Apply(highlightColor * pulse);
        }

        private void Apply(Color emission)
        {
            if (renderers == null)
            {
                return;
            }

            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer renderer = renderers[i];
                if (renderer == null)
                {
                    continue;
                }

                renderer.GetPropertyBlock(block);
                block.SetColor(EmissionColorId, emission);
                renderer.SetPropertyBlock(block);
            }
        }

        private void OnDisable()
        {
            if (highlighted)
            {
                SetHighlighted(false);
            }
        }
    }
}
