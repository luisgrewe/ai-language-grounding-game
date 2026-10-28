using System.Collections.Generic;
using UnityEngine;

namespace GroundingGame.World
{
    /// <summary>
    /// Every live interactable in the scene. Objects self-register on enable, so the list stays
    /// correct when stock is carried away, sold or destroyed.
    /// </summary>
    public static class WorldRegistry
    {
        private static readonly List<InteractableObject> objects = new List<InteractableObject>();

        public static IReadOnlyList<InteractableObject> All { get { return objects; } }

        public static void Register(InteractableObject obj)
        {
            if (obj != null && !objects.Contains(obj))
            {
                objects.Add(obj);
            }
        }

        public static void Unregister(InteractableObject obj)
        {
            objects.Remove(obj);
        }

        public static InteractableObject Find(string objectId)
        {
            if (string.IsNullOrEmpty(objectId))
            {
                return null;
            }

            for (int i = 0; i < objects.Count; i++)
            {
                if (objects[i] != null && objects[i].ObjectId == objectId)
                {
                    return objects[i];
                }
            }

            return null;
        }

        public static ObjectDescriptor DescriptorFor(string objectId)
        {
            InteractableObject obj = Find(objectId);
            return obj != null ? obj.Descriptor : null;
        }

        /// <summary>Objects the alien could plausibly go and fetch right now.</summary>
        public static List<InteractableObject> Fetchable()
        {
            var result = new List<InteractableObject>();
            for (int i = 0; i < objects.Count; i++)
            {
                InteractableObject obj = objects[i];
                if (obj == null || obj.Carryable == null)
                {
                    continue;
                }

                if (obj.Carryable.IsHeld)
                {
                    continue;
                }

                result.Add(obj);
            }

            return result;
        }

        public static void Clear()
        {
            objects.Clear();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetOnPlay()
        {
            objects.Clear();
        }
    }
}
