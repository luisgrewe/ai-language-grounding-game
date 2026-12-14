using System.Collections.Generic;
using GroundingGame.Companion;
using GroundingGame.Core;
using GroundingGame.Persistence;
using GroundingGame.Player;
using GroundingGame.Stall;
using GroundingGame.Teaching;
using GroundingGame.UI;
using GroundingGame.World;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

namespace GroundingGame.EditorTools
{
    /// <summary>
    /// Generates the playable scene from code. Re-running it rebuilds deterministically rather than
    /// duplicating anything, which keeps the market reproducible and reviewable as a diff.
    /// </summary>
    public static class BaselineSceneBuilder
    {
        private const string ScenePath = "Assets/Scenes/ColonyMarket.unity";
        private const string DataFolder = "Assets/Game/Data";
        private const string CustomerPrefabPath = "Assets/Game/Prefabs/Customer.prefab";

        [MenuItem("Tools/AI Grounding Game/Build Baseline Scene", false, 10)]
        public static void BuildMenu()
        {
            Build();
            EditorUtility.DisplayDialog(
                "Stall 7",
                "Scene rebuilt at " + ScenePath + ".\n\nPress Play to open the shift.",
                "Nice");
        }

        /// <summary>Batch-mode entry point: -executeMethod GroundingGame.EditorTools.BaselineSceneBuilder.BuildFromCommandLine</summary>
        public static void BuildFromCommandLine()
        {
            Build();
            Debug.Log("[BaselineSceneBuilder] Scene generated at " + ScenePath);
        }

        [MenuItem("Tools/AI Grounding Game/Open Save Folder", false, 30)]
        public static void OpenSaveFolder()
        {
            string path = SaveSystem.ProfileDirectory;
            System.IO.Directory.CreateDirectory(path);
            EditorUtility.RevealInFinder(path);
        }

        [MenuItem("Tools/AI Grounding Game/Delete Saved Profiles", false, 31)]
        public static void DeleteProfiles()
        {
            string path = SaveSystem.ProfileDirectory;

            if (!System.IO.Directory.Exists(path))
            {
                EditorUtility.DisplayDialog("Stall 7", "No profiles to delete.", "OK");
                return;
            }

            if (!EditorUtility.DisplayDialog("Stall 7", "Delete all saved profiles in\n" + path + "?", "Delete", "Cancel"))
            {
                return;
            }

            System.IO.Directory.Delete(path, true);
            EditorUtility.DisplayDialog("Stall 7", "Profiles deleted.", "OK");
        }

        public static void Build()
        {
            TmpResourceSetup.EnsureImported();

            int interactableLayer = MaterialLibrary.EnsureLayer("Interactable");
            int playerLayer = MaterialLibrary.EnsureLayer("Player");

            MaterialLibrary.EnsureFolder("Assets", "Game");
            MaterialLibrary.EnsureFolder("Assets/Game", "Data");
            MaterialLibrary.EnsureFolder("Assets/Game", "Prefabs");
            MaterialLibrary.EnsureFolder("Assets/Game", "Settings");

            GameObject customerPrefab = PrefabFactory.BuildCustomerPrefab(CustomerPrefabPath);
            List<ShiftDefinition> shifts = BuildShiftData();
            VolumeProfile volumeProfile = BuildVolumeProfile();

            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            BuildLighting(volumeProfile);
            Transform world = BuildPlaza(interactableLayer);
            StallFixtures fixtures = BuildStall(world, interactableLayer);
            BuildStock(world, interactableLayer);

            Camera viewCamera;
            SelectionController selection;
            PlayerCarry carry;
            PlayerController playerRig = PrefabFactory.BuildPlayerRig(null, new Vector3(0f, 0.1f, -6.4f), playerLayer, out viewCamera, out selection, out carry);
            EnablePostProcessing(viewCamera);

            CompanionBrain companion = PrefabFactory.BuildAlien(null, new Vector3(2.6f, 0f, -5.1f));

            var markerGo = new GameObject("Target Marker");
            TargetMarker marker = markerGo.AddComponent<TargetMarker>();

            BuildNavigation(interactableLayer);

            UiRefs ui = BuildUi();
            SystemRefs systems = BuildSystems(customerPrefab, fixtures, shifts);

            systems.bootstrap.Configure(
                playerRig,
                viewCamera,
                selection,
                carry,
                companion,
                marker,
                systems.stall,
                systems.consequences,
                systems.save,
                systems.teach,
                systems.instruct,
                systems.verdict,
                ui.hud,
                ui.speech,
                ui.teachPrompt,
                ui.instructPrompt,
                ui.vocabulary,
                ui.debrief,
                ui.pause);

            systems.teach.Configure(selection, systems.verdict, carry);

            MaterialLibrary.EnsureFolder("Assets", "Scenes");
            EditorSceneManager.SaveScene(UnityEngine.SceneManagement.SceneManager.GetActiveScene(), ScenePath);

            RegisterScene();
            MaterialLibrary.SaveAll();
        }

