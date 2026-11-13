using GroundingGame.Companion;
using GroundingGame.Player;
using GroundingGame.Stall;
using GroundingGame.World;
using UnityEditor;
using UnityEngine;
using UnityEngine.AI;

namespace GroundingGame.EditorTools
{
    /// <summary>Which silhouette a piece of stock is dressed as. Shape tags stay truthful.</summary>
    public enum StockKind
    {
        Crate,
        Berry,
        Shard,
        PowerCell,
        Flask,
        Plant,
        Lamp,
        Critter,
        Wrench
    }

    /// <summary>Describes one piece of stock so the market can be authored as a table of data.</summary>
    public class StockSpec
    {
        public string id;
        public string display;
        public StockKind kind = StockKind.Crate;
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
            var go = new GameObject(spec.display);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = position;
            go.layer = interactableLayer;

            FitCollider(go, spec);

            var body = go.AddComponent<Rigidbody>();
            body.mass = 1.2f;
            body.linearDamping = 0.6f;
            body.angularDamping = 1.4f;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;

            go.AddComponent<Carryable>();
            go.AddComponent<HighlightDriver>();

            var visual = new GameObject("Visual").transform;
            visual.SetParent(go.transform, false);
            DressStock(spec, visual);
            visual.localScale = Vector3.one * ReadScale(spec.kind);

            var anchor = new GameObject("PointAnchor");
            anchor.transform.SetParent(go.transform, false);
            anchor.transform.localPosition = Vector3.up * (spec.scale.y * 0.55f + 0.28f);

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

        private static void FitCollider(GameObject go, StockSpec spec)
        {
            Vector3 size = spec.scale * ReadScale(spec.kind);

            switch (spec.kind)
            {
                case StockKind.Berry:
                case StockKind.Lamp:
                    var sphere = go.AddComponent<SphereCollider>();
                    sphere.radius = Mathf.Max(size.x, Mathf.Max(size.y, size.z)) * 0.5f;
                    break;

                case StockKind.Shard:
                case StockKind.PowerCell:
                case StockKind.Flask:
                case StockKind.Plant:
                    var capsule = go.AddComponent<CapsuleCollider>();
                    capsule.direction = 1;
                    capsule.height = size.y;
                    capsule.radius = Mathf.Max(size.x, size.z) * 0.5f;
                    break;

                default:
                    var box = go.AddComponent<BoxCollider>();
                    box.size = size;
                    break;
            }
        }

        private static float ReadScale(StockKind kind)
        {
            switch (kind)
            {
                case StockKind.Berry:
                    return 1.15f;
                case StockKind.Shard:
                    return 1.25f;
                case StockKind.Lamp:
                case StockKind.Plant:
                case StockKind.Wrench:
                case StockKind.Crate:
                    return 1.7f;
                default:
                    return 1.45f;
            }
        }

        private static void DressStock(StockSpec spec, Transform visual)
        {
            Material body = MaterialLibrary.Get(
                "Stock_" + spec.id,
                spec.color,
                spec.metallic,
                spec.smoothness,
                spec.emission);

            switch (spec.kind)
            {
                case StockKind.Crate:
                    DressCrate(visual, spec, body);
                    break;
                case StockKind.Berry:
                    DressBerry(visual, spec, body);
                    break;
                case StockKind.Shard:
                    DressShard(visual, spec, body);
                    break;
                case StockKind.PowerCell:
                    DressPowerCell(visual, spec, body);
                    break;
                case StockKind.Flask:
                    DressFlask(visual, spec, body);
                    break;
                case StockKind.Plant:
                    DressPlant(visual, spec, body);
                    break;
                case StockKind.Lamp:
                    DressLamp(visual, spec, body);
                    break;
                case StockKind.Critter:
                    DressCritter(visual, spec, body);
                    break;
                case StockKind.Wrench:
                    DressWrench(visual, spec, body);
                    break;
            }
        }

