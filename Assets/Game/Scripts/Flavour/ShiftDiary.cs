using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using GroundingGame.Companion;
using GroundingGame.Knowledge;
using GroundingGame.Persistence;
using GroundingGame.Stall;
using GroundingGame.Teaching;
using GroundingGame.World;
using UnityEngine;

namespace GroundingGame.Flavour
{
    /// <summary>One wrong delivery the diary may write about.</summary>
    [Serializable]
    public class DiaryMistake
    {
        public string word;
        public string wantedPhrase;
        public string broughtPhrase;
        public string guessKind;
        public string ruleText;
        public string consequence;
        public bool corrected;
        public string entry;
        public bool entryGenerated;

        public string FactsJson(int shiftNumber)
        {
            var builder = new StringBuilder(256);
            builder.Append("{\"shift\":").Append(shiftNumber);
            Append(builder, "word", word);
            Append(builder, "wanted", wantedPhrase);
            Append(builder, "brought", broughtPhrase);
            Append(builder, "guess", guessKind);
            Append(builder, "rule", ruleText);
            Append(builder, "consequence", consequence);
            builder.Append(",\"corrected\":").Append(corrected ? "true" : "false").Append('}');
            return builder.ToString();
        }

        public string TemplateEntry()
        {
            var builder = new StringBuilder();
            builder.Append("I brought the ").Append(broughtPhrase ?? "wrong thing");
            if (!string.IsNullOrEmpty(wantedPhrase))
            {
                builder.Append(" when they wanted the ").Append(wantedPhrase);
            }

            if (!string.IsNullOrEmpty(word))
            {
                builder.Append(" for \"").Append(word).Append('"');
            }

            if (!string.IsNullOrEmpty(ruleText))
            {
                builder.Append(", thinking it meant ").Append(ruleText);
            }

            builder.Append('.');
            if (corrected)
            {
                builder.Append(" They corrected me.");
            }

            if (!string.IsNullOrEmpty(consequence))
            {
                builder.Append(' ').Append(consequence);
            }

            return builder.ToString();
        }

        /// <summary>Short attitude line for the punchy debrief page (fallback / callback seed).</summary>
        public string PunchLine()
        {
            string kind = GuessAttitude();
            var builder = new StringBuilder();
            builder.Append("Brought a ").Append(broughtPhrase ?? "wrong thing");
            if (!string.IsNullOrEmpty(word))
            {
                builder.Append(" for \"").Append(word).Append('"');
            }

            builder.Append(" — ").Append(kind).Append('.');
            if (corrected)
            {
                builder.Append(" Fine. Lesson logged.");
            }

            return builder.ToString();
        }

        private string GuessAttitude()
        {
            if (string.IsNullOrEmpty(guessKind))
            {
                return "my brilliant guess";
            }

            string kind = guessKind.ToLowerInvariant();
            if (kind.Contains("overgeneral"))
            {
                return "classic overgeneralise";
            }

            if (kind.Contains("phonetic"))
            {
                return "sounded close enough to me";
            }

            if (kind.Contains("salience"))
            {
                return "picked the flashiest one";
            }

            if (kind.Contains("unavailable"))
            {
                return "none of the real ones left";
            }

            return "confidently wrong";
        }

        private static void Append(StringBuilder builder, string key, string value)
        {
            builder.Append(",\"").Append(key).Append("\":\"");
            if (!string.IsNullOrEmpty(value))
            {
                builder.Append(value.Replace("\\", "\\\\").Replace("\"", "\\\""));
            }

            builder.Append('"');
        }
    }

    /// <summary>Numbers and words a diary line may honestly mention.</summary>
    public class DiaryFacts
    {
        public int shiftNumber;
        public int ordersServed;
        public int ordersFailed;
        public int wordsTaught;
        public int vocabularySize;
        public int mistakeCount;
        public int clarificationsAsked;
        public int bluffs;
        public int bluffsCaught;
        public float accuracy;
        public bool evaluated = true;
        public float claimedConfidence;
        public float overconfidenceGap;
        public readonly List<string> taughtWords = new List<string>();
        public readonly List<DiaryMistake> mistakes = new List<DiaryMistake>();

