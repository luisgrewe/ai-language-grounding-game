using GroundingGame.Companion;
using GroundingGame.Knowledge;
using GroundingGame.World;
using NUnit.Framework;

namespace GroundingGame.EditorTests
{
    public class GuessEvidenceTests
    {
        private static GuessEvidence Evidence(GuessKind kind)
        {
            var evidence = new GuessEvidence
            {
                askedWord = "blork",
                kind = kind,
                viaWord = "blorp",
                item = new ObjectDescriptor(ColorTag.Blue, ShapeTag.Cube, SizeTag.Large, CategoryTag.Container, 0.3f),
                itemPhrase = "large blue cube",
                axis = GeneralizationAxis.Color,
                axisValue = "blue",
                anchorPhrase = "small blue ball",
                matching = 3
            };

            evidence.featureWords.Add("Blue");
            evidence.featureWords.Add("Large");
            evidence.featureWords.Add("Small");
            return evidence;
        }

        [Test]
        public void PhraseUsesFeaturesNotNames()
        {
            Assert.AreEqual("small purple capsule",
                GuessEvidence.Phrase(new ObjectDescriptor(ColorTag.Purple, ShapeTag.Capsule, SizeTag.Small, CategoryTag.Machinery, 0.5f)));
            Assert.AreEqual("green creature",
                GuessEvidence.Phrase(new ObjectDescriptor(ColorTag.Green, ShapeTag.None, SizeTag.Medium, CategoryTag.Livestock, 0.5f)));
            Assert.AreEqual("thing", GuessEvidence.Phrase(null));
        }

        [Test]
        public void TemplatesStateTheRuleThatWasApplied()
        {
            string exact = Evidence(GuessKind.ExactMapping).Template();
            StringAssert.Contains("small blue ball", exact);
            StringAssert.Contains("anything blue", exact);
            StringAssert.Contains("large blue cube", exact);

            StringAssert.Contains("3 things", Evidence(GuessKind.Overgeneralized).Template());
            StringAssert.Contains("\"blorp\"", Evidence(GuessKind.PhoneticNeighbour).Template());
            StringAssert.Contains("none is left", Evidence(GuessKind.MappingUnavailable).Template());
            StringAssert.Contains("do not know", Evidence(GuessKind.Salience).Template());
        }

        [Test]
        public void TemplatesMentionACounterexample()
        {
            GuessEvidence evidence = Evidence(GuessKind.Overgeneralized);
            evidence.counterexamples.Add("red cube");
            StringAssert.Contains("Not the red cube", evidence.Template());
            StringAssert.Contains("is NOT \"blork\"", evidence.Facts());
        }

        [Test]
        public void AnyTargetIsExplainedPlainly()
        {
            GuessEvidence evidence = Evidence(GuessKind.Salience);
            evidence.anyTarget = true;
            evidence.askedWord = null;
            StringAssert.StartsWith("You said anything", evidence.Template());
        }

        [Test]
        public void ShapeRulesReadNaturally()
        {
            GuessEvidence evidence = Evidence(GuessKind.ExactMapping);
            evidence.axis = GeneralizationAxis.Shape;
            evidence.axisValue = "cube";
            Assert.AreEqual("anything cube-shaped", evidence.RuleText);

            evidence.axis = GeneralizationAxis.Exact;
            Assert.AreEqual("only that exact small blue ball", evidence.RuleText);
        }

        [Test]
        public void InventedFeaturesAreCaught()
        {
            GuessEvidence evidence = Evidence(GuessKind.ExactMapping);
            Assert.IsNull(evidence.FirstInventedFeature("Blork is blue, and this large thing is blue."));
            Assert.AreEqual("red", evidence.FirstInventedFeature("I took the red one because blork."));
            Assert.AreEqual("medium", evidence.FirstInventedFeature("A medium blork."));
            Assert.IsNull(evidence.FirstInventedFeature("Bluest of reddish things."), "only whole words count");
        }
    }
}
