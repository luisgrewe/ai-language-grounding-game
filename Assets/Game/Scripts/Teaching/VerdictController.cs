using System;
using GroundingGame.Companion;
using GroundingGame.Core;
using GroundingGame.Knowledge;
using GroundingGame.Stall;
using GroundingGame.World;
using UnityEngine;
using UnityEngine.InputSystem;

namespace GroundingGame.Teaching
{
    /// <summary>
    /// The correction step. After a wrong hand-over the player re-points the word at what they
    /// actually meant, which turns a failure into a narrowed concept instead of a lost order. This
    /// is also where the misinterpretation and mastery numbers come from.
    /// </summary>
    public class VerdictController : MonoBehaviour
    {
        private KnowledgeBase knowledge;
        private SessionMetrics metrics;
        private CompanionBrain companion;

        public bool HasPending { get; private set; }

        public string PendingWord { get; private set; }

        public InteractableObject WrongItem { get; private set; }
        public StallController Stall { private get; set; }

        public event Action<string, InteractableObject> CorrectionStarted;

        public event Action<TeachReport> CorrectionApplied;

        public event Action CorrectionDismissed;

        public void Initialize(KnowledgeBase knowledgeBase, SessionMetrics sessionMetrics, CompanionBrain brain)
        {
            knowledge = knowledgeBase;
            metrics = sessionMetrics;
            companion = brain;
        }

        public bool CanCorrectActiveGuess => companion != null && companion.IsBusy &&
            !string.IsNullOrEmpty(companion.LastFetchWord) && companion.LastGuess?.target != null;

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

            if (HasPending && keyboard.escapeKey.wasPressedThisFrame)
            {
                InputGate.ConsumeFrame();
                Dismiss();
            }
            else if (keyboard.rKey.wasPressedThisFrame && companion != null && companion.IsBusy)
            {
                string word = companion.LastFetchWord;
                InteractableObject wrongItem = companion.LastGuess != null ? companion.LastGuess.target : null;
                var order = companion.FetchRecipient?.Order;
                if (order != null && order.HasColor &&
                    (order.MatchesNoun(wrongItem) || order.requestedWord != word))
                {
                    companion.ReturnCarriedHome();
                    companion.ReturnToFollow();
                    companion.SayInstruction("Order stopped. Check the color and customer with T. I kept the object name.");
                    return;
                }
                if (knowledge != null && wrongItem != null)
                {
                    knowledge.RejectExample(word, wrongItem.ObjectId);
                }

                companion.ReturnCarriedHome();
                companion.ReturnToFollow();
                if (!string.IsNullOrEmpty(word))
                {
                    Begin(word, wrongItem);
                    string line = wrongItem != null
                        ? "Not that one. I will not grab it for \"" + word + "\" again. Point at the item you meant and press E."
                        : "Point at the item you meant and press E.";
                    companion.SayInstruction(line, SpeechTone.Neutral, word);
                }
                else
                {
                    companion.SayInstruction("Guess interrupted. Press T to give another instruction.");
                }
            }
        }

        public void Begin(string word, InteractableObject wrongItem)
        {
            if (string.IsNullOrEmpty(word))
            {
                return;
            }

            HasPending = true;
            PendingWord = word;
            WrongItem = wrongItem;

            if (CorrectionStarted != null)
            {
                CorrectionStarted(word, wrongItem);
            }
        }

        /// <summary>Player points at the object the word should have meant.</summary>
        public void ApplyCorrection(InteractableObject intended)
        {
            if (!HasPending || intended == null || knowledge == null)
            {
                return;
            }

            string word = PendingWord;
            if (Stall?.CurrentShift != null && Stall.CurrentShift.shiftNumber >= 2 &&
                ShiftFeatures.IsFeatureWord(word) && !ShiftFeatures.Matches(word, intended.Descriptor))
            {
                companion?.SayInstruction("That example isn't " + word + ". Point at any " + word + " item and press E.");
                return;
            }
            string wrongId = WrongItem != null ? WrongItem.ObjectId : null;

            TeachReport report = knowledge.Correct(word, wrongId, intended.ObjectId, intended.Descriptor);

            if (report == null)
            {
                return;
            }

            if (metrics != null)
            {
                metrics.corrections++;
            }

            if (companion != null)
            {
                companion.SayFormat(BarkLibrary.Learned, SpeechTone.Happy, word);
            }

            Clear();

            if (CorrectionApplied != null)
            {
                CorrectionApplied(report);
            }
        }

        public void Dismiss()
        {
            if (!HasPending)
            {
                return;
            }

            Clear();

            if (CorrectionDismissed != null)
            {
                CorrectionDismissed();
            }
        }

        private void Clear()
        {
            HasPending = false;
            PendingWord = null;
            WrongItem = null;
        }
    }
}