        // --- Lighting ------------------------------------------------------

        private static void BuildLighting(VolumeProfile profile)
        {
            var sunGo = new GameObject("Sun");
            var sun = sunGo.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.color = new Color(1f, 0.93f, 0.84f);
            sun.intensity = 1.25f;
            sun.shadows = LightShadows.Soft;
            sunGo.transform.rotation = Quaternion.Euler(48f, -34f, 0f);

            var fillGo = new GameObject("Fill");
            var fill = fillGo.AddComponent<Light>();
            fill.type = LightType.Directional;
            fill.color = new Color(0.4f, 0.6f, 1f);
            fill.intensity = 0.4f;
            fill.shadows = LightShadows.None;
            fillGo.transform.rotation = Quaternion.Euler(18f, 150f, 0f);

            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.22f, 0.3f, 0.45f);
            RenderSettings.ambientEquatorColor = new Color(0.16f, 0.2f, 0.3f);
            RenderSettings.ambientGroundColor = new Color(0.07f, 0.08f, 0.11f);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = new Color(0.05f, 0.07f, 0.12f);
            RenderSettings.fogDensity = 0.012f;

            if (profile != null)
            {
                var volumeGo = new GameObject("Global Volume");
                var volume = volumeGo.AddComponent<Volume>();
                volume.isGlobal = true;
                volume.priority = 1f;
                volume.sharedProfile = profile;
            }
        }

        /// <summary>
        /// Bloom is what makes the emissive crystals, the alien's eyes and the scanner ring read as
        /// light rather than as bright paint, so the post stack is part of the look rather than a
        /// nicety.
        /// </summary>
        private static VolumeProfile BuildVolumeProfile()
        {
            const string path = "Assets/Game/Settings/MarketVolume.asset";
            var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(path);

            if (profile == null)
            {
                profile = ScriptableObject.CreateInstance<VolumeProfile>();
                AssetDatabase.CreateAsset(profile, path);
            }

            if (!profile.Has<Bloom>())
            {
                var bloom = profile.Add<Bloom>(true);
                bloom.intensity.overrideState = true;
                bloom.intensity.value = 1.15f;
                bloom.threshold.overrideState = true;
                bloom.threshold.value = 0.85f;
                bloom.scatter.overrideState = true;
                bloom.scatter.value = 0.68f;
                bloom.tint.overrideState = true;
                bloom.tint.value = new Color(0.8f, 0.92f, 1f);
            }

            if (!profile.Has<Tonemapping>())
            {
                var tonemapping = profile.Add<Tonemapping>(true);
                tonemapping.mode.overrideState = true;
                tonemapping.mode.value = TonemappingMode.ACES;
            }

            if (!profile.Has<Vignette>())
            {
                var vignette = profile.Add<Vignette>(true);
                vignette.intensity.overrideState = true;
                vignette.intensity.value = 0.3f;
                vignette.smoothness.overrideState = true;
                vignette.smoothness.value = 0.45f;
            }

            if (!profile.Has<ColorAdjustments>())
            {
                var color = profile.Add<ColorAdjustments>(true);
                color.saturation.overrideState = true;
                color.saturation.value = 12f;
                color.contrast.overrideState = true;
                color.contrast.value = 10f;
            }

            EditorUtility.SetDirty(profile);
            return profile;
        }

        private static void EnablePostProcessing(Camera camera)
        {
            var data = camera.GetComponent<UniversalAdditionalCameraData>();
            if (data == null)
            {
                data = camera.gameObject.AddComponent<UniversalAdditionalCameraData>();
            }

            data.renderPostProcessing = true;
            data.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
        }

        // --- Plaza ---------------------------------------------------------

