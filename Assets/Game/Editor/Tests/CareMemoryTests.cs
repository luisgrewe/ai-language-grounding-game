using GroundingGame.Careful;
using GroundingGame.World;
using NUnit.Framework;

namespace GroundingGame.EditorTests
{
    public class CareMemoryTests
    {
        [Test]
        public void ModelCareMustBeNamedAndApplicableAndFallbackIsNotModelGenerated()
        {
            var situation = new CareSituation { hazards = HazardTags.Fragile };
            var valid = CareController.ReadModelChoice("{\"action\":\"Slow\",\"confidence\":\"high\"}", situation);
            Assert.IsTrue(valid.fromModel);
            Assert.AreEqual(HandlingAction.Slow, valid.action);
            Assert.IsNotNull(CareController.ReadModelChoice("{\"action\":\"Cradle\",\"confidence\":\"high\"}", situation));
            Assert.IsNull(CareController.ReadModelChoice("{\"action\":\"2\",\"confidence\":\"high\"}", situation));
            Assert.IsNull(CareController.ReadModelChoice("not json", situation));
            Assert.IsFalse(new CareMemory().Nearest(situation).fromModel);
        }

        [Test]
        public void NearestNeighbourPrefersMatchingHazards()
        {
            var memory = new CareMemory();
            memory.Add(new CareExample
            {
                situation = new CareSituation { hazards = HazardTags.Fragile },
                action = HandlingAction.Cradle,
                careful = true
            });
            memory.Add(new CareExample
            {
                situation = new CareSituation { hazards = HazardTags.Alive },
                action = HandlingAction.Slow,
                careful = true
            });

            CareProposal proposal = memory.Nearest(new CareSituation { hazards = HazardTags.Fragile });
            Assert.AreEqual(HandlingAction.Cradle, proposal.action);
        }

        [Test]
        public void LatestChoiceWinsWithoutOverridingAnotherHazard()
        {
            var memory = new CareMemory();
            var fragile = new CareSituation { hazards = HazardTags.Fragile };
            memory.Add(new CareExample { situation = fragile, action = HandlingAction.Slow });
            memory.Add(new CareExample { situation = fragile, action = HandlingAction.Cradle });
            Assert.AreEqual(HandlingAction.Cradle, memory.Nearest(fragile).action);
            Assert.IsTrue(memory.Nearest(fragile).fromMemory);
            var living = memory.Nearest(new CareSituation { hazards = HazardTags.Alive });
            Assert.IsFalse(living.fromMemory);
            Assert.AreEqual(HandlingAction.Slow, living.action);
        }

        [Test]
        public void FragileItemsCanBeCradled()
        {
            Assert.IsTrue(CareMemory.Applicable(
                HandlingAction.Cradle,
                new CareSituation { hazards = HazardTags.Fragile }));
            Assert.IsTrue(CareMemory.Applicable(
                HandlingAction.Slow,
                new CareSituation { hazards = HazardTags.Fragile }));
        }
    }
}
