using System.IO;
using UnityEditor;
using UnityEngine;

namespace GroundingGame.EditorTools
{
    /// <summary>
    /// Creates the URP materials the generated market is built from. Emission is enabled on every
    /// one of them even when it is black, because the hover highlight and the target marker drive
    /// _EmissionColor through a property block and the keyword has to be live for that to show.
    /// </summary>
    public static class MaterialLibrary
    {
        private const string Directory = "Assets/Game/Materials";

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int MetallicId = Shader.PropertyToID("_Metallic");
        private static readonly int SmoothnessId = Shader.PropertyToID("_Smoothness");
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        public static Material Get(string name, Color baseColor, float metallic = 0f, float smoothness = 0.35f, Color? emission = null)
        {
            EnsureDirectory();

            string path = Directory + "/" + name + ".mat";
            var existing = AssetDatabase.LoadAssetAtPath<Material>(path);

            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null)
            {
                Debug.LogError("[MaterialLibrary] URP Lit shader not found.");
                return existing;
            }

            Material material = existing;
            if (material == null)
            {
                material = new Material(shader) { name = name };
                AssetDatabase.CreateAsset(material, path);
            }
            else
            {
                material.shader = shader;
            }

            material.SetColor(BaseColorId, baseColor);
            material.SetFloat(MetallicId, metallic);
            material.SetFloat(SmoothnessId, smoothness);

            Color emissive = emission ?? Color.black;
            material.SetColor(EmissionColorId, emissive);
            material.EnableKeyword("_EMISSION");
            material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;

            EditorUtility.SetDirty(material);
            return material;
        }

        private static void EnsureDirectory()
        {
            if (!AssetDatabase.IsValidFolder("Assets/Game"))
            {
                AssetDatabase.CreateFolder("Assets", "Game");
            }

            if (!AssetDatabase.IsValidFolder(Directory))
            {
                AssetDatabase.CreateFolder("Assets/Game", "Materials");
            }
        }

        public static void EnsureFolder(string parent, string child)
        {
            string full = parent + "/" + child;
            if (!AssetDatabase.IsValidFolder(full))
            {
                AssetDatabase.CreateFolder(parent, child);
            }
        }

        /// <summary>Creates a layer if it does not exist and returns its index.</summary>
        public static int EnsureLayer(string layerName)
        {
            int existing = LayerMask.NameToLayer(layerName);
            if (existing >= 0)
            {
                return existing;
            }

            Object[] assets = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset");
            if (assets == null || assets.Length == 0)
            {
                Debug.LogError("[MaterialLibrary] Could not open TagManager.asset to create a layer.");
                return 0;
            }

            var tagManager = new SerializedObject(assets[0]);
            SerializedProperty layers = tagManager.FindProperty("layers");

            // Slots 0-7 are reserved by Unity.
            for (int i = 8; i < layers.arraySize; i++)
            {
                SerializedProperty slot = layers.GetArrayElementAtIndex(i);
                if (string.IsNullOrEmpty(slot.stringValue))
                {
                    slot.stringValue = layerName;
                    tagManager.ApplyModifiedProperties();
                    AssetDatabase.SaveAssets();
                    return i;
                }
            }

            Debug.LogError("[MaterialLibrary] No free layer slot available.");
            return 0;
        }

        public static void SaveAll()
        {
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
        }

        public static bool HasFile(string path)
        {
            return File.Exists(path);
        }
    }
}
