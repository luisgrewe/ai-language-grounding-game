using System;
using GroundingGame.Core;
using GroundingGame.World;
using UnityEngine;

namespace GroundingGame.Player
{
    /// <summary>
    /// Pointing. A ray from the centre of the screen decides what the player is indicating, which
    /// is the gesture the whole teaching mechanic is built on.
    /// </summary>
    public class SelectionController : MonoBehaviour
    {
        [SerializeField] private Camera viewCamera;
        [SerializeField] private float maxDistance = 8f;
        [SerializeField] private LayerMask interactableMask = ~0;

        private InteractableObject hovered;
        private HighlightDriver hoveredHighlight;

        public InteractableObject Hovered { get { return hovered; } }

        public float MaxDistance { get { return maxDistance; } }

        public event Action<InteractableObject> HoverChanged;

        private void Update()
        {
            if (viewCamera == null)
            {
                return;
            }

            InteractableObject found = InputGate.UiCaptured ? hovered : Probe();

            if (found != hovered)
            {
                SetHovered(found);
            }
        }

        private InteractableObject Probe()
        {
            Ray ray = new Ray(viewCamera.transform.position, viewCamera.transform.forward);
            RaycastHit hit;

            if (!Physics.Raycast(ray, out hit, maxDistance, interactableMask, QueryTriggerInteraction.Ignore))
            {
                return null;
            }

            return hit.collider.GetComponentInParent<InteractableObject>();
        }

        private void SetHovered(InteractableObject next)
        {
            if (hoveredHighlight != null)
            {
                hoveredHighlight.SetHighlighted(false);
            }

            hovered = next;
            hoveredHighlight = hovered != null ? hovered.GetComponent<HighlightDriver>() : null;

            if (hoveredHighlight != null)
            {
                hoveredHighlight.SetHighlighted(true);
            }

            if (HoverChanged != null)
            {
                HoverChanged(hovered);
            }
        }

        public void Configure(Camera camera, LayerMask mask)
        {
            viewCamera = camera;
            interactableMask = mask;
        }
    }
}