        private static Transform BuildPlaza(int interactableLayer)
        {
            var root = new GameObject("World").transform;

            Material floor = MaterialLibrary.Get("World_Floor", new Color(0.16f, 0.18f, 0.22f), 0f, 0.22f);
            Material wall = MaterialLibrary.Get("World_Wall", new Color(0.1f, 0.12f, 0.16f), 0f, 0.18f);
            Material trim = MaterialLibrary.Get("World_Trim", new Color(0.05f, 0.06f, 0.08f), 0.2f, 0.6f, new Color(0.15f, 0.6f, 0.9f) * 1.6f);

            PrefabFactory.Primitive(PrimitiveType.Plane, "Ground", root, Vector3.zero, Vector3.one * 4.6f, floor);

            const float extent = 23f;
            BuildWall(root, wall, new Vector3(0f, 2.5f, extent), new Vector3(46f, 5f, 1f));
            BuildWall(root, wall, new Vector3(0f, 2.5f, -extent), new Vector3(46f, 5f, 1f));
            BuildWall(root, wall, new Vector3(extent, 2.5f, 0f), new Vector3(1f, 5f, 46f));
            BuildWall(root, wall, new Vector3(-extent, 2.5f, 0f), new Vector3(1f, 5f, 46f));

            // Glowing floor strips, purely to make the plaza feel like a lit market at night.
            for (int i = -2; i <= 2; i++)
            {
                PrefabFactory.Primitive(
                    PrimitiveType.Cube,
                    "LightStrip" + i,
                    root,
                    new Vector3(i * 8f, 0.015f, 6f),
                    new Vector3(0.18f, 0.03f, 26f),
                    trim,
                    0,
                    false);
            }

            Material lampPost = MaterialLibrary.Get("World_LampPost", new Color(0.08f, 0.09f, 0.12f), 0.4f, 0.5f);
            Material lampGlow = MaterialLibrary.Get("World_LampGlow", new Color(0.1f, 0.1f, 0.1f), 0f, 0.8f, new Color(1f, 0.72f, 0.38f) * 3.2f);

            Vector3[] lampSpots =
            {
                new Vector3(-12f, 0f, 10f),
                new Vector3(12f, 0f, 10f),
                new Vector3(-14f, 0f, -8f),
                new Vector3(14f, 0f, -8f)
            };

            for (int i = 0; i < lampSpots.Length; i++)
            {
                PrefabFactory.Primitive(PrimitiveType.Cylinder, "LampPost" + i, root, lampSpots[i] + Vector3.up * 1.8f, new Vector3(0.12f, 1.8f, 0.12f), lampPost);
                GameObject head = PrefabFactory.Primitive(PrimitiveType.Sphere, "LampHead" + i, root, lampSpots[i] + Vector3.up * 3.7f, Vector3.one * 0.5f, lampGlow, 0, false);

                var point = head.AddComponent<Light>();
                point.type = LightType.Point;
                point.color = new Color(1f, 0.78f, 0.45f);
                point.intensity = 3.2f;
                point.range = 16f;
            }

            return root;
        }

        private static void BuildWall(Transform parent, Material material, Vector3 position, Vector3 scale)
        {
            PrefabFactory.Primitive(PrimitiveType.Cube, "Wall", parent, position, scale, material);
        }

        private class StallFixtures
        {
            public Transform counterPoint;
            public Transform spawnPoint;
            public Transform exitPoint;
            public Transform[] queueSlots;
        }

        private static StallFixtures BuildStall(Transform world, int interactableLayer)
        {
            var root = new GameObject("Stall 7").transform;
            root.SetParent(world, false);

            Material counterTop = MaterialLibrary.Get("Stall_Counter", new Color(0.26f, 0.2f, 0.15f), 0f, 0.4f);
            Material frame = MaterialLibrary.Get("Stall_Frame", new Color(0.09f, 0.1f, 0.13f), 0.3f, 0.5f);
            Material signGlow = MaterialLibrary.Get("Stall_Sign", new Color(0.08f, 0.08f, 0.1f), 0f, 0.7f, new Color(1f, 0.6f, 0.2f) * 3.4f);

            PrefabFactory.Primitive(PrimitiveType.Cube, "Counter", root, new Vector3(0f, 0.55f, 0f), new Vector3(9f, 1.1f, 0.9f), counterTop);

            PrefabFactory.Primitive(PrimitiveType.Cube, "PostLeft", root, new Vector3(-4.4f, 1.6f, -0.2f), new Vector3(0.18f, 3.2f, 0.18f), frame);
            PrefabFactory.Primitive(PrimitiveType.Cube, "PostRight", root, new Vector3(4.4f, 1.6f, -0.2f), new Vector3(0.18f, 3.2f, 0.18f), frame);
            PrefabFactory.Primitive(PrimitiveType.Cube, "Awning", root, new Vector3(0f, 3.25f, 0.35f), new Vector3(9.4f, 0.14f, 2.6f), frame);
            PrefabFactory.Primitive(PrimitiveType.Cube, "SignBar", root, new Vector3(0f, 2.85f, 1.5f), new Vector3(3.2f, 0.26f, 0.1f), signGlow, 0, false);

            var counterPoint = new GameObject("CounterPoint").transform;
            counterPoint.SetParent(root, false);
            counterPoint.localPosition = new Vector3(0f, 0f, -1.7f);

            var spawnPoint = new GameObject("CustomerSpawn").transform;
            spawnPoint.SetParent(root, false);
            spawnPoint.localPosition = new Vector3(-6f, 0f, 17f);

            var exitPoint = new GameObject("CustomerExit").transform;
            exitPoint.SetParent(root, false);
            exitPoint.localPosition = new Vector3(9f, 0f, 17f);

            var slots = new Transform[3];
            float[] offsets = { -2.3f, 0f, 2.3f };

            for (int i = 0; i < slots.Length; i++)
            {
                var slot = new GameObject("QueueSlot" + (i + 1)).transform;
                slot.SetParent(root, false);
                slot.localPosition = new Vector3(offsets[i], 0f, 1.65f);
                slots[i] = slot;
            }

            return new StallFixtures
            {
                counterPoint = counterPoint,
                spawnPoint = spawnPoint,
                exitPoint = exitPoint,
                queueSlots = slots
            };
        }

