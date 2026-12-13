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
        private const float SpokenTimeoutSeconds = 30f;
        private const float SpokenQueueSeconds = 30f;

        public const string Persona =
            "You are Zib in a game. The player is playing with you right now at a space-colony market stall. " +
            "They teach you human words by pointing, then send you to fetch things, and you often get the " +
            "meaning wrong in a way that is funny. Your job is to make that moment fun and reactive. " +
            "Be cheerful, vain, and much too confident. The bullet list is what just happened in the game. " +
            "Recent spoken lines are only there to help you avoid repeating their wording or joke; they are not current events. " +
            "React to those facts only. Do not invent a different word, object, or event. " +
            "Vary your phrasing and joke shape. Do not echo or repeat the target word; if asked to name a newly taught word, say it once. " +
            "One short spoken line, in English only. No emojis, hashtags, quotation marks, or stage directions. Family-friendly. " +
            "Joke about the word and your own mistake, never about the player.";

        public static FlavourPrompt Gloat(int serial, GuessEvidence evidence, FlavourBeat beat = null)
        {
            return new FlavourPrompt
            {
                key = "gloat:" + serial,
                label = "gloat",
                situation = "the customer accepted the item you fetched; you are very pleased with yourself",
                recentLines = beat != null ? beat.recentLines : null,
                system = Persona,
                user = "The customer just ACCEPTED the item you fetched.\n" + evidence.Facts() +
                       SceneFacts(beat, evidence) +
                       "Write one line of at most 14 words gloating about your success. " +
                       ComedyRule(evidence, accepted: true),
                temperature = 0.95f,
                numPredict = 48,
                maxChars = 100,
                timeoutSeconds = SpokenTimeoutSeconds,
                maxQueueSeconds = SpokenQueueSeconds,
                validate = ShortLine(18)
            };
        }

        public static FlavourPrompt Sulk(int serial, GuessEvidence evidence, FlavourBeat beat = null)
        {
            return new FlavourPrompt
            {
                key = "sulk:" + serial,
                label = "sulk",
                situation = "the customer rejected the item you fetched; it was wrong and you are sulking",
                recentLines = beat != null ? beat.recentLines : null,
                system = Persona,
                user = "The customer just REJECTED the item you fetched; it was wrong.\n" + evidence.Facts() +
                       SceneFacts(beat, evidence) +
                       "Write one line of at most 14 words sulking, still sure you were nearly right. " +
                       ComedyRule(evidence, accepted: false),
                temperature = 0.95f,
                numPredict = 48,
                maxChars = 100,
                timeoutSeconds = SpokenTimeoutSeconds,
                maxQueueSeconds = SpokenQueueSeconds,
                validate = ShortLine(18)
            };
        }

        public static FlavourPrompt Explain(int serial, GuessEvidence evidence, FlavourBeat beat = null)
        {
            return new FlavourPrompt
            {
                key = "explain:" + serial,
                label = "explain",
                situation = "you are carrying an item to a customer and say why you picked it",
                recentLines = beat != null ? beat.recentLines : null,
                system = Persona,
                user = "You are carrying an item to a customer. Explain to the player why you picked it.\n" +
                       evidence.Facts() +
                       SceneFacts(beat, evidence) +
                       "In first person, at most 28 words, one or two sentences: say what you think the word " +
                       "means and why this item fits that. Use only these facts and mention the word you were " +
                       "asked for. Do not invent colours, sizes or other items. " +
                       ExplainPunchline(evidence),
                temperature = 0.6f,
                numPredict = 80,
                maxChars = 170,
                timeoutSeconds = SpokenTimeoutSeconds,
                maxQueueSeconds = SpokenQueueSeconds,
                background = true,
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

        public static FlavourPrompt Taught(int serial, string word, string outcome, string context, FlavourBeat beat = null)
        {
            return new FlavourPrompt
            {
                key = "taught:" + serial,
                label = "taught",
                situation = "the player just taught you a word by pointing at an object",
                recentLines = beat != null ? beat.recentLines : null,
                system = Persona,
                user = "The player just taught you by pointing.\n" +
                       "- Word they taught: \"" + word + "\"\n" +
                       "- What that did: " + outcome + "\n" +
                       (string.IsNullOrEmpty(context) ? string.Empty : context) +
                       SceneFacts(beat, null) +
                       "Write one vain, funny line of at most 14 words about THIS pointing and THIS word. " +
                       "Mention \"" + word + "\" once and make clear what was learned. Avoid calling the word fun just because it is a word; " +
                       "make a fresh observation about the object or discovery. If the context marks it as a feature, " +
                       "describe that feature on the pointed object (for example, 'this cube is blue'), not as the object's name. " +
                       "Use only the stated descriptor; do not invent an object or category. Never tease the player.",
                temperature = 0.95f,
                numPredict = 48,
                maxChars = 100,
                timeoutSeconds = SpokenTimeoutSeconds,
                maxQueueSeconds = SpokenQueueSeconds,
                background = true,
                validate = line =>
                {
                    string length = ShortLine(18)(line);
                    if (length != null)
                    {
                        return length;
                    }

                    if (line.text.IndexOf(word, System.StringComparison.OrdinalIgnoreCase) < 0)
                    {
                        return "does not mention \"" + word + "\"";
                    }

                    return null;
                }
            };
        }

        public static FlavourPrompt Idle(int serial, IList<string> knownWords, FlavourBeat beat = null)
        {
            return new FlavourPrompt
            {
                key = "idle:" + serial,
                label = "idle",
                situation = "you are waiting at the stall for the next order",
                recentLines = beat != null ? beat.recentLines : null,
                system = Persona,
                user = "You are waiting at the stall for the next order. Words the player has taught you so far: " +
                       (knownWords.Count > 0 ? string.Join(", ", knownWords) : "none") +
                       ".\n" + SceneFacts(beat, null) +
                       "Say one short idle remark of at most 12 words, about the market or about those words. " +
                       "Choose a fresh angle; do not list taught words or reuse a recent line's joke or opening. " +
                       "Be vain and funny; never tease the player.",
                temperature = 1f,
                numPredict = 40,
                maxChars = 90,
                timeoutSeconds = SpokenTimeoutSeconds,
                maxQueueSeconds = SpokenQueueSeconds,
                validate = ShortLine(16)
            };
        }

        [System.Serializable]
        private class WordsReply
        {
            public string[] words;
        }

        public const string ZibSystem =
            "You are Zib in a game, a cheerful vain alien the player is teaching. You can only use the allowed words " +
            "(the schema enforces this). Make a short, funny, broken but understandable sentence about the " +
            "situation, speaking as me. Match the joke shape of english_gist if given, not its English words. " +
            "Use helper words for grammar. Vary sentence openings and joke shapes; do not echo a recent line. " +
            "At most one alien noise. Tease the mistake type or your brilliance, never the player.";

        private static readonly string[][] ZibHappy =
        {
            new[] { "{\"situation\":\"you fetched the right thing\",\"mood\":\"delighted\",\"focus_words\":[\"wib\"],\"english_gist\":\"Correct! I am an excellent assistant.\"}", "{\"words\":[\"wib\",\"!\",\"me\",\"good\",\"!\"]}" },
            new[] { "{\"situation\":\"you fetched the right thing\",\"mood\":\"delighted\",\"focus_words\":[\"mug\"],\"english_gist\":\"That was me. I did that.\"}", "{\"words\":[\"mug\",\"yes\",\"me\",\"best\",\"!\"]}" },
            new[] { "{\"situation\":\"you fetched the right thing\",\"mood\":\"delighted\",\"focus_words\":[\"lamp\"],\"english_gist\":\"Flawless. Give me a harder one.\"}", "{\"words\":[\"lamp\",\"!\",\"easy\",\"me\",\"!\"]}" }
        };

        private static readonly string[][] ZibSulk =
        {
            new[] { "{\"situation\":\"the customer rejected your pick\",\"mood\":\"sulking\",\"focus_words\":[\"mug\",\"lamp\"],\"english_gist\":\"...I was confident about that one.\"}", "{\"words\":[\"mug\",\"not\",\"lamp\",\"...\",\"hrrm\"]}" },
            new[] { "{\"situation\":\"the customer rejected your pick\",\"mood\":\"sulking\",\"focus_words\":[\"wib\"],\"english_gist\":\"Hmph. Your words are badly designed.\"}", "{\"words\":[\"wib\",\"bad\",\"?\",\"me\",\"sure\",\"...\"]}" },
            new[] { "{\"situation\":\"the customer rejected your pick\",\"mood\":\"sulking\",\"focus_words\":[\"red\",\"cube\"],\"english_gist\":\"I will allow this correction. This once.\"}", "{\"words\":[\"red\",\"cube\",\"no\",\"...\",\"fine\"]}" }
        };

        private static readonly string[][] ZibSure =
        {
            new[] { "{\"situation\":\"explain your pick\",\"mood\":\"sure of itself\",\"focus_words\":[\"wib\",\"red\"],\"english_gist\":\"To me wib means anything red, so I took this.\"}", "{\"words\":[\"me\",\"think\",\"wib\",\"red\",\".\",\"wib\",\"good\",\"!\"]}" },
            new[] { "{\"situation\":\"explain your pick\",\"mood\":\"sure of itself\",\"focus_words\":[\"mug\"],\"english_gist\":\"I learned mug on that one. Exact match.\"}", "{\"words\":[\"mug\",\"this\",\"yes\",\".\",\"me\",\"know\",\"!\"]}" }
        };

        private static readonly string[][] ZibOver =
        {
            new[] { "{\"situation\":\"explain a stretched rule\",\"mood\":\"overconfident\",\"focus_words\":[\"blork\",\"blue\"],\"english_gist\":\"Blue means all blue things, obviously.\"}", "{\"words\":[\"blork\",\"blue\",\"all\",\"blue\",\"!\",\"yes\"]}" },
            new[] { "{\"situation\":\"explain a stretched rule\",\"mood\":\"overconfident\",\"focus_words\":[\"glorp\"],\"english_gist\":\"Three things fit. I picked the shiny one.\"}", "{\"words\":[\"glorp\",\"many\",\"me\",\"pick\",\"this\",\"!\"]}" }
        };

        private static readonly string[][] ZibConfused =
        {
            new[] { "{\"situation\":\"you guessed wildly\",\"mood\":\"confused\",\"focus_words\":[\"zib\"],\"english_gist\":\"I do not know that word. This looked impressive.\"}", "{\"words\":[\"zib\",\"?\",\"me\",\"no\",\"know\",\"...\"]}" },
            new[] { "{\"situation\":\"waiting for an order\",\"mood\":\"curious\",\"focus_words\":[]}", "{\"words\":[\"blip\",\"?\",\"you\",\"want\",\"this\",\"?\"]}" },
            new[] { "{\"situation\":\"a sound-alike guess\",\"mood\":\"confused\",\"focus_words\":[\"blork\",\"blorp\"],\"english_gist\":\"Never learned blorp. Sounds like blork though.\"}", "{\"words\":[\"blorp\",\"like\",\"blork\",\"?\",\"me\",\"think\",\"yes\"]}" }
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
            string mood = MoodOf(tone);

            var facts = new System.Text.StringBuilder();
            facts.Append("{\"situation\":").Append(Language.OllamaService.Quote(prompt.situation ?? prompt.label))
                .Append(",\"mood\":").Append(Language.OllamaService.Quote(mood))
                .Append(",\"tier\":").Append(tier)
                .Append(",\"max_words\":").Append(AlienLexicon.MaxTokens(tier))
                .Append(",\"focus_words\":[");
            for (int i = 0; i < focus.Count; i++)
            {
                facts.Append(i > 0 ? "," : string.Empty).Append(Language.OllamaService.Quote(focus[i]));
            }

            facts.Append("]");
            if (!string.IsNullOrEmpty(plain))
            {
                facts.Append(",\"english_gist\":").Append(Language.OllamaService.Quote(plain));
            }

            if (prompt.recentLines != null && prompt.recentLines.Count > 0)
            {
                facts.Append(",\"recent_lines\":[");
                int firstRecent = System.Math.Max(0, prompt.recentLines.Count - 3);
                for (int i = firstRecent; i < prompt.recentLines.Count; i++)
                {
                    if (i > firstRecent)
                    {
                        facts.Append(',');
                    }

                    facts.Append(Language.OllamaService.Quote(prompt.recentLines[i]));
                }

                facts.Append(']');
            }

            if (evidence != null)
            {
                facts.Append(",\"mistake_type\":").Append(Language.OllamaService.Quote(KindLabel(evidence)));
            }

            facts.Append('}');

            string[][] pool = ExamplesFor(mood);
            int first = exampleTurn++;
            var examples = new List<string[]>();
            for (int i = 0; i < 2; i++)
            {
                examples.Add(pool[(first + i) % pool.Length]);
            }

            return new FlavourPrompt
            {
                key = "words:v" + lexicon.Version + ":" + prompt.key,
                label = prompt.label + " (taught words)",
                system = ZibSystem,
                examples = examples,
                user = facts.ToString(),
                situation = prompt.situation,
                recentLines = prompt.recentLines,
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

        private static string[][] ExamplesFor(string mood)
        {
            switch (mood)
            {
                case "delighted": return ZibHappy;
                case "sulking": return ZibSulk;
                case "sure of itself": return ZibSure;
                case "overconfident": return ZibOver;
                case "confused": return ZibConfused;
                default: return ZibConfused;
            }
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

        public static string KindLabel(GuessEvidence evidence)
        {
            if (evidence == null || evidence.anyTarget)
            {
                return "any-item pick";
            }

            switch (evidence.kind)
            {
                case GuessKind.ExactMapping: return "exact match";
                case GuessKind.Overgeneralized: return "overgeneralising";
                case GuessKind.PhoneticNeighbour: return "sound-alike guess";
                case GuessKind.MappingUnavailable: return "none left";
                default: return "wild guess";
            }
        }

        private static string SceneFacts(FlavourBeat beat, GuessEvidence evidence)
        {
            var builder = new System.Text.StringBuilder();
            if (evidence != null)
            {
                builder.Append("- Mistake type: ").Append(KindLabel(evidence)).Append('\n');
            }

            if (beat == null)
            {
                return builder.ToString();
            }

            builder.Append("- Shift: ").Append(beat.shiftNumber).Append('\n');
            if (!string.IsNullOrEmpty(beat.customer))
            {
                builder.Append("- Customer: ").Append(beat.customer);
                if (!string.IsNullOrEmpty(beat.customerMood))
                {
                    builder.Append(" (").Append(beat.customerMood).Append(')');
                }

                builder.Append('\n');
            }

            if (beat.streak > 0)
            {
                builder.Append("- Accept streak so far: ").Append(beat.streak).Append('\n');
            }

            if (beat.recentWords != null && beat.recentWords.Count > 0)
            {
                builder.Append("- Recent taught words: ").Append(string.Join(", ", beat.recentWords)).Append('\n');
            }

            if (!string.IsNullOrEmpty(beat.plainGist))
            {
                builder.Append("- What this moment is (same facts, say it in your own words): ").Append(beat.plainGist).Append('\n');
            }

            if (beat.recentLines != null && beat.recentLines.Count > 0)
            {
                builder.Append("- Recent spoken lines to avoid repeating (not current events):\n");
                int firstRecent = System.Math.Max(0, beat.recentLines.Count - 3);
                for (int i = firstRecent; i < beat.recentLines.Count; i++)
                {
                    builder.Append("  - ").Append(beat.recentLines[i]).Append('\n');
                }
            }

            return builder.ToString();
        }

        private static string ComedyRule(GuessEvidence evidence, bool accepted)
        {
            string kind = KindLabel(evidence);
            if (accepted)
            {
                return "Make it vain and funny; joke about how brilliant your " + kind + " was, never about the player.";
            }

            return "Make it vain and funny; joke about your " + kind + " going wrong, never about the player.";
        }

        private static string ExplainPunchline(GuessEvidence evidence)
        {
            string kind = KindLabel(evidence);
            string tip;
            switch (evidence != null && !evidence.anyTarget ? evidence.kind : GuessKind.Salience)
            {
                case GuessKind.Overgeneralized:
                    tip = "own how you stretched the rule";
                    break;
                case GuessKind.PhoneticNeighbour:
                    tip = "own that it only sounded close enough";
                    break;
                case GuessKind.Salience:
                    tip = "own that you guessed by impressiveness";
                    break;
                case GuessKind.MappingUnavailable:
                    tip = "own that none of the real ones were left";
                    break;
                default:
                    tip = "stay smugly sure of your exact match";
                    break;
            }

            string counter = evidence != null && evidence.counterexamples.Count > 0
                ? " If a counterexample is listed, nod at it briefly."
                : string.Empty;

            return "Close with a short vain punchline about this " + kind + " (" + tip + "). " +
                   "Never tease the player." + counter;
        }

        public const string PlainSystem =
            "You are Zib, a cheerful, vain alien shop assistant at Stall 7. Write in short simple English. " +
            "Only use the facts given. Never invent facts or numbers. No emojis, hashtags or stage directions.";

        /// <summary>One short diary beat about a wrong delivery, written in a quiet moment after it.</summary>
        public static FlavourPrompt DiaryEntry(int serial, DiaryMistake mistake, DiaryFacts facts)
        {
            return new FlavourPrompt
            {
                key = "diary:" + serial,
                label = "diary entry",
                system = PlainSystem + " You are writing your private diary in English only. " +
                         "Be vain and funny; joke about your mistake type, never the player.",
                user = mistake.FactsJson(facts.shiftNumber) +
                       "\nWrite one short diary beat about this wrong delivery, first person, at most 18 words. " +
                       "Attitude over stats. Own the mistake type (overgeneralise / sound-alike / flashy guess / etc).",
                temperature = 0.85f,
                numPredict = 60,
                maxChars = 140,
                timeoutSeconds = 10f,
                maxQueueSeconds = 60f,
                validate = line => facts.Problem(line.text, 22)
            };
        }

        [System.Serializable]
        private class DiaryReply
        {
            public string title;
            public string[] entries;
        }

        /// <summary>
        /// Full diary page rewrite at shift end: one vain headline plus three short bullets that callback
        /// to real moments. Template page stays on screen if the model is late or offline.
        /// </summary>
        public static FlavourPrompt DiaryEnding(int shift, DiaryFacts facts, IList<string> soFar, int fewest, int most)
        {
            string mood = facts.MoodKey();
            string toneHint;
            switch (mood)
            {
                case "untested":
                    toneHint = "No assistant delivery was judged. Do not claim measured accuracy or a confidence gap.";
                    break;
                case "sulky":
                    toneHint = "Tone: sulky — wounded pride, still convinced you were nearly right.";
                    break;
                case "robbed":
                    toneHint = "Tone: \"I was robbed\" — accuracy okay-ish but your confidence was higher; the universe cheated.";
                    break;
                default:
                    toneHint = "Tone: triumphant — vain, smug, lightly generous about any slip.";
                    break;
            }

            var user = new System.Text.StringBuilder(facts.Json());
            user.Append("\nDraft bullets (callback seeds, rewrite them; do not copy wording): ");
            for (int i = 0; i < soFar.Count; i++)
            {
                if (i > 0)
                {
                    user.Append(" | ");
                }

                user.Append(soFar[i]);
            }

            user.Append("\n").Append(toneHint)
                .Append("\nWrite the diary PAGE: a vain title (at most 6 words) matching that mood, and ")
                .Append(fewest == most ? fewest.ToString() : fewest + " to " + most)
                .Append(" short bullets (at most 22 words each). Make each bullet distinct: one specific callback, ")
                .Append("one grand boast or excuse, and one theatrical closer. Callback to 1–2 real moments from \"moments\". ")
                .Append("No raw stat echo (avoid \"I filled N orders at X%\"). Attitude over stats. Use only these numbers. Never tease the player.");

            return new FlavourPrompt
            {
                key = "diary-end:" + shift,
                label = "diary ending",
                system = PlainSystem + " You are writing your private end-of-shift diary page in English only. " +
                         "Comedy comes from callbacks to this shift's mistakes, bluffs, or taught words.",
                user = user.ToString(),
                schema = "{\"type\":\"object\",\"properties\":{\"title\":{\"type\":\"string\"},\"entries\":{\"type\":\"array\",\"minItems\":" +
                         fewest + ",\"maxItems\":" + most + ",\"items\":{\"type\":\"string\"}}},\"required\":[\"title\",\"entries\"]}",
                temperature = 0.9f,
                numPredict = 160,
                maxChars = 160,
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
                        problem = problem ?? facts.Problem(entry, 22);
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
