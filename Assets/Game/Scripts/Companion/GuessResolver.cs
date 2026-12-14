using System;
using System.Collections.Generic;
using GroundingGame.Knowledge;
using GroundingGame.World;
using UnityEngine;

namespace GroundingGame.Companion
{
    public enum GuessKind
    {
        /// <summary>A single match or a choice among examples of a rule the player confirmed.</summary>
        ExactMapping,

        /// <summary>The word was taught, but the alien's hypothesis covers more than the player meant.</summary>
        Overgeneralized,

        /// <summary>Unknown word that merely sounds like a taught one.</summary>
        PhoneticNeighbour,

        /// <summary>The word was taught but nothing matching it is on the shelves any more.</summary>
        MappingUnavailable,

        /// <summary>No idea whatsoever, so it fetches whatever looks most impressive.</summary>
        Salience
    }

    public class GuessResult
    {
        public InteractableObject target;
        public GuessKind kind;
        public string spokenReason;
        public float baseConfidence;
        public string resolvedViaWord;
        public int matchingCandidates;
        public string specificityHint;

        public bool IsGrounded
        {
            get { return kind == GuessKind.ExactMapping || kind == GuessKind.Overgeneralized; }
        }
    }

    /// <summary>
    /// The heart of the game. Asked for a word it does not know, the alien never shrugs and never
    /// blocks: it reasons badly, out loud, and commits. Each branch of the cascade speaks its own
    /// justification, which is what makes a confabulating system legible to the player.
    /// </summary>
    public class GuessResolver
    {
        private readonly KnowledgeBase knowledge;
        private readonly System.Random random;

        public GuessResolver(KnowledgeBase knowledge, int seed = 0)
        {
            this.knowledge = knowledge;
            random = seed == 0 ? new System.Random() : new System.Random(seed);
        }

        public GuessResult Resolve(string rawWord, Vector3 fromPosition, string color = null)
        {
            string word = ConceptMatcher.Normalize(rawWord);
            List<InteractableObject> available = WorldRegistry.Fetchable();

            if (!string.IsNullOrEmpty(color))
            {
                available.RemoveAll(item => item.Descriptor == null ||
                    !string.Equals(item.Descriptor.color.ToString(), color, StringComparison.OrdinalIgnoreCase));
            }

            if (available.Count == 0)
            {
                return new GuessResult
                {
                    target = null,
                    kind = GuessKind.MappingUnavailable,
                    spokenReason = string.IsNullOrEmpty(color) ? "There is nothing left on the shelves!"
                        : "There is no " + color.ToLowerInvariant() + " item available.",
                    baseConfidence = 0f
                };
            }

            if (string.IsNullOrEmpty(word))
            {
                return new GuessResult
                {
                    target = PickMostAppealing(available, fromPosition),
                    kind = available.Count == 1 ? GuessKind.ExactMapping : GuessKind.Salience,
                    spokenReason = "You left the item open, so I chose one from the shelf.",
                    baseConfidence = 0.4f,
                    matchingCandidates = available.Count
                };
            }

            VocabularyEntry entry = knowledge.Find(word);
            if (entry != null)
            {
                GuessResult result = ResolveFromEntry(entry, word, available, fromPosition, false);
                if (!string.IsNullOrEmpty(color) && result.kind == GuessKind.MappingUnavailable)
                {
                    result.target = null;
                    result.spokenReason = "No available " + color.ToLowerInvariant() + " item matches what I learned for \"" + word +
                        "\". Point at the matching item and teach the color and name together.";
                }
                return result;
            }

            VocabularyEntry neighbour = FindPhoneticNeighbour(word);
            if (neighbour != null)
            {
                GuessResult result = ResolveFromEntry(neighbour, neighbour.Word, available, fromPosition, true);
                result.kind = GuessKind.PhoneticNeighbour;
                result.spokenReason = string.Format(PickLine(PhoneticLines), word, neighbour.Word);
                result.baseConfidence = 0.55f;
                return result;
            }

            return ResolveBySalience(word, available, fromPosition);
        }

        private GuessResult ResolveFromEntry(
            VocabularyEntry entry,
            string word,
            List<InteractableObject> available,
            Vector3 fromPosition,
            bool viaNeighbour)
        {
            var matches = new List<InteractableObject>();
            for (int i = 0; i < available.Count; i++)
            {
                InteractableObject candidate = available[i];
                if (ConceptMatcher.Matches(entry.hypothesis, candidate.ObjectId, candidate.Descriptor))
                {
                    matches.Add(candidate);
                }
            }

            if (matches.Count == 0)
            {
                // It knows the word and still cannot act on it, which is its own kind of failure.
                // Objects the player already rejected for this word stay off the shelf.
                var elsewhere = new List<InteractableObject>();
                for (int i = 0; i < available.Count; i++)
                {
                    InteractableObject candidate = available[i];
                    if (candidate != null &&
                        (entry.hypothesis == null || !entry.hypothesis.negativeExamples.Contains(candidate.ObjectId)))
                    {
                        elsewhere.Add(candidate);
                    }
                }

                InteractableObject fallback = PickMostAppealing(elsewhere, fromPosition);
                return new GuessResult
                {
                    target = fallback,
                    kind = GuessKind.MappingUnavailable,
                    spokenReason = fallback == null ? "You ruled out every available item. Try another example or change the order." : string.Format(
                        "I know what \"{0}\" means and there are none left. I brought something else.",
                        word),
                    baseConfidence = 0.3f,
                    resolvedViaWord = word,
                    matchingCandidates = 0
                };
            }

            // Deliberately not biased toward the object the word was taught on. Picking whatever is
            // nearest and shiniest among everything the hypothesis covers is exactly how an
            // over-broad mapping reveals itself.
            InteractableObject chosen = PickMostAppealing(matches, fromPosition);
            bool overgeneralized = matches.Count > 1 && !entry.hypothesis.axisLocked;

            string reason;
            string axis = entry.hypothesis.anchorDescriptor != null
                ? entry.hypothesis.anchorDescriptor.DescribeAxis(entry.hypothesis.axis)
                : "that";
            if (overgeneralized)
            {
                reason = string.Format(PickLine(OvergeneralizedLines), word, axis, matches.Count);
            }
            else if (matches.Count > 1)
            {
                reason = string.Format("You confirmed the rule for \"{0}\". {1} items fit; I'll take this one.", word, matches.Count);
            }
            else
            {
                reason = string.Format(PickLine(ConfidentLines), word);
            }

            return new GuessResult
            {
                target = chosen,
                kind = overgeneralized ? GuessKind.Overgeneralized : GuessKind.ExactMapping,
                spokenReason = viaNeighbour ? null : reason,
                baseConfidence = overgeneralized ? 0.75f : 0.9f,
                resolvedViaWord = word,
                matchingCandidates = matches.Count
            };
        }