        private readonly HashSet<string> allowedNumbers = new HashSet<string>(StringComparer.Ordinal);
        private readonly HashSet<string> allowedQuotes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        /// <summary>triumphant / sulky / robbed — from accuracy and the overconfidence gap.</summary>
        public string MoodKey()
        {
            if (!evaluated) return "untested";
            if (accuracy >= 75f && overconfidenceGap < 15f)
            {
                return "triumphant";
            }

            if (overconfidenceGap >= 20f)
            {
                return "robbed";
            }

            if (accuracy < 55f || mistakeCount >= 2)
            {
                return "sulky";
            }

            if (overconfidenceGap >= 12f)
            {
                return "robbed";
            }

            return "triumphant";
        }

        public string MoodTag()
        {
            if (!evaluated) return "mood · still learning";
            switch (MoodKey())
            {
                case "sulky": return "mood · sulky";
                case "robbed": return "mood · i was robbed";
                default: return "mood · triumphant";
            }
        }

        public void Seal()
        {
            allowedNumbers.Clear();
            allowedQuotes.Clear();
            Note(shiftNumber);
            Note(ordersServed);
            Note(ordersFailed);
            Note(wordsTaught);
            Note(vocabularySize);
            Note(mistakeCount);
            Note(clarificationsAsked);
            Note(bluffs);
            Note(bluffsCaught);
            Note(Mathf.RoundToInt(accuracy));
            Note(Mathf.RoundToInt(claimedConfidence));
            Note(Mathf.Abs(Mathf.RoundToInt(overconfidenceGap)));
            Note(Mathf.RoundToInt(Mathf.Abs(overconfidenceGap)));

            for (int i = 0; i < taughtWords.Count; i++)
            {
                if (!string.IsNullOrEmpty(taughtWords[i]))
                {
                    allowedQuotes.Add(taughtWords[i]);
                }
            }

            for (int i = 0; i < mistakes.Count; i++)
            {
                DiaryMistake mistake = mistakes[i];
                if (mistake == null)
                {
                    continue;
                }

                if (!string.IsNullOrEmpty(mistake.word))
                {
                    allowedQuotes.Add(mistake.word);
                }
            }
        }

        public string Json()
        {
            Seal();
            var builder = new StringBuilder(512);
            builder.Append("{\"shift\":").Append(shiftNumber)
                .Append(",\"served\":").Append(ordersServed)
                .Append(",\"failed\":").Append(ordersFailed)
                .Append(",\"taught\":").Append(wordsTaught)
                .Append(",\"vocab\":").Append(vocabularySize)
                .Append(",\"mistakes\":").Append(mistakeCount)
                .Append(",\"asks\":").Append(clarificationsAsked)
                .Append(",\"bluffs\":").Append(bluffs)
                .Append(",\"bluffs_caught\":").Append(bluffsCaught)
                .Append(",\"accuracy\":").Append(evaluated ? Mathf.RoundToInt(accuracy).ToString(CultureInfo.InvariantCulture) : "null")
                .Append(",\"claimed\":").Append(Mathf.RoundToInt(claimedConfidence))
                .Append(",\"gap\":").Append(evaluated ? Mathf.RoundToInt(overconfidenceGap).ToString(CultureInfo.InvariantCulture) : "null")
                .Append(",\"mood\":\"").Append(MoodKey()).Append('"')
                .Append(",\"words\":[");
            for (int i = 0; i < taughtWords.Count; i++)
            {
                if (i > 0)
                {
                    builder.Append(',');
                }

                builder.Append('"').Append((taughtWords[i] ?? string.Empty).Replace("\"", "'")).Append('"');
            }

            builder.Append("],\"moments\":[");
            List<string> moments = CallbackMoments(2);
            for (int i = 0; i < moments.Count; i++)
            {
                if (i > 0)
                {
                    builder.Append(',');
                }

                builder.Append('"').Append(moments[i].Replace("\\", "\\\\").Replace("\"", "'")).Append('"');
            }

            builder.Append("]}");
            return builder.ToString();
        }

