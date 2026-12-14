using GroundingGame.Stall;
using GroundingGame.World;
using UnityEngine;

namespace GroundingGame.Companion
{
    /// <summary>Trails the player around the market, which is the default when nothing is asked of it.</summary>
    public class FollowState : ICompanionState
    {
        private float stationaryTime;

        public string Name { get { return "Follow"; } }

        public void Enter(CompanionBrain brain)
        {
            stationaryTime = 0f;

            // Back to normal duties, so the target telegraph comes down.
            brain.ClearTarget();
        }

        public void Tick(CompanionBrain brain)
        {
            if (brain.PlayerTarget == null)
            {
                return;
            }

            float distance = brain.DistanceToPlayer;

            if (distance > brain.FollowDistance)
            {
                stationaryTime = 0f;
                brain.SetDestination(brain.FollowAnchor);
            }
            else
            {
                brain.StopMoving();
                brain.FaceTowards(brain.PlayerTarget.position);
                stationaryTime += Time.deltaTime;

                if (stationaryTime > brain.IdleDelay)
                {
                    brain.Fsm.Change(new IdleState());
                }
            }
        }

        public void Exit(CompanionBrain brain) { }
    }

    /// <summary>
    /// Bored. This is where the personality lives: poking things, chasing anything shiny, muttering
    /// about objects it has no word for.
    /// </summary>
    public class IdleState : ICompanionState
    {
        private Antic antic;
        private float elapsed;

        public string Name { get { return "Idle"; } }

        public void Enter(CompanionBrain brain)
        {
            elapsed = 0f;
            antic = brain.Mischief != null ? brain.Mischief.NextAntic(brain) : null;

            if (antic != null && !string.IsNullOrEmpty(antic.line))
            {
                brain.SayIdle(antic.line);
            }
        }

        public void Tick(CompanionBrain brain)
        {
            elapsed += Time.deltaTime;

            if (brain.PlayerTarget != null && brain.DistanceToPlayer > brain.FollowDistance + 1.5f)
            {
                brain.Fsm.Change(new FollowState());
                return;
            }

            if (antic == null)
            {
                brain.StopMoving();
                if (elapsed > 4f)
                {
                    brain.Fsm.Change(new IdleState());
                }

                return;
            }

            if (antic.hasDestination)
            {
                brain.SetDestination(antic.destination);
                if (brain.HasArrivedAt(antic.destination, brain.ArriveThreshold))
                {
                    brain.StopMoving();
                    if (antic.subject != null)
                    {
                        brain.FaceTowards(antic.subject.transform.position);
                    }
                }
            }
            else
            {
                brain.StopMoving();
            }

            if (elapsed > antic.duration)
            {
                brain.Fsm.Change(new IdleState());
            }
        }

        public void Exit(CompanionBrain brain) { }
    }

    /// <summary>Attentive while a teach or instruct panel is open.</summary>
    public class ListeningState : ICompanionState
    {
        public string Name { get { return "Listening"; } }

        public void Enter(CompanionBrain brain)
        {
            brain.StopMoving();
        }

        public void Tick(CompanionBrain brain)
        {
            brain.StopMoving();
            if (brain.PlayerTarget != null)
            {
                brain.FaceTowards(brain.PlayerTarget.position);
            }
        }

        public void Exit(CompanionBrain brain) { }
    }

    /// <summary>On its way to whatever it decided the player's word meant.</summary>
    public class FetchingState : ICompanionState
    {
        private readonly GuessResult guess;
        private readonly string word;
        private const float ReviewSeconds = 5f;
        private float reviewRemaining;
        private bool reviewStarted;

        public bool IsApproaching => !reviewStarted;
        private float elapsed;

        public float ReviewFraction => reviewRemaining / ReviewSeconds;

        public FetchingState(GuessResult guess, string word)
        {
            this.guess = guess;
            this.word = word;
        }

        public string Name { get { return "Fetching"; } }

