using GroundingGame.Careful;
using GroundingGame.World;
using NUnit.Framework;

namespace GroundingGame.EditorTests
{
    public class CareMemoryTests
    {
        [Test]
        public void NearestNeighbourPrefersMatchingHazards()
        {
            var memory = new CareMemory();
            memory.Add(new CareExample
            {
                situation = new CareSituation { hazards = HazardTags.Fragile, size = SizeTag.Small },
                action = HandlingAction.Cradle,
                careful = true
            });
            memory.Add(new CareExample
            {
                situation = new CareSituation { hazards = HazardTags.Alive, size = SizeTag.Medium },
                action = HandlingAction.Slow,
                careful = true
            });

            CareProposal proposal = memory.Nearest(new CareSituation { hazards = HazardTags.Fragile, size = SizeTag.Small });
            Assert.AreEqual(HandlingAction.Cradle, proposal.action);
        }

        [Test]
        public void CradleRejectedForLargeItems()
        {
            Assert.IsFalse(CareMemory.Applicable(
                HandlingAction.Cradle,
                new CareSituation { hazards = HazardTags.Fragile, size = SizeTag.Large }));
            Assert.IsTrue(CareMemory.Applicable(
                HandlingAction.Slow,
                new CareSituation { hazards = HazardTags.Fragile, size = SizeTag.Large }));
        }
    }
}
