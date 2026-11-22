using System;
using System.Collections.Generic;
using System.Text;
using GroundingGame.Companion;
using GroundingGame.Knowledge;
using GroundingGame.World;

namespace GroundingGame.Flavour
{
    /// <summary>
    /// The words the alien can actually say: the ones the player taught it, a few helper words that
    /// unlock as its vocabulary grows, and alien noises. Model-written lines are constrained to this
    /// list by the request schema and checked against it again here; canned lines are turned into
    /// short templates from the same list. The English meaning is shown as a subtitle.
    /// </summary>
    public class AlienLexicon
    {
        public static readonly string[] Noises = { "glorp", "blip", "hrrm", "zzk", "meep" };
        public static readonly string[] Punctuation = { "!", "?", ",", ".", "..." };

        public const int MaxTaughtOutsideFocus = 2;
        public const int MaxRepeats = 2;
        public const int RecentLines = 8;

        private static readonly string[][] HelpersByTier =
        {
            new string[0],
            new[] { "me", "you", "yes", "no", "not", "this", "good", "bad" },
            new[] { "is", "want", "give", "more", "that", "the", "a", "and", "or" },
            new[] { "i", "think", "know", "because", "but", "so", "wrong", "right", "again", "same", "my", "your", "it", "was" },
            new[]
            {
                "we", "they", "us", "them", "our", "its", "am", "are", "be", "do", "did", "have", "has", "can",
                "will", "would", "if", "then", "when", "where", "what", "who", "how", "why", "with", "for",
                "from", "to", "of", "in", "on", "at", "up", "out", "too", "very", "all", "some", "any", "every",
                "here", "there", "now", "just", "only", "also", "than"
            }
        };

        private static readonly int[] MaxTokensByTier = { 3, 6, 8, 10, 12 };

        private readonly Func<IEnumerable<string>> taughtWords;
        private readonly Func<IEnumerable<VocabularyEntry>> taughtEntries;
        private readonly List<string> recent = new List<string>();

        public AlienLexicon(KnowledgeBase knowledge)
            : this(() => knowledge.Words, () => knowledge.Entries)
        {
            knowledge.Changed += NoteChanged;
        }

        public AlienLexicon(Func<IEnumerable<string>> words, Func<IEnumerable<VocabularyEntry>> entries = null)
        {
            taughtWords = words;
            taughtEntries = entries;
        }

        /// <summary>
        /// Bumped whenever what it knows changes. Cached lines are keyed on it, so a line written
        /// before a word was forgotten is never the one that gets reused.
        /// </summary>
        public int Version { get; private set; }

        public void NoteChanged()
        {
            Version++;
        }

        /// <summary>T0 with no words, then T1 (1–3), T2 (4–8), T3 (9–14), T4 (15+).</summary>
        public static int TierFor(int vocabularySize)
        {
            if (vocabularySize <= 0) return 0;
            if (vocabularySize <= 3) return 1;
            if (vocabularySize <= 8) return 2;
            if (vocabularySize <= 14) return 3;
            return 4;
        }

        public static int MaxTokens(int tier)
        {
            return MaxTokensByTier[Math.Max(0, Math.Min(4, tier))];
        }

        public static string TierName(int tier)
        {
            switch (tier)
            {
                case 0: return "noises only";
                case 1: return "first words";
                case 2: return "short phrases";
                case 3: return "reasons";
                default: return "chatty";
            }
        }

        /// <summary>Taught words that may be spoken: screened, and lowercased as the schema needs.</summary>
        public List<string> Speakable()
        {
            var words = new List<string>();
            foreach (string word in taughtWords())
            {
                string lower = word != null ? word.Trim().ToLowerInvariant() : null;
                if (TextSafety.IsAcceptableTeachWord(lower) && !words.Contains(lower))
                {
                    words.Add(lower);
                }
            }

            words.Sort(StringComparer.Ordinal);
            return words;
        }

        public int Tier { get { return TierFor(Speakable().Count); } }

        public static IEnumerable<string> HelpersUpTo(int tier)
        {
            for (int t = 1; t <= Math.Min(4, tier); t++)
            {
                foreach (string helper in HelpersByTier[t])
                {
                    yield return helper;
                }
            }
        }

        /// <summary>Every token a line may use right now.</summary>
        public List<string> Allowed()
        {
            List<string> taught = Speakable();
            var allowed = new List<string>(taught);
            foreach (string helper in HelpersUpTo(TierFor(taught.Count)))
            {
                if (!allowed.Contains(helper))
                {
                    allowed.Add(helper);
                }
            }

            foreach (string noise in Noises)
            {
                if (!allowed.Contains(noise))
                {
                    allowed.Add(noise);
                }
            }

            allowed.AddRange(Punctuation);
            return allowed;
        }

