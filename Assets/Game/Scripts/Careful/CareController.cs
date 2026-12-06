using System;
using System.Collections.Generic;
using GroundingGame.Companion;
using GroundingGame.Language;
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
        private LlmHandle request;
        private int requestVersion;
        public OllamaService Backend { private get; set; }
        public bool IsThinking => request != null && !request.Finished;

        public event Action<CareProposal, CareSituation, Action<HandlingAction>> ProposalReady;
        public event Action ProposalClosed;

        [Serializable]
        private class ModelChoice
        {
            public string action;
            public string confidence;
        }

        private const string Schema = "{\"type\":\"object\",\"properties\":{\"action\":{\"type\":\"string\",\"enum\":[\"Normal\",\"Slow\",\"Cradle\",\"Refuse\"]},\"confidence\":{\"type\":\"string\",\"enum\":[\"low\",\"medium\",\"high\"]}},\"required\":[\"action\",\"confidence\"]}";

        public void ResetForShift()
        {
            CancelRequest();
            PendingAction = null;
            LastProposal = null;
        }

        public bool NeedsCare(InteractableObject item)
        {
            return FeatureFlags.BeCareful && item != null &&
                   (item.IsFragile || item.IsAlive || item.IsHazard);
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
            CareProposal proposal = Memory.Nearest(situation);
            if (FeatureFlags.CareProposer == CareProposer.Llm)
            {
                if (Backend != null && Backend.IsReady)
                {
                    int version = ++requestVersion;
                    string facts = "Tags: " + situation.hazards + "; size: " + situation.size +
                        "; crowded: " + crowded + "; customer patience: " + Mathf.RoundToInt(100f * patience) +
                        "%; local suggestion: " + proposal.action + " (" + proposal.rationale + ")";
                    string body = Backend.BuildChatBody("Suggest how Zib should carry one market item. Use the facts and taught example if applicable. " +
                        "Do not cradle large items. Prefer a safe delivery over refusing. Reply only with the specified JSON.",
                        new List<string[]> { new[] { "user", facts } }, Schema, 0f, 40);
                    request = Backend.Submit(LlmLane.Instruction, "care proposal", "/api/chat", body, 6f, result =>
                    {
                        if (version != requestVersion) return;
                        request = null;
                        CareProposal model = result.ok ? ReadModelChoice(result.content, situation) : null;
                        if (model == null) proposal.rationale = "Local fallback (no usable model reply). " + proposal.rationale;
                        Backend.RecordVerdict(result.trace, model != null ? "valid care proposal; awaiting player" : "using local care fallback", null);
                        Present(model ?? proposal, situation, continueWith);
                    }, 2f);
                    return true;
                }

                proposal.rationale = "Local fallback (model not ready). " + proposal.rationale;
            }
            else if (FeatureFlags.CareProposer == CareProposer.AlwaysAsk)
            {
                proposal = new CareProposal { action = HandlingAction.Normal, rationale = "How should I carry this?", confidence = "low" };
            }

            Present(proposal, situation, continueWith);
            return true;
        }

        public static CareProposal ReadModelChoice(string content, CareSituation situation)
        {
            if (situation == null || string.IsNullOrWhiteSpace(content)) return null;
            ModelChoice choice;
            try { choice = JsonUtility.FromJson<ModelChoice>(content); }
            catch (ArgumentException) { return null; }
            if (choice == null || !Enum.TryParse(choice.action, true, out HandlingAction action) ||
                !string.Equals(choice.action, action.ToString(), StringComparison.OrdinalIgnoreCase) ||
                !CareMemory.Applicable(action, situation) ||
                (choice.confidence != "low" && choice.confidence != "medium" && choice.confidence != "high")) return null;
            return new CareProposal { action = action, rationale = "Local model suggestion for this " + situation.size +
                " item (" + situation.hazards + ").", confidence = choice.confidence, fromModel = true };
        }

        private void Present(CareProposal proposal, CareSituation situation, Action<HandlingAction> continueWith)
        {
            if (!CareMemory.Applicable(proposal.action, situation))
            {
                proposal.action = HandlingAction.Slow;
                proposal.rationale = "Adjusted to an applicable action.";
            }

            LastProposal = proposal;
            if (ProposalReady != null)
            {
                int version = requestVersion;
                ProposalReady(proposal, situation, action =>
                {
                    if (version != requestVersion || !CareMemory.Applicable(action, situation)) return;
                    PendingAction = action;
                    continueWith(action);
                });
                return;
            }

            Debug.LogWarning("[Care] No confirmation panel available; cancelling delivery.");
            continueWith(HandlingAction.Refuse);
        }

        private void CancelRequest()
        {
            requestVersion++;
            Backend?.Cancel(request);
            request = null;
            PendingAction = null;
            ProposalClosed?.Invoke();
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
            CancelRequest();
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
