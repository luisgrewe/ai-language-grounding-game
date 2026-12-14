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
        public void FeatureWordSetCoversOnlyColors()
        {
            CollectionAssert.AreEquivalent(new[] { "red", "blue", "yellow", "green", "purple" }, ShiftFeatures.Words);
            Assert.IsFalse(ShiftFeatures.IsFeatureWord("Large"));
            Assert.IsTrue(ShiftFeatures.IsFeatureWord(" red "));
            Assert.IsFalse(ShiftFeatures.IsFeatureWord("small"));
            Assert.IsTrue(ShiftFeatures.IsFeatureWord("BLUE"));
            Assert.IsFalse(ShiftFeatures.IsFeatureWord("lamp"));
            Assert.IsFalse(ShiftFeatures.IsFeatureWord(null));
        }

        [Test]
        public void ColorLessonsTransferToDifferentObjects()
        {
            var knowledge = new KnowledgeBase(1);
            foreach (string word in ShiftFeatures.Words)
            {
                var color = (ColorTag)System.Enum.Parse(typeof(ColorTag), word, true);
                var example = new ObjectDescriptor { color = color, shape = ShapeTag.Cylinder };
                var other = new ObjectDescriptor { color = color, shape = ShapeTag.Sphere };
                Assert.IsTrue(ShiftFeatures.Matches(word, example));
                knowledge.TeachFeature(word, "example", example, GeneralizationAxis.Color);
                var belief = knowledge.Find(word).hypothesis;
                Assert.IsTrue(ConceptMatcher.Matches(belief, "other", other));
                other.color = ColorTag.White;
                Assert.IsFalse(ConceptMatcher.Matches(belief, "other", other));
            }
        }

        [Test]
        public void FeatureWordsMapToTheirColorAxis()
        {
            GeneralizationAxis axis;

            Assert.IsTrue(ShiftFeatures.TryGetAxis("BLUE", out axis));
            Assert.AreEqual(GeneralizationAxis.Color, axis);
            Assert.IsFalse(ShiftFeatures.TryGetAxis("large", out axis));
            Assert.IsFalse(ShiftFeatures.TryGetAxis("lamp", out axis));
        }

        [Test]
        public void OnlyColorsHaveFeatureLabels()
        {
            Assert.AreEqual("color", ShiftFeatures.AxisLabel("blue"));
            Assert.AreEqual("word", ShiftFeatures.AxisLabel("small"));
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
            Assert.IsFalse(TeachingPhraseInterpreter.TryParse(
                "{\"feature_word\":\"small\"}",
                "This is a small object.",
                smallItem,
                out word,
                out axis,
                out reason));

            Assert.IsFalse(TeachingPhraseInterpreter.TryParse(
                "{\"feature_word\":\"blue\"}",
                "That is red and blue.",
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
        public void FeatureConceptUsesSetOrColourAxisOnFeatureShift()
        {
            var sizeEntry = Entry("blorp", GeneralizationAxis.Size);
            var objectEntry = Entry("lamp", GeneralizationAxis.Exact);

            Assert.IsFalse(ShiftFeatures.IsFeatureConcept("large", null, true));
            Assert.IsFalse(ShiftFeatures.IsFeatureConcept("blorp", sizeEntry, true));
            Assert.IsFalse(ShiftFeatures.IsFeatureConcept("blorp", sizeEntry, false));
            Assert.IsFalse(ShiftFeatures.IsFeatureConcept("lamp", objectEntry, true));
        }

        [Test]
        public void ObjectListExcludesFeatureWords()
        {
            var knowledge = new KnowledgeBase(1);
            knowledge.Teach("lamp", "lamp_1", new ObjectDescriptor(ColorTag.Yellow, ShapeTag.Cylinder, SizeTag.Medium, CategoryTag.None, 0.5f));
            knowledge.Teach("blue", "crate_blue", new ObjectDescriptor(ColorTag.Blue, ShapeTag.Capsule, SizeTag.Large, CategoryTag.None, 0.5f));
            knowledge.StageBelief("lamp", GeneralizationAxis.Exact, true);
            knowledge.StageBelief("blue", GeneralizationAxis.Color, true);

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

            CollectionAssert.Contains(features, "blue");
            CollectionAssert.Contains(objects, "lamp");
            CollectionAssert.DoesNotContain(objects, "blue");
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
                Assert.IsFalse(order.IsSatisfiedBy(item));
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

        [Test]
        public void CombinedLessonReusesEarlierWordsAndSurvivesReload()
        {
            var memory = new KnowledgeBase(6);
            var red = new ObjectDescriptor(ColorTag.Red, ShapeTag.Cube, SizeTag.Medium, CategoryTag.Container, 0f);
            var blue = new ObjectDescriptor(ColorTag.Blue, ShapeTag.Cube, SizeTag.Medium, CategoryTag.Container, 0f);
            memory.Teach("crate", "crate_blue", blue);
            memory.StageBelief("crate", GeneralizationAxis.Exact, true);
            memory.RecordTest("crate", true);
            memory.TeachFeature("blue", "crate_blue", blue, GeneralizationAxis.Color);

            Assert.IsTrue(ShiftFeatures.TryLesson("This is a RED crate.", red, out var color, out var noun, out _));
            Assert.AreEqual("red", color);
            Assert.AreEqual("crate", noun);
            memory.TeachFeature(color, "crate_red", red, GeneralizationAxis.Color);
            memory.TeachObject(noun, "crate_red", red);
            var restored = new KnowledgeBase(7);
            restored.Import(memory.Export());
            Assert.AreEqual(3, restored.Count);
            Assert.IsTrue(restored.KnowsColor("blue"));
            Assert.IsTrue(restored.KnowsColor("red"));
            Assert.AreEqual(1, restored.Find("crate").timesCorrect);
            var belief = restored.Find("crate").hypothesis;
            Assert.IsTrue(ConceptMatcher.Matches(belief, "crate_blue", blue));
            Assert.IsTrue(ConceptMatcher.Matches(belief, "crate_red", red));
            Assert.IsTrue(ConceptMatcher.Matches(belief, "another_crate", blue));
            blue.category = CategoryTag.Tool;
            Assert.IsFalse(ConceptMatcher.Matches(belief, "wrench", blue));
        }

        [Test]
        public void RejectWrongOrConflictingColorsBeforeTeaching()
        {
            var green = new ObjectDescriptor { color = ColorTag.Green };
            Assert.IsFalse(ShiftFeatures.TryLesson("red berry", green, out _, out _, out _));
            Assert.IsFalse(ShiftFeatures.TryLesson("green yellow berry", green, out _, out _, out _));
            Assert.IsTrue(ShiftFeatures.TryLesson("green berry", green, out _, out _, out _));
        }

        [Test]
        public void SavedColorAndNounResolveTogetherAgainstDecoys()
        {
            var shelf = new UnityEngine.GameObject("Test shelf");
            var items = new System.Collections.Generic.List<InteractableObject>();
            InteractableObject Stock(string id, ColorTag color, ShapeTag shape, CategoryTag category)
            {
                var go = new UnityEngine.GameObject(id);
                go.transform.SetParent(shelf.transform);
                go.AddComponent<Carryable>();
                var item = go.AddComponent<InteractableObject>();
                item.Configure(id, id, new ObjectDescriptor(color, shape, SizeTag.Medium, category, 0f), null, HazardTags.None, null);
                // Edit Mode does not run MonoBehaviour.Awake for these temporary objects.
                typeof(InteractableObject).GetMethod("Awake", System.Reflection.BindingFlags.Instance |
                    System.Reflection.BindingFlags.NonPublic).Invoke(item, null);
                WorldRegistry.Register(item);
                items.Add(item);
                return item;
            }

            try
            {
                var plant = Stock("plant", ColorTag.Green, ShapeTag.Cylinder, CategoryTag.Decor);
                var yellow = Stock("berry_yellow", ColorTag.Yellow, ShapeTag.Sphere, CategoryTag.Produce);
                var green = Stock("berry_green", ColorTag.Green, ShapeTag.Sphere, CategoryTag.Produce);
                var memory = new KnowledgeBase(1);
                memory.TeachFeature("green", plant.ObjectId, plant.Descriptor, GeneralizationAxis.Color);
                memory.TeachObject("berry", yellow.ObjectId, yellow.Descriptor);
                var profile = new Persistence.PlayerProfile { vocabulary = memory.Export(), shiftNumber = 4 };
                var saved = UnityEngine.JsonUtility.ToJson(profile);
                var restored = new KnowledgeBase(2);
                restored.Import(UnityEngine.JsonUtility.FromJson<Persistence.PlayerProfile>(saved).vocabulary);
                Assert.IsTrue(restored.KnowsColor("GREEN"));
                var resolver = new Companion.GuessResolver(restored);
                Assert.AreEqual(green, resolver.Resolve("berry", UnityEngine.Vector3.zero, "GREEN").target);
                Assert.IsNull(resolver.Resolve("berry", UnityEngine.Vector3.zero, "purple").target);
            }
            finally
            {
                foreach (var item in items) WorldRegistry.Unregister(item);
                UnityEngine.Object.DestroyImmediate(shelf);
            }
        }

        [Test]
        public void AuthoredOrdersRequireBothPartsAndIncludeTwoCareRounds()
        {
            var item = new UnityEngine.GameObject("sample");
            try
            {
                var stock = item.AddComponent<InteractableObject>();
                var shift = UnityEditor.AssetDatabase.LoadAssetAtPath<ShiftDefinition>("Assets/Game/Data/Shift_03.asset");
                Assert.AreEqual(5, shift.orderPool.Count);
                var order = shift.orderPool.Find(o => o.RequestLabel == "green berry");
                Assert.IsNotNull(order);
                var descriptor = new ObjectDescriptor { color = ColorTag.Green };
                stock.Configure("plant", "plant", descriptor, null, HazardTags.None, null);
                Assert.IsFalse(order.IsSatisfiedBy(stock));
                stock.Configure("berry_green", "berry", descriptor, null, HazardTags.None, null);
                Assert.IsTrue(order.IsSatisfiedBy(stock));
                stock.Configure("berry_yellow", "berry", new ObjectDescriptor { color = ColorTag.Yellow }, null, HazardTags.None, null);
                Assert.IsFalse(order.IsSatisfiedBy(stock));

                var rush = UnityEditor.AssetDatabase.LoadAssetAtPath<ShiftDefinition>("Assets/Game/Data/Shift_04.asset");
                Assert.AreEqual(3, rush.maxSimultaneousCustomers);
                Assert.AreEqual(rush.orderPool[0].requestedWord, rush.orderPool[1].requestedWord);
                Assert.AreNotEqual(rush.orderPool[0].requiredColor, rush.orderPool[1].requiredColor);

                var care = UnityEditor.AssetDatabase.LoadAssetAtPath<ShiftDefinition>("Assets/Game/Data/Shift_05.asset");
                CollectionAssert.AreEquivalent(new[] { "flask", "cell", "critter" }, care.orderPool.ConvertAll(o => o.requestedWord));
                Assert.AreEqual(2 * care.orderPool.Count, care.customerCount);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(item);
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
