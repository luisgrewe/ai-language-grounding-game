using System;
using GroundingGame.Companion;
using GroundingGame.Core;
using GroundingGame.Knowledge;
using GroundingGame.Language;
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
        private KnowledgeBase knowledge;
        private SessionMetrics metrics;
        private CompanionBrain companion;
        private IInstructionInterpreter interpreter;

        public IInstructionInterpreter Interpreter { get { return interpreter; } }

        /// <summary>Lets the first shift turn the customer's visible word into a one-key order.</summary>
        public bool QuickSendEnabled { get; set; }

        /// <summary>Supplies the word currently requested at the counter.</summary>
        public Func<string> QuickWordProvider { get; set; }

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
            knowledge = knowledgeBase;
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
                string quickWord = QuickWordProvider != null ? QuickWordProvider() : null;
                if (QuickSendEnabled && !string.IsNullOrEmpty(quickWord))
                {
                    SubmitInstruction("fetch the " + quickWord);
                }
                else
                {
                    OpenPrompt();
                }
            }
        }

        public void OpenPrompt()
        {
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

            interpreter.Interpret(text, OnInterpreted);
        }

        private void OnInterpreted(ActionProposal proposal)
        {
            if (proposal == null || !proposal.IsActionable)
            {
                companion.Say("That was not an instruction I can act on.");
                companion.ReturnToFollow();
                RaiseNotice("Try: fetch the " + (string.IsNullOrEmpty(HintWord) ? "lamp" : HintWord));
                return;
            }

            if (metrics != null)
            {
                metrics.instructionsIssued++;
            }

            if (companion.Mischief != null)
            {
                companion.Mischief.NoteWord(proposal.targetWord);
            }

            if (InstructionIssued != null)
            {
                InstructionIssued(proposal);
            }

            companion.BeginFetch(proposal.targetWord);
        }

        public void SetInterpreter(IInstructionInterpreter instructionInterpreter)
        {
            interpreter = instructionInterpreter;
        }

        public void CancelPrompt()
        {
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