        public bool IsSpeakable(string word)
        {
            return !string.IsNullOrEmpty(word) && Speakable().Contains(word.Trim().ToLowerInvariant());
        }

        /// <summary>
        /// What it would call an item: a taught word whose belief covers it, never the item's real
        /// name. Words taught on this very item win over words that merely generalise to it.
        /// </summary>
        public string WordFor(string itemId, ObjectDescriptor descriptor)
        {
            if (taughtEntries == null || string.IsNullOrEmpty(itemId) || descriptor == null)
            {
                return null;
            }

            string best = null;
            int bestScore = -1;
            foreach (VocabularyEntry entry in taughtEntries())
            {
                ConceptHypothesis hypothesis = entry != null ? entry.hypothesis : null;
                if (hypothesis == null || !IsSpeakable(entry.Word) || !ConceptMatcher.Matches(hypothesis, itemId, descriptor))
                {
                    continue;
                }

                bool shown = hypothesis.anchorObjectId == itemId || hypothesis.positiveExamples.Contains(itemId);
                int score = (shown ? 4 : 0) + (hypothesis.axisLocked ? 2 : 0);
                string word = entry.Word.Trim().ToLowerInvariant();
                if (score > bestScore || (score == bestScore && string.CompareOrdinal(word, best) < 0))
                {
                    best = word;
                    bestScore = score;
                }
            }

            return best;
        }

        /// <summary>How it points at an item it has no word for: "this... zzk", or just a noise before any words.</summary>
        public List<string> ItemTokens(string itemId, ObjectDescriptor descriptor)
        {
            string word = WordFor(itemId, descriptor);
            if (word != null)
            {
                return new List<string> { word };
            }

            return Tier == 0 ? new List<string> { "zzk" } : new List<string> { "this", "...", "zzk" };
        }

        /// <summary>The reply schema: an array of tokens from <see cref="Allowed"/>.</summary>
        public string Schema()
        {
            var builder = new StringBuilder();
            builder.Append("{\"type\":\"object\",\"properties\":{\"words\":{\"type\":\"array\",\"items\":{\"type\":\"string\",\"enum\":[");
            List<string> allowed = Allowed();
            for (int i = 0; i < allowed.Count; i++)
            {
                if (i > 0)
                {
                    builder.Append(',');
                }

                builder.Append(Language.OllamaService.Quote(allowed[i]));
            }

            builder.Append("]},\"minItems\":1,\"maxItems\":").Append(MaxTokens(Tier) + 4)
                .Append("}},\"required\":[\"words\"]}");
            return builder.ToString();
        }

        public string Validate(IList<string> tokens, string focus)
        {
            return ValidateAround(tokens, string.IsNullOrEmpty(focus) ? null : new[] { focus });
        }

        /// <summary>
        /// Why a token list is not a line the alien could say right now, or null if it is. When any
        /// of <paramref name="focus"/> is speakable the line has to use one of them; past that it may
        /// bring in only a couple of other taught words, so lines stay about the situation.
        /// </summary>
        public string ValidateAround(IList<string> tokens, IList<string> focus)
        {
            if (tokens == null || tokens.Count == 0)
            {
                return "empty";
            }

            List<string> taught = Speakable();
            int tier = TierFor(taught.Count);
            List<string> allowed = Allowed();

            if (IsPunctuation(Clean(tokens[0])))
            {
                return "starts with punctuation";
            }

            var focusSet = new HashSet<string>();
            if (focus != null)
            {
                foreach (string word in focus)
                {
                    string lower = Clean(word);
                    if (taught.Contains(lower))
                    {
                        focusSet.Add(lower);
                    }
                }
            }

            int words = 0;
            int noises = 0;
            bool usesFocus = false;
            var counts = new Dictionary<string, int>();
            var others = new HashSet<string>();

            foreach (string raw in tokens)
            {
                string token = Clean(raw);
                if (!allowed.Contains(token))
                {
                    return "uses a word it was never taught: " + token;
                }

                if (IsPunctuation(token))
                {
                    continue;
                }

                words++;
                int seen;
                counts.TryGetValue(token, out seen);
                counts[token] = seen + 1;
                if (seen + 1 > MaxRepeats)
                {
                    return "repeats \"" + token + "\"";
                }

                if (Array.IndexOf(Noises, token) >= 0)
                {
                    noises++;
                }
                else if (focusSet.Contains(token))
                {
                    usesFocus = true;
                }
                else if (taught.Contains(token))
                {
                    others.Add(token);
                }
            }

            if (words == 0)
            {
                return "only punctuation";
            }

            if (words > MaxTokens(tier))
            {
                return "too long for what it knows";
            }

            if (tier >= 2 && noises > 1)
            {
                return "more than one noise";
            }

            if (focusSet.Count > 0 && !usesFocus)
            {
                return "does not use a focus word";
            }

            if (others.Count > MaxTaughtOutsideFocus)
            {
                return "word salad";
            }

            return null;
        }