        private GuessResult ResolveBySalience(string word, List<InteractableObject> available, Vector3 fromPosition)
        {
            InteractableObject chosen = PickMostAppealing(available, fromPosition);
            return new GuessResult
            {
                target = chosen,
                kind = GuessKind.Salience,
                spokenReason = string.Format(PickLine(SalienceLines), word),
                baseConfidence = 0.4f,
                resolvedViaWord = null,
                matchingCandidates = 0
            };
        }

        private InteractableObject PickMostAppealing(List<InteractableObject> candidates, Vector3 fromPosition)
        {
            InteractableObject best = null;
            float bestScore = float.NegativeInfinity;

            for (int i = 0; i < candidates.Count; i++)
            {
                InteractableObject candidate = candidates[i];
                if (candidate == null)
                {
                    continue;
                }

                float distance = Vector3.Distance(fromPosition, candidate.transform.position);
                float proximity = 1f / (1f + distance * 0.12f);
                float score = candidate.Descriptor.salience * 0.6f
                              + proximity * 0.4f
                              + (float)random.NextDouble() * 0.08f;

                if (score > bestScore)
                {
                    bestScore = score;
                    best = candidate;
                }
            }

            return best;
        }

        private VocabularyEntry FindPhoneticNeighbour(string word)
        {
            if (string.IsNullOrEmpty(word))
            {
                return null;
            }

            VocabularyEntry best = null;
            int bestDistance = int.MaxValue;

            foreach (VocabularyEntry entry in knowledge.Entries)
            {
                string known = entry.Word;
                if (string.IsNullOrEmpty(known))
                {
                    continue;
                }

                int distance = Levenshtein(word, known);
                int tolerance = Mathf.Max(1, Mathf.Min(word.Length, known.Length) / 2);

                if (distance <= tolerance && distance < bestDistance)
                {
                    bestDistance = distance;
                    best = entry;
                }
            }

            return best;
        }

        public static int Levenshtein(string a, string b)
        {
            if (string.IsNullOrEmpty(a))
            {
                return string.IsNullOrEmpty(b) ? 0 : b.Length;
            }

            if (string.IsNullOrEmpty(b))
            {
                return a.Length;
            }

            var previous = new int[b.Length + 1];
            var current = new int[b.Length + 1];

            for (int j = 0; j <= b.Length; j++)
            {
                previous[j] = j;
            }

            for (int i = 1; i <= a.Length; i++)
            {
                current[0] = i;
                for (int j = 1; j <= b.Length; j++)
                {
                    int cost = a[i - 1] == b[j - 1] ? 0 : 1;
                    current[j] = Math.Min(Math.Min(current[j - 1] + 1, previous[j] + 1), previous[j - 1] + cost);
                }

                Array.Copy(current, previous, current.Length);
            }

            return previous[b.Length];
        }

        private string PickLine(string[] lines)
        {
            return lines[random.Next(lines.Length)];
        }

        // {0} word
        private static readonly string[] ConfidentLines =
        {
            "\"{0}\". Yes. This one. Obviously.",
            "One \"{0}\". I remember which one you pointed at.",
            "\"{0}\". I know this one."
        };

        // {0} word, {1} axis value, {2} match count
        private static readonly string[] OvergeneralizedLines =
        {
            "You taught me \"{0}\" means anything {1}. I found {2}. This one counts.",
            "\"{0}\" is {1}, and I found {2} of those. I picked one.",
            "All {1} things are \"{0}\", yes? Therefore: this one."
        };

        // {0} unknown word, {1} known word
        private static readonly string[] PhoneticLines =
        {
            "\"{0}\"? That sounds like \"{1}\". So I brought a \"{1}\".",
            "I do not know \"{0}\", but it is nearly \"{1}\".",
            "\"{0}\", \"{1}\", almost the same word. Close enough."
        };

        // {0} unknown word
        private static readonly string[] SalienceLines =
        {
            "I have never heard \"{0}\", so I brought the shiniest thing.",
            "\"{0}\" is a new word. I chose the one that looks important.",
            "No idea what \"{0}\" is. This one seemed important."
        };
    }
}
