using System;
using System.Collections.Generic;
using GroundingGame.Knowledge;
using GroundingGame.World;
using UnityEngine;

namespace GroundingGame.Companion
{
    public enum GuessKind
    {
        /// <summary>The word was taught and exactly one thing matches. The boring, correct case.</summary>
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

        public GuessResult Resolve(string rawWord, Vector3 fromPosition)
        {
            string word = ConceptMatcher.Normalize(rawWord);
            List<InteractableObject> available = WorldRegistry.Fetchable();

            if (available.Count == 0)
            {
                return new GuessResult
                {
                    target = null,
                    kind = GuessKind.MappingUnavailable,
                    spokenReason = "There is nothing left on the shelves!",
                    baseConfidence = 0f
                };
            }

            VocabularyEntry entry = knowledge.Find(word);
            if (entry != null)
            {
                return ResolveFromEntry(entry, word, available, fromPosition, false);
            }

            VocabularyEntry neighbour = FindPhoneticNeighbour(word);
            if (neighbour != null)
            {
                GuessResult result = ResolveFromEntry(neighbour, neighbour.Word, available, fromPosition, true);
                result.kind = GuessKind.PhoneticNeighbour;
                result.spokenReason = string.Format(
                    PickLine(PhoneticLines),
                    word,
                    neighbour.Word,
                    result.target != null ? result.target.DisplayName : "this");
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
                InteractableObject fallback = PickMostAppealing(available, fromPosition);
                return new GuessResult
                {
                    target = fallback,
                    kind = GuessKind.MappingUnavailable,
                    spokenReason = string.Format(
                        "I know what \"{0}\" means and there are none left. I brought the {1} instead.",
                        word,
                        fallback != null ? fallback.DisplayName : "nearest thing"),
                    baseConfidence = 0.3f,
                    resolvedViaWord = word,
                    matchingCandidates = 0
                };
            }

            // Deliberately not biased toward the object the word was taught on. Picking whatever is
            // nearest and shiniest among everything the hypothesis covers is exactly how an
            // over-broad mapping reveals itself.
            InteractableObject chosen = PickMostAppealing(matches, fromPosition);
            bool overgeneralized = matches.Count > 1;

            string reason;
            if (overgeneralized)
            {
                reason = string.Format(
                    PickLine(OvergeneralizedLines),
                    word,
                    entry.hypothesis.anchorDescriptor.DescribeAxis(entry.hypothesis.axis),
                    chosen != null ? chosen.DisplayName : "this",
                    matches.Count);
            }
            else
            {
                reason = string.Format(PickLine(ConfidentLines), word, chosen != null ? chosen.DisplayName : "this");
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
                spokenReason = string.Format(
                    PickLine(SalienceLines),
                    word,
                    chosen != null ? chosen.DisplayName : "best thing"),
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

        // {0} word, {1} chosen object
        private static readonly string[] ConfidentLines =
        {
            "\"{0}\". Yes. The {1}. Obviously.",
            "One \"{0}\", which is the {1}. I am very good at this.",
            "\"{0}\" means the {1}. I remembered!"
        };

        // {0} word, {1} axis value, {2} chosen object, {3} match count
        private static readonly string[] OvergeneralizedLines =
        {
            "You taught me \"{0}\" means anything {1}. The {2} is {1}. So this is a \"{0}\".",
            "\"{0}\" is {1}, and I found {3} of those. I brought the {2}.",
            "All {1} things are \"{0}\", yes? The {2} is {1}. Therefore: correct."
        };

        // {0} unknown word, {1} known word, {2} chosen object
        private static readonly string[] PhoneticLines =
        {
            "\"{0}\"? \"{0}\" sounds like \"{1}\". This is a \"{1}\". Here is the {2}.",
            "I do not know \"{0}\", but it is nearly \"{1}\", so: the {2}.",
            "\"{0}\", \"{1}\", almost the same word. I brought the {2}."
        };

        // {0} unknown word, {1} chosen object
        private static readonly string[] SalienceLines =
        {
            "I have never heard \"{0}\", so I brought the best thing. The {1}.",
            "\"{0}\" is a new word! I chose the {1}, because look at it.",
            "No idea what \"{0}\" is. The {1} seemed important."
        };
    }
}
