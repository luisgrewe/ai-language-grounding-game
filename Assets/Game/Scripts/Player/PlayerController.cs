using GroundingGame.Core;
using UnityEngine;
using UnityEngine.InputSystem;

namespace GroundingGame.Player
{
    /// <summary>
    /// First-person market trader. Reads the project-wide action asset directly rather than a
    /// generated wrapper, since the template already ships a configured Player map.
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public class PlayerController : MonoBehaviour
    {
        [SerializeField] private Transform cameraPivot;
        [SerializeField] private float walkSpeed = 4.2f;
        [SerializeField] private float sprintSpeed = 7f;
        [SerializeField] private float lookSensitivity = 0.11f;
        [SerializeField] private float minPitch = -80f;
        [SerializeField] private float maxPitch = 80f;
        [SerializeField] private float gravity = -18f;
        [SerializeField] private float jumpSpeed = 5.2f;

        private CharacterController controller;
        private InputAction moveAction;
        private InputAction lookAction;
        private InputAction sprintAction;
        private InputAction jumpAction;

        public GroundingGame.Companion.CompanionBrain Companion { get; set; }

        private float pitch;
        private float verticalVelocity;

        public Transform CameraPivot { get { return cameraPivot; } }

        private void Awake()
        {
            controller = GetComponent<CharacterController>();

            InputActionAsset actions = InputSystem.actions;
            if (actions == null)
            {
                Debug.LogError("[PlayerController] No project-wide input actions assigned.");
                return;
            }

            moveAction = actions.FindAction("Player/Move");
            lookAction = actions.FindAction("Player/Look");
            sprintAction = actions.FindAction("Player/Sprint");
            jumpAction = actions.FindAction("Player/Jump");

            EnableIfPresent(moveAction);
            EnableIfPresent(lookAction);
            EnableIfPresent(sprintAction);
            EnableIfPresent(jumpAction);
        }

        private static void EnableIfPresent(InputAction action)
        {
            if (action != null && !action.enabled)
            {
                action.Enable();
            }
        }

        private void Start()
        {
            InputGate.ReleaseAll();
        }

        private void Update()
        {
            bool uiCaptured = InputGate.UiCaptured;

            if (!uiCaptured)
            {
                ApplyLook();
            }

            ApplyMovement(uiCaptured);
        }

        private void ApplyLook()
        {
            if (lookAction == null || cameraPivot == null)
            {
                return;
            }

            if (Companion != null &&
                Companion.Fsm?.Current is GroundingGame.Companion.FetchingState fetch &&
                Companion.LastGuess?.target != null)
            {
                Vector3 focus = fetch.IsApproaching
                    ? Companion.transform.position + Vector3.up
                    : Companion.LastGuess.target.transform.position;
                Vector3 direction = focus - cameraPivot.position;
                Vector3 flat = Vector3.ProjectOnPlane(direction, Vector3.up);
                if (flat.sqrMagnitude > 0.01f)
                {
                    float blend = 1f - Mathf.Exp(-7f * Time.deltaTime);
                    transform.rotation = Quaternion.Slerp(transform.rotation,
                        Quaternion.LookRotation(flat), blend);
                    float targetPitch = -Mathf.Atan2(direction.y, flat.magnitude) * Mathf.Rad2Deg;
                    pitch = Mathf.Lerp(pitch, Mathf.Clamp(targetPitch, minPitch, maxPitch), blend);
                    cameraPivot.localRotation = Quaternion.Euler(pitch, 0f, 0f);
                    return;
                }
            }

            Vector2 look = lookAction.ReadValue<Vector2>();

            transform.Rotate(Vector3.up, look.x * lookSensitivity, Space.World);

            pitch = Mathf.Clamp(pitch - look.y * lookSensitivity, minPitch, maxPitch);
            cameraPivot.localRotation = Quaternion.Euler(pitch, 0f, 0f);
        }

        private void ApplyMovement(bool uiCaptured)
        {
            Vector2 input = Vector2.zero;
            if (!uiCaptured)
            {
                input = moveAction != null ? moveAction.ReadValue<Vector2>() : Vector2.zero;
                Keyboard keyboard = Keyboard.current;
                if (input == Vector2.zero && keyboard != null)
                {
                    bool left = keyboard.aKey.isPressed || keyboard.leftArrowKey.isPressed;
                    bool right = keyboard.dKey.isPressed || keyboard.rightArrowKey.isPressed;
                    bool forward = keyboard.wKey.isPressed || keyboard.upArrowKey.isPressed;
                    bool backward = keyboard.sKey.isPressed || keyboard.downArrowKey.isPressed;
                    input = Vector2.ClampMagnitude(new Vector2(
                        (right ? 1 : 0) - (left ? 1 : 0),
                        (forward ? 1 : 0) - (backward ? 1 : 0)), 1f);
                }
            }

            bool sprinting = !uiCaptured && sprintAction != null && sprintAction.IsPressed();
            float speed = sprinting ? sprintSpeed : walkSpeed;

            Vector3 planar = (transform.right * input.x + transform.forward * input.y) * speed;

            if (controller.isGrounded)
            {
                verticalVelocity = -1f;

                if (!uiCaptured && jumpAction != null && jumpAction.WasPressedThisFrame())
                {
                    verticalVelocity = jumpSpeed;
                }
            }
            else
            {
                verticalVelocity += gravity * Time.deltaTime;
            }

            Vector3 motion = planar;
            motion.y = verticalVelocity;

            controller.Move(motion * Time.deltaTime);
        }

        public void Configure(Transform pivot)
        {
            cameraPivot = pivot;
        }
    }
}
