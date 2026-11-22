using System;
using GroundingGame.Companion;
using GroundingGame.Core;
using GroundingGame.Flavour;
using GroundingGame.Knowledge;
using GroundingGame.Persistence;
using GroundingGame.Player;
using GroundingGame.World;
using UnityEngine;
using UnityEngine.InputSystem;

namespace GroundingGame.Teaching
{
    /// <summary>
    /// Pointing plus a word. Teaching an existing word on a different object is read as a
    /// counterexample and narrows the alien's hypothesis rather than overwriting it, which is the
    /// player's main tool for fixing an over-broad mapping before it costs an order.
    /// </summary>
    public class TeachController : MonoBehaviour
    {
        [SerializeField] private SelectionController selection;
        [SerializeField] private VerdictController verdict;
        [SerializeField] private PlayerCarry carry;

        private KnowledgeBase knowledge;
        private CompanionBrain companion;
        private InputAction interactAction;

        public InteractableObject PendingTarget { get; private set; }

        /// <summary>Raised when the player points at something and asks to name it.</summary>
        public event Action<InteractableObject> TeachPromptRequested;

        public event Action<TeachReport> Taught;

        public event Action<string> Notice;

        public void Initialize(KnowledgeBase knowledgeBase, CompanionBrain brain)
        {
            knowledge = knowledgeBase;
            companion = brain;
        }

        private void Awake()
        {
            InputActionAsset actions = InputSystem.actions;
            if (actions != null)
            {
                interactAction = actions.FindAction("Player/Interact");
                if (interactAction != null && !interactAction.enabled)
                {
                    interactAction.Enable();
                }
            }
        }

        private void Update()
        {
            if (InputGate.UiCaptured || interactAction == null)
            {
                return;
            }

            if (!interactAction.WasPressedThisFrame())
            {
                return;
            }

            InteractableObject hovered = Indicated();

            if (hovered == null)
            {
                RaiseNotice("Point at something first.");
                return;
            }

            // A pending correction takes priority: the same gesture that teaches a new word is the
            // one that fixes a wrong one.
            if (verdict != null && verdict.HasPending)
            {
                verdict.ApplyCorrection(hovered);
                return;
            }

            PendingTarget = hovered;

            if (companion != null)
            {
                companion.EnterListening();
            }

            if (TeachPromptRequested != null)
            {
                TeachPromptRequested(hovered);
            }
        }

        /// <summary>
        /// What the player is indicating. A held item counts: its colliders are off while carried,
        /// so the crosshair cannot see it, and holding something up to name it is the obvious thing
        /// to try once it is in your hands.
        /// </summary>
        private InteractableObject Indicated()
        {
            InteractableObject hovered = selection != null ? selection.Hovered : null;

            if (hovered != null)
            {
                return hovered;
            }

            return carry != null ? carry.Carried : null;
        }

        /// <summary>Called by the teach panel once the player has typed a word.</summary>
        public void SubmitWord(string word)
        {
            InteractableObject target = PendingTarget;
            PendingTarget = null;

            if (companion != null)
            {
                companion.ReturnToFollow();
            }

            if (target == null || knowledge == null)
            {
                return;
            }

            string normalized = ConceptMatcher.Normalize(word);
            if (string.IsNullOrEmpty(normalized))
            {
                return;
            }

            TeachReport report = knowledge.Teach(normalized, target.ObjectId, target.Descriptor);

            if (report == null)
            {
                return;
            }

            if (companion != null)
            {
                if (companion.Mischief != null)
                {
                    companion.Mischief.NoteWord(normalized);
                }

                switch (report.outcome)
                {
                    case TeachOutcome.NewWord:
                        companion.SayFormat(BarkLibrary.Taught, SpeechTone.Happy, normalized);
                        break;
                    case TeachOutcome.HypothesisNarrowed:
                        companion.SayFormat(BarkLibrary.Narrowed, SpeechTone.Confident, normalized);
                        break;
                    case TeachOutcome.AlreadyKnown:
                        companion.Say(
                            string.Format("I already know that one is a \"{0}\".", normalized),
                            SpeechTone.Neutral);
                        break;
                }

                if (FeatureFlags.Flavour && !TextSafety.IsAcceptableTeachWord(normalized))
                {
                    companion.Hint("It learned \"" + normalized + "\" for fetching, but will not use it in anything it says.");
                }
            }

            if (Taught != null)
            {
                Taught(report);
            }
        }

        public void CancelPrompt()
        {
            PendingTarget = null;

            if (companion != null)
            {
                companion.ReturnToFollow();
            }
        }

        private void RaiseNotice(string message)
        {
            if (Notice != null)
            {
                Notice(message);
            }
        }

        public void Configure(
            SelectionController selectionController,
            VerdictController verdictController,
            PlayerCarry playerCarry)
        {
            selection = selectionController;
            verdict = verdictController;
            carry = playerCarry;
        }
    }
}
