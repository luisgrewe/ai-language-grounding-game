using System;
using GroundingGame.Core;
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
                TryHandOverOrDrop();
            }
            else
            {
                TryPickUp();
            }
        }

        private void TryPickUp()
        {
            if (selection == null || selection.Hovered == null || holdAnchor == null)
            {
                return;
            }

            InteractableObject target = selection.Hovered;
            if (target.Carryable == null || target.Carryable.IsHeld)
            {
                return;
            }

            if (Vector3.Distance(transform.position, target.transform.position) > reach)
            {
                return;
            }

            target.Carryable.PickUp(holdAnchor);
            Carried = target;
            Raise();
        }

        private void TryHandOverOrDrop()
        {
            bool atCounter = CounterPoint != null &&
                             Vector3.Distance(transform.position, CounterPoint.position) <= reach + 1.2f;

            if (atCounter && DeliveryHandler != null)
            {
                InteractableObject item = Carried;
                if (DeliveryHandler(item))
                {
                    Carried = null;
                    Raise();
                    return;
                }
            }

            Carried.Carryable.Drop(transform.forward * 2f);
            Carried = null;
            Raise();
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
