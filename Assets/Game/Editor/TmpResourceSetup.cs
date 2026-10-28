using System;
using System.IO;
using System.IO.Compression;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace GroundingGame.EditorTools
{
    /// <summary>
    /// Imports TextMeshPro's essential resources, which the project cannot run without:
    /// every TMP_Text.Awake calls LoadDefaultSettings and dereferences TMP_Settings.instance, so
    /// with no settings asset present each label in the HUD throws and the interface never builds.
    /// The SDF shaders come from the same package and are not in com.unity.ugui itself.
    ///
    /// TMPro's own TMP_PackageResourceImporter.ImportResources is a silent no-op under -batchmode,
    /// so the .unitypackage (a gzipped tar of guid/asset + guid/pathname entries) is unpacked here
    /// directly. That also makes project setup reproducible from the command line.
    /// </summary>
    public static class TmpResourceSetup
    {
        private const string SettingsAsset = "Assets/TextMesh Pro/Resources/TMP Settings.asset";
        private const string PackageRelativePath = "Package Resources/TMP Essential Resources.unitypackage";

        public static bool IsImported
        {
            get { return File.Exists(SettingsAsset); }
        }

        [MenuItem("Tools/AI Grounding Game/Import TMP Essentials", false, 60)]
        public static void EnsureImported()
        {
            if (IsImported)
            {
                return;
            }

            string package = FindPackage();
            if (package == null)
            {
                Debug.LogError("[TmpResourceSetup] Could not find " + PackageRelativePath + " in the ugui package.");
                return;
            }

            int written = Unpack(package);
            AssetDatabase.Refresh();

            if (IsImported)
            {
                Debug.Log("[TmpResourceSetup] Imported TMP essential resources (" + written + " files).");
            }
            else
            {
                Debug.LogError("[TmpResourceSetup] Unpacked " + written + " files but " + SettingsAsset + " is still missing.");
            }
        }

        public static void ImportFromCommandLine()
        {
            EnsureImported();
        }

        private static string FindPackage()
        {
            string[] roots = { "Library/PackageCache", "Packages" };

            for (int i = 0; i < roots.Length; i++)
            {
                if (!Directory.Exists(roots[i]))
                {
                    continue;
                }

                string[] candidates = Directory.GetDirectories(roots[i], "com.unity.ugui*");

                for (int c = 0; c < candidates.Length; c++)
                {
                    string path = Path.Combine(candidates[c], PackageRelativePath);
                    if (File.Exists(path))
                    {
                        return path;
                    }
                }
            }

            return null;
        }

        // --- .unitypackage extraction --------------------------------------

        private static int Unpack(string packagePath)
        {
            // guid -> payload, collected first because an entry's destination path arrives in a
            // separate tar member that may be ordered after the asset bytes.
            var assets = new System.Collections.Generic.Dictionary<string, byte[]>();
            var metas = new System.Collections.Generic.Dictionary<string, byte[]>();
            var paths = new System.Collections.Generic.Dictionary<string, string>();

            using (FileStream file = File.OpenRead(packagePath))
            using (var gzip = new GZipStream(file, CompressionMode.Decompress))
            {
                foreach (TarEntry entry in ReadTar(gzip))
                {
                    string name = entry.Name.Replace('\\', '/');
                    int slash = name.LastIndexOf('/');
                    if (slash <= 0)
                    {
                        continue;
                    }

                    string guid = name.Substring(0, slash);
                    string kind = name.Substring(slash + 1);

                    if (kind == "asset")
                    {
                        assets[guid] = entry.Data;
                    }
                    else if (kind == "asset.meta")
                    {
                        metas[guid] = entry.Data;
                    }
                    else if (kind == "pathname")
                    {
                        paths[guid] = Encoding.UTF8.GetString(entry.Data)
                            .Split('\n')[0]
                            .Trim();
                    }
                }
            }

            int written = 0;

            foreach (var pair in paths)
            {
                string destination = pair.Value;
                if (string.IsNullOrEmpty(destination) || !destination.StartsWith("Assets/"))
                {
                    continue;
                }

                byte[] payload;
                if (!assets.TryGetValue(pair.Key, out payload))
                {
                    // Folder entries carry a pathname but no asset.
                    Directory.CreateDirectory(destination);
                    continue;
                }

                Directory.CreateDirectory(Path.GetDirectoryName(destination));
                File.WriteAllBytes(destination, payload);
                written++;

                byte[] meta;
                if (metas.TryGetValue(pair.Key, out meta))
                {
                    File.WriteAllBytes(destination + ".meta", meta);
                }
            }

            return written;
        }

        private struct TarEntry
        {
            public string Name;
            public byte[] Data;
        }

        private static System.Collections.Generic.IEnumerable<TarEntry> ReadTar(Stream stream)
        {
            var header = new byte[512];

            while (true)
            {
                if (!ReadExactly(stream, header, 512))
                {
                    break;
                }

                string name = Encoding.UTF8.GetString(header, 0, 100).TrimEnd('\0', ' ');
                if (name.Length == 0)
                {
                    break; // Two zero blocks terminate the archive.
                }

                long size = ParseOctal(header, 124, 12);
                char type = (char)header[156];

                var data = new byte[size];
                if (size > 0 && !ReadExactly(stream, data, (int)size))
                {
                    break;
                }

                long padding = (512 - (size % 512)) % 512;
                if (padding > 0)
                {
                    var skip = new byte[padding];
                    ReadExactly(stream, skip, (int)padding);
                }

                if (type == '0' || type == '\0')
                {
                    yield return new TarEntry { Name = name, Data = data };
                }
            }
        }

        private static bool ReadExactly(Stream stream, byte[] buffer, int count)
        {
            int offset = 0;

            while (offset < count)
            {
                int read = stream.Read(buffer, offset, count - offset);
                if (read <= 0)
                {
                    return false;
                }

                offset += read;
            }

            return true;
        }

        private static long ParseOctal(byte[] buffer, int offset, int length)
        {
            long value = 0;

            for (int i = offset; i < offset + length; i++)
            {
                byte b = buffer[i];
                if (b == 0 || b == ' ')
                {
                    continue;
                }

                value = (value * 8) + (b - (byte)'0');
            }

            return value;
        }
    }
}
