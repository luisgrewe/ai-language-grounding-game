using System;
using GroundingGame.Companion;
using GroundingGame.Core;
using GroundingGame.Stall;
using GroundingGame.World;
using UnityEngine;
using UnityEngine.InputSystem;

namespace GroundingGame.Player
{
    /// <summary>
    /// The player can serve customers personally, but only one item at a time and only by walking
    /// it over themselves. That slowness is the pressure valve: the alien is worth teaching because
    /// doing the job alone does not scale, not because the game forbids you from working.
    /// </summary>
    public class PlayerCarry : MonoBehaviour
    {
        [SerializeField] private Transform holdAnchor;
        [SerializeField] private SelectionController selection;
        [SerializeField] private float reach = 3.2f;

        private InputAction grabAction;
        private CompanionBrain companion;

        public InteractableObject Carried { get; private set; }

        public event Action<InteractableObject> CarriedChanged;

        /// <summary>Set by the stall so a hand-over at the counter can be offered.</summary>
        public Func<InteractableObject, bool> DeliveryHandler { get; set; }

        public Transform CounterPoint { get; set; }

        private void Awake()
        {
            InputActionAsset actions = InputSystem.actions;
            if (actions != null)
            {
                grabAction = actions.FindAction("Player/Attack");
                if (grabAction != null && !grabAction.enabled)
                {
                    grabAction.Enable();
                }
            }
        }

        private void Update()
        {
            if (InputGate.UiCaptured || grabAction == null)
            {
                return;
            }

            if (!grabAction.WasPressedThisFrame())
            {
                return;
            }

            if (Carried != null)
            {
                TryHandOverOrPutBack();
            }
            else
            {
                TryPickUp();
            }
        }

        private void TryPickUp()
        {
            InteractableObject target = ReachableTarget();
            if (target == null)
            {
                return;
            }

            TakeFromAlien(target);
            target.Carryable.PickUp(holdAnchor);
            Carried = target;
            MarketJuice.Grab();
            Raise();
        }

        /// <summary>What the crosshair is on, if it is something this player could pick up.</summary>
        private InteractableObject ReachableTarget()
        {
            if (selection == null || selection.Hovered == null || holdAnchor == null)
            {
                return null;
            }

            InteractableObject target = selection.Hovered;

            if (target.Carryable == null)
            {
                return null;
            }

            if (target.Carryable.IsHeld && target.Carryable.Holder == holdAnchor)
            {
                return null;
            }

            return Vector3.Distance(transform.position, target.transform.position) <= reach ? target : null;
        }

        private void TryHandOverOrPutBack()
        {
            bool near = CounterPoint == null ||
                        Vector3.Distance(transform.position, CounterPoint.position) <= StallController.HandoffDistance;

            if (near && DeliveryHandler != null && DeliveryHandler(Carried))
            {
                Carried = null;
                Raise();
                return;
            }

            InteractableObject next = ReachableTarget();
            if (next != null)
            {
                Carried.Carryable.ReturnHome();
                Carried = null;
                TakeFromAlien(next);
                next.Carryable.PickUp(holdAnchor);
                Carried = next;
                MarketJuice.Grab();
                Raise();
                return;
            }

            // A click in the air must not throw away the thing they walked over to give.
            if (!near)
            {
                return;
            }

            Carried.Carryable.ReturnHome();
            Carried = null;
            Raise();
        }

        private void TakeFromAlien(InteractableObject item)
        {
            if (companion == null)
            {
                companion = FindAnyObjectByType<CompanionBrain>();
            }

            if (companion != null)
            {
                companion.ReleaseIfCarrying(item);
            }
        }

        /// <summary>Called when a customer accepts the held item so it leaves play cleanly.</summary>
        public void ClearCarried()
        {
            Carried = null;
            Raise();
        }

        private void Raise()
        {
            if (CarriedChanged != null)
            {
                CarriedChanged(Carried);
            }
        }

        public void Configure(Transform anchor, SelectionController selectionController)
        {
            holdAnchor = anchor;
            selection = selectionController;
        }
    }
}