        /// <summary>
        /// Tokens as a sentence: punctuation attached, capitals after sentence ends, and a final mark
        /// by tone: "!" happy, "…" sad, "?" for a question.
        /// </summary>
        public static string Render(IList<string> tokens, SpeechTone tone, bool question = false)
        {
            var builder = new StringBuilder();
            bool capital = true;

            foreach (string raw in tokens)
            {
                string token = Clean(raw);
                if (token.Length == 0)
                {
                    continue;
                }

                if (IsPunctuation(token))
                {
                    if (builder.Length == 0 || EndsWithPunctuation(builder.ToString()))
                    {
                        continue;
                    }

                    builder.Append(token == "..." ? "…" : token);
                    capital = token != "," && token != "...";
                    continue;
                }

                if (builder.Length > 0)
                {
                    builder.Append(' ');
                }

                builder.Append(capital || token == "i" ? char.ToUpperInvariant(token[0]) + token.Substring(1) : token);
                capital = false;
            }

            string text = builder.ToString().TrimEnd(',');
            if (text.Length == 0)
            {
                return text;
            }

            if (question)
            {
                return EndsWithPunctuation(text) ? text.TrimEnd('.', '!', '…') + "?" : text + "?";
            }

            if (!EndsWithPunctuation(text))
            {
                text += tone == SpeechTone.Happy || tone == SpeechTone.Overreach ? "!"
                    : tone == SpeechTone.Sad ? "…"
                    : tone == SpeechTone.Nonsense ? "?"
                    : ".";
            }

            return text;
        }

        /// <summary>
        /// The rendered line with taught words picked out in TMP rich text. Anything else that looks
        /// like markup is wrapped in noparse, so only the highlight can style the line.
        /// </summary>
        public string Highlight(string rendered, string colorHex)
        {
            if (string.IsNullOrEmpty(rendered))
            {
                return rendered;
            }

            var builder = new StringBuilder(rendered.Length + 32);
            List<string> taught = Speakable();
            taught.Sort((a, b) => b.Length.CompareTo(a.Length));
            string lower = rendered.ToLowerInvariant();
            int i = 0;
            while (i < rendered.Length)
            {
                string match = null;
                foreach (string word in taught)
                {
                    if (string.CompareOrdinal(lower, i, word, 0, word.Length) == 0 && IsBoundary(lower, i - 1) &&
                        IsBoundary(lower, i + word.Length))
                    {
                        match = word;
                        break;
                    }
                }

                if (match != null)
                {
                    builder.Append("<color=").Append(colorHex).Append('>');
                    AppendEscaped(builder, rendered.Substring(i, match.Length));
                    builder.Append("</color>");
                    i += match.Length;
                }
                else
                {
                    AppendEscaped(builder, rendered[i].ToString());
                    i++;
                }
            }

            return builder.ToString();
        }

        private static void AppendEscaped(StringBuilder builder, string text)
        {
            foreach (char c in text)
            {
                if (c == '<' || c == '>')
                {
                    builder.Append("<noparse>").Append(c).Append("</noparse>");
                }
                else
                {
                    builder.Append(c);
                }
            }
        }

        /// <summary>The first speakable taught word in an English line, if any.</summary>
        public string FocusWordIn(string english)
        {
            if (string.IsNullOrEmpty(english))
            {
                return null;
            }

            string lower = english.ToLowerInvariant();
            List<string> taught = Speakable();
            taught.Sort((a, b) => b.Length.CompareTo(a.Length));

            string best = null;
            int bestIndex = int.MaxValue;
            foreach (string word in taught)
            {
                int index = lower.IndexOf(word, StringComparison.Ordinal);
                while (index >= 0 && !(IsBoundary(lower, index - 1) && IsBoundary(lower, index + word.Length)))
                {
                    index = lower.IndexOf(word, index + 1, StringComparison.Ordinal);
                }

                if (index >= 0 && index < bestIndex)
                {
                    best = word;
                    bestIndex = index;
                }
            }

            return best;
        }