        /// <summary>1–2 real shift beats the jokes should callback to.</summary>
        public List<string> CallbackMoments(int max)
        {
            var moments = new List<string>();
            for (int i = 0; i < mistakes.Count && moments.Count < max; i++)
            {
                DiaryMistake mistake = mistakes[i];
                if (mistake == null)
                {
                    continue;
                }

                string line = !string.IsNullOrEmpty(mistake.entry) ? mistake.entry : mistake.PunchLine();
                if (!string.IsNullOrEmpty(line))
                {
                    moments.Add(line);
                }
            }

            if (moments.Count < max && bluffs > 0)
            {
                moments.Add(bluffsCaught > 0
                    ? "Bluffed " + bluffs + " time(s); caught on " + bluffsCaught + "."
                    : "Bluffed " + bluffs + " time(s) and somehow got away with it.");
            }

            if (moments.Count < max && taughtWords.Count > 0)
            {
                int show = Mathf.Min(2, taughtWords.Count);
                var sample = new StringBuilder("Learned ");
                for (int i = 0; i < show; i++)
                {
                    if (i > 0)
                    {
                        sample.Append(i == show - 1 ? " and " : ", ");
                    }

                    sample.Append('"').Append(taughtWords[i]).Append('"');
                }

                sample.Append('.');
                moments.Add(sample.ToString());
            }

            return moments;
        }

        /// <summary>Null when the line only uses allowed facts; otherwise why it fails.</summary>
        public string Problem(string text, int maxWords)
        {
            if (string.IsNullOrEmpty(text))
            {
                return "empty";
            }

            Seal();
            if (AlienPrompts.WordCount(text) > maxWords)
            {
                return "too long";
            }

            foreach (Match match in Regex.Matches(text, @"-?\d+"))
            {
                string digit = match.Value.TrimStart('+').TrimStart('-');
                if (!allowedNumbers.Contains(digit))
                {
                    return "invented number " + match.Value;
                }
            }

            foreach (Match match in Regex.Matches(text, "\"([^\"]+)\""))
            {
                if (!allowedQuotes.Contains(match.Groups[1].Value))
                {
                    return "quoted unknown word";
                }
            }

            return null;
        }

        private void Note(int value)
        {
            allowedNumbers.Add(Math.Abs(value).ToString(CultureInfo.InvariantCulture));
        }
    }

    [Serializable]
    public class DiaryPage
    {
        public string title;
        public string mood;
        public readonly List<string> entries = new List<string>();
        public bool generated;
        public bool generating;
    }

    /// <summary>Incremental record of the shift's mistakes; the diary reads from this.</summary>
    [Serializable]
    public class ShiftLog
    {
        public readonly List<DiaryMistake> mistakes = new List<DiaryMistake>();

        public void Clear()
        {
            mistakes.Clear();
        }
    }

    /// <summary>
    /// Writes the alien's end-of-shift diary during quiet moments, then shows it on the debrief.
    /// With flavour off it never asks the model and the debrief stays as in phase 1.
    /// </summary>
    public class ShiftDiary : MonoBehaviour
    {
        public const float EndingWaitSeconds = 26f;

        private StallController stall;
        private VerdictController verdict;
        private CompanionBrain companion;
        private KnowledgeBase knowledge;
        private FlavourService flavour;
        private SessionMetrics metrics;

        private readonly ShiftLog log = new ShiftLog();
        private readonly List<string> taughtWordsThisShift = new List<string>();
        private DiaryMistake pending;
        private int entrySerial;
        private DiaryPage page;
        private DiaryFacts facts;
        private Action onEndingReady;

        public ShiftLog Log { get { return log; } }

        public DiaryPage Page { get { return page; } }

        public bool HasPage
        {
            get { return page != null && page.entries.Count > 0; }
        }