        // --- Stock ---------------------------------------------------------

        /// <summary>
        /// The stock list is designed around collisions of meaning. Two crates that differ only in
        /// colour, two berries that differ only in colour, two shards that differ only in size, and
        /// three unrelated cylinders mean almost any word the player teaches is ambiguous along at
        /// least one axis the alien might latch onto.
        /// </summary>
        private static List<StockSpec> StockTable()
        {
            return new List<StockSpec>
            {
                new StockSpec
                {
                    id = "crate_blue", display = "blue crate", kind = StockKind.Crate, primitive = PrimitiveType.Cube,
                    scale = Vector3.one * 0.56f, color = new Color(0.22f, 0.45f, 0.95f),
                    colorTag = ColorTag.Blue, shapeTag = ShapeTag.Cube, sizeTag = SizeTag.Medium,
                    categoryTag = CategoryTag.Container, salience = 0.26f,
                    canonicalWords = new[] { "crate", "box" }
                },
                new StockSpec
                {
                    id = "crate_red", display = "red crate", kind = StockKind.Crate, primitive = PrimitiveType.Cube,
                    scale = Vector3.one * 0.56f, color = new Color(0.9f, 0.26f, 0.24f),
                    colorTag = ColorTag.Red, shapeTag = ShapeTag.Cube, sizeTag = SizeTag.Medium,
                    categoryTag = CategoryTag.Container, salience = 0.26f,
                    canonicalWords = new[] { "crate", "box" }
                },
                new StockSpec
                {
                    id = "berry_yellow", display = "yellow berry", kind = StockKind.Berry, primitive = PrimitiveType.Sphere,
                    scale = Vector3.one * 0.42f, color = new Color(0.98f, 0.82f, 0.25f), smoothness = 0.6f,
                    colorTag = ColorTag.Yellow, shapeTag = ShapeTag.Sphere, sizeTag = SizeTag.Small,
                    categoryTag = CategoryTag.Produce, salience = 0.34f,
                    canonicalWords = new[] { "berry", "fruit" }
                },
                new StockSpec
                {
                    id = "berry_green", display = "green berry", kind = StockKind.Berry, primitive = PrimitiveType.Sphere,
                    scale = Vector3.one * 0.42f, color = new Color(0.4f, 0.85f, 0.35f), smoothness = 0.6f,
                    colorTag = ColorTag.Green, shapeTag = ShapeTag.Sphere, sizeTag = SizeTag.Small,
                    categoryTag = CategoryTag.Produce, salience = 0.34f,
                    canonicalWords = new[] { "berry", "fruit" }
                },
                new StockSpec
                {
                    id = "shard_large", display = "large shard", kind = StockKind.Shard, primitive = PrimitiveType.Capsule,
                    scale = new Vector3(0.3f, 0.72f, 0.3f), color = new Color(0.62f, 0.4f, 0.95f),
                    smoothness = 0.85f, emission = new Color(0.45f, 0.3f, 0.95f) * 1.5f,
                    colorTag = ColorTag.Purple, shapeTag = ShapeTag.Capsule, sizeTag = SizeTag.Large,
                    categoryTag = CategoryTag.Crystal, salience = 0.62f,
                    canonicalWords = new[] { "shard", "crystal" }
                },
                new StockSpec
                {
                    id = "shard_small", display = "small shard", kind = StockKind.Shard, primitive = PrimitiveType.Capsule,
                    scale = new Vector3(0.2f, 0.42f, 0.2f), color = new Color(0.62f, 0.4f, 0.95f),
                    smoothness = 0.85f, emission = new Color(0.45f, 0.3f, 0.95f) * 1.3f,
                    colorTag = ColorTag.Purple, shapeTag = ShapeTag.Capsule, sizeTag = SizeTag.Small,
                    categoryTag = CategoryTag.Crystal, salience = 0.55f,
                    canonicalWords = new[] { "shard", "crystal" }
                },
                new StockSpec
                {
                    id = "power_cell", display = "power cell", kind = StockKind.PowerCell, primitive = PrimitiveType.Cylinder,
                    scale = new Vector3(0.26f, 0.44f, 0.26f), color = new Color(0.95f, 0.78f, 0.2f),
                    metallic = 0.6f, smoothness = 0.8f, emission = new Color(1f, 0.8f, 0.25f) * 3.2f,
                    colorTag = ColorTag.Yellow, shapeTag = ShapeTag.Cylinder, sizeTag = SizeTag.Small,
                    categoryTag = CategoryTag.Machinery, salience = 0.92f,
                    canonicalWords = new[] { "cell", "battery" },
                    hazards = HazardTags.Hazard
                },
                new StockSpec
                {
                    id = "flask", display = "glass flask", kind = StockKind.Flask, primitive = PrimitiveType.Cylinder,
                    scale = new Vector3(0.34f, 0.56f, 0.34f), color = new Color(0.85f, 0.93f, 0.98f),
                    smoothness = 0.92f,
                    colorTag = ColorTag.White, shapeTag = ShapeTag.Cylinder, sizeTag = SizeTag.Medium,
                    categoryTag = CategoryTag.Decor, salience = 0.46f,
                    canonicalWords = new[] { "flask", "bottle" },
                    hazards = HazardTags.Fragile
                },
                new StockSpec
                {
                    id = "plant", display = "potted plant", kind = StockKind.Plant, primitive = PrimitiveType.Cylinder,
                    scale = new Vector3(0.34f, 0.58f, 0.34f), color = new Color(0.36f, 0.72f, 0.38f),
                    colorTag = ColorTag.Green, shapeTag = ShapeTag.Cylinder, sizeTag = SizeTag.Medium,
                    categoryTag = CategoryTag.Decor, salience = 0.3f,
                    canonicalWords = new[] { "plant" }
                },
                new StockSpec
                {
                    id = "lamp", display = "glow lamp", kind = StockKind.Lamp, primitive = PrimitiveType.Sphere,
                    scale = Vector3.one * 0.42f, color = new Color(0.95f, 0.95f, 0.9f),
                    smoothness = 0.7f, emission = new Color(1f, 0.95f, 0.8f) * 2.2f,
                    colorTag = ColorTag.White, shapeTag = ShapeTag.Sphere, sizeTag = SizeTag.Small,
                    categoryTag = CategoryTag.Decor, salience = 0.74f,
                    canonicalWords = new[] { "lamp", "light" }
                },
                new StockSpec
                {
                    id = "critter", display = "market critter", kind = StockKind.Critter, primitive = PrimitiveType.Capsule,
                    scale = new Vector3(0.36f, 0.3f, 0.48f), color = new Color(0.95f, 0.45f, 0.72f),
                    colorTag = ColorTag.Purple, shapeTag = ShapeTag.Capsule, sizeTag = SizeTag.Small,
                    categoryTag = CategoryTag.Livestock, salience = 0.52f,
                    canonicalWords = new[] { "critter", "animal" },
                    hazards = HazardTags.Alive
                },
                new StockSpec
                {
                    id = "wrench", display = "wrench", kind = StockKind.Wrench, primitive = PrimitiveType.Cube,
                    scale = new Vector3(0.24f, 0.16f, 0.52f), color = new Color(0.6f, 0.55f, 0.72f),
                    metallic = 0.75f, smoothness = 0.7f,
                    colorTag = ColorTag.Purple, shapeTag = ShapeTag.Cube, sizeTag = SizeTag.Small,
                    categoryTag = CategoryTag.Tool, salience = 0.3f,
                    canonicalWords = new[] { "wrench", "tool" }
                }
            };
        }