        /// <summary>
        /// A canned English line said the alien's way: a short template for the tone and its current
        /// tier, built around the taught word the line mentions and the alien's own word for the item
        /// involved. Valid by construction; it avoids the lines it said most recently.
        /// </summary>
        public List<string> Translate(string english, SpeechTone tone, int seed, string itemWord = null, string focusWord = null)
        {
            string focus = IsSpeakable(focusWord) ? focusWord.Trim().ToLowerInvariant() : FocusWordIn(english);
            if (focus == null && itemWord != null)
            {
                focus = itemWord;
                itemWord = null;
            }

            if (itemWord == focus)
            {
                itemWord = null;
            }

            int tier = Tier;
            string[][] options = Templates(tone, tier, focus != null, itemWord != null);
            List<string> tokens = null;
            for (int attempt = 0; attempt < options.Length; attempt++)
            {
                string[] chosen = options[Math.Abs(seed + attempt) % options.Length];
                tokens = Fill(chosen, focus, itemWord);
                if (!recent.Contains(Render(tokens, tone)))
                {
                    break;
                }
            }

            Remember(Render(tokens, tone));
            return tokens;
        }

        private void Remember(string rendered)
        {
            recent.Remove(rendered);
            recent.Add(rendered);
            if (recent.Count > RecentLines)
            {
                recent.RemoveAt(0);
            }
        }

        private static List<string> Fill(string[] template, string focus, string item)
        {
            var tokens = new List<string>();
            foreach (string token in template)
            {
                tokens.Add(token == "{w}" ? focus : token == "{i}" ? item : token);
            }

            return tokens;
        }

        /// <summary>A single noise, for when the real message is on the HUD instead.</summary>
        public static List<string> Noise(int seed)
        {
            return new List<string> { Noises[Math.Abs(seed) % Noises.Length], "!" };
        }

