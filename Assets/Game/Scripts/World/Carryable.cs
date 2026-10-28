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
        [SerializeField] private float followSpeed = 14f;

        private Rigidbody body;
        private Collider[] colliders;
        private Transform holdAnchor;

        public bool IsHeld { get { return holdAnchor != null; } }

        public Transform Holder { get { return holdAnchor; } }

        private void Awake()
        {
            body = GetComponent<Rigidbody>();
            colliders = GetComponentsInChildren<Collider>();
        }

        public void PickUp(Transform anchor)
        {
            if (anchor == null)
            {
                return;
            }

            holdAnchor = anchor;

            if (body != null)
            {
                body.isKinematic = true;
                body.linearVelocity = Vector3.zero;
                body.angularVelocity = Vector3.zero;
            }

            SetCollidersEnabled(false);
        }

        public void Drop(Vector3 impulse)
        {
            holdAnchor = null;
            SetCollidersEnabled(true);

            if (body != null)
            {
                body.isKinematic = false;
                body.AddForce(impulse, ForceMode.Impulse);
            }
        }

        /// <summary>Removes the object from play once a customer has accepted it.</summary>
        public void Consume()
        {
            holdAnchor = null;
            gameObject.SetActive(false);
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
            if (holdAnchor == null)
            {
                return;
            }

            transform.position = Vector3.Lerp(transform.position, holdAnchor.position, followSpeed * Time.deltaTime);
            transform.rotation = Quaternion.Slerp(transform.rotation, holdAnchor.rotation, followSpeed * Time.deltaTime);
        }
    }
}
