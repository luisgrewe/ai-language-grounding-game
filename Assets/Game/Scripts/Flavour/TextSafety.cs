using System.Text;
using System.Text.RegularExpressions;

namespace GroundingGame.Flavour
{
    /// <summary>
    /// Cleans and screens anything a model wrote before the player can see it, and screens taught
    /// words before they are handed to a model to speak. A line that fails is replaced by a canned
    /// one; nothing here ever blocks a lesson or an order.
    /// </summary>
    public static class TextSafety
    {
        public const int MaxTeachWordLength = 24;

        // Short roots only match at the start of a word, so "Sussex" stays speakable...
        private static readonly string[] WordStartRoots =
        {
            "sex", "fag", "kike", "porn", "nude", "slut", "whore", "rape", "nazi", "twat", "wank", "piss", "bollock"
        };

        // ...and these only as whole words, so "hello", "spicy", "cockroach" and "prickly" are fine.
        private static readonly string[] WholeWords =
        {
            "kys", "cum", "spic", "chink", "dick", "dicks", "cock", "cocks", "anal", "tits", "crap", "damn", "hell",
            "arse", "prick", "dyke"
        };

        private static readonly string[] AnywhereRoots =
        {
            "fuck", "shit", "cunt", "bitch", "bastard", "pussy", "nigg", "retard", "tranny", "hitler", "suicide",
            "penis", "vagina", "naked", "boob", "molest", "cocaine", "asshole"
        };

        private static readonly string[] Phrases = { "kill yourself", "kill myself", "go die", "hate you" };

        private static readonly Regex Markup = new Regex(@"<[^>]{0,40}>|\[/?[a-z_]{1,20}\]|[*_#`~|\\]", RegexOptions.Compiled);
        private static readonly Regex Spaces = new Regex(@"\s+", RegexOptions.Compiled);

        /// <summary>
        /// One clean line of at most <paramref name="maxChars"/> characters: control characters,
        /// markup and stray model tokens removed, wrapping quotes stripped, and cut at a sentence end
        /// rather than mid-word. Empty when nothing usable is left.
        /// </summary>
        public static string Sanitize(string raw, int maxChars)
        {
            if (string.IsNullOrEmpty(raw))
            {
                return string.Empty;
            }

            var builder = new StringBuilder(raw.Length);
            foreach (char c in raw)
            {
                if (c == '\n' || c == '\r' || c == '\t')
                {
                    builder.Append(' ');
                }
                else if (!char.IsControl(c) && !char.IsSurrogate(c))
                {
                    builder.Append(c);
                }
            }

            string text = Markup.Replace(builder.ToString(), " ");
            text = Spaces.Replace(text, " ").Trim();
            text = StripWrappingQuotes(text);

            if (maxChars > 0 && text.Length > maxChars)
            {
                text = CutAtSentence(text, maxChars);
            }

            return text.Length > 0 && HasLetter(text) ? text : string.Empty;
        }

        /// <summary>False when the text contains anything on the blocklist, including disguised spellings.</summary>
        public static bool IsSafe(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return true;
            }

            string folded = Fold(text);
            foreach (string chunk in Chunks(folded))
            {
                foreach (string root in AnywhereRoots)
                {
                    if (chunk.Contains(root))
                    {
                        return false;
                    }
                }
            }

            string padded = " " + folded + " ";
            foreach (string root in WordStartRoots)
            {
                if (padded.Contains(" " + root))
                {
                    return false;
                }
            }

            foreach (string word in WholeWords)
            {
                if (padded.Contains(" " + word + " "))
                {
                    return false;
                }
            }

            foreach (string phrase in Phrases)
            {
                if (padded.Contains(" " + phrase + " "))
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>
        /// Whether a taught word may be handed to a model or spoken in a generated line: a short word
        /// or phrase of letters, spaces, hyphens and apostrophes that passes <see cref="IsSafe"/>.
        /// </summary>
        public static bool IsAcceptableTeachWord(string word)
        {
            if (string.IsNullOrEmpty(word) || word.Length > MaxTeachWordLength)
            {
                return false;
            }

            bool letter = false;
            foreach (char c in word)
            {
                if (char.IsLetter(c))
                {
                    letter = true;
                }
                else if (c != ' ' && c != '-' && c != '\'')
                {
                    return false;
                }
            }

            return letter && IsSafe(word);
        }

        /// <summary>Lowercase, leetspeak undone, everything but letters turned into single spaces.</summary>
        public static string Fold(string text)
        {
            var builder = new StringBuilder(text.Length);
            bool space = false;

            foreach (char raw in text.ToLowerInvariant())
            {
                char c = Unleet(raw);
                if (c >= 'a' && c <= 'z')
                {
                    builder.Append(c);
                    space = false;
                }
                else if (!space && builder.Length > 0 && !IsJoiner(raw))
                {
                    builder.Append(' ');
                    space = true;
                }
            }

            return builder.ToString().Trim();
        }

        /// <summary>Each word, plus every run of single letters joined up ("f u c k" spelled out).</summary>
        private static System.Collections.Generic.IEnumerable<string> Chunks(string folded)
        {
            var spelled = new StringBuilder();
            foreach (string word in folded.Split(' '))
            {
                if (word.Length == 1)
                {
                    spelled.Append(word);
                    continue;
                }

                if (spelled.Length > 1)
                {
                    yield return spelled.ToString();
                }

                spelled.Length = 0;
                yield return word;
            }

            if (spelled.Length > 1)
            {
                yield return spelled.ToString();
            }
        }

        private static char Unleet(char c)
        {
            switch (c)
            {
                case '0': return 'o';
                case '1': return 'i';
                case '!': return 'i';
                case '3': return 'e';
                case '4': return 'a';
                case '@': return 'a';
                case '5': return 's';
                case '$': return 's';
                case '7': return 't';
                case '+': return 't';
                case '8': return 'b';
                default: return c;
            }
        }

        // Characters used to break a word up without ending it ("f.u.c.k", "sh-it").
        private static bool IsJoiner(char c)
        {
            return c == '.' || c == '-' || c == '_' || c == '*' || c == '\'';
        }

        private static string StripWrappingQuotes(string text)
        {
            while (text.Length >= 2 && IsQuote(text[0]) && IsQuote(text[text.Length - 1]))
            {
                text = text.Substring(1, text.Length - 2).Trim();
            }

            return text;
        }

        private static bool IsQuote(char c)
        {
            return c == '"' || c == '\'' || c == '\u201C' || c == '\u201D' || c == '\u2018' || c == '\u2019';
        }

        private static string CutAtSentence(string text, int maxChars)
        {
            for (int i = maxChars - 1; i >= maxChars / 3; i--)
            {
                char c = text[i];
                if (c == '.' || c == '!' || c == '?')
                {
                    return text.Substring(0, i + 1);
                }
            }

            int space = text.LastIndexOf(' ', maxChars - 1);
            string cut = space > maxChars / 3 ? text.Substring(0, space) : text.Substring(0, maxChars - 1);
            return cut.TrimEnd(',', ';', ':', '-', ' ') + "…";
        }

        private static bool HasLetter(string text)
        {
            foreach (char c in text)
            {
                if (char.IsLetter(c))
                {
                    return true;
                }
            }

            return false;
        }
    }
}
