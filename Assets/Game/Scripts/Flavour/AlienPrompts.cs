using System.Collections.Generic;
using GroundingGame.Companion;

namespace GroundingGame.Flavour
{
    /// <summary>
    /// Every prompt the alien's lines are written from. The model only ever gets the facts of the
    /// moment and is asked for words; nothing it returns can move an item or change a belief.
    /// </summary>
    public static class AlienPrompts
    {
        public const string Persona =
            "You are the alien assistant at Stall 7, a market stall in a space colony. You are learning " +
            "human words from the player, who teaches you by pointing at things. You are cheerful, vain " +
            "and far more confident than you should be. You speak in short, funny lines. No emojis, " +
            "hashtags, quotation marks or stage directions. Keep it family-friendly; tease the words, " +
            "never the player.";

        public static FlavourPrompt Gloat(int serial, GuessEvidence evidence)
        {
            return new FlavourPrompt
            {
                key = "gloat:" + serial,
                label = "gloat",
                situation = "the customer accepted the item you fetched; you are very pleased with yourself",
                system = Persona,
                user = "The customer just ACCEPTED the item you fetched.\n" + evidence.Facts() +
                       "Write one line of at most 14 words gloating about your success.",
                temperature = 0.95f,
                numPredict = 48,
                maxChars = 100,
                maxQueueSeconds = 15f,
                validate = ShortLine(18)
            };
        }

        public static FlavourPrompt Sulk(int serial, GuessEvidence evidence)
        {
            return new FlavourPrompt
            {
                key = "sulk:" + serial,
                label = "sulk",
                situation = "the customer rejected the item you fetched; it was wrong and you are sulking",
                system = Persona,
                user = "The customer just REJECTED the item you fetched; it was wrong.\n" + evidence.Facts() +
                       "Write one line of at most 14 words sulking, still sure you were nearly right.",
                temperature = 0.95f,
                numPredict = 48,
                maxChars = 100,
                maxQueueSeconds = 15f,
                validate = ShortLine(18)
            };
        }

        public static FlavourPrompt Explain(int serial, GuessEvidence evidence)
        {
            return new FlavourPrompt
            {
                key = "explain:" + serial,
                label = "explain",
                situation = "you are carrying an item to a customer and say why you picked it",
                system = Persona,
                user = "You are carrying an item to a customer. Explain to the player why you picked it.\n" +
                       evidence.Facts() +
                       "In first person, at most 28 words, one or two sentences: say what you think the word " +
                       "means and why this item fits that. Use only these facts and mention the word you were " +
                       "asked for. Do not invent colours, sizes or other items.",
                temperature = 0.6f,
                numPredict = 80,
                maxChars = 170,
                maxQueueSeconds = 4f,
                validate = line =>
                {
                    string length = ShortLine(34)(line);
                    if (length != null)
                    {
                        return length;
                    }

                    if (!evidence.anyTarget && line.text.IndexOf(evidence.askedWord, System.StringComparison.OrdinalIgnoreCase) < 0)
                    {
                        return "does not mention \"" + evidence.askedWord + "\"";
                    }

                    string invented = evidence.FirstInventedFeature(line.text);
                    return invented != null ? "claims a feature that is not there: " + invented : null;
                }
            };
        }

        public static FlavourPrompt Idle(int serial, IList<string> knownWords)
        {
            return new FlavourPrompt
            {
                key = "idle:" + serial,
                label = "idle",
                situation = "you are waiting at the stall for the next order",
                system = Persona,
                user = "You are waiting at the stall for the next order. Words the player has taught you so far: " +
                       (knownWords.Count > 0 ? string.Join(", ", knownWords) : "none") +
                       ".\nSay one short idle remark of at most 12 words, about the market or about those words.",
                temperature = 1f,
                numPredict = 40,
                maxChars = 90,
                maxQueueSeconds = 30f,
                validate = ShortLine(16)
            };
        }

        [System.Serializable]
        private class WordsReply
        {
            public string[] words;
        }

        public const string ZibSystem =
            "You are Zib, a cheerful, vain little alien at a market stall. You can only use the allowed words " +
            "(the schema enforces this). Make a short, funny, broken but understandable sentence about the " +
            "situation, speaking as me. Use helper words for grammar. At most one alien noise.";

