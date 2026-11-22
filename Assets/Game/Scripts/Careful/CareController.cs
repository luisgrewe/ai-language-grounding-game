using System;
using GroundingGame.Companion;
using GroundingGame.Persistence;
using GroundingGame.World;
using UnityEngine;

namespace GroundingGame.Careful
{
    /// <summary>
    /// Proposes how to handle a careful order. The model (or nearest neighbour) only suggests; the
    /// player confirms, and Unity validates the action against the fixed enum before the FSM runs it.
    /// </summary>
    public class CareController : MonoBehaviour
    {
        public CareMemory Memory { get; private set; } = new CareMemory();

        public HandlingAction? PendingAction { get; private set; }

        public CareProposal LastProposal { get; private set; }

        public event Action<CareProposal, CareSituation, Action<HandlingAction>> ProposalReady;

        public void ResetForShift()
        {
            PendingAction = null;
            LastProposal = null;
        }

        public bool NeedsCare(InteractableObject item)
        {
            return FeatureFlags.BeCareful && item != null &&
                   (item.IsFragile || item.IsHazard || item.IsAlive);
        }

        /// <summary>
        /// Asks for a handling choice before the alien starts walking with a fragile/hazard/alive item.
        /// Returns false when care is off or not needed (caller proceeds normally).
        /// </summary>
        public bool TryPropose(InteractableObject item, bool crowded, float patience, Action<HandlingAction> continueWith)
        {
            if (!NeedsCare(item) || continueWith == null)
            {
                return false;
            }

            CareSituation situation = CareSituation.From(item, crowded, patience);
            CareProposal proposal;
            switch (FeatureFlags.CareProposer)
            {
                case CareProposer.AlwaysAsk:
                    proposal = new CareProposal
                    {
                        action = HandlingAction.Normal,
                        rationale = "Always ask the player how to handle this.",
                        confidence = "low",
                        fromModel = false
                    };
                    break;
                case CareProposer.NearestNeighbour:
                    proposal = Memory.Nearest(situation);
                    break;
                default:
                    proposal = Memory.Nearest(situation);
                    if (proposal.action == HandlingAction.Normal)
                    {
                        proposal = CareMemory.DefaultFor(situation, true);
                    }

                    break;
            }

            if (!CareMemory.Applicable(proposal.action, situation))
            {
                proposal.action = HandlingAction.Slow;
                proposal.rationale = "Adjusted to an applicable action.";
            }

            LastProposal = proposal;
            if (ProposalReady != null)
            {
                ProposalReady(proposal, situation, action =>
                {
                    PendingAction = action;
                    continueWith(action);
                });
                return true;
            }

            PendingAction = proposal.action;
            continueWith(proposal.action);
            return true;
        }

        public void Remember(CareSituation situation, HandlingAction action, bool careful)
        {
            Memory.Add(new CareExample { situation = situation, action = action, careful = careful });
        }

        public void Apply(CompanionBrain alien, HandlingAction action)
        {
            if (alien == null)
            {
                return;
            }

            NavMeshTuning(alien, action);
        }

        private static void NavMeshTuning(CompanionBrain alien, HandlingAction action)
        {
            var agent = alien.GetComponent<UnityEngine.AI.NavMeshAgent>();
            if (agent == null)
            {
                return;
            }

            switch (action)
            {
                case HandlingAction.Slow:
                case HandlingAction.Cradle:
                    agent.speed = Mathf.Min(agent.speed, 1.6f);
                    break;
                case HandlingAction.AvoidCrowd:
                    agent.avoidancePriority = 20;
                    break;
                case HandlingAction.Refuse:
                    alien.SayInstruction("I will not carry that. Too risky.");
                    alien.ReturnToFollow();
                    break;
                default:
                    break;
            }
        }
    }
}
