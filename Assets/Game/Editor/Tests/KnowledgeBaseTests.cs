using GroundingGame.Knowledge;
using GroundingGame.World;
using NUnit.Framework;

namespace GroundingGame.EditorTests
{
    public class KnowledgeBaseTests
    {
        [Test]
        public void OldSizeRulesAreRetiredWithoutLosingObjectNames()
        {
            var knowledge = new KnowledgeBase(1);
            var item = new ObjectDescriptor { size = SizeTag.Small };
            Assert.IsEmpty(ConceptMatcher.SharedAxes(item, new ObjectDescriptor { size = SizeTag.Small }));
            foreach (string word in new[] { "small", "mip" })
            {
                knowledge.Teach(word, "sample", item);
                knowledge.StageBelief(word, GeneralizationAxis.Size, true);
            }

            var restored = new KnowledgeBase(2);
            restored.Import(knowledge.Export());
            Assert.IsFalse(restored.Knows("small"));
            Assert.AreEqual(GeneralizationAxis.Exact, restored.Find("mip").hypothesis.axis);
        }

        [Test]
        public void AConfirmedColorLessonRepairsAnOldNameAndSurvivesReload()
        {
            var knowledge = new KnowledgeBase(1);
            var red = new ObjectDescriptor { color = ColorTag.Red };
            var blue = new ObjectDescriptor { color = ColorTag.Blue };
            knowledge.Teach("blue", "red_box", red);
            knowledge.RejectExample("blue", "blue_lamp");
            knowledge.TeachFeature("blue", "blue_lamp", blue, GeneralizationAxis.Color);

            var restored = new KnowledgeBase(2);
            restored.Import(knowledge.Export());
            var belief = restored.Find("blue").hypothesis;
            Assert.IsTrue(ConceptMatcher.Matches(belief, "blue_lamp", blue));
            Assert.IsTrue(ConceptMatcher.Matches(belief, "unseen_blue_box", blue));
            Assert.IsFalse(ConceptMatcher.Matches(belief, "red_box", red));
        }

        [Test]
        public void CorrectingBackToARejectedExampleMakesItUsableAgain()
        {
            var knowledge = new KnowledgeBase(8);
            var descriptor = new ObjectDescriptor { color = ColorTag.Blue };
            knowledge.Teach("mip", "box", descriptor);
            knowledge.RejectExample("mip", "box");
            var correction = knowledge.Correct("mip", "lamp", "box", descriptor);
            Assert.IsTrue(ConceptMatcher.Matches(correction.entry.hypothesis, "box", descriptor));
            Assert.IsFalse(ConceptMatcher.Matches(correction.entry.hypothesis, "lamp", descriptor));
        }

        [Test]
        public void TeachingAnotherBerryAfterExactCorrectionKeepsBothBerriesAndExcludesRoundDecoys()
        {
            var knowledge = new KnowledgeBase(1);
            var yellowBerry = new ObjectDescriptor(
                ColorTag.Yellow, ShapeTag.Sphere, SizeTag.Small, CategoryTag.Produce, 0.34f);
            var greenBerry = new ObjectDescriptor(
                ColorTag.Green, ShapeTag.Sphere, SizeTag.Small, CategoryTag.Produce, 0.34f);
            var lamp = new ObjectDescriptor(
                ColorTag.White, ShapeTag.Sphere, SizeTag.Small, CategoryTag.Decor, 0.74f);

            knowledge.Teach("berry", "berry_yellow", yellowBerry);
            Assert.IsNotNull(knowledge.Correct("berry", "other_decoy", "berry_yellow", yellowBerry));
            knowledge.StageBelief("berry", GeneralizationAxis.Exact, true);

            Assert.AreEqual(TeachOutcome.HypothesisNarrowed,
                knowledge.Teach("berry", "berry_green", greenBerry).outcome);

            ConceptHypothesis hypothesis = knowledge.Find("berry").hypothesis;
            Assert.AreEqual(GeneralizationAxis.Exact, hypothesis.axis);
            Assert.IsTrue(hypothesis.axisLocked);
            Assert.IsTrue(ConceptMatcher.Matches(hypothesis, "berry_yellow", yellowBerry));
            Assert.IsTrue(ConceptMatcher.Matches(hypothesis, "berry_green", greenBerry));
            Assert.IsFalse(ConceptMatcher.Matches(hypothesis, "lamp", lamp));
        }
    }
}
