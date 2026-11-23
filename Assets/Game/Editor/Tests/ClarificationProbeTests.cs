using GroundingGame.Companion;
using GroundingGame.Knowledge;
using GroundingGame.World;
using NUnit.Framework;

namespace GroundingGame.EditorTests
{
    public class ClarificationProbeTests
    {
        [Test]
        public void ShouldAskOnlyOnShiftTwo()
        {
            VocabularyEntry entry = UnlockedColourEntry();

            Assert.IsFalse(ClarificationProbe.ShouldAsk(entry, 1));
            Assert.IsTrue(ClarificationProbe.ShouldAsk(entry, 2));
            Assert.IsFalse(ClarificationProbe.ShouldAsk(entry, 3));
            Assert.IsFalse(ClarificationProbe.ShouldAsk(null, 2));
        }

        [Test]
        public void BuildReturnsNullOutsideShiftTwo()
        {
            VocabularyEntry entry = UnlockedColourEntry();

            Assert.IsNull(ClarificationProbe.Build(entry, _ => { }, 3));
            Assert.IsNotNull(ClarificationProbe.Build(entry, _ => { }, 2));
        }

        private static VocabularyEntry UnlockedColourEntry()
        {
            return new VocabularyEntry
            {
                hypothesis = new ConceptHypothesis
                {
                    word = "zib",
                    axis = GeneralizationAxis.Color,
                    axisLocked = false,
                    anchorDescriptor = new ObjectDescriptor(
                        ColorTag.Red, ShapeTag.Cube, SizeTag.Medium, CategoryTag.None, 0.5f)
                }
            };
        }
    }
}
