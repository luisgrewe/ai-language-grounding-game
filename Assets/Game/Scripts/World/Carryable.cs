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
        private Collider[] colliders;
        private Transform holdAnchor;

        private Vector3 homePosition;
        private Quaternion homeRotation;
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

        private void Restock()
        {
            gameObject.SetActive(true);
            holdAnchor = null;
            returnProgress = -1f;
            transform.position = homePosition;
            transform.rotation = homeRotation;
            SetCollidersEnabled(true);

            if (body != null)
            {
                body.isKinematic = false;
                body.linearVelocity = Vector3.zero;
                body.angularVelocity = Vector3.zero;
            }
        }

        public void PickUp(Transform anchor)
        {
            if (anchor == null)
            {
                return;
            }

            holdAnchor = anchor;
            returnProgress = -1f;

            if (body != null && !body.isKinematic)
            {
                body.linearVelocity = Vector3.zero;
                body.angularVelocity = Vector3.zero;
                body.isKinematic = true;
            }
            else if (body != null)
            {
                body.isKinematic = true;
            }

            SetCollidersEnabled(false);
        }

        public void Drop(Vector3 impulse)
        {
            holdAnchor = null;
            returnProgress = -1f;
            SetCollidersEnabled(true);

            if (body != null)
            {
                body.isKinematic = false;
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
            SetCollidersEnabled(true);

            if (body != null)
            {
                if (!body.isKinematic)
                {
                    body.linearVelocity = Vector3.zero;
                    body.angularVelocity = Vector3.zero;
                }

                body.isKinematic = true;
            }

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
                returnProgress = -1f;

                if (body != null)
                {
                    body.isKinematic = false;
                }
            }
        }
    }
}
