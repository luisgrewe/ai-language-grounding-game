using System;
using System.Collections.Generic;
using System.Text;
using GroundingGame.Knowledge;
using GroundingGame.World;

namespace GroundingGame.Companion
{
    /// <summary>
    /// The facts behind one guess, in the alien's own perceptual terms: what was asked, which rule it
    /// applied, the example it learned the word from, and the counterexamples it was given. Items are
    /// described by their features ("small purple capsule"), never by their shop names, because
    /// features are all the alien can see. Both the canned explanation and the model's are built
    /// only from these facts.
    /// </summary>
    public class GuessEvidence
    {
        public string askedWord;
        public bool anyTarget;
        public GuessKind kind;
        public string viaWord;
        public string itemPhrase;
        public string itemId;
        public ObjectDescriptor item;
        public GeneralizationAxis axis = GeneralizationAxis.Exact;
        public bool axisLocked;
        public string axisValue;
        public string anchorPhrase;
        public readonly List<string> counterexamples = new List<string>();
        public int matching;
        public float confidence;

        /// <summary>Colour and size words the facts mention; an explanation may use no others.</summary>
        public readonly HashSet<string> featureWords = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        public static GuessEvidence From(GuessResult guess, string asked, KnowledgeBase knowledge)
        {
            if (guess == null || guess.target == null)
            {
                return null;
            }

            var evidence = new GuessEvidence
            {
                askedWord = asked,
                anyTarget = string.IsNullOrEmpty(asked),
                kind = guess.kind,
                viaWord = guess.resolvedViaWord,
                item = guess.target.Descriptor,
                itemId = guess.target.ObjectId,
                itemPhrase = Phrase(guess.target.Descriptor),
                matching = guess.matchingCandidates,
                confidence = guess.baseConfidence
            };

            evidence.Note(guess.target.Descriptor);

            VocabularyEntry entry = knowledge != null
                ? knowledge.Find(!string.IsNullOrEmpty(guess.resolvedViaWord) ? guess.resolvedViaWord : asked)
                : null;
            ConceptHypothesis belief = entry != null ? entry.hypothesis : null;

            if (belief != null && guess.kind != GuessKind.Salience)
            {
                evidence.axis = belief.axis;
                evidence.axisLocked = belief.axisLocked;
                evidence.axisValue = belief.anchorDescriptor != null ? belief.anchorDescriptor.DescribeAxis(belief.axis) : null;
                evidence.anchorPhrase = Phrase(belief.anchorDescriptor);
                evidence.Note(belief.anchorDescriptor);

                foreach (string id in belief.negativeExamples)
                {
                    ObjectDescriptor negative = knowledge.DescriptorLookup != null ? knowledge.DescriptorLookup(id) : null;
                    if (negative != null && evidence.counterexamples.Count < 3)
                    {
                        evidence.counterexamples.Add(Phrase(negative));
                        evidence.Note(negative);
                    }
                }
            }

            return evidence;
        }

        /// <summary>"small purple capsule": size (unless medium), colour, then shape or kind of thing.</summary>
        public static string Phrase(ObjectDescriptor descriptor)
        {
            if (descriptor == null)
            {
                return "thing";
            }

            var builder = new StringBuilder();
            if (descriptor.size != SizeTag.Medium)
            {
                builder.Append(descriptor.size.ToString().ToLowerInvariant()).Append(' ');
            }

            if (descriptor.color != ColorTag.None)
            {
                builder.Append(descriptor.color.ToString().ToLowerInvariant()).Append(' ');
            }

            builder.Append(Noun(descriptor));
            return builder.ToString();
        }

        private static string Noun(ObjectDescriptor descriptor)
        {
            switch (descriptor.shape)
            {
                case ShapeTag.Cube: return "cube";
                case ShapeTag.Sphere: return "ball";
                case ShapeTag.Cylinder: return "cylinder";
                case ShapeTag.Capsule: return "capsule";
                case ShapeTag.Flat: return "flat thing";
            }

            switch (descriptor.category)
            {
                case CategoryTag.Produce: return "fruit";
                case CategoryTag.Tool: return "tool";
                case CategoryTag.Container: return "box";
                case CategoryTag.Crystal: return "crystal";
                case CategoryTag.Machinery: return "machine";
                case CategoryTag.Livestock: return "creature";
                case CategoryTag.Decor: return "ornament";
                default: return "thing";
            }
        }

        private void Note(ObjectDescriptor descriptor)
        {
            if (descriptor == null)
            {
                return;
            }

            if (descriptor.color != ColorTag.None)
            {
                featureWords.Add(descriptor.color.ToString());
            }

            featureWords.Add(descriptor.size.ToString());
        }

        public string WordShown { get { return string.IsNullOrEmpty(askedWord) ? "anything" : askedWord; } }

