using System;
using System.Collections.Generic;
using System.IO;
using GroundingGame.Knowledge;
using UnityEngine;

namespace GroundingGame.Persistence
{
    /// <summary>Session-scoped options chosen in the menu before a profile is loaded.</summary>
    public static class SessionOptions
    {
        /// <summary>Start the shift with an empty-headed alien while keeping progression.</summary>
        public static bool FreshMemory;
    }

    /// <summary>
    /// JSON profile storage. Writes go to a temp file and are then moved into place, so a crash
    /// part-way through a save cannot leave a half-written profile behind.
    /// </summary>
    public class SaveSystem : MonoBehaviour
    {
        [SerializeField] private string slotName = "default";
        [SerializeField] private float autosaveDebounceSeconds = 1.5f;

        private PlayerProfile profile;
        private KnowledgeBase knowledge;
        private bool dirty;
        private float dirtyAt;
        private float sessionStartTime;
        private bool freshValidationRun;

        private void Awake()
        {
            string[] args = Environment.GetCommandLineArgs();
            if (Array.IndexOf(args, "-ggsmokereload") >= 0) slotName = "validation-smoke";
            else if (Array.IndexOf(args, "-ggsmoke") >= 0) { slotName = "validation-smoke"; freshValidationRun = true; }
            else if (Array.IndexOf(args, "-gglive") >= 0 || Array.IndexOf(args, "-gguiaudit") >= 0)
            {
                slotName = "validation-check";
                freshValidationRun = true;
            }
        }

        public PlayerProfile Profile { get { return profile; } }

        public static string ProfileDirectory
        {
            get { return Path.Combine(Application.persistentDataPath, "profiles"); }
        }

        public static string PathForSlot(string slot)
        {
            return Path.Combine(ProfileDirectory, (string.IsNullOrEmpty(slot) ? "default" : slot) + ".json");
        }

        public void Bind(KnowledgeBase knowledgeBase)
        {
            knowledge = knowledgeBase;
            knowledge.Changed += MarkDirty;
            sessionStartTime = Time.unscaledTime;
        }

        private void OnDestroy()
        {
            if (knowledge != null)
            {
                knowledge.Changed -= MarkDirty;
            }
        }

        public PlayerProfile LoadOrCreate()
        {
            string path = PathForSlot(slotName);

            if (!freshValidationRun && File.Exists(path))
            {
                try
                {
                    string json = File.ReadAllText(path);
                    profile = JsonUtility.FromJson<PlayerProfile>(json);
                }
                catch (Exception e)
                {
                    Debug.LogWarning("[SaveSystem] Could not read profile, starting a new one: " + e.Message);
                    profile = null;
                }
            }

            freshValidationRun = false;
            if (profile == null)
            {
                profile = PlayerProfile.CreateNew(slotName);
            }

            Migrate(profile);

            if (SessionOptions.FreshMemory || profile.freshMemoryNextSession)
            {
                profile.ForgetVocabulary();
                profile.freshMemoryNextSession = false;
            }

            if (profile.knowledgeSeed == 0)
            {
                profile.knowledgeSeed = Math.Abs(Guid.NewGuid().GetHashCode());
            }

            return profile;
        }

        private void Migrate(PlayerProfile loaded)
        {
            if (loaded.vocabulary == null)
            {
                loaded.vocabulary = new List<VocabularyEntry>();
            }

            if (loaded.lifetimeMetrics == null)
            {
                loaded.lifetimeMetrics = new SessionMetrics();
            }

            if (loaded.shiftHistory == null)
            {
                loaded.shiftHistory = new List<ShiftRecord>();
            }

            if (loaded.schemaVersion < PlayerProfile.CurrentSchemaVersion)
            {
                // No breaking changes yet; stamp the version so future migrations have a baseline.
                loaded.schemaVersion = PlayerProfile.CurrentSchemaVersion;
            }
        }

        public void ResetSlot()
        {
            profile = PlayerProfile.CreateNew(slotName);

            if (knowledge != null)
            {
                knowledge.Clear();
            }

            SaveNow();
        }

        public void MarkDirty()
        {
            dirty = true;
            dirtyAt = Time.unscaledTime;
        }

        private void Update()
        {
            if (dirty && Time.unscaledTime - dirtyAt >= autosaveDebounceSeconds)
            {
                SaveNow();
            }
        }

        public void SaveNow()
        {
            if (profile == null || knowledge == null)
            {
                return;
            }

            profile.vocabulary = knowledge.Export();

            profile.lastPlayedUtcTicks = DateTime.UtcNow.Ticks;
            profile.totalPlaytimeSeconds += Time.unscaledTime - sessionStartTime;
            sessionStartTime = Time.unscaledTime;

            try
            {
                Directory.CreateDirectory(ProfileDirectory);

                string path = PathForSlot(slotName);
                string temp = path + ".tmp";
                string json = JsonUtility.ToJson(profile, true);

                File.WriteAllText(temp, json);

                if (File.Exists(path))
                {
                    File.Replace(temp, path, null);
                }
                else File.Move(temp, path);
                dirty = false;
            }
            catch (Exception e)
            {
                Debug.LogError("[SaveSystem] Save failed: " + e.Message);
                MarkDirty();
            }
        }

        private void OnApplicationPause(bool paused)
        {
            if (paused)
            {
                SaveNow();
            }
        }

        private void OnApplicationFocus(bool focused)
        {
            if (!focused)
            {
                SaveNow();
            }
        }

        private void OnApplicationQuit()
        {
            SaveNow();
        }
    }
}
