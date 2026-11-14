using System;
using GroundingGame.Companion;
using GroundingGame.Core;
using GroundingGame.Knowledge;
using GroundingGame.Language;
using GroundingGame.Stall;
using GroundingGame.World;
using UnityEngine;
using UnityEngine.InputSystem;

namespace GroundingGame.Teaching
{
    /// <summary>
    /// Giving the alien an order. The interpreter turns free text into a structured proposal, which
    /// is validated against the supported action set before the FSM is allowed to act. Swapping the
    /// template parser for a local model changes nothing downstream.
    /// </summary>
    public class InstructionController : MonoBehaviour
    {
        private int requestVersion;

        public StallController Stall { get; set; }
        public event Action<ActionProposal> StructuredInputRequested;
        private SessionMetrics metrics;
        private CompanionBrain companion;
        private IInstructionInterpreter interpreter;

        public IInstructionInterpreter Interpreter { get { return interpreter; } }

        /// <summary>Raised when the player opens the instruct prompt.</summary>
        public event Action InstructPromptRequested;

        public event Action<ActionProposal> InstructionIssued;

        public event Action<string> Notice;

        /// <summary>The word a waiting customer is using, filled in by the bootstrap.</summary>
        public string HintWord { get; set; }

        public void Initialize(
            KnowledgeBase knowledgeBase,
            SessionMetrics sessionMetrics,
            CompanionBrain brain,
            IInstructionInterpreter instructionInterpreter)
        {
            metrics = sessionMetrics;
            companion = brain;
            interpreter = instructionInterpreter;
        }

        private void Update()
        {
            if (InputGate.UiCaptured)
            {
                return;
            }

            Keyboard keyboard = Keyboard.current;
            if (keyboard == null)
            {
                return;
            }

            if (keyboard.tKey.wasPressedThisFrame)
            {
                OpenPrompt();
            }
        }

        public void OpenPrompt()
        {
            requestVersion++;

            if (Stall == null || Stall.FindWaiting() == null)
            {
                if (companion != null)
                {
                    companion.Say("Wait until a customer reaches the counter.");
                    companion.ReturnToFollow();
                }

                if (Notice != null)
                {
                    Notice("No customer is ready for a delivery yet.");
                }

                return;
            }

            if (companion != null)
            {
                companion.EnterListening();
            }

            if (InstructPromptRequested != null)
            {
                InstructPromptRequested();
            }
        }

        public void SubmitInstruction(string text)
        {
            if (interpreter == null || companion == null)
            {
                return;
            }

            if (string.IsNullOrEmpty(ConceptMatcher.Normalize(text)))
            {
                companion.ReturnToFollow();
                return;
            }

            int version = ++requestVersion;
            interpreter.Interpret(text, proposal =>
            {
                if (version == requestVersion && isActiveAndEnabled)
                {
                    if (proposal != null && proposal.failureReason == InterpretFailure.BackendUnavailable)
                    {
                        SetInterpreter(new RuleBasedInterpreter());
                        StructuredInputRequested?.Invoke(proposal);
                        return;
                    }

                    SubmitProposal(proposal);
                }
            });
        }

        public void SubmitProposal(ActionProposal proposal)
        {
            if (proposal == null || !proposal.IsActionable)
            {
                companion.Say("That was not an instruction I can act on.");
                companion.ReturnToFollow();
                RaiseNotice("Try: fetch the " + (string.IsNullOrEmpty(HintWord) ? "lamp" : HintWord));
                return;
            }

            if (!string.IsNullOrEmpty(proposal.color) &&
                (!Enum.TryParse(proposal.color, true, out ColorTag color) ||
                 !string.Equals(color.ToString(), proposal.color, StringComparison.OrdinalIgnoreCase) ||
                 color == ColorTag.None))
            {
                Reject("I don't recognize that color. Try again with a shelf color.");
                return;
            }

            Customer recipient = null;
            if (Stall != null)
            {
                if (proposal.recipientSlot != 0)
                {
                    recipient = Stall.WaitingInSlot(proposal.recipientSlot);
                    if (recipient == null)
                    {
                        Reject("Nobody is waiting in that slot. Choose another recipient.");
                        return;
                    }
                }
                else
                {
                    recipient = Stall.FindWaiting();
                    int waitingCount = 0;
                    for (int slot = 1; slot <= Stall.RecipientSlotCount; slot++)
                    {
                        if (Stall.WaitingInSlot(slot) != null)
                        {
                            waitingCount++;
                        }
                    }

                    if (waitingCount > 1)
                    {
                        proposal.recipientAssumption = "You didn't say who. I'll serve the customer closest to leaving.";
                    }
                }

                if (recipient == null)
                {
                    Reject("Nobody is waiting for a delivery yet.");
                    return;
                }
            }

            if (metrics != null)
            {
                metrics.instructionsIssued++;
            }

            if (companion.Mischief != null && !proposal.anyTarget)
            {
                companion.Mischief.NoteWord(proposal.targetWord);
            }

            if (InstructionIssued != null)
            {
                InstructionIssued(proposal);
            }

            companion.BeginFetch(proposal.targetWord, proposal.color, recipient,
                proposal.recipientAssumption, proposal.recipientSlot == 0);
        }

        private void Reject(string message)
        {
            companion.Say(message);
            companion.ReturnToFollow();
            RaiseNotice(message);
        }

        public void SetInterpreter(IInstructionInterpreter instructionInterpreter)
        {
            requestVersion++;
            interpreter = instructionInterpreter;
        }

        public void CancelPrompt()
        {
            requestVersion++;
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
    }
}
