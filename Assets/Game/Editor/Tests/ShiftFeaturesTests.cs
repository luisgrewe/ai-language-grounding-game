using GroundingGame.Knowledge;
using GroundingGame.Stall;
using GroundingGame.Teaching;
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
        public void SelectorRoutesColorAndSizeWordsToTheirOwnColumns()
        {
            Assert.AreEqual("color", ShiftFeatures.AxisLabel("blue"));
            Assert.AreEqual("size", ShiftFeatures.AxisLabel("small"));
            Assert.AreEqual("blue", ShiftFeatures.TargetWordForSelection(null, "BLUE"));
            Assert.AreEqual("small", ShiftFeatures.TargetWordForSelection("SMALL", "BLUE"));
        }

        [Test]
        public void TeachingPhraseExtractsAndGroundsOneFeature()
        {
            var blueCube = new ObjectDescriptor(ColorTag.Blue, ShapeTag.Cube, SizeTag.Medium, CategoryTag.None, 0.5f);
            string word;
            string reason;
            GeneralizationAxis axis;

            Assert.IsTrue(TeachingPhraseInterpreter.TryParse(
                "{\"feature_word\":\"blue\"}",
                "This is a nice blue crate.",
                blueCube,
                out word,
                out axis,
                out reason));
            Assert.AreEqual("blue", word);
            Assert.AreEqual(GeneralizationAxis.Color, axis);

            var smallItem = new ObjectDescriptor(ColorTag.Red, ShapeTag.Capsule, SizeTag.Small, CategoryTag.None, 0.5f);
            Assert.IsTrue(TeachingPhraseInterpreter.TryParse(
                "{\"feature_word\":\"small\"}",
                "This is a small object.",
                smallItem,
                out word,
                out axis,
                out reason));
            Assert.AreEqual("small", word);
            Assert.AreEqual(GeneralizationAxis.Size, axis);

            Assert.IsFalse(TeachingPhraseInterpreter.TryParse(
                "{\"feature_word\":\"blue\"}",
                "That is red and small.",
                blueCube,
                out word,
                out axis,
                out reason));
            StringAssert.Contains("one color", reason);
        }

        [Test]
        public void TeachingPhraseRejectsFeatureThatDoesNotMatchThePointedItem()
        {
            var redCube = new ObjectDescriptor(ColorTag.Red, ShapeTag.Cube, SizeTag.Medium, CategoryTag.None, 0.5f);
            string word;
            string reason;
            GeneralizationAxis axis;

            Assert.IsFalse(TeachingPhraseInterpreter.TryParse(
                "{\"feature_word\":\"blue\"}",
                "That is a blue object.",
                redCube,
                out word,
                out axis,
                out reason));
            StringAssert.Contains("doesn't match", reason);
            Assert.IsFalse(TeachingPhraseInterpreter.TryParse("{\"feature_word\":\"red\"}",
                "This is not red.", redCube, out word, out axis, out reason));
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

        [Test]
        public void AFeatureOrderAcceptsAnotherMatchingExampleButANounStillNeedsItsObject()
        {
            var order = UnityEngine.ScriptableObject.CreateInstance<OrderDefinition>();
            var shelf = new UnityEngine.GameObject("Alternative example");
            try
            {
                var item = shelf.AddComponent<InteractableObject>();
                item.Configure("sample", "sample", new ObjectDescriptor(ColorTag.Blue, ShapeTag.Sphere,
                    SizeTag.Small, CategoryTag.Produce, 0f), null, HazardTags.None, null);
                order.acceptableObjectIds = new[] { "crate_blue" };
                order.requestedWord = "blue";
                Assert.IsTrue(order.IsSatisfiedBy(item));
                order.requestedWord = "small";
                Assert.IsTrue(order.IsSatisfiedBy(item));
                order.requestedWord = "large";
                Assert.IsFalse(order.IsSatisfiedBy(item));
                order.requestedWord = "crate";
                Assert.IsFalse(order.IsSatisfiedBy(item));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(shelf);
                UnityEngine.Object.DestroyImmediate(order);
            }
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