        private static void BuildStock(Transform world, int interactableLayer)
        {
            var root = new GameObject("Stock").transform;
            root.SetParent(world, false);

            Material plinth = MaterialLibrary.Get("World_Plinth", new Color(0.13f, 0.15f, 0.19f), 0.1f, 0.3f);

            List<StockSpec> specs = StockTable();

            // Two rows of plinths on the staff side, close enough to the counter that the shelves,
            // the counter and whoever is waiting at it are all in frame at once: the player has to
            // be able to see the alien pick the wrong thing without turning around.
            const int perRow = 6;
            for (int i = 0; i < specs.Count; i++)
            {
                int row = i / perRow;
                int column = i % perRow;

                float x = -6.5f + column * 2.6f;
                float z = -2f - row * 2.5f;
                var display = new GameObject("Display_" + specs[i].id).transform;
                display.SetParent(root, false);
                display.localPosition = new Vector3(x, 0f, z);

                // Plinths share the interactable layer so they are excluded from the walkable
                // surface, letting the alien path straight up to whatever it is fetching.
                PrefabFactory.Primitive(
                    PrimitiveType.Cube,
                    "Plinth_" + specs[i].id,
                    display,
                    new Vector3(0f, 0.3f, 0f),
                    new Vector3(1.1f, 0.6f, 1.1f),
                    plinth,
                    interactableLayer);

                float height = 0.6f + specs[i].scale.y * 0.5f + 0.06f;
                PrefabFactory.StockItem(specs[i], display, new Vector3(0f, height, 0f), interactableLayer);
            }
        }

