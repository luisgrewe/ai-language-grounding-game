using GroundingGame.Companion;
using GroundingGame.Player;
using GroundingGame.Stall;
using GroundingGame.World;
using UnityEditor;
using UnityEngine;
using UnityEngine.AI;

namespace GroundingGame.EditorTools
{
    /// <summary>Describes one piece of stock so the market can be authored as a table of data.</summary>
    public class StockSpec
    {
        public string id;
        public string display;
        public PrimitiveType primitive = PrimitiveType.Cube;
        public Vector3 scale = Vector3.one * 0.5f;
        public Color color = Color.gray;
        public float smoothness = 0.35f;
        public float metallic = 0f;
        public Color emission = Color.black;

        public ColorTag colorTag;
        public ShapeTag shapeTag;
        public SizeTag sizeTag = SizeTag.Medium;
        public CategoryTag categoryTag;
        public float salience = 0.3f;

        public string[] canonicalWords = new string[0];
        public HazardTags hazards = HazardTags.None;
    }

    /// <summary>
    /// Builds the objects the generated scene is made of. Everything is a Unity primitive with a
    /// generated URP material, so the project needs no imported art to be playable.
    /// </summary>
    public static class PrefabFactory
    {
        public static GameObject Primitive(
            PrimitiveType type,
            string name,
            Transform parent,
            Vector3 position,
            Vector3 scale,
            Material material,
            int layer = 0,
            bool keepCollider = true)
        {
            GameObject go = GameObject.CreatePrimitive(type);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = position;
            go.transform.localScale = scale;
            go.layer = layer;

            if (material != null)
            {
                go.GetComponent<Renderer>().sharedMaterial = material;
            }

            if (!keepCollider)
            {
                var collider = go.GetComponent<Collider>();
                if (collider != null)
                {
                    Object.DestroyImmediate(collider);
                }
            }

            return go;
        }

        /// <summary>A carryable, pointable, teachable piece of stock.</summary>
        public static GameObject StockItem(StockSpec spec, Transform parent, Vector3 position, int interactableLayer)
        {
            Material material = MaterialLibrary.Get(
                "Stock_" + spec.id,
                spec.color,
                spec.metallic,
                spec.smoothness,
                spec.emission);

            GameObject go = Primitive(spec.primitive, spec.display, parent, position, spec.scale, material, interactableLayer);

            var body = go.AddComponent<Rigidbody>();
            body.mass = 1.2f;
            body.linearDamping = 0.6f;
            body.angularDamping = 1.4f;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;

            go.AddComponent<Carryable>();
            go.AddComponent<HighlightDriver>();

            var anchor = new GameObject("PointAnchor");
            anchor.transform.SetParent(go.transform, false);
            anchor.transform.localPosition = Vector3.up * 0.9f;

            var descriptor = new ObjectDescriptor(
                spec.colorTag,
                spec.shapeTag,
                spec.sizeTag,
                spec.categoryTag,
                spec.salience);

            var interactable = go.AddComponent<InteractableObject>();
            interactable.Configure(spec.id, spec.display, descriptor, spec.canonicalWords, spec.hazards, anchor.transform);

            return go;
        }

        /// <summary>The first-person trader rig: controller, camera, pointing ray and carry anchor.</summary>
        public static PlayerController BuildPlayerRig(Transform parent, Vector3 position, int playerLayer, out Camera viewCamera, out SelectionController selection, out PlayerCarry carry)
        {
            var root = new GameObject("Player");
            root.transform.SetParent(parent, false);
            root.transform.position = position;
            root.layer = playerLayer;

            var controller = root.AddComponent<CharacterController>();
            controller.height = 1.8f;
            controller.radius = 0.32f;
            controller.center = new Vector3(0f, 0.9f, 0f);
            controller.slopeLimit = 50f;
            controller.stepOffset = 0.35f;

            var pivot = new GameObject("CameraPivot");
            pivot.transform.SetParent(root.transform, false);
            pivot.transform.localPosition = new Vector3(0f, 1.66f, 0f);

            var cameraGo = new GameObject("MainCamera");
            cameraGo.tag = "MainCamera";
            cameraGo.transform.SetParent(pivot.transform, false);

            viewCamera = cameraGo.AddComponent<Camera>();
            viewCamera.fieldOfView = 68f;
            viewCamera.nearClipPlane = 0.08f;
            viewCamera.farClipPlane = 220f;
            cameraGo.AddComponent<AudioListener>();

            selection = cameraGo.AddComponent<SelectionController>();

            // Everything except the player's own capsule, so walls correctly block pointing while
            // the camera sitting inside the player collider does not.
            LayerMask mask = ~(1 << playerLayer);
            selection.Configure(viewCamera, mask);

            var hold = new GameObject("HoldAnchor");
            hold.transform.SetParent(pivot.transform, false);
            hold.transform.localPosition = new Vector3(0.42f, -0.3f, 0.78f);

            var playerController = root.AddComponent<PlayerController>();
            playerController.Configure(pivot.transform);

            carry = root.AddComponent<PlayerCarry>();
            carry.Configure(hold.transform, selection);

            return playerController;
        }

