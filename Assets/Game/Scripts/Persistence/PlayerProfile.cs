using System;
using System.Collections.Generic;
using GroundingGame.Knowledge;

namespace GroundingGame.Persistence
{
    /// <summary>
    /// Everything that survives a restart. The point is that you come back to the specific alien
    /// you mis-educated, with its particular wrong beliefs intact, rather than to a blank slate.
    /// </summary>
    [Serializable]
    public class PlayerProfile
    {
        public const int CurrentSchemaVersion = 1;

        public int schemaVersion = CurrentSchemaVersion;
        public string slotName = "default";

        public long lastPlayedUtcTicks;
        public float totalPlaytimeSeconds;

        public int shiftNumber = 1;
        public int shiftsCompleted;
        public int credits;
        public int bestShiftCredits;
        public float reputation = 1f;

        /// <summary>Seeds the alien's axis guessing so a reloaded save behaves consistently.</summary>
        public int knowledgeSeed;

        public List<VocabularyEntry> vocabulary = new List<VocabularyEntry>();

        public SessionMetrics lifetimeMetrics = new SessionMetrics();

        /// <summary>Per-shift snapshots, which is the before/after/transfer record the report wants.</summary>
        public List<ShiftRecord> shiftHistory = new List<ShiftRecord>();

        public bool HasProgress
        {
            get { return shiftsCompleted > 0 || vocabulary.Count > 0; }
        }

        public static PlayerProfile CreateNew(string slot)
        {
            return new PlayerProfile
            {
                schemaVersion = CurrentSchemaVersion,
                slotName = string.IsNullOrEmpty(slot) ? "default" : slot,
                knowledgeSeed = Math.Abs(Guid.NewGuid().GetHashCode()),
                lastPlayedUtcTicks = DateTime.UtcNow.Ticks,
                vocabulary = new List<VocabularyEntry>(),
                lifetimeMetrics = new SessionMetrics(),
                shiftHistory = new List<ShiftRecord>()
            };
        }

        /// <summary>
        /// Drops the alien's vocabulary but keeps progression and lifetime stats. Reproduces the
        /// "memory resets each session" behaviour from the report for controlled evaluation runs.
        /// </summary>
        public void ForgetVocabulary()
        {
            vocabulary = new List<VocabularyEntry>();
        }
    }

    [Serializable]
    public class ShiftRecord
    {
        public int shiftNumber;
        public int creditsEarned;
        public int ordersServed;
        public int ordersFailed;
        public int wordsTaughtDuringShift;
        public int vocabularySizeAtEnd;
        public float accuracy;
        public float errorRate;
        public float medianLatency;
        public float selfReportedConfidence;
        public float overconfidenceGap;
        public long completedUtcTicks;
    }
}
