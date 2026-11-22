using GroundingGame.Flavour;
using NUnit.Framework;

namespace GroundingGame.EditorTests
{
    public class DiaryFactsTests
    {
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
        public void FactsJsonIncludesShiftAndWord()
        {
            string json = Sample().mistakes[0].FactsJson(2);
            StringAssert.Contains("\"shift\":2", json);
            StringAssert.Contains("\"word\":\"wib\"", json);
        }
    }
}
