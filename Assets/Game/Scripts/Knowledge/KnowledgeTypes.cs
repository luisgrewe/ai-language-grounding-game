using System;
using System.Collections.Generic;
using GroundingGame.World;

namespace GroundingGame.Knowledge
{
    /// <summary>
    /// The attribute a taught word generalizes along. The alien picks one when it is taught and
    /// does not tell the player which, so an underspecified mapping only reveals itself on failure.
    /// </summary>
    public enum GeneralizationAxis
    {
        Exact = 0,
        Shape = 1,
        Color = 2,
        Size = 3,
        Category = 4,
        ObjectKind = 5
    }

    /// <summary>
    /// What the alien privately believes a word means: an anchor object it was taught on, plus the
    /// axis it guessed the player was pointing out.
    /// </summary>
    [Serializable]
    public class ConceptHypothesis
    {
        public string word;
        public string anchorObjectId;
        public ObjectDescriptor anchorDescriptor = new ObjectDescriptor();
        public GeneralizationAxis axis = GeneralizationAxis.Exact;
        public float axisConfidence = 0.5f;
        public bool axisLocked;
        public List<string> positiveExamples = new List<string>();
        public List<string> negativeExamples = new List<string>();

        public ConceptHypothesis Clone()
        {
            return new ConceptHypothesis
            {
                word = word,
                anchorObjectId = anchorObjectId,
                anchorDescriptor = anchorDescriptor != null ? anchorDescriptor.Clone() : new ObjectDescriptor(),
                axis = axis,
                axisConfidence = axisConfidence,
                axisLocked = axisLocked,
                positiveExamples = new List<string>(positiveExamples),
                negativeExamples = new List<string>(negativeExamples)
            };
        }

        /// <summary>How the alien would describe its own belief, shown in the vocabulary panel.</summary>
        public string Describe()
        {
            string value = anchorDescriptor != null ? anchorDescriptor.DescribeAxis(axis) : "something";
            string body;
            switch (axis)
            {
                case GeneralizationAxis.Exact:
                    body = string.Format("\"{0}\" = that one specific thing", word);
                    break;
                case GeneralizationAxis.Color:
                    body = string.Format("\"{0}\" = anything {1}", word, value);
                    break;
                case GeneralizationAxis.Shape:
                    body = string.Format("\"{0}\" = anything {1}-shaped", word, value);
                    break;
                default:
                    body = string.Format("\"{0}\" = anything that is {1}", word, value);
                    break;
            }

            return axisLocked ? body : body + "? I think?";
        }
    }

    /// <summary>A taught word: the alien's belief about it plus how that belief has held up under test.</summary>
    [Serializable]
    public class VocabularyEntry
    {
        public ConceptHypothesis hypothesis = new ConceptHypothesis();
        public int timesTested;
        public int timesCorrect;
        public int corrections;
        public long taughtAtUtcTicks;
        public long lastTestedUtcTicks;

        public string Word { get { return hypothesis != null ? hypothesis.word : null; } }

        public bool NotYetEvaluated { get { return timesTested == 0; } }

        /// <summary>
        /// Mastery per the Sprint 1 report: correct applications divided by tests, times 100.
        /// Returns -1 for an entry that has never been tested ("not yet evaluated").
        /// </summary>
        public float MasteryScore
        {
            get { return timesTested == 0 ? -1f : 100f * timesCorrect / timesTested; }
        }

        public string MasteryLabel
        {
            get { return timesTested == 0 ? "not yet evaluated" : string.Format("{0:0}%", MasteryScore); }
        }
    }

    /// <summary>Decides whether a candidate object falls under a hypothesis.</summary>
    public static class ConceptMatcher
    {
        // A named kind can have several colors. A lamp and a berry share only shape.
        public static bool SameKind(ObjectDescriptor a, ObjectDescriptor b)
        {
            return a != null && b != null && a.category != CategoryTag.None && a.category == b.category &&
                a.shape != ShapeTag.None && a.shape == b.shape;
        }

        public static bool Matches(ConceptHypothesis hypothesis, string candidateId, ObjectDescriptor candidate)
        {
            if (hypothesis == null || candidate == null || string.IsNullOrEmpty(candidateId))
            {
                return false;
            }

            if (hypothesis.negativeExamples.Contains(candidateId))
            {
                return false;
            }

            if (candidateId == hypothesis.anchorObjectId || hypothesis.positiveExamples.Contains(candidateId))
            {
                return true;
            }

            ObjectDescriptor anchor = hypothesis.anchorDescriptor;
            if (anchor == null)
            {
                return false;
            }

            switch (hypothesis.axis)
            {
                case GeneralizationAxis.Exact:
                    return false;
                case GeneralizationAxis.Shape:
                    return anchor.shape != ShapeTag.None && candidate.shape == anchor.shape;
                case GeneralizationAxis.Color:
                    return anchor.color != ColorTag.None && candidate.color == anchor.color;
                case GeneralizationAxis.ObjectKind:
                    return SameKind(anchor, candidate);
                case GeneralizationAxis.Category:
                    return anchor.category != CategoryTag.None && candidate.category == anchor.category;
                default:
                    return false;
            }
        }

        /// <summary>Axes along which two descriptors agree. Used to narrow a hypothesis from examples.</summary>
        public static List<GeneralizationAxis> SharedAxes(ObjectDescriptor a, ObjectDescriptor b)
        {
            var shared = new List<GeneralizationAxis>();
            if (a == null || b == null)
            {
                return shared;
            }

            if (a.shape != ShapeTag.None && a.shape == b.shape)
            {
                shared.Add(GeneralizationAxis.Shape);
            }

            if (a.color != ColorTag.None && a.color == b.color)
            {
                shared.Add(GeneralizationAxis.Color);
            }

            if (a.category != CategoryTag.None && a.category == b.category)
            {
                shared.Add(GeneralizationAxis.Category);
            }

            return shared;
        }

        public static string Normalize(string word)
        {
            if (string.IsNullOrEmpty(word))
            {
                return string.Empty;
            }

            string trimmed = word.Trim().ToLowerInvariant();
            var builder = new System.Text.StringBuilder(trimmed.Length);
            bool lastWasSpace = false;
            foreach (char c in trimmed)
            {
                if (char.IsWhiteSpace(c))
                {
                    if (!lastWasSpace && builder.Length > 0)
                    {
                        builder.Append(' ');
                    }

                    lastWasSpace = true;
                    continue;
                }

                lastWasSpace = false;
                builder.Append(c);
            }

            return builder.ToString().TrimEnd();
        }
    }
}
