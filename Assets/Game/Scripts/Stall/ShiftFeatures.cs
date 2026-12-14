using GroundingGame.Knowledge;
using GroundingGame.World;

namespace GroundingGame.Stall
{
    /// <summary>
    /// Shift 2 teaches color words as properties, not shelf-object names. The T selector and
    /// coach copy use this set (plus a learned Color axis) so those words are not offered as
    /// if they were objects.
    /// </summary>
    public static class ShiftFeatures
    {
        public static readonly string[] Words = { "red", "blue", "yellow", "green", "purple" };

        public static bool UsesPhrases(ShiftDefinition shift)
        {
            return shift != null && shift.shiftNumber >= 3;
        }

        // Split a short color + name lesson before writing either word to memory.
        public static bool TryLesson(string input, ObjectDescriptor item, out string color, out string noun, out string error)
        {
            color = null;
            noun = null;
            error = null;
            string text = ConceptMatcher.Normalize(input).TrimEnd('.', '!', '?', ',');
            if (text.StartsWith("this is ")) text = text.Substring(8);
            if (text.StartsWith("a ")) text = text.Substring(2);
            else if (text.StartsWith("the ")) text = text.Substring(4);
            var words = text.Split(' ');
            if (IsFeatureWord(words[0]))
            {
                color = words[0];
                if (!Matches(color, item))
                {
                    error = "That item isn't " + color + ". Check the color or point at another item.";
                    return false;
                }
                if (words.Length == 1) return true;
                text = text.Substring(color.Length + 1);
            }
            if (string.IsNullOrWhiteSpace(text) || Teaching.TeachingPhraseInterpreter.ContainsFeatureWord(text))
            {
                error = "Use one color followed by the name, like green berry.";
                return false;
            }
            noun = text;
            return true;
        }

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
            bool supported = System.Array.IndexOf(Words, ConceptMatcher.Normalize(word)) >= 0;
            axis = supported ? GeneralizationAxis.Color : GeneralizationAxis.Exact;
            return supported;
        }

        public static string AxisLabel(string word)
        {
            GeneralizationAxis axis;
            if (!TryGetAxis(word, out axis))
            {
                return "word";
            }

            return "color";
        }

        public static bool Matches(string word, ObjectDescriptor descriptor)
        {
            return descriptor != null && TryGetAxis(word, out GeneralizationAxis axis) &&
                string.Equals(descriptor.DescribeAxis(axis), word.Trim(), System.StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// True when the word is in the authored color set, or (on Shift 2) the alien has
        /// already locked onto a colour axis for it.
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
            return axis == GeneralizationAxis.Color;
        }
    }
}
