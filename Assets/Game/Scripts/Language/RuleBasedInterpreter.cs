using System;
using System.Collections.Generic;
using GroundingGame.Knowledge;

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
            "fetch me the", "fetch me a", "fetch the", "fetch a", "fetch",
            "bring me the", "bring me a", "bring the", "bring a", "bring",
            "get me the", "get me a", "get the", "get a", "get",
            "find me the", "find the", "find",
            "give me the", "give me a", "give me",
            "go get the", "go and get the",
            "grab me the", "grab the", "grab",
            "i need the", "i need a", "i need",
            "pass me the", "pass the",
            "hand me the", "hand me a"
        };

        private static readonly string[] Fillers = { "please", "now", "quickly", "thanks", "thank you" };

        public string Name { get { return "Templates"; } }

        public bool IsReady { get { return true; } }

        public void Interpret(string text, Action<ActionProposal> onComplete)
        {
            if (onComplete != null)
            {
                onComplete(Parse(text));
            }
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

            string remainder;
            if (TryStripPrefix(normalized, out remainder))
            {
                remainder = StripArticles(remainder);

                if (string.IsNullOrEmpty(remainder))
                {
                    return ActionProposal.Failed(text, InterpretFailure.NoTargetWord);
                }

                return new ActionProposal
                {
                    actionType = GameActionType.Fetch,
                    targetWord = remainder,
                    confidence = 0.9f,
                    rawText = text
                };
            }

            // A bare word is treated as "fetch that", which keeps the loop quick under pressure.
            string bare = StripArticles(normalized);
            if (!string.IsNullOrEmpty(bare) && !bare.Contains(" "))
            {
                return new ActionProposal
                {
                    actionType = GameActionType.Fetch,
                    targetWord = bare,
                    confidence = 0.7f,
                    rawText = text
                };
            }

            return ActionProposal.Failed(text, InterpretFailure.NoRecognisedAction);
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
    }
}
