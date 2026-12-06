using GroundingGame.Knowledge;
using GroundingGame.World;
using NUnit.Framework;

namespace GroundingGame.EditorTests
{
    public class KnowledgeBaseTests
    {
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
