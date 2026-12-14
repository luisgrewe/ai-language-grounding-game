using System.Collections.Generic;
using UnityEngine;

namespace GroundingGame.World
{
    /// <summary>
    /// Physical pickup. Mis-fetching only lands as comedy if the wrong object is genuinely carried
    /// across the market and handed to a stranger, so stock is real rigidbodies rather than icons.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public class Carryable : MonoBehaviour
    {
        private const float ReturnSeconds = 0.28f;
        private static readonly List<Carryable> all = new List<Carryable>();
        public static event System.Action StockRemoved;

        [SerializeField] private float followSpeed = 14f;

        private Rigidbody body;
        private RigidbodyInterpolation dropInterpolation;
        private Collider[] colliders;
        private Transform holdAnchor;

        private Vector3 homePosition;
        private Quaternion homeRotation;
        private bool homeAligned;
        private float returnProgress = -1f;
        private Vector3 returnFrom;
        private Quaternion returnFromRotation;

        public bool IsHeld { get { return holdAnchor != null; } }

        public Transform Holder { get { return holdAnchor; } }

        /// <summary>Where this item started the shift, which is the shelf space it belongs on.</summary>
        public Vector3 HomePosition { get { return homePosition; } }

        private void Awake()
        {
            body = GetComponent<Rigidbody>();
            dropInterpolation = body.interpolation;
            colliders = GetComponentsInChildren<Collider>();

            homePosition = transform.position;
            homeRotation = transform.rotation;
            all.Add(this);
        }

        private void OnDestroy()
        {
            all.Remove(this);
        }

        /// <summary>Restores all authored stock between shifts without resetting learned words.</summary>
        public static void RestockAll()
        {
            for (int i = all.Count - 1; i >= 0; i--)
            {
                if (all[i] == null)
                {
                    all.RemoveAt(i);
                    continue;
                }

                all[i].Restock();
            }
        }

        public static void RestockIfMissing(System.Predicate<InteractableObject> matches)
        {
            Carryable replacement = null;
            foreach (Carryable stock in all)
            {
                if (stock == null || !matches(stock.GetComponent<InteractableObject>())) continue;
                if (stock.gameObject.activeInHierarchy) return;
                if (replacement == null) replacement = stock;
            }

            if (replacement != null) replacement.Restock();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetOnPlay()
        {
            all.Clear();
            StockRemoved = null;
        }

        // ShelfReadability can resize the model after Awake. Align the visible base once,
        // before any pickup, instead of relying on gravity to settle an oversized collider.
        private void AlignHomeToStand()
        {
            if (homeAligned) return;
            homeAligned = true;
            var item = GetComponent<InteractableObject>();
            if (item == null || transform.parent == null) return;
            var stand = transform.parent.Find("Plinth_" + item.ObjectId);
            var visual = transform.Find("Visual");
            if (stand == null || visual == null || !stand.TryGetComponent<Collider>(out var support)) return;

            float bottom = float.PositiveInfinity;
            foreach (var mesh in visual.GetComponentsInChildren<MeshRenderer>())
                bottom = Mathf.Min(bottom, mesh.bounds.min.y);
            if (!float.IsInfinity(bottom))
                homePosition.y += support.bounds.max.y - bottom;
        }

        private void BeginManualMotion()
        {
            // Held and returning items move in LateUpdate. Physics interpolation would
            // otherwise overwrite those transforms between fixed steps.
            body.interpolation = RigidbodyInterpolation.None;
            body.isKinematic = true;
        }

        private void PlaceOnStand()
        {
            holdAnchor = null;
            returnProgress = -1f;
            // Teleport the physics pose as well as the interpolated visual pose. A sold
            // item may still have its last physics pose at the handover counter.
            BeginManualMotion();
            body.position = homePosition;
            body.rotation = homeRotation;
            transform.SetPositionAndRotation(homePosition, homeRotation);
            SetCollidersEnabled(true);
        }

        private void Restock()
        {
            gameObject.SetActive(true);
            AlignHomeToStand();
            PlaceOnStand();
        }

        public void PickUp(Transform anchor)
        {
            if (anchor == null)
            {
                return;
            }

            holdAnchor = anchor;
            returnProgress = -1f;

            BeginManualMotion();
            SetCollidersEnabled(false);
        }

        public void Drop(Vector3 impulse)
        {
            holdAnchor = null;
            returnProgress = -1f;
            SetCollidersEnabled(true);

            if (body != null)
            {
                body.position = transform.position;
                body.rotation = transform.rotation;
                body.isKinematic = false;
                body.interpolation = dropInterpolation;
                body.AddForce(impulse, ForceMode.Impulse);
            }
        }

        /// <summary>
        /// Puts the item back where it belongs instead of letting it tumble across the floor.
        /// The alien still drops things properly, so the mess stays its fault rather than being
        /// something the player has to tidy up after every mis-click.
        /// </summary>
        public void ReturnHome()
        {
            holdAnchor = null;
            SetCollidersEnabled(false);
            BeginManualMotion();

            returnFrom = transform.position;
            returnFromRotation = transform.rotation;
            returnProgress = 0f;
        }

        /// <summary>Removes the object from play once a customer has accepted it.</summary>
        public void Consume()
        {
            holdAnchor = null;
            gameObject.SetActive(false);
            StockRemoved?.Invoke();
        }

        private void SetCollidersEnabled(bool enabled)
        {
            if (colliders == null)
            {
                return;
            }

            for (int i = 0; i < colliders.Length; i++)
            {
                if (colliders[i] != null)
                {
                    colliders[i].enabled = enabled;
                }
            }
        }

        private void LateUpdate()
        {
            if (holdAnchor != null)
            {
                transform.position = Vector3.Lerp(transform.position, holdAnchor.position, followSpeed * Time.deltaTime);
                transform.rotation = Quaternion.Slerp(transform.rotation, holdAnchor.rotation, followSpeed * Time.deltaTime);
                return;
            }

            if (returnProgress < 0f)
            {
                return;
            }

            returnProgress += Time.deltaTime / ReturnSeconds;
            float t = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(returnProgress));

            transform.position = Vector3.Lerp(returnFrom, homePosition, t);
            transform.rotation = Quaternion.Slerp(returnFromRotation, homeRotation, t);

            if (returnProgress >= 1f)
            {
                PlaceOnStand();
            }
        }
    }
}
