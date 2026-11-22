using GroundingGame.Flavour;
using GroundingGame.Persistence;
using NUnit.Framework;

namespace GroundingGame.EditorTests
{
    public class TextSafetyTests
    {
        [Test]
        public void SanitizeStripsModelTokensAndMarkup()
        {
            Assert.AreEqual("Glorp! I win.", TextSafety.Sanitize("<tool_call> **Glorp!** I win.", 120));
            Assert.AreEqual("Two lines become one.", TextSafety.Sanitize("Two lines\n\nbecome one.", 120));
        }

        [Test]
        public void SanitizeRemovesWrappingQuotes()
        {
            Assert.AreEqual("I am right.", TextSafety.Sanitize("\"I am right.\"", 120));
            Assert.AreEqual("Nested.", TextSafety.Sanitize("'\"Nested.\"'", 120));
        }

        [Test]
        public void SanitizeCutsAtASentenceEndNotMidWord()
        {
            string cut = TextSafety.Sanitize("First sentence here. Second sentence that runs far too long for the box.", 40);
            Assert.AreEqual("First sentence here.", cut);

            string noStop = TextSafety.Sanitize("one two three four five six seven eight nine ten eleven", 30);
            Assert.That(noStop.Length, Is.LessThanOrEqualTo(30));
            Assert.That(noStop, Does.EndWith("…"));
            Assert.That(noStop, Does.Not.Contain("eleve"));
        }

        [Test]
        public void SanitizeRejectsLinesWithNoWords()
        {
            Assert.AreEqual(string.Empty, TextSafety.Sanitize("  <tool_call>  ", 120));
            Assert.AreEqual(string.Empty, TextSafety.Sanitize("!!! ...", 120));
            Assert.AreEqual(string.Empty, TextSafety.Sanitize(null, 120));
        }

        [Test]
        public void SafetyCatchesDisguisedSpellings()
        {
            Assert.IsFalse(TextSafety.IsSafe("what the fuck"));
            Assert.IsFalse(TextSafety.IsSafe("you are a sh1t shopkeeper"));
            Assert.IsFalse(TextSafety.IsSafe("f u c k this"));
            Assert.IsFalse(TextSafety.IsSafe("B!tch"));
            Assert.IsFalse(TextSafety.IsSafe("go kill yourself"));
        }

        [Test]
        public void SafetyLeavesInnocentWordsAlone()
        {
            Assert.IsTrue(TextSafety.IsSafe("Hello! The spicy cockroach is in Sussex, it's hit here."));
            Assert.IsTrue(TextSafety.IsSafe("A prickly class of glass assets."));
            Assert.IsTrue(TextSafety.IsSafe("Glorp. Blork is purple, I think."));
        }

        [Test]
        public void TeachWordsMustBeShortCleanWords()
        {
            Assert.IsTrue(TextSafety.IsAcceptableTeachWord("blork"));
            Assert.IsTrue(TextSafety.IsAcceptableTeachWord("glow cube"));
            Assert.IsTrue(TextSafety.IsAcceptableTeachWord("zap-stick"));
            Assert.IsFalse(TextSafety.IsAcceptableTeachWord("shit"));
            Assert.IsFalse(TextSafety.IsAcceptableTeachWord("<b>bold</b>"));
            Assert.IsFalse(TextSafety.IsAcceptableTeachWord("abcdefghijklmnopqrstuvwxyz"));
            Assert.IsFalse(TextSafety.IsAcceptableTeachWord("123"));
            Assert.IsFalse(TextSafety.IsAcceptableTeachWord(string.Empty));
        }

        [Test]
        public void CommandLineBaselineTurnsEveryFeatureOff()
        {
            var defaults = new FlagSet { flavour = true, taughtWordsSpeech = true, askWhenUnsure = true, bluffing = true, beCareful = true, voice = true };

            FlagSet baseline = FeatureFlags.FromCommandLine(new[] { "game", "-baseline" }, defaults);
            Assert.IsFalse(baseline.flavour || baseline.taughtWordsSpeech || baseline.askWhenUnsure ||
                           baseline.bluffing || baseline.beCareful || baseline.voice);

            FlagSet onlyFlavour = FeatureFlags.FromCommandLine(new[] { "game", "-baseline", "-flavour", "on" }, defaults);
            Assert.IsTrue(onlyFlavour.flavour);
            Assert.IsFalse(onlyFlavour.bluffing);

            FlagSet noFlavour = FeatureFlags.FromCommandLine(new[] { "game", "-flavour", "off", "-careproposer", "nn" }, defaults);
            Assert.IsFalse(noFlavour.flavour);
            Assert.IsTrue(noFlavour.bluffing);
            Assert.AreEqual(CareProposer.NearestNeighbour, noFlavour.careProposer);
        }
    }
}