        /// <summary>
        /// Lines for when no model is writing. "{w}" is the taught word the situation is about and
        /// "{i}" its word for the item in hand, when that is a different word.
        /// </summary>
        public static string[][] Templates(SpeechTone tone, int tier, bool hasFocus, bool hasItem = false)
        {
            if (tier <= 0)
            {
                switch (tone)
                {
                    case SpeechTone.Happy: return new[] { T("glorp", "!", "blip", "!"), T("blip", "blip", "!") };
                    case SpeechTone.Sad: return new[] { T("meep", "..."), T("hrrm", "...") };
                    case SpeechTone.Nonsense: return new[] { T("blip", "?", "zzk", "!"), T("zzk", "?", "glorp", "?") };
                    default: return new[] { T("blip", "?", "zzk", "!"), T("hrrm", ".", "blip", "!"), T("glorp", "?") };
                }
            }

            if (tier == 1)
            {
                if (hasFocus && hasItem)
                {
                    switch (tone)
                    {
                        case SpeechTone.Sad: return new[] { T("{i}", "not", "{w}", "..."), T("no", "...", "{i}", "not", "{w}", "...") };
                        case SpeechTone.Happy: return new[] { T("{w}", "!", "me", "good", "!") };
                        default: return new[] { T("{i}", "?", "{w}", "?"), T("this", "{i}", ".", "{w}", "?") };
                    }
                }

                if (hasFocus)
                {
                    switch (tone)
                    {
                        case SpeechTone.Happy: return new[] { T("{w}", "!", "me", "good", "!"), T("yes", "!", "{w}", "!", "me", "good", "!") };
                        case SpeechTone.Sad: return new[] { T("no", "...", "{w}", "not", "bad", "..."), T("meep", "...", "{w}", "...") };
                        case SpeechTone.Overreach: return new[] { T("{w}", "!", "this", "{w}", "!", "yes", "!") };
                        case SpeechTone.Nonsense: return new[] { T("{w}", "?", "this", "?", "yes", "!") };
                        default: return new[] { T("this", "{w}", ".", "yes", "."), T("{w}", ".", "hrrm", ".") };
                    }
                }

                switch (tone)
                {
                    case SpeechTone.Happy: return new[] { T("good", "!", "me", "good", "!"), T("yes", "!", "glorp", "!") };
                    case SpeechTone.Sad: return new[] { T("bad", "...", "me", "not", "bad", "...") };
                    case SpeechTone.Nonsense: return new[] { T("this", "?", "yes", "!") };
                    default: return new[] { T("hrrm", ".", "yes", "."), T("this", ".", "good", ".") };
                }
            }

            if (tier == 2)
            {
                if (hasFocus && hasItem)
                {
                    switch (tone)
                    {
                        case SpeechTone.Sad: return new[] { T("{i}", "not", "{w}", ".", "hrrm", "..."), T("no", "...", "that", "is", "{i}", ",", "not", "{w}", "...") };
                        case SpeechTone.Happy: return new[] { T("{w}", "!", "me", "give", "{w}", "!") };
                        case SpeechTone.Overreach: return new[] { T("{i}", "is", "{w}", "!", "yes", "!") };
                        default: return new[] { T("this", "is", "{i}", ".", "{i}", "is", "{w}", "?"), T("me", "give", "{i}", ".", "{w}", "?") };
                    }
                }

                if (hasFocus)
                {
                    switch (tone)
                    {
                        case SpeechTone.Happy: return new[] { T("me", "give", "{w}", "!", "good", "!"), T("{w}", "is", "good", "!", "more", "{w}", "!") };
                        case SpeechTone.Sad: return new[] { T("no", "...", "that", "is", "not", "{w}", "..."), T("me", "want", "{w}", "...") };
                        case SpeechTone.Overreach: return new[] { T("that", "is", "{w}", "!", "this", "is", "{w}", "!") };
                        case SpeechTone.Nonsense: return new[] { T("this", "is", "{w}", "?", "yes", "!") };
                        default: return new[] { T("this", "is", "{w}", "."), T("me", "give", "the", "{w}", ".") };
                    }
                }

                switch (tone)
                {
                    case SpeechTone.Happy: return new[] { T("good", "!", "me", "give", "more", "!") };
                    case SpeechTone.Sad: return new[] { T("that", "is", "bad", "..."), T("me", "want", "more", "...") };
                    case SpeechTone.Nonsense: return new[] { T("this", "or", "that", "?", "this", "!") };
                    default: return new[] { T("hrrm", ".", "this", "is", "good", ".") };
                }
            }

            if (hasFocus && hasItem)
            {
                switch (tone)
                {
                    case SpeechTone.Sad: return new[] { T("i", "think", "{i}", "was", "{w}", "...", "wrong", "..."), T("not", "{w}", "again", "...", "{i}", "...") };
                    case SpeechTone.Happy: return new[] { T("{w}", "!", "i", "was", "right", "!") };
                    default: return new[] { T("me", "think", "{w}", "{i}", ".", "{w}", "good", "!"), T("i", "know", "{i}", "is", "{w}", ".") };
                }
            }

            if (hasFocus)
            {
                switch (tone)
                {
                    case SpeechTone.Happy: return new[] { T("i", "know", "{w}", "!", "i", "was", "right", "!"), T("{w}", "!", "i", "know", "it", "!") };
                    case SpeechTone.Sad: return new[] { T("but", "i", "think", "it", "was", "{w}", "..."), T("no", "...", "not", "{w}", "again", "...") };
                    case SpeechTone.Overreach: return new[] { T("{w}", "!", "it", "is", "{w}", "again", "!"), T("me", "think", "{w}", ".", "{w}", "good", "!") };
                    case SpeechTone.Nonsense: return new[] { T("i", "think", "this", "is", "{w}", "?") };
                    default: return new[] { T("i", "think", "this", "is", "{w}", "."), T("i", "know", "{w}", ".", "it", "is", "this", ".") };
                }
            }

            switch (tone)
            {
                case SpeechTone.Happy: return new[] { T("i", "was", "right", "!", "good", "!") };
                case SpeechTone.Sad: return new[] { T("i", "was", "wrong", "...", "again", "...") };
                case SpeechTone.Nonsense: return new[] { T("i", "think", "so", "?", "yes", "!") };
                default: return new[] { T("hrrm", ".", "i", "think", "so", ".") };
            }
        }

        private static string[] T(params string[] tokens)
        {
            return tokens;
        }

        public static bool IsPunctuation(string token)
        {
            return Array.IndexOf(Punctuation, token) >= 0;
        }

        private static string Clean(string token)
        {
            return token != null ? token.Trim().ToLowerInvariant() : string.Empty;
        }

        private static bool EndsWithPunctuation(string text)
        {
            char last = text[text.Length - 1];
            return last == '!' || last == '?' || last == '.' || last == '…' || last == ',';
        }

        private static bool IsBoundary(string text, int index)
        {
            return index < 0 || index >= text.Length || !char.IsLetter(text[index]);
        }
    }
}