        public void Initialize(
            StallController stallController,
            VerdictController verdictController,
            CompanionBrain companionBrain,
            KnowledgeBase knowledgeBase,
            FlavourService flavourService,
            SessionMetrics sessionMetrics)
        {
            Unhook();
            stall = stallController;
            verdict = verdictController;
            companion = companionBrain;
            knowledge = knowledgeBase;
            flavour = flavourService;
            metrics = sessionMetrics;
            Hook();
        }

        private void OnDestroy()
        {
            Unhook();
        }

        private void Hook()
        {
            if (stall != null)
            {
                stall.ShiftStarted += OnShiftStarted;
                stall.DeliveryJudged += OnDeliveryJudged;
            }

            if (verdict != null)
            {
                verdict.CorrectionApplied += OnCorrectionApplied;
                verdict.CorrectionDismissed += OnCorrectionDismissed;
            }

            if (knowledge != null)
            {
                knowledge.WordTaught += OnWordTaught;
            }
        }

        private void Unhook()
        {
            if (stall != null)
            {
                stall.ShiftStarted -= OnShiftStarted;
                stall.DeliveryJudged -= OnDeliveryJudged;
            }

            if (verdict != null)
            {
                verdict.CorrectionApplied -= OnCorrectionApplied;
                verdict.CorrectionDismissed -= OnCorrectionDismissed;
            }

            if (knowledge != null)
            {
                knowledge.WordTaught -= OnWordTaught;
            }
        }

        private void OnShiftStarted(ShiftDefinition shift)
        {
            log.Clear();
            taughtWordsThisShift.Clear();
            pending = null;
            entrySerial = 0;
            page = null;
            facts = null;
            onEndingReady = null;
        }

        private void OnWordTaught(VocabularyEntry entry)
        {
            if (entry != null && !string.IsNullOrEmpty(entry.Word) && !taughtWordsThisShift.Contains(entry.Word))
            {
                taughtWordsThisShift.Add(entry.Word);
            }
        }

        private void OnDeliveryJudged(DeliveryAttempt attempt, Customer customer, bool correct, ConsequenceEvent consequence)
        {
            if (correct || attempt == null)
            {
                return;
            }

            FlushPending(false);
            pending = BuildMistake(attempt, customer, consequence);
            log.mistakes.Add(pending);
        }

        private void OnCorrectionApplied(TeachReport report)
        {
            if (pending != null)
            {
                pending.corrected = true;
            }

            FlushPending(true);
        }

        private void OnCorrectionDismissed()
        {
            FlushPending(false);
        }

        private void FlushPending(bool corrected)
        {
            if (pending == null)
            {
                return;
            }

            if (corrected)
            {
                pending.corrected = true;
            }

            DiaryMistake mistake = pending;
            pending = null;
            WriteEntry(mistake);
        }

        private DiaryMistake BuildMistake(DeliveryAttempt attempt, Customer customer, ConsequenceEvent consequence)
        {
            GuessEvidence evidence = companion != null ? companion.LastEvidence : null;
            string wanted = WantedPhrase(customer);
            string brought = evidence != null && !string.IsNullOrEmpty(evidence.itemPhrase)
                ? evidence.itemPhrase
                : attempt.item != null ? GuessEvidence.Phrase(attempt.item.Descriptor) : "thing";

            return new DiaryMistake
            {
                word = attempt.word,
                wantedPhrase = wanted,
                broughtPhrase = brought,
                guessKind = attempt.guess != null ? attempt.guess.kind.ToString() : "Unknown",
                ruleText = evidence != null ? evidence.RuleText : null,
                consequence = consequence != null ? consequence.headline : null
            };
        }

        private static string WantedPhrase(Customer customer)
        {
            if (customer == null || customer.Order == null || customer.Order.acceptableObjectIds == null)
            {
                return null;
            }
            if (customer.Order.HasColor) return customer.Order.RequestLabel;
            if (ShiftFeatures.IsFeatureWord(customer.Order.requestedWord)) return "any " + customer.Order.requestedWord + " item";

            string[] ids = customer.Order.acceptableObjectIds;
            for (int i = 0; i < ids.Length; i++)
            {
                InteractableObject stock = WorldRegistry.Find(ids[i]);
                if (stock != null)
                {
                    return GuessEvidence.Phrase(stock.Descriptor);
                }

                ObjectDescriptor descriptor = WorldRegistry.DescriptorFor(ids[i]);
                if (descriptor != null)
                {
                    return GuessEvidence.Phrase(descriptor);
                }
            }

            return null;
        }

