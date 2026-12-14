using System;
using GroundingGame.Companion;
using GroundingGame.Core;
using GroundingGame.Flavour;
using GroundingGame.Knowledge;
using GroundingGame.Persistence;
using GroundingGame.Player;
using GroundingGame.Stall;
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

        public InteractableObject LastExample { get; private set; }
        public InteractableObject PendingTarget { get; private set; }
        public StallController Stall { private get; set; }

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

            TeachReport report;
            if (ShiftFeatures.UsesPhrases(Stall?.CurrentShift))
            {
                if (!ShiftFeatures.TryLesson(normalized, target.Descriptor, out var color, out var noun, out var error))
                {
                    RaiseNotice(error);
                    return;
                }
                report = null;
                if (color != null)
                    report = knowledge.TeachFeature(color, target.ObjectId, target.Descriptor, GeneralizationAxis.Color);
                if (noun != null)
                    report = knowledge.TeachObject(noun, target.ObjectId, target.Descriptor);
                normalized = noun ?? color;
                if (color != null && noun != null)
                    RaiseNotice("Zib can now use " + color + " and " + noun + " separately. Press T to combine them.");
            }
            else if (Stall != null && ShiftFeatures.IsFeatureShift(Stall.CurrentShift) && ShiftFeatures.TryGetAxis(normalized, out var axis))
            {
                if (!ShiftFeatures.Matches(normalized, target.Descriptor))
                {
                    RaiseNotice("Point at an item that is " + normalized + " to teach that property.");
                    return;
                }
                report = knowledge.TeachFeature(normalized, target.ObjectId, target.Descriptor, axis);
            }
            else
            {
                report = knowledge.Teach(normalized, target.ObjectId, target.Descriptor);
            }

            if (report == null)
            {
                return;
            }

            // Let the game stage the belief before the alien drafts its spoken reaction.
            if (Taught != null)
            {
                LastExample = target;
                Taught(report);
            }

            if (companion != null)
            {
                if (companion.Mischief != null)
                {
                    companion.Mischief.NoteWord(normalized);
                }

                companion.ReactToTeaching(normalized, report.outcome, target);

                if (FeatureFlags.Flavour && !TextSafety.IsAcceptableTeachWord(normalized))
                {
                    companion.Hint("It learned \"" + normalized + "\" for fetching, but will not use it in anything it says.");
                }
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
