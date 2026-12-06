using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using GroundingGame.Knowledge;
using GroundingGame.World;

namespace GroundingGame.Language
{
    /// <summary>
    /// The shipped default: a small set of instruction templates. Deliberately dumb about language
    /// so that every interesting failure comes from grounding rather than from parsing.
    /// </summary>
    public class RuleBasedInterpreter : IInstructionInterpreter
    {
        private static readonly string[] FetchPrefixes =
        {
            "fetch me the", "fetch me a", "fetch me", "fetch the", "fetch a", "fetch",
            "bring me the", "bring me a", "bring me", "bring the", "bring a", "bring",
            "get me the", "get me a", "get the", "get a", "get",
            "find me the", "find the", "find",
            "give me the", "give me a", "give me", "give",
            "go get the", "go and get the",
            "grab me the", "grab the", "grab",
            "i need the", "i need a", "i need",
            "pass me the", "pass the", "pass",
            "hand me the", "hand me a", "hand",
            "deliver the", "deliver a", "deliver"
        };

        private static readonly string[] Fillers = { "please", "now", "quickly", "thanks", "thank you" };

        private static readonly Regex CustomerSlot = new Regex(
            @"\b(?:to\s+)?(?:the\s+)?(?:customer|slot)\s*(\d+|one|two|three)\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex OrdinalCustomer = new Regex(
            @"\b(?:to\s+)?(?:the\s+)?(first|second|third|1st|2nd|3rd)\s+customer\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex BareCustomer = new Regex(
            @"\b(?:to\s+)?(?:the\s+)?customer\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        public string Name { get { return "Templates"; } }

        public bool IsReady { get { return true; } }

        public void Interpret(string text, Action<ActionProposal> onComplete)
        {
            if (onComplete != null)
            {
                onComplete(Parse(text));
            }
        }

        public void Cancel()
        {
        }

        public ActionProposal Parse(string text)
        {
            string normalized = ConceptMatcher.Normalize(text);

            if (string.IsNullOrEmpty(normalized))
            {
                return ActionProposal.Failed(text, InterpretFailure.Empty);
            }

            normalized = StripTrailingPunctuation(normalized);
            normalized = StripFillers(normalized);

            string color;
            normalized = ExtractColor(normalized, out color);

            int slot;
            normalized = ExtractSlot(normalized, out slot);

            string remainder;
            if (TryStripPrefix(normalized, out remainder))
            {
                remainder = StripArticles(remainder);
                remainder = BareCustomer.Replace(remainder, " ").Trim();
                remainder = StripArticles(CollapseSpaces(remainder));

                if (string.IsNullOrEmpty(remainder) && string.IsNullOrEmpty(color))
                {
                    return ActionProposal.Failed(text, InterpretFailure.NoTargetWord);
                }

                remainder = OpenSizeWord(remainder) ?? remainder;
                bool any = string.IsNullOrEmpty(remainder) || IsAnyTarget(remainder);
                return new ActionProposal
                {
                    actionType = GameActionType.Fetch,
                    targetWord = any ? string.Empty : remainder,
                    anyTarget = any,
                    color = color,
                    recipientSlot = slot,
                    confidence = 0.9f,
                    rawText = text
                };
            }

            // A bare word is treated as "fetch that", which keeps the loop quick under pressure.
            string bare = OpenSizeWord(normalized) ?? StripArticles(normalized);
            if (bare.Length == 0 && !string.IsNullOrEmpty(color))
            {
                return new ActionProposal { actionType = GameActionType.Fetch, anyTarget = true, color = color, recipientSlot = slot, rawText = text };
            }
            if (!string.IsNullOrEmpty(bare) && !bare.Contains(" "))
            {
                return new ActionProposal
                {
                    actionType = GameActionType.Fetch,
                    anyTarget = IsAnyTarget(bare),
                    targetWord = IsAnyTarget(bare) ? null : bare,
                    color = color,
                    recipientSlot = slot,
                    confidence = 0.7f,
                    rawText = text
                };
            }

            return ActionProposal.Failed(text, InterpretFailure.NoRecognisedAction);
        }

        private static bool IsAnyTarget(string word)
        {
            return word == "any" || word == "anything" || word == "something" ||
                   word == "whatever" || word == "item" || word == "thing" || word == "object" ||
                   word == "one" || word == "any item" || word == "any object";
        }

        // A size without a concrete noun belongs in the learned Size block, not a new multi-word label.
        internal static string OpenSizeWord(string phrase)
        {
            string size = null;
            foreach (string token in ConceptMatcher.Normalize(phrase).Split(' '))
            {
                if (token == "small" || token == "large")
                {
                    if (size != null && token != size) return null;
                    size = token;
                }
                else if (!IsAnyTarget(token) && token != "a" && token != "an" && token != "the" &&
                    token != "that" && token != "is" && token != "and") return null;
            }
            return size;
        }

        private static string ExtractColor(string input, out string color)
        {
            color = string.Empty;
            foreach (ColorTag tag in Enum.GetValues(typeof(ColorTag)))
            {
                if (tag == ColorTag.None)
                {
                    continue;
                }

                string name = tag.ToString().ToLowerInvariant();
                string pattern = @"\b" + Regex.Escape(name) + @"\b";
                if (Regex.IsMatch(input, pattern, RegexOptions.IgnoreCase))
                {
                    color = name;
                    return CollapseSpaces(Regex.Replace(input, pattern, " ", RegexOptions.IgnoreCase));
                }
            }

            return input;
        }

        private static string ExtractSlot(string input, out int slot)
        {
            slot = 0;
            Match numbered = CustomerSlot.Match(input);
            if (numbered.Success)
            {
                string number = numbered.Groups[1].Value;
                if (!int.TryParse(number, out slot)) slot = number == "one" ? 1 : number == "two" ? 2 : 3;
                return CollapseSpaces(CustomerSlot.Replace(input, " "));
            }

            Match ordinal = OrdinalCustomer.Match(input);
            if (ordinal.Success)
            {
                slot = OrdinalToSlot(ordinal.Groups[1].Value);
                return CollapseSpaces(OrdinalCustomer.Replace(input, " "));
            }

            return input;
        }

        internal static int NamedSlot(string normalized)
        {
            ExtractSlot(normalized, out int slot);
            return slot;
        }

        private static int OrdinalToSlot(string word)
        {
            switch (word.ToLowerInvariant())
            {
                case "first":
                case "1st":
                    return 1;
                case "second":
                case "2nd":
                    return 2;
                case "third":
                case "3rd":
                    return 3;
                default:
                    return 0;
            }
        }

        private static bool TryStripPrefix(string input, out string remainder)
        {
            // Longest prefix first so "fetch me the" wins over "fetch".
            var ordered = new List<string>(FetchPrefixes);
            ordered.Sort((a, b) => b.Length.CompareTo(a.Length));

            for (int i = 0; i < ordered.Count; i++)
            {
                string prefix = ordered[i];
                if (input.StartsWith(prefix + " ", StringComparison.Ordinal))
                {
                    remainder = input.Substring(prefix.Length + 1).Trim();
                    return true;
                }

                if (input == prefix)
                {
                    remainder = string.Empty;
                    return true;
                }
            }

            remainder = null;
            return false;
        }

        private static string StripArticles(string input)
        {
            string[] articles = { "the ", "a ", "an ", "some ", "that ", "this " };
            string result = input;

            bool changed = true;
            while (changed)
            {
                changed = false;
                for (int i = 0; i < articles.Length; i++)
                {
                    if (result.StartsWith(articles[i], StringComparison.Ordinal))
                    {
                        result = result.Substring(articles[i].Length).Trim();
                        changed = true;
                    }
                }
            }

            return result;
        }

        private static string StripFillers(string input)
        {
            string result = input;
            for (int i = 0; i < Fillers.Length; i++)
            {
                string filler = " " + Fillers[i];
                if (result.EndsWith(filler, StringComparison.Ordinal))
                {
                    result = result.Substring(0, result.Length - filler.Length).Trim();
                }
            }

            return result;
        }

        private static string StripTrailingPunctuation(string input)
        {
            return input.TrimEnd('.', '!', '?', ',', ' ');
        }

        private static string CollapseSpaces(string input)
        {
            return Regex.Replace(input ?? string.Empty, @"\s+", " ").Trim();
        }
    }
}