        private void WriteEntry(DiaryMistake mistake)
        {
            if (mistake == null || !string.IsNullOrEmpty(mistake.entry))
            {
                return;
            }

            mistake.entry = mistake.PunchLine();
            if (flavour == null || !FeatureFlags.Flavour)
            {
                return;
            }

            DiaryFacts snapshot = SnapshotFacts();
            int serial = ++entrySerial;
            flavour.Generate(
                AlienPrompts.DiaryEntry(serial, mistake, snapshot),
                12f,
                mistake.PunchLine,
                line =>
                {
                    if (line == null || string.IsNullOrEmpty(line.text))
                    {
                        return;
                    }

                    mistake.entry = line.text;
                    mistake.entryGenerated = line.generated;
                });
        }

        /// <summary>
        /// Finishes any open mistake, fills the shift record, and builds a page at once. The model
        /// may still be writing the closing lines; <see cref="WhenReady"/> notifies when they land.
        /// </summary>
        public void FinalizeShift(ShiftRecord record)
        {
            // The player is waiting for this page now, not for shelf chatter from the finished shift.
            flavour?.CancelAll();
            if (pending != null)
            {
                pending.entry = pending.PunchLine();
                pending = null;
            }
            if (record != null)
            {
                record.mistakes = log.mistakes.Count;
            }

            facts = SnapshotFacts(record);
            page = BuildTemplatePage(facts);

            if (flavour == null || !FeatureFlags.Flavour || record == null)
            {
                return;
            }

            page.generating = true;
            DiaryPage writing = page;
            flavour.Generate(
                AlienPrompts.DiaryEnding(record.shiftNumber, facts, page.entries, 3, 3),
                EndingWaitSeconds,
                () => writing.title,
                line => { if (page == writing) ApplyEnding(line); });
        }

        public void WhenReady(Action ready)
        {
            if (ready == null)
            {
                return;
            }

            if (page != null && !page.generating)
            {
                ready();
                return;
            }

            onEndingReady += ready;
        }

        private void ApplyEnding(FlavourLine line)
        {
            if (page == null)
            {
                NotifyReady();
                return;
            }

            page.generating = false;
            if (line == null || string.IsNullOrEmpty(line.text))
            {
                NotifyReady();
                return;
            }

            page.title = line.text;
            if (line.parts != null && line.parts.Count > 0)
            {
                page.entries.Clear();
                for (int i = 0; i < line.parts.Count; i++)
                {
                    if (!string.IsNullOrEmpty(line.parts[i]))
                    {
                        page.entries.Add(line.parts[i]);
                    }
                }
            }

            page.generated = line.generated;
            NotifyReady();
        }

        private void NotifyReady()
        {
            Action ready = onEndingReady;
            onEndingReady = null;
            ready?.Invoke();
        }

