using System;
using System.Collections.Generic;
using GroundingGame.World;

namespace GroundingGame.Careful
{
    /// <summary>How a careful order may be carried out. Unity only ever executes these.</summary>
    public enum HandlingAction
    {
        Normal = 0,
        Slow = 1,
        Cradle = 2,
        AvoidCrowd = 3,
        Refuse = 4
    }

    [Serializable]
    public class CareSituation
    {
        public HazardTags hazards;
        public SizeTag size = SizeTag.Medium;
        public bool crowded;
        public float patience = 1f;

        public static CareSituation From(InteractableObject item, bool crowded, float patience)
        {
            return new CareSituation
            {
                hazards = item != null ? item.Hazards : HazardTags.None,
                size = item != null && item.Descriptor != null ? item.Descriptor.size : SizeTag.Medium,
                crowded = crowded,
                patience = patience
            };
        }

        public int Overlap(CareSituation other)
        {
            if (other == null)
            {
                return 0;
            }

            int score = 0;
            if ((hazards & other.hazards) != 0)
            {
                score += 3;
            }

            if (size == other.size)
            {
                score += 1;
            }

            if (crowded == other.crowded)
            {
                score += 1;
            }

            return score;
        }
    }

    [Serializable]
    public class CareExample
    {
        public CareSituation situation = new CareSituation();
        public HandlingAction action;
        public bool careful = true;
    }

    public class CareProposal
    {
        public HandlingAction action;
        public string rationale;
        public string confidence;
        public bool fromModel;
    }

    /// <summary>Examples the player tagged after deliveries; nearest-neighbour reads from these.</summary>
    public class CareMemory
    {
        private readonly List<CareExample> examples = new List<CareExample>();

        public IReadOnlyList<CareExample> Examples { get { return examples; } }

        public void Clear()
        {
            examples.Clear();
        }

        public void Add(CareExample example)
        {
            if (example != null)
            {
                examples.Add(example);
            }
        }

        public CareProposal Nearest(CareSituation situation)
        {
            CareExample best = null;
            int bestScore = -1;
            for (int i = 0; i < examples.Count; i++)
            {
                CareExample example = examples[i];
                if (example == null || !example.careful)
                {
                    continue;
                }

                int score = example.situation.Overlap(situation);
                if (score > bestScore)
                {
                    bestScore = score;
                    best = example;
                }
            }

            if (best == null)
            {
                return DefaultFor(situation, false);
            }

            return new CareProposal
            {
                action = best.action,
                rationale = "Closest taught example matched on " + bestScore + " features.",
                confidence = bestScore >= 3 ? "high" : bestScore >= 1 ? "medium" : "low",
                fromModel = false
            };
        }

        public static CareProposal DefaultFor(CareSituation situation, bool fromModel)
        {
            HandlingAction action = HandlingAction.Normal;
            if (situation != null)
            {
                if ((situation.hazards & HazardTags.Fragile) != 0)
                {
                    action = situation.size == SizeTag.Large ? HandlingAction.Slow : HandlingAction.Cradle;
                }
                else if ((situation.hazards & HazardTags.Alive) != 0)
                {
                    action = HandlingAction.Slow;
                }
                else if ((situation.hazards & HazardTags.Hazard) != 0)
                {
                    action = HandlingAction.AvoidCrowd;
                }
            }

            return new CareProposal
            {
                action = action,
                rationale = "Default rule from the item's hazard tags.",
                confidence = "medium",
                fromModel = fromModel
            };
        }

        public static bool Applicable(HandlingAction action, CareSituation situation)
        {
            if (situation == null)
            {
                return action == HandlingAction.Normal;
            }

            if (action == HandlingAction.Cradle && situation.size == SizeTag.Large)
            {
                return false;
            }

            return true;
        }
    }
}