        private static readonly string[][] ZibExamples =
        {
            new[] { "{\"situation\":\"you fetched the right thing\",\"focus_words\":[\"wib\"]}", "{\"words\":[\"wib\",\"!\",\"me\",\"good\",\"!\"]}" },
            new[] { "{\"situation\":\"the customer rejected your pick\",\"focus_words\":[\"mug\",\"lamp\"]}", "{\"words\":[\"mug\",\"not\",\"lamp\",\"...\",\"hrrm\"]}" },
            new[] { "{\"situation\":\"explain your pick\",\"focus_words\":[\"wib\",\"red\"]}", "{\"words\":[\"me\",\"think\",\"wib\",\"red\",\".\",\"wib\",\"good\",\"!\"]}" },
            new[] { "{\"situation\":\"waiting for an order\",\"focus_words\":[]}", "{\"words\":[\"blip\",\"?\",\"you\",\"want\",\"this\",\"?\"]}" }
        };

        private static int exampleTurn;

        /// <summary>The words a line about this moment should be built around: the word asked for and its word for the item.</summary>
        public static List<string> FocusWords(AlienLexicon lexicon, GuessEvidence evidence)
        {
            var focus = new List<string>();
            if (evidence == null)
            {
                return focus;
            }

            if (lexicon.IsSpeakable(evidence.askedWord))
            {
                focus.Add(evidence.askedWord.Trim().ToLowerInvariant());
            }

            string itemWord = lexicon.WordFor(evidence.itemId, evidence.item);
            if (itemWord != null && !focus.Contains(itemWord))
            {
                focus.Add(itemWord);
            }

            return focus;
        }

        /// <summary>
        /// The same moment, said only with words the alien knows. The schema limits the reply to the
        /// lexicon; the lexicon checks it again, and again when the line is used, in case a word was
        /// forgotten in between. <paramref name="plain"/> is the English the game would have said,
        /// shown as the translator subtitle; the model's words never change it.
        /// </summary>
        public static FlavourPrompt InTaughtWords(FlavourPrompt prompt, AlienLexicon lexicon, GuessEvidence evidence, SpeechTone tone, string plain = null)
        {
            int tier = lexicon.Tier;
            List<string> focus = FocusWords(lexicon, evidence);

            var facts = new System.Text.StringBuilder();
            facts.Append("{\"situation\":").Append(Language.OllamaService.Quote(prompt.situation ?? prompt.label))
                .Append(",\"mood\":").Append(Language.OllamaService.Quote(MoodOf(tone)))
                .Append(",\"tier\":").Append(tier)
                .Append(",\"max_words\":").Append(AlienLexicon.MaxTokens(tier))
                .Append(",\"focus_words\":[");
            for (int i = 0; i < focus.Count; i++)
            {
                facts.Append(i > 0 ? "," : string.Empty).Append(Language.OllamaService.Quote(focus[i]));
            }

            facts.Append("]}");

            int first = exampleTurn++;
            var examples = new List<string[]>();
            for (int i = 0; i < 2; i++)
            {
                examples.Add(ZibExamples[(first + i) % ZibExamples.Length]);
            }

            return new FlavourPrompt
            {
                key = "words:v" + lexicon.Version + ":" + prompt.key,
                label = prompt.label + " (taught words)",
                system = ZibSystem,
                examples = examples,
                user = facts.ToString(),
                situation = prompt.situation,
                schema = lexicon.Schema(),
                temperature = 0.85f,
                numPredict = 80,
                timeoutSeconds = prompt.timeoutSeconds,
                maxQueueSeconds = prompt.maxQueueSeconds,
                maxChars = 120,
                skipSanitize = true,
                lexiconLine = true,
                extract = content =>
                {
                    WordsReply reply = UnityEngine.JsonUtility.FromJson<WordsReply>(content);
                    if (reply == null || reply.words == null)
                    {
                        return null;
                    }

                    var tokens = new List<string>();
                    foreach (string word in reply.words)
                    {
                        if (!string.IsNullOrEmpty(word))
                        {
                            tokens.Add(word.Trim().ToLowerInvariant());
                        }
                    }

                    return new FlavourLine
                    {
                        tokens = tokens,
                        text = AlienLexicon.Render(tokens, tone),
                        subtitle = plain
                    };
                },
                validate = line => lexicon.ValidateAround(line.tokens, focus)
            };
        }

