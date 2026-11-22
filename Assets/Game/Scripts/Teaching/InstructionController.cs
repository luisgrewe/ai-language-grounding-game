using System;
using System.Collections;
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
    /// Giving the alien an order. Orders are built in the structured selector; typing one (F2) only
    /// fills the selector in, so the player always confirms what the model understood before the FSM
    /// is allowed to act. Every proposal is validated against the supported action set here.
    /// </summary>
    public class InstructionController : MonoBehaviour
    {
        [SerializeField] private float interpretTimeoutSeconds = 10f;

        private int requestVersion;

        public StallController Stall { get; set; }
        private SessionMetrics metrics;
        private CompanionBrain companion;
        private IInstructionInterpreter freeText;
        private readonly RuleBasedInterpreter templates = new RuleBasedInterpreter();

        /// <summary>The interpreter behind typed orders, or null when typing is off.</summary>
        public IInstructionInterpreter FreeText { get { return freeText; } }

        public bool FreeTextAvailable { get { return freeText != null && freeText.IsReady; } }

        public bool IsInterpreting { get; private set; }

        /// <summary>What a typed order was understood as, waiting for the player to review it.</summary>
        public ActionProposal PendingHeard { get; private set; }

        public float InterpretTimeoutSeconds
        {
            get { return interpretTimeoutSeconds; }
            set { interpretTimeoutSeconds = Mathf.Max(0.1f, value); }
        }

        /// <summary>Raised when the player opens the instruct prompt.</summary>
        public event Action InstructPromptRequested;

        /// <summary>Raised when a typed order has been read, or has failed to be, and can be reviewed.</summary>
        public event Action<ActionProposal> FreeTextInterpreted;

        public event Action<ActionProposal> InstructionIssued;

        public event Action<string> Notice;

        /// <summary>The word a waiting customer is using, filled in by the bootstrap.</summary>
        public string HintWord { get; set; }

        public void Initialize(
            KnowledgeBase knowledgeBase,
            SessionMetrics sessionMetrics,
            CompanionBrain brain)
        {
            metrics = sessionMetrics;
            companion = brain;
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
            IsInterpreting = false;

            if (Stall == null || Stall.FindWaiting() == null)
            {
                if (companion != null)
                {
                    companion.SayInstruction("Wait until a customer reaches the counter.");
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

        public ActionProposal TakePendingHeard()
        {
            ActionProposal heard = PendingHeard;
            PendingHeard = null;
            return heard;
        }

        /// <summary>
        /// A typed order. Whatever happens (an answer, a timeout, no server, nonsense back) the result
        /// comes back through <see cref="FreeTextInterpreted"/> so the player is never left waiting.
        /// </summary>
        public void SubmitFreeText(string text)
        {
            if (companion == null)
            {
                return;
            }

            if (string.IsNullOrEmpty(ConceptMatcher.Normalize(text)))
            {
                companion.ReturnToFollow();
                return;
            }

            int version = ++requestVersion;
            IsInterpreting = true;
            PendingHeard = null;
            companion.EnterListening();
            companion.Say("Hmm... let me work out what you meant.");
            RaiseNotice("Thinking it over. Press T to choose instead.");

            if (!FreeTextAvailable)
            {
                Finish(version, Fallback(text, InterpretFailure.BackendUnavailable));
                return;
            }

            StartCoroutine(Watchdog(version, text));
            freeText.Interpret(text, proposal =>
                Finish(version, proposal ?? ActionProposal.Failed(text, InterpretFailure.UnparseableReply)));
        }

        private IEnumerator Watchdog(int version, string text)
        {
            yield return new WaitForSecondsRealtime(interpretTimeoutSeconds);
            Finish(version, Fallback(text, InterpretFailure.TimedOut));
        }

        private ActionProposal Fallback(string text, InterpretFailure reason)
        {
            ActionProposal draft = templates.Parse(text);
            draft.failureReason = reason;
            return draft;
        }

        private void Finish(int version, ActionProposal proposal)
        {
            if (version != requestVersion || !isActiveAndEnabled)
            {
                return;
            }

            requestVersion++;
            IsInterpreting = false;
            proposal.source = InputSource.Typed;

            if (metrics != null)
            {
                metrics.RecordInterpretation(proposal.failureReason, proposal.interpretSeconds);
            }

            if (InputGate.PanelOpen || Stall == null || Stall.FindWaiting() == null)
            {
                PendingHeard = proposal;
                if (companion != null)
                {
                    companion.SayInstruction("I think I have it. Press T and I will show you.");
                    companion.ReturnToFollow();
                }

                RaiseNotice("Press T to review the typed order.");
                return;
            }

            FreeTextInterpreted?.Invoke(proposal);
        }

        public void SubmitProposal(ActionProposal proposal)
        {
            if (proposal == null || !proposal.IsActionable)
            {
                companion.SayInstruction("That was not an instruction I can act on.");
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
                metrics.RecordInstruction(proposal.source, proposal.editedAfterParse);
            }

            if (companion.Mischief != null && !proposal.anyTarget)
            {
                companion.Mischief.NoteWord(proposal.targetWord);
            }

            if (InstructionIssued != null)
            {
                InstructionIssued(proposal);
            }

            companion.PendingSource = proposal.source;
            companion.BeginFetch(proposal.targetWord, proposal.color, recipient,
                proposal.recipientAssumption, proposal.recipientSlot == 0);
        }

        private void Reject(string message)
        {
            bool hinted = companion.SpeaksInTaughtWords;
            companion.SayInstruction(message);
            companion.ReturnToFollow();
            if (!hinted)
            {
                RaiseNotice(message);
            }
        }

        public void SetFreeTextInterpreter(IInstructionInterpreter interpreter)
        {
            requestVersion++;
            IsInterpreting = false;
            freeText = interpreter;
        }

        public void CancelPrompt()
        {
            requestVersion++;
            IsInterpreting = false;
            if (companion != null)
            {
                companion.ReturnToFollow();
            }
        }

        public void RaiseNotice(string message)
        {
            if (Notice != null)
            {
                Notice(message);
            }
        }
    }
}
