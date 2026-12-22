using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Serialization;

namespace MeltTheDeep.Player
{
    // First-person player: walks, looks with the mouse and jumps.
    [RequireComponent(typeof(CharacterController))]
    public class PlayerController : MonoBehaviour
    {
        [SerializeField] InputActionReference moveAction, lookAction;
        [Tooltip("Holds the camera. It tilts up and down; the body only turns left and right")]
        [SerializeField] Transform cameraPivot;
        [SerializeField] float moveSpeed = 5f, lookSpeed = 0.1f;
        [Tooltip("Degrees. Under 90, or the camera would flip over")]
        [SerializeField] float maxPitch = 85f;

        [Header("Jump")]
        [SerializeField] float gravity = -20f;
        [FormerlySerializedAs("jumphHeight")]
        [SerializeField] float jumpHeight = 2f;
        [Tooltip("Seconds: you can still jump just after leaving the ground, or press just before landing")]
        [SerializeField] float coyoteTime = 0.15f, jumpBufferTime = 0.15f;

        const float GroundStick = -2f; // small push down: without it isGrounded flickers

        CharacterController controller;
        InputAction jumpAction; // from the same action map as moveAction
        float pitch, verticalVelocity, coyoteTimer, jumpBufferTimer;

        public float JumpHeight { get => jumpHeight; set => jumpHeight = value; } // the upgrades

        void Awake() => controller = GetComponent<CharacterController>();

        void OnEnable()
        {
            // Input actions read nothing until they are enabled
            moveAction.action.Enable();
            lookAction.action.Enable();
            jumpAction = moveAction.action.actionMap.FindAction("Jump", true);
            jumpAction.Enable();
        }

        void OnDisable()
        {
            moveAction.action.Disable();
            lookAction.action.Disable();
            jumpAction.Disable();
        }

        void Start()
        {
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }

        void Update()
        {
            Look();
            Move();
            Jump();
        }

        // No deltaTime: the mouse delta already is what it moved in this frame
        void Look()
        {
            Vector2 look = lookAction.action.ReadValue<Vector2>() * lookSpeed;
            pitch = Mathf.Clamp(pitch - look.y, -maxPitch, maxPitch); // looking up is a negative angle in X
            cameraPivot.localRotation = Quaternion.Euler(pitch, 0f, 0f);
            transform.Rotate(0f, look.x, 0f);
        }

        void Move()
        {
            Vector2 input = moveAction.action.ReadValue<Vector2>();
            verticalVelocity += gravity * Time.deltaTime;
            Vector3 velocity = (transform.right * input.x + transform.forward * input.y) * moveSpeed + Vector3.up * verticalVelocity;
            controller.Move(velocity * Time.deltaTime);
        }

        // After Move: isGrounded tells what happened in the last one
        void Jump()
        {
            coyoteTimer = controller.isGrounded ? coyoteTime : coyoteTimer - Time.deltaTime;
            jumpBufferTimer = jumpAction.WasPressedThisFrame() ? jumpBufferTime : jumpBufferTimer - Time.deltaTime;
            if (controller.isGrounded && verticalVelocity < 0f) verticalVelocity = GroundStick;

            if (jumpBufferTimer <= 0f || coyoteTimer <= 0f) return;
            verticalVelocity = Mathf.Sqrt(-2f * gravity * jumpHeight); // speed that reaches exactly jumpHeight
            jumpBufferTimer = coyoteTimer = 0f;
        }
    }
}
