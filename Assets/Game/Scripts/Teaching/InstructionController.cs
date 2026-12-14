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
        private float interpretStarted;
        private Coroutine watchdogRoutine;

        public StallController Stall { get; set; }
        private KnowledgeBase knowledge;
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
            set { interpretTimeoutSeconds = Mathf.Clamp(value, 0.1f, 10f); }
        }

        /// <summary>Raised when the player opens the instruct prompt.</summary>
        public event Action<bool> InstructPromptRequested;

        /// <summary>Raised when a typed order has been read, or has failed to be, and can be reviewed.</summary>
        public event Action<ActionProposal> FreeTextInterpreted;

        public event Action<ActionProposal> InstructionIssued;

        public event Action<string> Notice;

        /// <summary>The word a waiting customer is using, filled in by the bootstrap.</summary>
        public string HintWord { get; set; }

        /// <summary>
        /// One-shot word for the next T selector after a successful teach while a customer was
        /// already present. It is a fallback when the customer's known request is not a better
        /// default. On feature shifts this may be a colour word for column 1.
        /// </summary>
        public string PendingPrefillWord { get; private set; }
        public string PendingPrefillColor { get; set; }

        public void Initialize(
            KnowledgeBase knowledgeBase,
            SessionMetrics sessionMetrics,
            CompanionBrain brain)
        {
            knowledge = knowledgeBase;
            metrics = sessionMetrics;
            companion = brain;
        }

        /// <summary>
        /// Remembers a just-taught word (object or feature) for the next order only when a customer
        /// was present at teach time (want-board visible: arriving or waiting). Teaching with an
        /// empty counter clears any leftover fallback so it cannot stick.
        /// </summary>
        public void NoteTeachPrefill(string word, bool customerAlreadyPresent)
        {
            if (customerAlreadyPresent && !string.IsNullOrEmpty(word))
            {
                PendingPrefillWord = word;
                return;
            }

            PendingPrefillColor = null;
            PendingPrefillWord = null;
        }

        public void ClearPendingPrefill()
        {
            PendingPrefillColor = null;
            PendingPrefillWord = null;
        }

        private void Update()
        {
            // Esc always aborts a hung free-text interpret, even with no panel open.
            Keyboard keyboard = Keyboard.current;
            if (keyboard != null && keyboard.escapeKey.wasPressedThisFrame && companion?.Care?.IsThinking == true)
            {
                InputGate.ConsumeFrame();
                companion.ReturnToFollow();
                RaiseNotice("Care check cancelled. The item is back on the shelf.");
                return;
            }
            if (keyboard != null && keyboard.escapeKey.wasPressedThisFrame && IsInterpreting)
            {
                InputGate.ConsumeFrame();
                CancelPrompt();
                RaiseNotice("Cancelled. Press T for the selector, or F2 to type again.");
                return;
            }

            if (InputGate.UiCaptured)
            {
                return;
            }

            if (keyboard == null)
            {
                return;
            }

            if (companion != null && companion.IsBusy && companion.CurrentShift >= 4 &&
                !IsInterpreting && companion.Care?.IsThinking != true)
            {
                int slot = InputGate.CustomerNumberPressed(keyboard);
                if (slot != 0)
                {
                    Customer customer = Stall.PresentInSlot(slot);
                    if (!companion.RedirectDelivery(customer))
                        RaiseNotice("Customer " + slot + " isn't waiting. The original delivery is unchanged.");
                    else
                        RaiseNotice("Delivering to Customer " + slot + " · " + customer.Order.RequestLabel +
                            ". Press T to change the item.");
                    return;
                }
            }

            if (keyboard.tKey.wasPressedThisFrame)
            {
                OpenPrompt();
            }
            else if (keyboard.f2Key.wasPressedThisFrame)
            {
                OpenPrompt(true);
            }
        }

        public void OpenPrompt()
        {
            OpenPrompt(false);
        }

        private void OpenPrompt(bool typed)
        {
            AbortInFlight();

            if (Stall == null || Stall.FindPresent() == null)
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
                InstructPromptRequested(typed);
            }
        }

        public ActionProposal TakePendingHeard()
        {
            ActionProposal heard = PendingHeard;
            PendingHeard = null;
            return heard;
        }

        /// <summary>
        /// Typed orders use the local model when ready; templates keep the same review flow offline.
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

            AbortInFlight();
            int version = ++requestVersion;
            IsInterpreting = true;
            interpretStarted = Time.realtimeSinceStartup;
            PendingHeard = null;
            companion.EnterListening();

            if (!FreeTextAvailable)
            {
                Finish(version, Fallback(text, InterpretFailure.BackendUnavailable));
                return;
            }

            RaiseNotice("Understanding… Esc cancels. Or press T for choices.");
            watchdogRoutine = StartCoroutine(Watchdog(version, text));
            freeText.Interpret(text, proposal =>
            {
                InterpretFailure reason = proposal?.failureReason ?? InterpretFailure.UnparseableReply;
                Finish(version, reason == InterpretFailure.UnparseableReply ||
                    reason == InterpretFailure.BackendUnavailable || reason == InterpretFailure.TimedOut
                    ? Fallback(text, reason) : proposal);
            });
        }

        private IEnumerator Watchdog(int version, string text)
        {
            yield return new WaitForSecondsRealtime(Mathf.Min(interpretTimeoutSeconds, 10f));
            if (version != requestVersion)
            {
                yield break;
            }

            watchdogRoutine = null;
            Finish(version, Fallback(text, InterpretFailure.TimedOut));
            freeText?.Cancel();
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

            AbortWatchdog();
            requestVersion++;
            IsInterpreting = false;
            proposal.source = InputSource.Typed;
            proposal.interpretSeconds = Time.realtimeSinceStartup - interpretStarted;

            if (metrics != null)
            {
                metrics.RecordInterpretation(proposal.failureReason, proposal.interpretSeconds);
            }

            if (Stall == null || Stall.FindPresent() == null)
            {
                CancelPrompt();
                RaiseNotice("That customer is no longer waiting. No order was sent.");
                return;
            }
            if (InputGate.PanelOpen)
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
            ClearPendingPrefill();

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

            int shift = Stall?.CurrentShift?.shiftNumber ?? 1;
            if (shift >= 3 && !string.IsNullOrEmpty(proposal.color) &&
                (knowledge == null || !knowledge.KnowsColor(proposal.color)))
            {
                Reject("Teach the color first. Point at an example and press E.");
                return;
            }

            Customer recipient = null;
            if (Stall != null)
            {
                if (proposal.recipientSlot != 0)
                {
                    recipient = Stall.PresentInSlot(proposal.recipientSlot);
                    if (recipient == null)
                    {
                        Reject("Nobody is waiting in that slot. Choose another recipient.");
                        return;
                    }
                }
                else
                {
                    recipient = Stall.FindPresent();
                    int presentCount = 0;
                    for (int slot = 1; slot <= Stall.RecipientSlotCount; slot++)
                    {
                        if (Stall.PresentInSlot(slot) != null)
                        {
                            presentCount++;
                        }
                    }

                    if (presentCount > 1)
                    {
                        Reject("More than one customer is waiting. Press T, then the customer number (1–3).");
                        return;
                    }
                }

                if (recipient == null)
                {
                    Reject("Nobody is waiting for a delivery yet.");
                    return;
                }

                if (recipient.Order != null && recipient.Order.HasColor &&
                    (proposal.anyTarget || string.IsNullOrEmpty(proposal.targetWord) ||
                     string.IsNullOrEmpty(proposal.color) || !knowledge.Knows(proposal.targetWord)))
                {
                    Reject("Choose a learned object and color. Press E at the shelf to teach both together.");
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
            AbortInFlight();
            freeText = interpreter;
        }

        public void CancelPrompt()
        {
            ClearPendingPrefill();
            PendingHeard = null;
            AbortInFlight();
            if (companion != null)
            {
                companion.ReturnToFollow();
            }
        }

        private void AbortInFlight()
        {
            requestVersion++;
            IsInterpreting = false;
            AbortWatchdog();
            if (freeText != null)
            {
                freeText.Cancel();
            }
        }

        private void AbortWatchdog()
        {
            if (watchdogRoutine != null)
            {
                StopCoroutine(watchdogRoutine);
                watchdogRoutine = null;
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