        /// <summary>What the rule says, e.g. "anything blue" or "only that exact large red cube".</summary>
        public string RuleText
        {
            get
            {
                if (axis == GeneralizationAxis.Exact || string.IsNullOrEmpty(axisValue))
                {
                    return "only that exact " + (anchorPhrase ?? "thing");
                }

                switch (axis)
                {
                    case GeneralizationAxis.Color: return "anything " + axisValue;
                    case GeneralizationAxis.Size: return "anything " + axisValue;
                    case GeneralizationAxis.Shape: return "anything " + axisValue + "-shaped";
                    default: return "any kind of " + axisValue;
                }
            }
        }

        /// <summary>The deterministic explanation, used whenever no model line is available.</summary>
        public string Template()
        {
            string line;
            if (anyTarget)
            {
                line = "You said anything, so I took the " + itemPhrase + ".";
            }
            else
            {
                switch (kind)
                {
                    case GuessKind.ExactMapping:
                        line = "I learned \"" + askedWord + "\" on the " + anchorPhrase + ". To me it means " + RuleText +
                               ", so I took this " + itemPhrase + ".";
                        break;
                    case GuessKind.Overgeneralized:
                        line = "To me \"" + askedWord + "\" means " + RuleText + ". " + matching +
                               " things here fit that, and I took the " + itemPhrase + ".";
                        break;
                    case GuessKind.PhoneticNeighbour:
                        line = "I never learned \"" + askedWord + "\". It sounds like \"" + viaWord + "\", which means " +
                               RuleText + ", so I took the " + itemPhrase + ".";
                        break;
                    case GuessKind.MappingUnavailable:
                        line = "\"" + askedWord + "\" means " + RuleText + ", but none is left, so I took the " + itemPhrase + ".";
                        break;
                    default:
                        line = "I do not know \"" + askedWord + "\" at all. The " + itemPhrase + " looked the most impressive.";
                        break;
                }
            }

            if (counterexamples.Count > 0 && kind != GuessKind.Salience)
            {
                line += " Not the " + counterexamples[0] + ", you told me that.";
            }

            return line;
        }

        /// <summary>The facts as a short list for a prompt.</summary>
        public string Facts()
        {
            var builder = new StringBuilder();
            builder.Append("- The player asked for: ").Append(anyTarget ? "anything at all" : "\"" + askedWord + "\"").Append('\n');
            builder.Append("- You fetched: a ").Append(itemPhrase).Append('\n');

            switch (anyTarget ? GuessKind.Salience : kind)
            {
                case GuessKind.ExactMapping:
                case GuessKind.Overgeneralized:
                    builder.Append("- You learned that word on a ").Append(anchorPhrase).Append(" and decided it means ")
                        .Append(RuleText).Append(axisLocked ? " (the player confirmed this)" : " (your own guess)").Append('\n');
                    if (matching > 1)
                    {
                        builder.Append("- ").Append(matching).Append(" items on the shelves fit your rule\n");
                    }

                    break;
                case GuessKind.PhoneticNeighbour:
                    builder.Append("- You never learned that word. It sounds like \"").Append(viaWord)
                        .Append("\", which you think means ").Append(RuleText).Append('\n');
                    break;
                case GuessKind.MappingUnavailable:
                    builder.Append("- You know the word means ").Append(RuleText).Append(", but none was left\n");
                    break;
                default:
                    builder.Append(anyTarget
                        ? "- Any item was fine, so you picked one that caught your eye\n"
                        : "- You do not know the word at all; you picked what looked most impressive\n");
                    break;
            }

            foreach (string negative in counterexamples)
            {
                builder.Append("- The player told you a ").Append(negative).Append(" is NOT \"").Append(askedWord).Append("\"\n");
            }

            return builder.ToString();
        }

        /// <summary>
        /// Null if <paramref name="line"/> only claims colours and sizes the facts contain, otherwise
        /// the first invented one. Keeps a model explanation from describing things that are not there.
        /// </summary>
        public string FirstInventedFeature(string line)
        {
            if (string.IsNullOrEmpty(line))
            {
                return null;
            }

            string lower = " " + line.ToLowerInvariant() + " ";
            foreach (ColorTag color in Enum.GetValues(typeof(ColorTag)))
            {
                if (color != ColorTag.None && ContainsWord(lower, color.ToString().ToLowerInvariant()) && !featureWords.Contains(color.ToString()))
                {
                    return color.ToString().ToLowerInvariant();
                }
            }

            foreach (SizeTag size in Enum.GetValues(typeof(SizeTag)))
            {
                if (ContainsWord(lower, size.ToString().ToLowerInvariant()) && !featureWords.Contains(size.ToString()))
                {
                    return size.ToString().ToLowerInvariant();
                }
            }

            return null;
        }

        private static bool ContainsWord(string padded, string word)
        {
            int index = padded.IndexOf(word, StringComparison.Ordinal);
            while (index >= 0)
            {
                bool startOk = index == 0 || !char.IsLetter(padded[index - 1]);
                int end = index + word.Length;
                bool endOk = end >= padded.Length || !char.IsLetter(padded[end]);
                if (startOk && endOk)
                {
                    return true;
                }

                index = padded.IndexOf(word, end, StringComparison.Ordinal);
            }

            return false;
        }
    }
}
