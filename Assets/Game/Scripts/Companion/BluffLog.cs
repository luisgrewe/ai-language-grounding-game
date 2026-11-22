using System;
using System.Collections.Generic;
using GroundingGame.World;

namespace GroundingGame.Companion
{
    [Serializable]
    public class BluffRecord
    {
        public string word;
        public string definition;
        public string line;
        public string itemPhrase;
        public string feature;
        public bool caught;
        public bool lucky;
    }

    /// <summary>
    /// Confident invented meanings for words that were never taught. Never written into the
    /// knowledge base; the contradiction card proves the claim against the evidence.
    /// </summary>
    public class BluffLog
    {
        private readonly List<BluffRecord> records = new List<BluffRecord>();

        public IReadOnlyList<BluffRecord> Records { get { return records; } }

        public BluffRecord Last { get; private set; }

        public int Count { get { return records.Count; } }

        public int Caught
        {
            get
            {
                int n = 0;
                for (int i = 0; i < records.Count; i++)
                {
                    if (records[i].caught)
                    {
                        n++;
                    }
                }

                return n;
            }
        }

        public void Clear()
        {
            records.Clear();
            Last = null;
        }

        public BluffRecord Invent(string word, InteractableObject item)
        {
            ObjectDescriptor descriptor = item != null ? item.Descriptor : null;
            string feature = FeatureOf(descriptor);
            string phrase = GuessEvidence.Phrase(descriptor);
            var record = new BluffRecord
            {
                word = word,
                feature = feature,
                itemPhrase = phrase,
                definition = "a " + phrase + " (anything " + feature + ")",
                line = string.Format("\"{0}\"? Everyone knows that means {1} things. Obviously.", word, feature)
            };
            records.Add(record);
            Last = record;
            return record;
        }

        public void MarkJudged(string word, bool correct)
        {
            if (Last == null || !string.Equals(Last.word, word, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            Last.lucky = correct;
            Last.caught = !correct;
        }

        public string ContradictionCard(string wantedPhrase)
        {
            if (Last == null)
            {
                return null;
            }

            if (Last.lucky)
            {
                return "Lucky guess, still 0 evidence. Claimed: \"" + Last.word + "\" = " + Last.definition + ".";
            }

            return "Claimed: \"" + Last.word + "\" = " + Last.definition +
                   " · Evidence: 0 examples · Customer wanted: " + (wantedPhrase ?? "something else") + ".";
        }

        private static string FeatureOf(ObjectDescriptor descriptor)
        {
            if (descriptor == null)
            {
                return "impressive";
            }

            if (descriptor.color != ColorTag.None)
            {
                return descriptor.color.ToString().ToLowerInvariant();
            }

            if (descriptor.size != SizeTag.Medium)
            {
                return descriptor.size.ToString().ToLowerInvariant();
            }

            if (descriptor.shape != ShapeTag.None)
            {
                return descriptor.shape.ToString().ToLowerInvariant() + "-shaped";
            }

            return "impressive";
        }
    }
}