        private static GameObject Part(
            PrimitiveType type,
            string name,
            Transform parent,
            Vector3 position,
            Vector3 scale,
            Material material,
            Vector3 euler)
        {
            GameObject go = Primitive(type, name, parent, position, scale, material, 0, false);
            if (euler.sqrMagnitude > 0.001f)
            {
                go.transform.localRotation = Quaternion.Euler(euler);
            }

            return go;
        }

        private static Material Shade(string name, Color color, float metallic, float smoothness, Color? emission = null)
        {
            return MaterialLibrary.Get(name, color, metallic, smoothness, emission);
        }

        private static Color Darken(Color color, float amount)
        {
            return Color.Lerp(color, new Color(0.04f, 0.04f, 0.06f), amount);
        }

        private static Color Lighten(Color color, float amount)
        {
            return Color.Lerp(color, Color.white, amount);
        }

        private static void DressCrate(Transform visual, StockSpec spec, Material body)
        {
            Material band = Shade("Stock_CrateBand_" + spec.id, Darken(spec.color, 0.45f), 0.15f, 0.28f);
            Material metal = Shade("Stock_CrateMetal", new Color(0.42f, 0.4f, 0.38f), 0.72f, 0.45f);
            Material lid = Shade("Stock_CrateLid_" + spec.id, Lighten(spec.color, 0.12f), 0f, 0.32f);

            Part(PrimitiveType.Cube, "Body", visual, Vector3.zero, new Vector3(0.5f, 0.46f, 0.5f), body, Vector3.zero);
            Part(PrimitiveType.Cube, "Lid", visual, new Vector3(0f, 0.26f, 0f), new Vector3(0.54f, 0.08f, 0.54f), lid, Vector3.zero);
            Part(PrimitiveType.Cube, "Band", visual, new Vector3(0f, 0.02f, 0f), new Vector3(0.52f, 0.07f, 0.52f), band, Vector3.zero);
            Part(PrimitiveType.Cube, "HandleL", visual, new Vector3(-0.2f, 0.32f, 0f), new Vector3(0.06f, 0.04f, 0.18f), metal, Vector3.zero);
            Part(PrimitiveType.Cube, "HandleR", visual, new Vector3(0.2f, 0.32f, 0f), new Vector3(0.06f, 0.04f, 0.18f), metal, Vector3.zero);
            Part(PrimitiveType.Cube, "Latch", visual, new Vector3(0f, 0.22f, 0.27f), new Vector3(0.1f, 0.08f, 0.04f), metal, Vector3.zero);
        }

        private static void DressBerry(Transform visual, StockSpec spec, Material body)
        {
            Material stem = Shade("Stock_Stem", new Color(0.32f, 0.2f, 0.1f), 0f, 0.25f);
            Material leaf = Shade("Stock_Leaf", new Color(0.28f, 0.72f, 0.32f), 0f, 0.4f);

            Part(PrimitiveType.Sphere, "Core", visual, new Vector3(0f, 0.02f, 0f), Vector3.one * 0.24f, body, Vector3.zero);
            Part(PrimitiveType.Sphere, "LobeA", visual, new Vector3(0.12f, 0.03f, 0.04f), Vector3.one * 0.18f, body, Vector3.zero);
            Part(PrimitiveType.Sphere, "LobeB", visual, new Vector3(-0.11f, 0.04f, 0.06f), Vector3.one * 0.17f, body, Vector3.zero);
            Part(PrimitiveType.Sphere, "LobeC", visual, new Vector3(0.03f, 0.1f, -0.11f), Vector3.one * 0.16f, body, Vector3.zero);
            Part(PrimitiveType.Sphere, "LobeD", visual, new Vector3(-0.04f, -0.07f, -0.05f), Vector3.one * 0.15f, body, Vector3.zero);
            Part(PrimitiveType.Cylinder, "Stem", visual, new Vector3(0.02f, 0.22f, -0.02f), new Vector3(0.028f, 0.07f, 0.028f), stem, new Vector3(8f, 0f, 12f));
            Part(PrimitiveType.Cube, "Leaf", visual, new Vector3(0.1f, 0.28f, 0.02f), new Vector3(0.16f, 0.02f, 0.08f), leaf, new Vector3(0f, 25f, 18f));
        }

