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

        private bool tuned;
        private float cruiseSpeed = -1f;

        public event Action<CareProposal, CareSituation, Action<HandlingAction>> ProposalReady;

        public void ResetForShift()
        {
            PendingAction = null;
            LastProposal = null;
        }

        public bool NeedsCare(InteractableObject item)
        {
            return FeatureFlags.BeCareful && item != null &&
                   (item.IsFragile || item.IsAlive);
        }

        /// <summary>
        /// Asks for a handling choice before the alien starts walking with a fragile or living item.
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

            var agent = alien.GetComponent<UnityEngine.AI.NavMeshAgent>();
            if (agent == null)
            {
                return;
            }

            CaptureCruise(agent);

            switch (action)
            {
                case HandlingAction.Slow:
                case HandlingAction.Cradle:
                    agent.speed = Mathf.Min(cruiseSpeed, 1.6f);
                    break;
                case HandlingAction.Refuse:
                    RestoreCruise(agent);
                    alien.SayInstruction("I will not carry that. Too risky.");
                    alien.ReturnToFollow();
                    break;
                default:
                    RestoreCruise(agent);
                    break;
            }
        }

        /// <summary>Puts walk speed back to what it was before this carry.</summary>
        public void Release(CompanionBrain alien)
        {
            if (alien == null || !tuned)
            {
                return;
            }

            var agent = alien.GetComponent<UnityEngine.AI.NavMeshAgent>();
            RestoreCruise(agent);
        }

        private void CaptureCruise(UnityEngine.AI.NavMeshAgent agent)
        {
            if (tuned || agent == null)
            {
                return;
            }

            cruiseSpeed = agent.speed;
            tuned = true;
        }

        private void RestoreCruise(UnityEngine.AI.NavMeshAgent agent)
        {
            if (!tuned)
            {
                return;
            }

            if (agent != null && cruiseSpeed >= 0f)
            {
                agent.speed = cruiseSpeed;
            }

            tuned = false;
            cruiseSpeed = -1f;
        }
    }
}
