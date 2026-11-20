using UnityEngine;
using UnityEngine.InputSystem;

// First-person player: moves with WASD/stick and looks with mouse/stick (new Input System).
public class PlayerController : MonoBehaviour
{
    // Input actions assigned in the Inspector (move = Vector2, look = Vector2)
    [SerializeField] InputActionReference moveAction, lookAction;
    // Object holding the camera; it tilts up/down while the body turns left/right
    [SerializeField] Transform cameraPivot;
    [SerializeField] float moveSpeed = 5f, lookSpeed = 0.1f;
    // gravity is negative (pulls down); maxPitch stops the camera from flipping over
    [SerializeField] float gravity = -20f, maxPitch = 85f;

    float pitch, verticalVelocity; // pitch = current up/down camera angle
    CharacterController characterController;

    #region Unity Methods
    void Awake()
    {
        // Get the CharacterController on this same object
        characterController = GetComponent<CharacterController>();
    }
    void OnEnable()
    {
        // Input actions only work after Enable()
        moveAction.action.Enable();
        lookAction.action.Enable();
    }
    void OnDisable()
    {
        // Turn them off again so nothing reads input while disabled
        moveAction.action.Disable();
        lookAction.action.Disable();
    }
    void Update()
    {
        // Run every frame: first look, then move
        HandleLook(lookAction.action);
        HandleMove(moveAction.action);
    }
    void HandleLook(InputAction lookAction)
    {
        Vector2 lookInput = lookAction.ReadValue<Vector2>();
        // Mouse up should look up, so subtract Y; then clamp so we can't look past straight up/down
        pitch -= lookInput.y * lookSpeed;
        pitch = Mathf.Clamp(pitch, -maxPitch, maxPitch);
        // Camera tilts up/down (local X), whole body turns left/right (world Y)
        cameraPivot.localRotation = Quaternion.Euler(pitch, 0f, 0f);
        transform.Rotate(Vector3.up * lookInput.x * lookSpeed);
    }
    void HandleMove(InputAction moveAction)
    {
        Vector2 moveInput = moveAction.ReadValue<Vector2>();
        // Convert input into a direction relative to where the player faces
        Vector3 move = transform.right * moveInput.x + transform.forward * moveInput.y;
        // Gravity keeps adding downward speed every frame
        verticalVelocity += gravity * Time.deltaTime;
        move.y = verticalVelocity;
        // Speed only applies to horizontal movement (not to falling)
        move.x *= moveSpeed;
        move.z *= moveSpeed;
        characterController.Move(move * Time.deltaTime);
        // On the ground: reset falling speed so it doesn't pile up
        if (IsGrounded() && verticalVelocity < 0f)
        {
            verticalVelocity = -2f; // Small negative value to keep the player glued to the ground
        }
    }
    // True when the CharacterController touched the ground in its last Move
    bool IsGrounded()
    {
        return characterController.isGrounded;
    }
    #endregion
    void Start()
    {
        // Hide the mouse cursor and lock it to the screen center
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
    }
}