        private static void DressShard(Transform visual, StockSpec spec, Material body)
        {
            float tall = spec.sizeTag == SizeTag.Large ? 1f : 0.58f;
            Material core = Shade(
                "Stock_ShardCore_" + spec.id,
                Lighten(spec.color, 0.2f),
                0.15f,
                0.92f,
                spec.emission * 1.2f);

            Part(PrimitiveType.Capsule, "Spine", visual, Vector3.zero, new Vector3(0.16f, 0.34f * tall, 0.16f), body, Vector3.zero);
            Part(PrimitiveType.Cube, "FacetA", visual, new Vector3(0.02f, 0.04f, 0f), new Vector3(0.18f, 0.62f * tall, 0.18f), body, new Vector3(18f, 35f, 12f));
            Part(PrimitiveType.Cube, "FacetB", visual, new Vector3(-0.04f, -0.02f, 0.02f), new Vector3(0.12f, 0.5f * tall, 0.12f), core, new Vector3(-22f, -18f, 40f));
            Part(PrimitiveType.Cube, "Tip", visual, new Vector3(0f, 0.34f * tall, 0f), new Vector3(0.08f, 0.16f * tall, 0.08f), core, new Vector3(45f, 20f, 10f));
        }

        private static void DressPowerCell(Transform visual, StockSpec spec, Material body)
        {
            Material metal = Shade("Stock_CellMetal", new Color(0.55f, 0.56f, 0.6f), 0.85f, 0.7f);
            Material ring = Shade("Stock_CellRing", spec.color, 0.2f, 0.85f, spec.emission);

            Part(PrimitiveType.Cylinder, "Can", visual, Vector3.zero, new Vector3(0.22f, 0.2f, 0.22f), body, Vector3.zero);
            Part(PrimitiveType.Cylinder, "CapTop", visual, new Vector3(0f, 0.2f, 0f), new Vector3(0.23f, 0.03f, 0.23f), metal, Vector3.zero);
            Part(PrimitiveType.Cylinder, "CapBottom", visual, new Vector3(0f, -0.2f, 0f), new Vector3(0.23f, 0.03f, 0.23f), metal, Vector3.zero);
            Part(PrimitiveType.Cylinder, "Glow", visual, Vector3.zero, new Vector3(0.24f, 0.04f, 0.24f), ring, Vector3.zero);
            Part(PrimitiveType.Cylinder, "Post", visual, new Vector3(0f, 0.26f, 0f), new Vector3(0.07f, 0.05f, 0.07f), metal, Vector3.zero);
            Part(PrimitiveType.Cylinder, "Nub", visual, new Vector3(0f, 0.32f, 0f), new Vector3(0.04f, 0.03f, 0.04f), ring, Vector3.zero);
        }

        private static void DressFlask(Transform visual, StockSpec spec, Material body)
        {
            Material glass = body;
            Material liquid = Shade("Stock_FlaskLiquid", new Color(0.25f, 0.85f, 0.95f), 0f, 0.95f, new Color(0.2f, 0.7f, 0.9f) * 0.8f);
            Material cork = Shade("Stock_Cork", new Color(0.55f, 0.38f, 0.22f), 0f, 0.22f);
            Material lip = Shade("Stock_FlaskLip", Lighten(spec.color, 0.15f), 0.05f, 0.9f);

            Part(PrimitiveType.Sphere, "Bulb", visual, new Vector3(0f, -0.06f, 0f), Vector3.one * 0.34f, glass, Vector3.zero);
            Part(PrimitiveType.Sphere, "Liquid", visual, new Vector3(0f, -0.08f, 0f), Vector3.one * 0.24f, liquid, Vector3.zero);
            Part(PrimitiveType.Cylinder, "Neck", visual, new Vector3(0f, 0.16f, 0f), new Vector3(0.09f, 0.14f, 0.09f), glass, Vector3.zero);
            Part(PrimitiveType.Cylinder, "Lip", visual, new Vector3(0f, 0.3f, 0f), new Vector3(0.12f, 0.025f, 0.12f), lip, Vector3.zero);
            Part(PrimitiveType.Cylinder, "Cork", visual, new Vector3(0f, 0.36f, 0f), new Vector3(0.08f, 0.05f, 0.08f), cork, Vector3.zero);
        }