        public void Enter(CompanionBrain brain)
        {
            elapsed = 0f;
            brain.StopMoving();
        }

        public void Tick(CompanionBrain brain)
        {
            InteractableObject target = guess.target;
            Customer recipient = brain.FetchRecipient;
            if (!ReferenceEquals(recipient, null) && !StallController.IsPresentForOrder(recipient))
            {
                brain.SayInstruction("That order closed before pickup. Choose a waiting customer.");
                brain.ReturnToFollow();
                return;
            }
            if (target == null || !target.gameObject.activeInHierarchy)
            {
                brain.Say("It was here a moment ago.");
                brain.Fsm.Change(new FollowState());
                return;
            }

            if (reviewStarted)
            {
                if (reviewRemaining > 0f)
                {
                    if (!GroundingGame.Core.InputGate.UiCaptured)
                    {
                        reviewRemaining = Mathf.Max(0f, reviewRemaining - Time.deltaTime);
                    }

                    return;
                }

                if (target.Carryable != null && target.Carryable.IsHeld)
                {
                    brain.SayInstruction("You already have it.", SpeechTone.Neutral, word);
                    brain.ReturnToFollow();
                    return;
                }

                brain.ClearTarget();
                brain.PickUp(target);
                if (brain.Carried != target)
                {
                    brain.SayInstruction("I couldn't pick that up. Please try another order.");
                    brain.ReturnToFollow();
                    return;
                }
                brain.Fsm.Change(new DeliveringState(guess, word));
                return;
            }

            elapsed += Time.deltaTime;
            if (elapsed > brain.FetchTimeout)
            {
                brain.SayInstruction("I cannot reach it. The market is against me.", SpeechTone.Neutral, word);
                brain.Fsm.Change(new FollowState());
                return;
            }

            brain.SetDestination(target.ApproachPosition);

            if (brain.HasArrivedAt(target.ApproachPosition, brain.ArriveThreshold))
            {
                brain.StopMoving();

                if (target.Carryable != null && target.Carryable.IsHeld && brain.Carried != target)
                {
                    brain.SayInstruction("You have it. Take it to the customer.", SpeechTone.Neutral, word);
                    brain.ClearTarget();
                    brain.Fsm.Change(new FollowState());
                    return;
                }

                reviewStarted = true;
                reviewRemaining = ReviewSeconds;
                brain.Metrics?.RecordLatency(elapsed);
                brain.MarkTarget(guess);
            }
        }

        public void Exit(CompanionBrain brain) { }
    }

    /// <summary>Carrying its choice to the counter to be judged.</summary>
    public class DeliveringState : ICompanionState
    {
        private readonly GuessResult guess;
        private readonly string word;
        private float elapsed;
        private bool announced;
        private bool handedOver;
        private bool waitingCare;

        public DeliveringState(GuessResult guess, string word)
        {
            this.guess = guess;
            this.word = word;
        }

        public string Name { get { return "Delivering"; } }

        public void Enter(CompanionBrain brain)
        {
            elapsed = 0f;
            announced = false;
            waitingCare = true;

            // Earlier lessons can match hazardous stock before handling is introduced.
            if (brain.CurrentShift == 5 && brain.Care != null && brain.Carried != null &&
                brain.Care.TryPropose(brain.Carried, brain.CounterCrowded?.Invoke() == true,
                    brain.FetchRecipient != null ? brain.FetchRecipient.PatienceFraction : 1f, action =>
                {
                    if (brain.Fsm.Current != this) return;
                    waitingCare = false;
                    brain.Care.Apply(brain, action);
                    if (action != Careful.HandlingAction.Refuse && brain.DeliveryPoint != null)
                    {
                        brain.SetDestination(brain.HandoffPosition);
                    }
                }))
            {
                if (brain.Care.IsThinking) brain.Hint("Checking how to carry this item. Esc cancels the order.");
                return;
            }

            waitingCare = false;
            if (brain.DeliveryPoint != null)
            {
                brain.SetDestination(brain.HandoffPosition);
            }
        }

