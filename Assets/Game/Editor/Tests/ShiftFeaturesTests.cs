using GroundingGame.Knowledge;
using GroundingGame.Stall;
using GroundingGame.World;
using NUnit.Framework;

namespace GroundingGame.EditorTests
{
    public class ShiftFeaturesTests
    {
        [Test]
        public void FeatureShiftIsOnlyShiftTwo()
        {
            var shift1 = ScriptableObjectShift(1);
            var shift2 = ScriptableObjectShift(2);
            Assert.IsFalse(ShiftFeatures.IsFeatureShift(shift1));
            Assert.IsTrue(ShiftFeatures.IsFeatureShift(shift2));
            Assert.IsFalse(ShiftFeatures.IsFeatureShift(null));
        }

        [Test]
        public void FeatureWordSetCoversColourAndSize()
        {
            Assert.IsTrue(ShiftFeatures.IsFeatureWord("Large"));
            Assert.IsTrue(ShiftFeatures.IsFeatureWord(" red "));
            Assert.IsTrue(ShiftFeatures.IsFeatureWord("small"));
            Assert.IsTrue(ShiftFeatures.IsFeatureWord("BLUE"));
            Assert.IsFalse(ShiftFeatures.IsFeatureWord("lamp"));
            Assert.IsFalse(ShiftFeatures.IsFeatureWord(null));
        }

        [Test]
        public void FeatureWordsMapToTheirColorOrSizeAxis()
        {
            GeneralizationAxis axis;

            Assert.IsTrue(ShiftFeatures.TryGetAxis("BLUE", out axis));
            Assert.AreEqual(GeneralizationAxis.Color, axis);
            Assert.IsTrue(ShiftFeatures.TryGetAxis("large", out axis));
            Assert.AreEqual(GeneralizationAxis.Size, axis);
            Assert.IsFalse(ShiftFeatures.TryGetAxis("lamp", out axis));
        }

        [Test]
        public void FeatureConceptUsesSetOrColourSizeAxisOnFeatureShift()
        {
            var sizeEntry = Entry("blorp", GeneralizationAxis.Size);
            var objectEntry = Entry("lamp", GeneralizationAxis.Exact);

            Assert.IsTrue(ShiftFeatures.IsFeatureConcept("large", null, true));
            Assert.IsTrue(ShiftFeatures.IsFeatureConcept("blorp", sizeEntry, true));
            Assert.IsFalse(ShiftFeatures.IsFeatureConcept("blorp", sizeEntry, false));
            Assert.IsFalse(ShiftFeatures.IsFeatureConcept("lamp", objectEntry, true));
        }

        [Test]
        public void ObjectListExcludesFeatureWords()
        {
            var knowledge = new KnowledgeBase(1);
            knowledge.Teach("lamp", "lamp_1", new ObjectDescriptor(ColorTag.Yellow, ShapeTag.Cylinder, SizeTag.Medium, CategoryTag.None, 0.5f));
            knowledge.Teach("large", "shard_large", new ObjectDescriptor(ColorTag.Purple, ShapeTag.Capsule, SizeTag.Large, CategoryTag.None, 0.5f));
            knowledge.StageBelief("lamp", GeneralizationAxis.Exact, true);
            knowledge.StageBelief("large", GeneralizationAxis.Size, true);

            var objects = new System.Collections.Generic.List<string>();
            var features = new System.Collections.Generic.List<string>();
            foreach (VocabularyEntry entry in knowledge.Entries)
            {
                if (ShiftFeatures.IsFeatureConcept(entry.Word, entry, true))
                {
                    features.Add(entry.Word);
                }
                else
                {
                    objects.Add(entry.Word);
                }
            }

            CollectionAssert.Contains(features, "large");
            CollectionAssert.Contains(objects, "lamp");
            CollectionAssert.DoesNotContain(objects, "large");
            CollectionAssert.DoesNotContain(features, "lamp");
        }

        private static ShiftDefinition ScriptableObjectShift(int number)
        {
            var shift = UnityEngine.ScriptableObject.CreateInstance<ShiftDefinition>();
            shift.shiftNumber = number;
            return shift;
        }

        private static VocabularyEntry Entry(string word, GeneralizationAxis axis)
        {
            return new VocabularyEntry
            {
                hypothesis = new ConceptHypothesis
                {
                    word = word,
                    axis = axis,
                    anchorDescriptor = new ObjectDescriptor()
                }
            };
        }
    }
}