        /// <summary>The alien: a bobbing capsule with oversized eyes and an antenna.</summary>
        public static CompanionBrain BuildAlien(Transform parent, Vector3 position)
        {
            var root = new GameObject("Alien Assistant");
            root.transform.SetParent(parent, false);
            root.transform.position = position;

            var agent = root.AddComponent<NavMeshAgent>();
            agent.radius = 0.38f;
            agent.height = 1.5f;
            agent.speed = 4.4f;
            agent.angularSpeed = 620f;
            agent.acceleration = 22f;
            agent.stoppingDistance = 0.7f;
            agent.autoBraking = true;

            Material skin = MaterialLibrary.Get("Alien_Skin", new Color(0.45f, 0.86f, 0.62f), 0f, 0.5f);
            Material eye = MaterialLibrary.Get("Alien_Eye", new Color(0.03f, 0.04f, 0.06f), 0f, 0.9f, new Color(0.2f, 0.9f, 1f) * 1.4f);
            Material tip = MaterialLibrary.Get("Alien_Tip", new Color(0.1f, 0.1f, 0.12f), 0f, 0.6f, new Color(1f, 0.55f, 0.9f) * 2.4f);

            var visual = new GameObject("Body");
            visual.transform.SetParent(root.transform, false);
            visual.transform.localPosition = new Vector3(0f, 0.62f, 0f);

            Primitive(PrimitiveType.Capsule, "Torso", visual.transform, Vector3.zero, new Vector3(0.62f, 0.52f, 0.62f), skin, 0, false);
            Primitive(PrimitiveType.Sphere, "EyeLeft", visual.transform, new Vector3(-0.15f, 0.3f, 0.26f), Vector3.one * 0.2f, eye, 0, false);
            Primitive(PrimitiveType.Sphere, "EyeRight", visual.transform, new Vector3(0.15f, 0.3f, 0.26f), Vector3.one * 0.2f, eye, 0, false);
            Primitive(PrimitiveType.Cylinder, "Antenna", visual.transform, new Vector3(0f, 0.62f, 0f), new Vector3(0.04f, 0.2f, 0.04f), skin, 0, false);
            Primitive(PrimitiveType.Sphere, "AntennaTip", visual.transform, new Vector3(0f, 0.86f, 0f), Vector3.one * 0.12f, tip, 0, false);

            var carryAnchor = new GameObject("CarryAnchor");
            carryAnchor.transform.SetParent(root.transform, false);
            carryAnchor.transform.localPosition = new Vector3(0f, 0.95f, 0.52f);

            root.AddComponent<MischiefDriver>();

            var brain = root.AddComponent<CompanionBrain>();
            brain.Configure(carryAnchor.transform, visual.transform);

            return brain;
        }

        /// <summary>Saves the customer prefab the stall instantiates at runtime.</summary>
        public static GameObject BuildCustomerPrefab(string path)
        {
            Material coat = MaterialLibrary.Get("Customer_Coat", new Color(0.55f, 0.58f, 0.74f), 0f, 0.3f);
            Material mood = MaterialLibrary.Get("Customer_Mood", new Color(0.3f, 0.9f, 0.4f), 0f, 0.6f, new Color(0.3f, 0.9f, 0.4f) * 1.2f);

            var root = new GameObject("Customer");

            GameObject bodyVisual = Primitive(PrimitiveType.Capsule, "Body", root.transform, new Vector3(0f, 0.9f, 0f), new Vector3(0.6f, 0.9f, 0.6f), coat);
            Object.DestroyImmediate(bodyVisual.GetComponent<Collider>());

            var collider = root.AddComponent<CapsuleCollider>();
            collider.height = 1.8f;
            collider.radius = 0.32f;
            collider.center = new Vector3(0f, 0.9f, 0f);

            GameObject indicator = Primitive(PrimitiveType.Sphere, "Mood", root.transform, new Vector3(0f, 2.1f, 0f), Vector3.one * 0.26f, mood, 0, false);

            var customer = root.AddComponent<Customer>();
            customer.Configure(indicator.transform);

            MaterialLibrary.EnsureFolder("Assets/Game", "Prefabs");

            GameObject saved = PrefabUtility.SaveAsPrefabAsset(root, path);
            Object.DestroyImmediate(root);

            return saved;
        }
    }
}