        private static void DressPlant(Transform visual, StockSpec spec, Material body)
        {
            Material pot = Shade("Stock_Pot", new Color(0.72f, 0.38f, 0.22f), 0f, 0.3f);
            Material rim = Shade("Stock_PotRim", new Color(0.58f, 0.3f, 0.18f), 0f, 0.28f);
            Material soil = Shade("Stock_Soil", new Color(0.22f, 0.14f, 0.08f), 0f, 0.18f);
            Material stem = Shade("Stock_PlantStem", new Color(0.22f, 0.45f, 0.2f), 0f, 0.35f);

            Part(PrimitiveType.Cylinder, "Pot", visual, new Vector3(0f, -0.16f, 0f), new Vector3(0.28f, 0.12f, 0.28f), pot, Vector3.zero);
            Part(PrimitiveType.Cylinder, "Rim", visual, new Vector3(0f, -0.04f, 0f), new Vector3(0.3f, 0.03f, 0.3f), rim, Vector3.zero);
            Part(PrimitiveType.Sphere, "Soil", visual, new Vector3(0f, -0.02f, 0f), Vector3.one * 0.22f, soil, Vector3.zero);
            Part(PrimitiveType.Cylinder, "Stem", visual, new Vector3(0f, 0.12f, 0f), new Vector3(0.035f, 0.14f, 0.035f), stem, Vector3.zero);
            Part(PrimitiveType.Sphere, "LeafA", visual, new Vector3(0.12f, 0.28f, 0.02f), new Vector3(0.28f, 0.08f, 0.16f), body, new Vector3(0f, 20f, 30f));
            Part(PrimitiveType.Sphere, "LeafB", visual, new Vector3(-0.12f, 0.34f, -0.02f), new Vector3(0.26f, 0.07f, 0.15f), body, new Vector3(10f, -30f, -24f));
            Part(PrimitiveType.Sphere, "LeafC", visual, new Vector3(0.02f, 0.46f, 0.04f), new Vector3(0.2f, 0.07f, 0.14f), body, new Vector3(-12f, 10f, 6f));
        }

        private static void DressLamp(Transform visual, StockSpec spec, Material body)
        {
            Material stand = Shade("Stock_LampStand", new Color(0.14f, 0.14f, 0.16f), 0.55f, 0.5f);
            Material glow = Shade("Stock_LampGlow", spec.color, 0f, 0.85f, spec.emission);

            Part(PrimitiveType.Cylinder, "Base", visual, new Vector3(0f, -0.2f, 0f), new Vector3(0.28f, 0.04f, 0.28f), stand, Vector3.zero);
            Part(PrimitiveType.Cylinder, "Stem", visual, new Vector3(0f, -0.04f, 0f), new Vector3(0.045f, 0.16f, 0.045f), stand, Vector3.zero);
            Part(PrimitiveType.Cylinder, "Shade", visual, new Vector3(0f, 0.16f, 0f), new Vector3(0.46f, 0.07f, 0.46f), stand, Vector3.zero);
            Part(PrimitiveType.Sphere, "Bulb", visual, new Vector3(0f, 0.1f, 0f), Vector3.one * 0.18f, glow, Vector3.zero);
            Part(PrimitiveType.Sphere, "Highlight", visual, new Vector3(-0.04f, 0.14f, 0.06f), Vector3.one * 0.05f, body, Vector3.zero);
        }

