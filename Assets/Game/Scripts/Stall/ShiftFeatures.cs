using GroundingGame.Knowledge;

namespace GroundingGame.Stall
{
    /// <summary>
    /// Shift 2 teaches colour/size words as features, not shelf-object names. The T selector and
    /// coach copy use this set (plus a learned Color/Size axis) so those words are not offered as
    /// if they were objects.
    /// </summary>
    public static class ShiftFeatures
    {
        public static readonly string[] Words = { "red", "blue", "small", "large" };

        public static bool IsFeatureShift(ShiftDefinition shift)
        {
            return shift != null && shift.shiftNumber == 2;
        }

        public static bool IsFeatureWord(string word)
        {
            GeneralizationAxis axis;
            return TryGetAxis(word, out axis);
        }

        public static bool TryGetAxis(string word, out GeneralizationAxis axis)
        {
            switch (ConceptMatcher.Normalize(word))
            {
                case "red":
                case "blue":
                    axis = GeneralizationAxis.Color;
                    return true;
                case "small":
                case "large":
                    axis = GeneralizationAxis.Size;
                    return true;
                default:
                    axis = GeneralizationAxis.Exact;
                    return false;
            }
        }

        /// <summary>
        /// True when the word is in the authored feature set, or (on a feature shift) the alien has
        /// already locked onto a colour/size axis for it.
        /// </summary>
        public static bool IsFeatureConcept(string word, VocabularyEntry entry, bool featureShift)
        {
            if (IsFeatureWord(word))
            {
                return true;
            }

            if (!featureShift || entry == null || entry.hypothesis == null)
            {
                return false;
            }

            GeneralizationAxis axis = entry.hypothesis.axis;
            return axis == GeneralizationAxis.Color || axis == GeneralizationAxis.Size;
        }
    }
}