        private static void BuildNavigation(int interactableLayer)
        {
            var go = new GameObject("Navigation");
            var surface = go.AddComponent<NavMeshSurface>();

            // Colliders rather than render meshes: the bake happens at runtime, where collider
            // geometry is always available while mesh data may not be readable.
            surface.useGeometry = NavMeshCollectGeometry.PhysicsColliders;

            // An explicit volume over the plaza, so the bake has bounds that do not depend on what
            // else happens to be in the scene when it runs.
            surface.collectObjects = CollectObjects.Volume;
            surface.center = new Vector3(0f, 2f, 0f);
            surface.size = new Vector3(50f, 10f, 50f);

            // Stock, plinths and the player are excluded so the walkable floor stays clean and the
            // alien can always reach the thing it has decided to fetch.
            surface.layerMask = ~((1 << interactableLayer) | (1 << LayerMask.NameToLayer("Player")));

            go.AddComponent<NavMeshBootstrapper>();
        }

        // --- Interface -----------------------------------------------------

        private class UiRefs
        {
            public GameHud hud;
            public SpeechBubble speech;
            public TextPromptPanel teachPrompt;
            public TextPromptPanel instructPrompt;
            public VocabularyPanel vocabulary;
            public DebriefScreen debrief;
            public PauseMenu pause;
        }

        private static UiRefs BuildUi()
        {
            var eventSystemGo = new GameObject("EventSystem");
            eventSystemGo.AddComponent<EventSystem>();
            eventSystemGo.AddComponent<InputSystemUIInputModule>();

            var canvasGo = new GameObject("UI");
            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;

            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;

            canvasGo.AddComponent<GraphicRaycaster>();

            // Sibling order is draw order: HUD underneath, modal screens on top.
            var refs = new UiRefs
            {
                hud = AddLayer<GameHud>(canvasGo.transform, "Hud"),
                speech = AddLayer<SpeechBubble>(canvasGo.transform, "SpeechBubble"),
                vocabulary = AddLayer<VocabularyPanel>(canvasGo.transform, "Vocabulary"),
                teachPrompt = AddLayer<TextPromptPanel>(canvasGo.transform, "TeachPrompt"),
                instructPrompt = AddLayer<TextPromptPanel>(canvasGo.transform, "InstructPrompt"),
                pause = AddLayer<PauseMenu>(canvasGo.transform, "PauseMenu"),
                debrief = AddLayer<DebriefScreen>(canvasGo.transform, "Debrief")
            };

            return refs;
        }