        private static string MoodOf(SpeechTone tone)
        {
            switch (tone)
            {
                case SpeechTone.Happy: return "delighted";
                case SpeechTone.Sad: return "sulking";
                case SpeechTone.Overreach: return "overconfident";
                case SpeechTone.Nonsense: return "confused";
                case SpeechTone.Confident: return "sure of itself";
                default: return "curious";
            }
        }

        public const string PlainSystem =
            "You are Zib, a cheerful, vain alien shop assistant at Stall 7. Write in short simple English. " +
            "Only use the facts given. Never invent facts or numbers. No emojis, hashtags or stage directions.";

        /// <summary>One diary sentence about one wrong delivery, written in a quiet moment after it.</summary>
        public static FlavourPrompt DiaryEntry(int serial, DiaryMistake mistake, DiaryFacts facts)
        {
            return new FlavourPrompt
            {
                key = "diary:" + serial,
                label = "diary entry",
                system = PlainSystem + " You are writing your private diary; it will be shown translated from alien.",
                user = mistake.FactsJson(facts.shiftNumber) +
                       "\nWrite one sentence for your diary about this mistake, in first person, at most 25 words. " +
                       "Admit what went wrong and what you learned, a little vain but honest.",
                temperature = 0.75f,
                numPredict = 70,
                maxChars = 200,
                timeoutSeconds = 10f,
                maxQueueSeconds = 60f,
                validate = line => facts.Problem(line.text, 34)
            };
        }

        [System.Serializable]
        private class DiaryReply
        {
            public string title;
            public string[] entries;
        }

        /// <summary>
        /// The page's title and its closing sentences, asked for when the shift ends. The model
        /// writes between <paramref name="fewest"/> and <paramref name="most"/> entries so the page
        /// keeps three to four in all.
        /// </summary>
        public static FlavourPrompt DiaryEnding(int shift, DiaryFacts facts, IList<string> soFar, int fewest, int most)
        {
            var user = new System.Text.StringBuilder(facts.Json());
            user.Append("\nYour diary page so far: ");
            for (int i = 0; i < soFar.Count; i++)
            {
                user.Append(i > 0 ? " " : string.Empty).Append(soFar[i]);
            }

            user.Append("\nWrite the title of this diary page (at most 6 words) and ")
                .Append(fewest == most ? fewest.ToString() : fewest + " to " + most)
                .Append(" closing sentence(s) about the whole shift, at most 25 words each. Use only these numbers.");

            return new FlavourPrompt
            {
                key = "diary-end:" + shift,
                label = "diary ending",
                system = PlainSystem + " You are writing your private diary; it will be shown translated from alien.",
                user = user.ToString(),
                schema = "{\"type\":\"object\",\"properties\":{\"title\":{\"type\":\"string\"},\"entries\":{\"type\":\"array\",\"minItems\":" +
                         fewest + ",\"maxItems\":" + most + ",\"items\":{\"type\":\"string\"}}},\"required\":[\"title\",\"entries\"]}",
                temperature = 0.75f,
                numPredict = 160,
                maxChars = 200,
                timeoutSeconds = 12f,
                maxQueueSeconds = 12f,
                background = true,
                extract = content =>
                {
                    DiaryReply reply = UnityEngine.JsonUtility.FromJson<DiaryReply>(content);
                    if (reply == null || reply.entries == null)
                    {
                        return null;
                    }

                    return new FlavourLine
                    {
                        text = TextSafety.Sanitize(reply.title, 60),
                        parts = new List<string>(reply.entries)
                    };
                },
                validate = line =>
                {
                    if (WordCount(line.text) > 8)
                    {
                        return "title too long";
                    }

                    if (line.parts == null || line.parts.Count < fewest || line.parts.Count > most)
                    {
                        return "wrong number of entries";
                    }

                    string problem = facts.Problem(line.text, 8);
                    foreach (string entry in line.parts)
                    {
                        problem = problem ?? facts.Problem(entry, 34);
                    }

                    return problem;
                }
            };
        }

        private static System.Func<FlavourLine, string> ShortLine(int maxWords)
        {
            return line => WordCount(line.text) > maxWords ? "too long" : null;
        }

        public static int WordCount(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return 0;
            }

            return text.Split(new[] { ' ' }, System.StringSplitOptions.RemoveEmptyEntries).Length;
        }
    }
}
