using System.Collections.Generic;
using GroundingGame.Flavour;
using GroundingGame.Knowledge;
using GroundingGame.Persistence;
using GroundingGame.World;
using NUnit.Framework;
using UnityEngine;

namespace GroundingGame.EditorTests
{
    public class DiaryFactsTests
    {
        [Test]
        public void ReportCountsJudgedDeliveriesOnceAndDoesNotCarryThemIntoTheNextShift()
        {
            var shift = new SessionMetrics { instructionsIssued = 3 };
            Assert.AreEqual(0, shift.JudgedAttempts);
            shift.RecordOutcome(GroundingGame.Language.InputSource.Typed, false);
            shift.RecordOutcome(GroundingGame.Language.InputSource.Structured, true);
            Assert.AreEqual(2, shift.JudgedAttempts);
            Assert.AreEqual(50f, shift.Accuracy);
            Assert.AreEqual(50f, shift.ErrorRate);
            Assert.AreEqual(1, shift.misinterpretations);
            var lifetime = new SessionMetrics();
            lifetime.Add(shift);
            shift.Reset();
            Assert.AreEqual(0, shift.JudgedAttempts);
            Assert.AreEqual(2, lifetime.JudgedAttempts);
        }

        [Test]
        public void AnUntestedShiftDoesNotTellTheModelItScoredZero()
        {
            var facts = new DiaryFacts { evaluated = false };
            StringAssert.Contains("\"accuracy\":null", facts.Json());
            StringAssert.Contains("\"gap\":null", facts.Json());
        }

        private static DiaryFacts Sample()
        {
            var facts = new DiaryFacts
            {
                shiftNumber = 2,
                ordersServed = 3,
                ordersFailed = 1,
                wordsTaught = 2,
                vocabularySize = 5,
                mistakeCount = 1,
                accuracy = 75f,
                claimedConfidence = 90f,
                overconfidenceGap = 15f
            };
            facts.taughtWords.Add("wib");
            facts.mistakes.Add(new DiaryMistake
            {
                word = "wib",
                wantedPhrase = "small blue cube",
                broughtPhrase = "large red ball",
                guessKind = "Overgeneralized",
                ruleText = "anything blue",
                corrected = true
            });
            facts.Seal();
            return facts;
        }

        [Test]
        public void AcceptsHonestNumbersAndQuotes()
        {
            DiaryFacts facts = Sample();
            Assert.IsNull(facts.Problem("I filled 3 orders at 75% and quoted \"wib\".", 34));
        }

        [Test]
        public void RejectsInventedNumbers()
        {
            DiaryFacts facts = Sample();
            Assert.AreEqual("invented number 99", facts.Problem("I made 99 mistakes today.", 34));
        }

        [Test]
        public void RejectsUnknownQuotedWords()
        {
            DiaryFacts facts = Sample();
            Assert.AreEqual("quoted unknown word", facts.Problem("I misunderstood \"zorblax\".", 34));
        }

        [Test]
        public void RejectsOverlongLines()
        {
            DiaryFacts facts = Sample();
            Assert.AreEqual("too long", facts.Problem("one two three four five", 4));
        }

        [Test]
        public void MistakeTemplateMentionsWordAndCorrection()
        {
            DiaryMistake mistake = Sample().mistakes[0];
            string line = mistake.TemplateEntry();
            StringAssert.Contains("wib", line);
            StringAssert.Contains("corrected", line.ToLowerInvariant());
            Assert.IsNull(Sample().Problem(line, 34));
        }

        [Test]
        public void PunchLineIsShortAndQuotesWord()
        {
            DiaryMistake mistake = Sample().mistakes[0];
            string line = mistake.PunchLine();
            StringAssert.Contains("wib", line);
            StringAssert.Contains("overgeneral", line.ToLowerInvariant());
            Assert.IsNull(Sample().Problem(line, 22));
        }

        [Test]
        public void MoodIsRobbedWhenGapIsLarge()
        {
            DiaryFacts facts = Sample();
            Assert.AreEqual("robbed", facts.MoodKey());
            StringAssert.Contains("robbed", facts.MoodTag());
        }

        [Test]
        public void MoodIsTriumphantWhenAccurateAndHonest()
        {
            DiaryFacts facts = Sample();
            facts.accuracy = 90f;
            facts.claimedConfidence = 92f;
            facts.overconfidenceGap = 2f;
            facts.mistakeCount = 0;
            Assert.AreEqual("triumphant", facts.MoodKey());
        }

        [Test]
        public void MoodIsSulkyWhenAccuracyIsLow()
        {
            DiaryFacts facts = Sample();
            facts.accuracy = 40f;
            facts.claimedConfidence = 45f;
            facts.overconfidenceGap = 5f;
            Assert.AreEqual("sulky", facts.MoodKey());
        }

        [Test]
        public void FactsJsonIncludesMoodAndMoments()
        {
            string json = Sample().Json();
            StringAssert.Contains("\"mood\":\"robbed\"", json);
            StringAssert.Contains("\"moments\":[", json);
            StringAssert.Contains("wib", json);
        }

        [Test]
        public void FactsJsonIncludesShiftAndWord()
        {
            string json = Sample().mistakes[0].FactsJson(2);
            StringAssert.Contains("\"shift\":2", json);
            StringAssert.Contains("\"word\":\"wib\"", json);
        }

        [Test]
        public void DiaryPageUsesOnlyWordsTaughtThisShiftAndHasThreeFallbackEntries()
        {
            var knowledge = new KnowledgeBase(1);
            var descriptor = new ObjectDescriptor(ColorTag.Blue, ShapeTag.Cube, SizeTag.Medium, CategoryTag.None, 0.5f);
            knowledge.Teach("oldword", "old-item", descriptor);

            var host = new GameObject("ShiftDiaryTests");
            try
            {
                ShiftDiary diary = host.AddComponent<ShiftDiary>();
                diary.Initialize(null, null, null, knowledge, null, null);
                knowledge.Teach("newword", "new-item", descriptor);
                diary.FinalizeShift(new ShiftRecord
                {
                    shiftNumber = 2,
                    wordsTaughtDuringShift = 1,
                    vocabularySizeAtEnd = 2,
                    accuracy = 100f
                });

                string body = string.Join(" ", diary.Page.entries);
                StringAssert.Contains("newword", body);
                StringAssert.DoesNotContain("oldword", body);
                Assert.AreEqual(3, diary.Page.entries.Count);
            }
            finally
            {
                Object.DestroyImmediate(host);
            }
        }

        [Test]
        public void DiaryEndingRequiresThreeBulletsWithRoomForJokes()
        {
            DiaryFacts facts = Sample();
            FlavourPrompt prompt = AlienPrompts.DiaryEnding(2, facts, facts.CallbackMoments(2), 3, 3);
            var draft = new FlavourLine
            {
                text = "My Stately Triumph",
                parts = new List<string>
                {
                    "One correction has been filed under applause.",
                    "My vocabulary has expanded; the galaxy may catch up.",
                    "I accept medals, portraits, and tasteful statues."
                }
            };

            Assert.IsNull(prompt.validate(draft));
            draft.parts.RemoveAt(2);
            Assert.AreEqual("wrong number of entries", prompt.validate(draft));
        }
    }
}