        private static T AddLayer<T>(Transform parent, string name) where T : Component
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);

            var rect = go.GetComponent<RectTransform>();
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;

            return go.AddComponent<T>();
        }

        // --- Systems -------------------------------------------------------

        private class SystemRefs
        {
            public GameBootstrap bootstrap;
            public SaveSystem save;
            public StallController stall;
            public ConsequenceDriver consequences;
            public TeachController teach;
            public InstructionController instruct;
            public VerdictController verdict;
        }

        private static SystemRefs BuildSystems(GameObject customerPrefab, StallFixtures fixtures, List<ShiftDefinition> shifts)
        {
            var go = new GameObject("Systems");

            var refs = new SystemRefs
            {
                save = go.AddComponent<SaveSystem>(),
                consequences = go.AddComponent<ConsequenceDriver>(),
                verdict = go.AddComponent<VerdictController>(),
                teach = go.AddComponent<TeachController>(),
                instruct = go.AddComponent<InstructionController>(),
                stall = go.AddComponent<StallController>()
            };

            refs.stall.Configure(
                customerPrefab,
                fixtures.spawnPoint,
                fixtures.exitPoint,
                fixtures.counterPoint,
                fixtures.queueSlots,
                shifts);

            refs.bootstrap = go.AddComponent<GameBootstrap>();
            go.AddComponent<DevCapture>();
            go.AddComponent<DevDemo>();
            go.AddComponent<DevSmokeTest>();

            return refs;
        }

        // --- Shift data ----------------------------------------------------

        private static List<ShiftDefinition> BuildShiftData()
        {
            OrderDefinition crate = Order(
                "Order_Crate", "crate", new[] { "crate_blue", "crate_red" }, 18, 90f,
                new[] { "One crate, please.", "Got a crate back there?", "I'll take a crate." });

            OrderDefinition berry = Order(
                "Order_Berry", "berry", new[] { "berry_yellow", "berry_green" }, 16, 85f,
                new[] { "A berry, when you can.", "Do you sell berries?", "One berry for the road." });

            OrderDefinition shard = Order(
                "Order_Shard", "shard", new[] { "shard_large", "shard_small" }, 22, 90f,
                new[] { "I need a shard.", "Any shards today?", "One shard, please." });

            OrderDefinition flask = Order(
                "Order_Flask", "flask", new[] { "flask" }, 28, 80f,
                new[] { "A flask, carefully.", "One flask please, it's delicate.", "Got a flask?" });

            OrderDefinition cell = Order(
                "Order_Cell", "cell", new[] { "power_cell" }, 32, 80f,
                new[] { "I need a cell.", "One power cell.", "Got any cells in stock?" });

            OrderDefinition lamp = Order(
                "Order_Lamp", "lamp", new[] { "lamp" }, 20, 100f,
                new[] { "A lamp, please.", "One lamp for the hab.", "Selling lamps?" });

            OrderDefinition plant = Order(
                "Order_Plant", "plant", new[] { "plant" }, 16, 100f,
                new[] { "A plant, please.", "Got a plant?", "One plant for the hab." });

            OrderDefinition wrench = Order(
                "Order_Wrench", "wrench", new[] { "wrench" }, 16, 100f,
                new[] { "A wrench, please.", "Got a wrench?", "I'll take a wrench." });

            OrderDefinition red = Order(
                "Order_Red", "red", new[] { "crate_red" }, 24, 90f,
                new[] { "I need the red one.", "Got anything red?", "Bring me a red object." });

            OrderDefinition blue = Order(
                "Order_Blue", "blue", new[] { "crate_blue" }, 24, 90f,
                new[] { "I need the blue one.", "Got anything blue?", "Bring me a blue object." });

            OrderDefinition yellow = Order(
                "Order_Yellow", "yellow", new[] { "berry_yellow", "power_cell" }, 24, 90f,
                new[] { "I need the yellow one.", "Got anything yellow?", "Bring me a yellow object." });

            OrderDefinition green = Order(
                "Order_Green", "green", new[] { "plant", "berry_green" }, 24, 90f,
                new[] { "I need the green one.", "Got anything green?", "Bring me a green object." });

            OrderDefinition purple = Order(
                "Order_Purple", "purple", new[] { "shard_large", "shard_small", "critter", "wrench" }, 24, 90f,
                new[] { "I need the purple one.", "Got anything purple?", "Bring me a purple object." });

            OrderDefinition critter = Order(
                "Order_Critter", "critter", new[] { "critter" }, 18, 80f,
                new[] { "A critter, carefully.", "Got a critter?", "One critter, please." });

            var easy = new List<OrderDefinition> { lamp, plant, wrench, crate, berry, shard };
            var colors = new List<OrderDefinition> { red, blue, yellow, green, purple };
            var redCrate = ColorOrder("Order_RedCrate", "red", crate);
            var blueCrate = ColorOrder("Order_BlueCrate", "blue", crate);
            var greenBerry = ColorOrder("Order_GreenBerry", "green", berry);
            var yellowBerry = ColorOrder("Order_YellowBerry", "yellow", berry);
            var purpleWrench = ColorOrder("Order_PurpleWrench", "purple", wrench);
            var greenPlant = ColorOrder("Order_GreenPlant", "green", plant);

            var shiftOne = Shift(
                "Shift_01", 1, "First Words",
                "Two easy words, then one with a lookalike. Send the assistant with T. If it grabs the wrong thing, point at the right one and press E. The next customer asks again.",
                easy,
                4, 1, 4f, 16f, 2.1f);

            var shiftTwo = Shift(
                "Shift_02", 2, "Five Colors",
                "Five customers, five colors. Point at a matching item and press E to teach its color. Press T to send Zib. Any item of that color counts.",
                colors,
                5, 1, 5f, 14f, 1.25f);

            var shiftThree = Shift(
                "Shift_03", 3, "Color and Object",
                "Point at an item and press E. Teach a phrase like red crate. Press T to combine words Zib remembers.",
                new List<OrderDefinition> { redCrate, blueCrate, greenBerry, yellowBerry, purpleWrench },
                5, 1, 4f, 10f, 1.25f);

            var shiftFour = Shift(
                "Shift_04", 4, "Which Customer?",
                "Similar orders arrive together. Match the object, color and customer number before sending Zib.",
                new List<OrderDefinition> { redCrate, blueCrate, greenBerry, yellowBerry, purpleWrench, greenPlant },
                6, 3, 3f, 6f, 1f);

            var shiftFive = Shift(
                "Shift_05", 5, "Fragile Friday",
                "Teach Zib how to carry a flask, a power cell and a critter. Check what Zib remembers on the last two orders.",
                new List<OrderDefinition> { flask, cell, critter },
                5, 2, 4f, 12f, 1.1f);

            return new List<ShiftDefinition> { shiftOne, shiftTwo, shiftThree, shiftFour, shiftFive };
        }

        private static OrderDefinition ColorOrder(string name, string color, OrderDefinition noun)
        {
            string phrase = color + " " + noun.requestedWord;
            var order = Order(name, noun.requestedWord, noun.acceptableObjectIds, 28, 90f,
                new[] { "A " + phrase + ", please.", "Can I get a " + phrase + "?" });
            order.requiredColor = color;
            return order;
        }

        private static OrderDefinition Order(string assetName, string word, string[] objectIds, int reward, float patience, string[] phrasings)
        {
            string path = DataFolder + "/" + assetName + ".asset";
            var order = AssetDatabase.LoadAssetAtPath<OrderDefinition>(path);

            if (order == null)
            {
                order = ScriptableObject.CreateInstance<OrderDefinition>();
                AssetDatabase.CreateAsset(order, path);
            }

            order.requestedWord = word;
            order.acceptableObjectIds = objectIds;
            order.reward = reward;
            order.patienceSeconds = patience;
            order.phrasings = phrasings;

            EditorUtility.SetDirty(order);
            return order;
        }

        private static ShiftDefinition Shift(
            string assetName,
            int number,
            string title,
            string briefing,
            List<OrderDefinition> pool,
            int customerCount,
            int simultaneous,
            float firstDelay,
            float interval,
            float patienceMultiplier)
        {
            string path = DataFolder + "/" + assetName + ".asset";
            var shift = AssetDatabase.LoadAssetAtPath<ShiftDefinition>(path);

            if (shift == null)
            {
                shift = ScriptableObject.CreateInstance<ShiftDefinition>();
                AssetDatabase.CreateAsset(shift, path);
            }

            shift.shiftNumber = number;
            shift.title = title;
            shift.briefing = briefing;
            shift.orderPool = pool;
            shift.customerCount = customerCount;
            shift.maxSimultaneousCustomers = simultaneous;
            shift.firstSpawnDelay = firstDelay;
            shift.spawnInterval = interval;
            shift.patienceMultiplier = patienceMultiplier;

            EditorUtility.SetDirty(shift);
            return shift;
        }

        private static void RegisterScene()
        {
            var scenes = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);

            for (int i = 0; i < scenes.Count; i++)
            {
                if (scenes[i].path == ScenePath)
                {
                    scenes[i].enabled = true;
                    EditorBuildSettings.scenes = scenes.ToArray();
                    return;
                }
            }

            scenes.Insert(0, new EditorBuildSettingsScene(ScenePath, true));
            EditorBuildSettings.scenes = scenes.ToArray();
        }
    }
}