        public void Tick(CompanionBrain brain)
        {
            Customer recipient = brain.FetchRecipient;
            if (!ReferenceEquals(recipient, null) && !StallController.IsPresentForOrder(recipient))
            {
                brain.SayInstruction("That order closed. I put the item back; choose a waiting customer.");
                brain.ReturnToFollow();
                return;
            }
            if (waitingCare)
            {
                return;
            }

            elapsed += Time.deltaTime;

            if (brain.DeliveryPoint == null || brain.Carried == null)
            {
                brain.ReturnToFollow();
                return;
            }

            if (!announced && elapsed > 0.6f)
            {
                announced = true;
                brain.SayFrom(BarkLibrary.Delivering);
            }

            brain.SetDestination(brain.HandoffPosition);

            if (elapsed > brain.FetchTimeout)
            {
                brain.Say("I have lost the counter.");
                brain.ReturnToFollow();
                return;
            }

            // Pickup reach overlaps adjacent queue slots. Hand over only in the selected lane.
            float handoffRadius = brain.CurrentShift >= 4 ? 0.9f : brain.ArriveThreshold;
            if (brain.HasArrivedAt(brain.HandoffPosition, handoffRadius))
            {
                if (handedOver || (recipient != null && recipient.Phase == CustomerPhase.Arriving))
                {
                    return;
                }

                handedOver = true;
                brain.StopMoving();

                var attempt = new DeliveryAttempt
                {
                    word = word,
                    item = brain.Carried,
                    guess = guess,
                    recipient = recipient,
                    source = brain.PendingSource
                };

                brain.RaiseDeliveryArrived(attempt);

                if (brain.Fsm.IsIn<DeliveringState>())
                {
                    brain.Fsm.Change(new FollowState());
                }
            }
        }

        public void Exit(CompanionBrain brain)
        {
            if (brain.Care != null)
            {
                brain.Care.Release(brain);
            }
        }
    }

    /// <summary>It got one right and would like everybody to know.</summary>
    public class GloatingState : ICompanionState
    {
        private float elapsed;

        public string Name { get { return "Gloating"; } }

        public void Enter(CompanionBrain brain)
        {
            elapsed = 0f;
            brain.StopMoving();
            brain.SayGloat();
        }

        public void Tick(CompanionBrain brain)
        {
            elapsed += Time.deltaTime;
            brain.transform.Rotate(Vector3.up, 460f * Time.deltaTime, Space.World);

            if (elapsed > 1.6f)
            {
                brain.Fsm.Change(new FollowState());
            }
        }

        public void Exit(CompanionBrain brain) { }
    }

    /// <summary>Corrected. Moves slowly and resents it, then comes back bolder than before.</summary>
    public class SulkingState : ICompanionState
    {
        private float elapsed;

        public string Name { get { return "Sulking"; } }

        public void Enter(CompanionBrain brain)
        {
            elapsed = 0f;
            brain.StopMoving();
            brain.SaySulk();
        }

        public void Tick(CompanionBrain brain)
        {
            elapsed += Time.deltaTime;

            if (brain.PlayerTarget != null)
            {
                brain.FaceTowards(brain.PlayerTarget.position);
            }

            float droop = Mathf.Sin(elapsed * 2f) * 3f - 8f;
            brain.transform.rotation = Quaternion.Euler(droop, brain.transform.eulerAngles.y, 0f);

            if (elapsed > 2.4f)
            {
                brain.transform.rotation = Quaternion.Euler(0f, brain.transform.eulerAngles.y, 0f);
                brain.Fsm.Change(new FollowState());
            }
        }

        public void Exit(CompanionBrain brain)
        {
            brain.transform.rotation = Quaternion.Euler(0f, brain.transform.eulerAngles.y, 0f);
        }
    }
}
