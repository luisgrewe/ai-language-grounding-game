using System;
using GroundingGame.Knowledge;

namespace GroundingGame.Companion
{
    /// <summary>A question the alien asks before fetching when a word could still mean two things.</summary>
    public class ClarificationAsk
    {
        public string word;
        public GeneralizationAxis first;
        public GeneralizationAxis second;
        public string prompt;
        public Action<GeneralizationAxis> Choose;
    }

    /// <summary>Builds the question from an unlocked hypothesis on the anchor object.</summary>
    public static class ClarificationProbe
    {
        /// <summary>
        /// Ask-when-unsure is a Shift 2 feature (colour/shape ambiguity). Later shifts keep
        /// normal matching and E correction without the clarification card.
        /// </summary>
        public static bool ShouldAsk(VocabularyEntry entry, int shiftNumber)
        {
            if (shiftNumber != 2)
            {
                return false;
            }

            return entry != null && entry.hypothesis != null && !entry.hypothesis.axisLocked &&
                   entry.hypothesis.axis != GeneralizationAxis.Exact &&
                   entry.hypothesis.anchorDescriptor != null;
        }

        public static ClarificationAsk Build(VocabularyEntry entry, Action<GeneralizationAxis> choose, int shiftNumber)
        {
            if (!ShouldAsk(entry, shiftNumber))
            {
                return null;
            }

            GeneralizationAxis current = entry.hypothesis.axis;
            GeneralizationAxis other = Alternate(current, entry.hypothesis.anchorDescriptor);
            string firstLabel = Label(current, entry.hypothesis.anchorDescriptor);
            string secondLabel = Label(other, entry.hypothesis.anchorDescriptor);
            return new ClarificationAsk
            {
                word = entry.Word,
                first = current,
                second = other,
                prompt = "Is \"" + entry.Word + "\" about " + firstLabel + ", or " + secondLabel + "?",
                Choose = choose
            };
        }

        private static GeneralizationAxis Alternate(GeneralizationAxis current, World.ObjectDescriptor anchor)
        {
            if (current != GeneralizationAxis.Color && anchor.color != World.ColorTag.None)
            {
                return GeneralizationAxis.Color;
            }

            if (current != GeneralizationAxis.Shape && anchor.shape != World.ShapeTag.None)
            {
                return GeneralizationAxis.Shape;
            }

            if (current != GeneralizationAxis.Size)
            {
                return GeneralizationAxis.Size;
            }

            return GeneralizationAxis.Exact;
        }

        private static string Label(GeneralizationAxis axis, World.ObjectDescriptor anchor)
        {
            switch (axis)
            {
                case GeneralizationAxis.Color: return "the colour (" + anchor.DescribeAxis(axis) + ")";
                case GeneralizationAxis.Shape: return "the shape (" + anchor.DescribeAxis(axis) + ")";
                case GeneralizationAxis.Size: return "the size (" + anchor.DescribeAxis(axis) + ")";
                case GeneralizationAxis.Category: return "the kind of thing (" + anchor.DescribeAxis(axis) + ")";
                default: return "only that exact item";
            }
        }
    }
}