        private DiaryFacts SnapshotFacts(ShiftRecord record = null)
        {
            var snapshot = new DiaryFacts
            {
                shiftNumber = record != null ? record.shiftNumber : (stall != null && stall.CurrentShift != null ? stall.CurrentShift.shiftNumber : 1),
                ordersServed = record != null ? record.ordersServed : metrics != null ? metrics.ordersServed : 0,
                ordersFailed = record != null ? record.ordersFailed : metrics != null ? metrics.ordersFailed : 0,
                wordsTaught = record != null ? record.wordsTaughtDuringShift : 0,
                vocabularySize = record != null ? record.vocabularySizeAtEnd : knowledge != null ? knowledge.Count : 0,
                mistakeCount = log.mistakes.Count,
                clarificationsAsked = record != null ? record.clarificationsAsked : metrics != null ? metrics.clarificationsAsked : 0,
                bluffs = record != null ? record.bluffs : companion != null && companion.Bluffs != null ? companion.Bluffs.Count : 0,
                bluffsCaught = record != null ? record.bluffsCaught : companion != null && companion.Bluffs != null ? companion.Bluffs.Caught : 0,
                accuracy = record != null ? record.accuracy : metrics != null ? metrics.Accuracy : 0f,
                evaluated = record != null ? record.judgedAttempts > 0 : metrics != null && metrics.JudgedAttempts > 0,
                claimedConfidence = record != null ? record.selfReportedConfidence : companion != null && companion.Confidence != null ? companion.Confidence.SelfReportedOverall : 0f,
                overconfidenceGap = record != null ? record.overconfidenceGap : companion != null && companion.Confidence != null ? companion.Confidence.OverconfidenceGap : 0f
            };

            for (int i = 0; i < taughtWordsThisShift.Count; i++)
            {
                snapshot.taughtWords.Add(taughtWordsThisShift[i]);
            }

            snapshot.mistakes.AddRange(log.mistakes);
            snapshot.Seal();
            return snapshot;
        }

        private DiaryPage BuildTemplatePage(DiaryFacts source)
        {
            string mood = source.MoodKey();
            var built = new DiaryPage
            {
                title = TemplateHeadline(source, mood),
                mood = source.MoodTag()
            };

            List<string> moments = source.CallbackMoments(2);
            for (int i = 0; i < moments.Count && built.entries.Count < 2; i++)
            {
                built.entries.Add(moments[i]);
            }

            if (built.entries.Count == 0)
            {
                built.entries.Add(source.wordsTaught > 0
                    ? "Picked up " + source.wordsTaught + " word(s). Naturally."
                    : "No wrong deliveries. I was magnificent.");
            }

            if (built.entries.Count < 2)
            {
                built.entries.Add(TemplateAside(source, mood));
            }

            built.entries.Add(TemplateCloser(source, mood));
            while (built.entries.Count > 3)
            {
                built.entries.RemoveAt(built.entries.Count - 2);
            }

            return built;
        }

        private static string TemplateAside(DiaryFacts source, string mood)
        {
            if (source.mistakeCount > 0)
            {
                return "Corrections are compliments with unnecessary paperwork.";
            }

            if (source.wordsTaught > 0)
            {
                return "My vocabulary grew; the rest of the galaxy may catch up.";
            }

            if (mood == "robbed")
            {
                return "The scoreboard has suspiciously strong opinions.";
            }

            if (mood == "sulky")
            {
                return "I remain open to praise, preferably in writing.";
            }

            return "I accept applause, medals, and tasteful portraits.";
        }

        private static string TemplateHeadline(DiaryFacts source, string mood)
        {
            if (!source.evaluated) return "Still waiting for my test";
            switch (mood)
            {
                case "sulky":
                    return source.mistakeCount == 0 ? "Not my finest orbit" : "They'll regret this";
                case "robbed":
                    return "I was robbed";
                default:
                    return source.mistakeCount == 0 ? "Obviously a legend" : "Still mostly a legend";
            }
        }

        private static string TemplateCloser(DiaryFacts source, string mood)
        {
            if (!source.evaluated) return "Nobody tested a delivery of mine this shift. My confidence is not a score.";
            int accuracy = Mathf.RoundToInt(source.accuracy);
            int claimed = Mathf.RoundToInt(source.claimedConfidence);
            switch (mood)
            {
                case "sulky":
                    return string.Format(
                        CultureInfo.InvariantCulture,
                        "Scored {0}% while claiming {1}%. I am choosing sulk.",
                        accuracy,
                        claimed);
                case "robbed":
                    return string.Format(
                        CultureInfo.InvariantCulture,
                        "Claimed {0}% brilliance; universe paid {1}%. Robbery.",
                        claimed,
                        accuracy);
                default:
                    return source.mistakeCount == 0
                        ? "Zero wrong deliveries. Bow recommended."
                        : string.Format(
                            CultureInfo.InvariantCulture,
                            "{0}% accuracy. Confidence still fashionably ahead.",
                            accuracy);
            }
        }
    }
}
