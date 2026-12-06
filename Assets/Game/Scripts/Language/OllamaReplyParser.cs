using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using GroundingGame.Knowledge;
using GroundingGame.World;
using UnityEngine;

namespace GroundingGame.Language
{
    /// <summary>
    /// Turns the model's JSON into an <see cref="ActionProposal"/>. The model only copies words out
    /// of the sentence; this is where the leftovers it tends to leave behind (a color repeated in the
    /// target, "anything" written as the target) are cleaned up, so the rules live in code that can
    /// be tested rather than in a prompt.
    /// </summary>
    public static class OllamaReplyParser
    {
        [Serializable]
        private class ChatReply
        {
            public ChatMessage message;
        }

        [Serializable]
        private class ChatMessage
        {
            public string content;
        }

        [Serializable]
        private class Extraction
        {
            public bool is_delivery;
            public string target;
            public bool any_target;
            public string color;
            public int slot;
        }

        private static readonly HashSet<string> AnyWords = new HashSet<string>
        {
            "anything", "whatever", "something", "any", "any item", "any object", "object", "item", "thing", "one", "stuff"
        };

        private static readonly HashSet<string> Articles = new HashSet<string> { "the", "a", "an", "some" };

        /// <summary>Parses a full /api/chat response body.</summary>
        public static ActionProposal ParseChat(string json, string raw, int slotCount)
        {
            string content = null;
            try
            {
                ChatReply reply = string.IsNullOrWhiteSpace(json) ? null : JsonUtility.FromJson<ChatReply>(json);
                content = reply != null && reply.message != null ? reply.message.content : null;
            }
            catch (ArgumentException)
            {
            }

            return ParseExtraction(content, raw, slotCount);
        }

        /// <summary>Parses the JSON object the model wrote, i.e. the message content.</summary>
        public static ActionProposal ParseExtraction(string content, string raw, int slotCount)
        {
            Extraction extraction = null;
            try
            {
                if (!string.IsNullOrWhiteSpace(content))
                {
                    extraction = JsonUtility.FromJson<Extraction>(content);
                }
            }
            catch (ArgumentException)
            {
            }

            if (extraction == null || extraction.target == null || extraction.color == null)
            {
                return ActionProposal.Failed(raw, InterpretFailure.UnparseableReply);
            }

            if (!extraction.is_delivery)
            {
                return ActionProposal.Failed(raw, InterpretFailure.NoRecognisedAction);
            }

            string color = IsColor(ConceptMatcher.Normalize(extraction.color)) ? ConceptMatcher.Normalize(extraction.color) : string.Empty;
            var words = new List<string>();
            foreach (string word in ConceptMatcher.Normalize(extraction.target).Split(' '))
            {
                string cleaned = word.Trim('.', ',', '!', '?', '"', '\'');
                if (cleaned.Length == 0 || Articles.Contains(cleaned))
                {
                    continue;
                }

                if (IsColor(cleaned))
                {
                    if (color.Length == 0)
                    {
                        color = cleaned;
                    }

                    continue;
                }

                words.Add(cleaned);
            }

            string target = string.Join(" ", words);
            string size = RuleBasedInterpreter.OpenSizeWord(target);
            if (size != null) target = size;
            int slot = extraction.slot >= 1 && extraction.slot <= slotCount ? extraction.slot : 0;
            bool any = size == null && (extraction.any_target || AnyWords.Contains(target) ||
                (target.Length == 0 && (color.Length > 0 || slot > 0)));

            if (!any && target.Length == 0)
            {
                return ActionProposal.Failed(raw, InterpretFailure.NoTargetWord);
            }

            return new ActionProposal
            {
                actionType = GameActionType.Fetch,
                targetWord = any ? null : target,
                anyTarget = any,
                color = color.Length == 0 ? null : color,
                recipientSlot = slot,
                rawText = raw,
                source = InputSource.Typed
            };
        }

        public static bool IsColor(string word)
        {
            ColorTag tag;
            return !string.IsNullOrEmpty(word) &&
                   Enum.TryParse(word, true, out tag) &&
                   tag != ColorTag.None &&
                   string.Equals(tag.ToString(), word, StringComparison.OrdinalIgnoreCase);
        }

        public static ActionProposal ParsePlayerOrder(string content, string raw, int slotCount)
        {
            ActionProposal proposal = ParseExtraction(content, raw, slotCount);
            if (!proposal.IsActionable) return proposal;

            string input = ConceptMatcher.Normalize(raw);
            if (proposal.anyTarget)
            {
                ActionProposal template = new RuleBasedInterpreter().Parse(raw);
                if (template.IsActionable && !template.anyTarget && !template.targetWord.Contains(" "))
                {
                    // Do not silently discard a size or an invented noun in a recognized template.
                    return ActionProposal.Failed(raw, InterpretFailure.UnparseableReply);
                }
            }
            foreach (string copied in new[] { proposal.targetWord, proposal.color })
            {
                if (!string.IsNullOrEmpty(copied) && !Regex.IsMatch(input, @"(?<!\w)" + Regex.Escape(copied) + @"(?!\w)"))
                    return ActionProposal.Failed(raw, InterpretFailure.UnparseableReply);
            }

            int namedSlot = RuleBasedInterpreter.NamedSlot(input);
            if (namedSlot != 0) proposal.recipientSlot = namedSlot;
            else if (proposal.recipientSlot != 0)
                return ActionProposal.Failed(raw, InterpretFailure.UnparseableReply);
            return proposal;
        }
    }
}
