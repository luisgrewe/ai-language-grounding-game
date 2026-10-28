using System;
using UnityEngine;

namespace GroundingGame.World
{
    /// <summary>
    /// Anything the player can point at and the alien can fetch. The attributes here are what the
    /// alien perceives; <see cref="CanonicalWords"/> is hidden ground truth used only for logging
    /// whether a taught mapping agrees with reality. The alien never reads it.
    /// </summary>
    [DisallowMultipleComponent]
    public class InteractableObject : MonoBehaviour
    {
        [SerializeField] private string objectId;
        [SerializeField] private string displayName;
        [SerializeField] private ObjectDescriptor descriptor = new ObjectDescriptor();

        [Tooltip("Ground truth only. Never used to resolve player language, only to log whether a taught mapping matches reality.")]
        [SerializeField] private string[] canonicalWords = new string[0];

        [SerializeField] private HazardTags hazardTags = HazardTags.None;
        [SerializeField] private Transform pointAnchor;

        public string ObjectId { get { return objectId; } }

        public string DisplayName { get { return string.IsNullOrEmpty(displayName) ? objectId : displayName; } }

        public ObjectDescriptor Descriptor { get { return descriptor; } }

        public string[] CanonicalWords { get { return canonicalWords; } }

        public HazardTags Hazards { get { return hazardTags; } }

        public bool IsFragile { get { return (hazardTags & HazardTags.Fragile) != 0; } }

        public bool IsHazard { get { return (hazardTags & HazardTags.Hazard) != 0; } }

        public bool IsAlive { get { return (hazardTags & HazardTags.Alive) != 0; } }

        public Carryable Carryable { get; private set; }

        public Vector3 PointPosition
        {
            get { return pointAnchor != null ? pointAnchor.position : transform.position; }
        }

        /// <summary>Walk-up position for the alien: just outside the object's footprint.</summary>
        public Vector3 ApproachPosition
        {
            get
            {
                Vector3 position = transform.position;
                position.y = 0f;
                return position;
            }
        }

        private void Awake()
        {
            Carryable = GetComponent<Carryable>();
        }

        private void OnEnable()
        {
            WorldRegistry.Register(this);
        }

        private void OnDisable()
        {
            WorldRegistry.Unregister(this);
        }

        /// <summary>True when a taught word happens to agree with this object's real name.</summary>
        public bool MatchesCanonicalWord(string word)
        {
            if (canonicalWords == null || string.IsNullOrEmpty(word))
            {
                return false;
            }

            for (int i = 0; i < canonicalWords.Length; i++)
            {
                if (string.Equals(canonicalWords[i], word, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>Used by the scene builder to author objects from code.</summary>
        public void Configure(string id, string display, ObjectDescriptor newDescriptor, string[] canonical, HazardTags hazards, Transform anchor)
        {
            objectId = id;
            displayName = display;
            descriptor = newDescriptor ?? new ObjectDescriptor();
            canonicalWords = canonical ?? new string[0];
            hazardTags = hazards;
            pointAnchor = anchor;
        }
    }
}
