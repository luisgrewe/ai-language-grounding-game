using System;
using System.Collections.Generic;
using GroundingGame.Companion;
using GroundingGame.Knowledge;
using GroundingGame.Language;
using GroundingGame.Stall;
using GroundingGame.World;

namespace GroundingGame.Teaching
{
    public static class TeachingPhraseInterpreter
    {
        [Serializable]
        private class Reply
        {
            public string feature_word;
        }

        private const string Schema =
            "{\"type\":\"object\",\"properties\":{\"feature_word\":{\"type\":\"string\",\"enum\":[\"\",\"red\",\"blue\",\"small\",\"large\"]}},\"required\":[\"feature_word\"]}";

        private const string SystemPrompt =
            "Interpret one short teaching phrase from a game. The player has pointed at one item and typed a phrase. " +
            "Return the single supported color or size word they intend to teach, in lowercase: red, blue, small, or large. " +
            "Only choose a word that appears in the phrase and matches the pointed item's visible description. " +
            "If the phrase is ambiguous, names multiple colors or sizes, or does not clearly teach one of those properties, return an empty string. " +
            "Do not return the noun object, crate, or any explanation.";

        public static string BuildRequestBody(OllamaService service, string phrase, ObjectDescriptor descriptor)
        {
            if (service == null)
            {
                throw new ArgumentNullException(nameof(service));
            }

            var turns = new List<string[]>
            {
                new[] { "user", "Player phrase: This is a nice blue crate.\nPointed item: " + GuessEvidence.Phrase(new ObjectDescriptor(ColorTag.Blue, ShapeTag.Cube, SizeTag.Medium, CategoryTag.None, 0f)) },
                new[] { "assistant", "{\"feature_word\":\"blue\"}" },
                new[] { "user", "Player phrase: This is red and small.\nPointed item: small red cube" },
                new[] { "assistant", "{\"feature_word\":\"\"}" },
                new[] { "user", "Player phrase: " + ConceptMatcher.Normalize(phrase) + "\nPointed item: " + GuessEvidence.Phrase(descriptor) }
            };

            return service.BuildChatBody(SystemPrompt, turns, Schema, 0f, 64);
        }

        public static bool ContainsFeatureWord(string phrase)
        {
            return MentionedFeatureWords(phrase).Count > 0;
        }

        public static bool TryParse(
            string content,
            string phrase,
            ObjectDescriptor descriptor,
            out string featureWord,
            out GeneralizationAxis axis,
            out string reason)
        {
            featureWord = null;
            axis = GeneralizationAxis.Exact;
            reason = null;

            Reply reply = null;
            try
            {
                if (!string.IsNullOrWhiteSpace(content))
                {
                    reply = UnityEngine.JsonUtility.FromJson<Reply>(content);
                }
            }
            catch (ArgumentException)
            {
            }

            if (reply == null)
            {
                reason = "I couldn't interpret that phrase. Try a short sentence that describes one color or size.";
                return false;
            }

            HashSet<string> mentioned = MentionedFeatureWords(phrase);
            if (mentioned.Count == 0)
            {
                reason = "I couldn't find a supported color or size word. Try one at a time.";
                return false;
            }

            if (mentioned.Count > 1)
            {
                reason = "Please teach one color or one size at a time.";
                return false;
            }

            featureWord = ConceptMatcher.Normalize(reply.feature_word);
            if (!ShiftFeatures.TryGetAxis(featureWord, out axis) || !ContainsWord(phrase, featureWord))
            {
                reason = "I couldn't identify one supported color or size word in that phrase. Try one at a time.";
                return false;
            }

            if (!mentioned.Contains(featureWord))
            {
                reason = "The interpretation didn't match the word in your phrase. Try one clear color or size.";
                return false;
            }

            if (!MatchesDescriptor(featureWord, axis, descriptor))
            {
                reason = "That item is " + GuessEvidence.Phrase(descriptor) +
                    ", so it doesn't match \"" + featureWord + "\". Point at a matching item or teach one word.";
                return false;
            }

            return true;
        }

        private static HashSet<string> MentionedFeatureWords(string phrase)
        {
            var mentioned = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < ShiftFeatures.Words.Length; i++)
            {
                string word = ShiftFeatures.Words[i];
                if (ContainsWord(phrase, word))
                {
                    mentioned.Add(word);
                }
            }

            return mentioned;
        }

        private static bool ContainsWord(string phrase, string word)
        {
            string[] parts = ConceptMatcher.Normalize(phrase).Split(' ');
            for (int i = 0; i < parts.Length; i++)
            {
                string part = parts[i].Trim('.', ',', '!', '?', ';', ':', '"', '\'', '(', ')');
                if (string.Equals(part, word, StringComparison.Ordinal))
                {
                    return true;
                }
            }

            return false;
        }

        public static bool MatchesDescriptor(string word, GeneralizationAxis axis, ObjectDescriptor descriptor)
        {
            if (descriptor == null)
            {
                return false;
            }

            string value = axis == GeneralizationAxis.Color
                ? descriptor.color.ToString()
                : descriptor.size.ToString();
            return string.Equals(value, word, StringComparison.OrdinalIgnoreCase);
        }
    }
}
