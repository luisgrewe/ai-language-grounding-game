using System.Collections.Generic;
using UnityEngine;

namespace GroundingGame.World
{
    /// <summary>
    /// Makes the shelf readable from the counter in the scene that is already open. A later scene
    /// rebuild bakes the same silhouettes, and this pass leaves those alone.
    /// </summary>
    public static class ShelfReadability
    {
        public static void Apply()
        {
            IReadOnlyList<InteractableObject> all = WorldRegistry.All;
            for (int i = 0; i < all.Count; i++)
            {
                InteractableObject item = all[i];
                if (item == null)
                {
                    continue;
                }

                Transform visual = item.transform.Find("Visual");
                if (visual == null || visual.localScale.x > 1.2f)
                {
                    continue;
                }

                float scale = ScaleFor(item.ObjectId);
                if (item.ObjectId == "lamp")
                {
                    EnsureLampShade(visual);
                }

                visual.localScale = Vector3.one * scale;
                ScaleCollider(item, scale);
            }
        }

        private static float ScaleFor(string objectId)
        {
            if (objectId != null && objectId.StartsWith("berry"))
            {
                return 1.15f;
            }

            if (objectId != null && objectId.StartsWith("shard"))
            {
                return 1.25f;
            }

            if (objectId == "lamp" || objectId == "plant" || objectId == "wrench" ||
                (objectId != null && objectId.StartsWith("crate")))
            {
                return 1.7f;
            }

            return 1.45f;
        }

        private static void EnsureLampShade(Transform visual)
        {
            if (visual.Find("Shade") != null)
            {
                return;
            }

            var shade = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            shade.name = "Shade";
            shade.transform.SetParent(visual, false);
            shade.transform.localPosition = new Vector3(0f, 0.16f, 0f);
            shade.transform.localScale = new Vector3(0.46f, 0.07f, 0.46f);

            var collider = shade.GetComponent<Collider>();
            if (collider != null)
            {
                Object.Destroy(collider);
            }

            Renderer renderer = shade.GetComponent<Renderer>();
            if (renderer == null)
            {
                return;
            }

            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null)
            {
                return;
            }

            var material = new Material(shader);
            Color ink = new Color(0.12f, 0.12f, 0.14f);
            material.SetColor("_BaseColor", ink);
            material.color = ink;
            renderer.sharedMaterial = material;

            Transform globe = visual.Find("Globe");
            if (globe != null)
            {
                globe.localScale = Vector3.one * 0.16f;
                globe.localPosition = new Vector3(0f, 0.08f, 0f);
            }
        }

        private static void ScaleCollider(InteractableObject item, float scale)
        {
            var sphere = item.GetComponent<SphereCollider>();
            if (sphere != null)
            {
                sphere.radius *= scale;
                return;
            }

            var capsule = item.GetComponent<CapsuleCollider>();
            if (capsule != null)
            {
                capsule.radius *= scale;
                capsule.height *= scale;
                return;
            }

            var box = item.GetComponent<BoxCollider>();
            if (box != null)
            {
                box.size *= scale;
            }
        }
    }
}