        private static void DressCritter(Transform visual, StockSpec spec, Material body)
        {
            Material belly = Shade("Stock_CritterBelly", Lighten(spec.color, 0.25f), 0f, 0.45f);
            Material eye = Shade("Stock_CritterEye", new Color(0.08f, 0.08f, 0.1f), 0f, 0.9f, new Color(0.9f, 0.4f, 0.7f) * 0.8f);
            Material snout = Shade("Stock_CritterSnout", new Color(0.95f, 0.82f, 0.78f), 0f, 0.4f);

            Part(PrimitiveType.Capsule, "Body", visual, new Vector3(0f, 0f, 0f), new Vector3(0.22f, 0.16f, 0.22f), body, new Vector3(90f, 0f, 0f));
            Part(PrimitiveType.Sphere, "Head", visual, new Vector3(0f, 0.08f, 0.16f), Vector3.one * 0.2f, body, Vector3.zero);
            Part(PrimitiveType.Sphere, "Belly", visual, new Vector3(0f, -0.04f, 0.02f), new Vector3(0.18f, 0.14f, 0.22f), belly, Vector3.zero);
            Part(PrimitiveType.Capsule, "EarL", visual, new Vector3(-0.08f, 0.2f, 0.14f), new Vector3(0.06f, 0.08f, 0.06f), body, new Vector3(12f, 0f, -18f));
            Part(PrimitiveType.Capsule, "EarR", visual, new Vector3(0.08f, 0.2f, 0.14f), new Vector3(0.06f, 0.08f, 0.06f), body, new Vector3(12f, 0f, 18f));
            Part(PrimitiveType.Sphere, "EyeL", visual, new Vector3(-0.05f, 0.12f, 0.24f), Vector3.one * 0.055f, eye, Vector3.zero);
            Part(PrimitiveType.Sphere, "EyeR", visual, new Vector3(0.05f, 0.12f, 0.24f), Vector3.one * 0.055f, eye, Vector3.zero);
            Part(PrimitiveType.Sphere, "Snout", visual, new Vector3(0f, 0.06f, 0.26f), new Vector3(0.08f, 0.06f, 0.08f), snout, Vector3.zero);
            Part(PrimitiveType.Cylinder, "LegFL", visual, new Vector3(-0.08f, -0.12f, 0.08f), new Vector3(0.04f, 0.05f, 0.04f), body, Vector3.zero);
            Part(PrimitiveType.Cylinder, "LegFR", visual, new Vector3(0.08f, -0.12f, 0.08f), new Vector3(0.04f, 0.05f, 0.04f), body, Vector3.zero);
            Part(PrimitiveType.Cylinder, "LegBL", visual, new Vector3(-0.08f, -0.12f, -0.08f), new Vector3(0.04f, 0.05f, 0.04f), body, Vector3.zero);
            Part(PrimitiveType.Cylinder, "LegBR", visual, new Vector3(0.08f, -0.12f, -0.08f), new Vector3(0.04f, 0.05f, 0.04f), body, Vector3.zero);
            Part(PrimitiveType.Capsule, "Tail", visual, new Vector3(0f, 0.04f, -0.18f), new Vector3(0.05f, 0.08f, 0.05f), body, new Vector3(70f, 0f, 0f));
        }

        private static void DressWrench(Transform visual, StockSpec spec, Material body)
        {
            Material grip = Shade("Stock_WrenchGrip", Darken(spec.color, 0.35f), 0.4f, 0.35f);

            Part(PrimitiveType.Cube, "Handle", visual, new Vector3(0f, 0f, -0.06f), new Vector3(0.07f, 0.07f, 0.36f), grip, Vector3.zero);
            Part(PrimitiveType.Cylinder, "Neck", visual, new Vector3(0f, 0f, 0.14f), new Vector3(0.08f, 0.04f, 0.08f), body, new Vector3(90f, 0f, 0f));
            Part(PrimitiveType.Cube, "JawTop", visual, new Vector3(0f, 0.07f, 0.22f), new Vector3(0.2f, 0.05f, 0.08f), body, Vector3.zero);
            Part(PrimitiveType.Cube, "JawBottom", visual, new Vector3(0f, -0.07f, 0.22f), new Vector3(0.2f, 0.05f, 0.08f), body, Vector3.zero);
            Part(PrimitiveType.Cube, "JawBack", visual, new Vector3(-0.08f, 0f, 0.22f), new Vector3(0.05f, 0.14f, 0.08f), body, Vector3.zero);
            Part(PrimitiveType.Cylinder, "Pin", visual, new Vector3(0.02f, 0f, 0.22f), new Vector3(0.035f, 0.03f, 0.035f), grip, new Vector3(90f, 0f, 0f));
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
