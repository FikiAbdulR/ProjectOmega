using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Movement sederhana untuk testing mecha (CharacterController + New Input System).
/// Pasang di GameObject root, bersama CharacterController dan ProceduralWalker.
/// Kontrol: WASD / Arrow / Left Stick = gerak, Left Shift / L3 = sprint.
/// Action dibuat lewat kode, jadi tidak perlu Input Actions asset.
/// </summary>
[RequireComponent(typeof(CharacterController))]
public class MechaMovement : MonoBehaviour
{
    [Header("Kecepatan")]
    public float walkSpeed = 3f;
    public float sprintSpeed = 8f;
    [Tooltip("Seberapa cepat kecepatan mencapai target (m/s^2)")]
    public float acceleration = 12f;
    [Tooltip("Kecepatan putar badan (derajat/detik)")]
    public float turnSpeed = 300f;

    [Header("Arah")]
    [Tooltip("Kalau diisi, gerak relatif terhadap arah kamera. Kosong = pakai sumbu dunia.")]
    public Transform cameraTransform;

    [Header("Gravitasi")]
    public float gravity = -25f;

    CharacterController controller;
    InputAction moveAction;
    InputAction sprintAction;

    Vector3 horizontalVelocity;
    float verticalVelocity;

    void Awake()
    {
        controller = GetComponent<CharacterController>();

        if (cameraTransform == null && Camera.main != null)
            cameraTransform = Camera.main.transform;

        // Move: WASD + Arrow + Gamepad left stick
        moveAction = new InputAction("Move", InputActionType.Value);
        moveAction.AddCompositeBinding("2DVector")
            .With("Up", "<Keyboard>/w")
            .With("Down", "<Keyboard>/s")
            .With("Left", "<Keyboard>/a")
            .With("Right", "<Keyboard>/d");
        moveAction.AddCompositeBinding("2DVector")
            .With("Up", "<Keyboard>/upArrow")
            .With("Down", "<Keyboard>/downArrow")
            .With("Left", "<Keyboard>/leftArrow")
            .With("Right", "<Keyboard>/rightArrow");
        moveAction.AddBinding("<Gamepad>/leftStick");

        // Sprint: Left Shift / L3
        sprintAction = new InputAction("Sprint", InputActionType.Button);
        sprintAction.AddBinding("<Keyboard>/leftShift");
        sprintAction.AddBinding("<Gamepad>/leftStickPress");
    }

    void OnEnable()
    {
        moveAction.Enable();
        sprintAction.Enable();
    }

    void OnDisable()
    {
        moveAction.Disable();
        sprintAction.Disable();
    }

    void OnDestroy()
    {
        moveAction.Dispose();
        sprintAction.Dispose();
    }

    void Update()
    {
        float dt = Time.deltaTime;

        // --- Input -> arah gerak di bidang horizontal ---
        Vector2 input = Vector2.ClampMagnitude(moveAction.ReadValue<Vector2>(), 1f);
        Vector3 forward = Vector3.forward;
        Vector3 right = Vector3.right;

        if (cameraTransform != null)
        {
            forward = Vector3.ProjectOnPlane(cameraTransform.forward, Vector3.up).normalized;
            right = Vector3.ProjectOnPlane(cameraTransform.right, Vector3.up).normalized;
        }

        Vector3 moveDir = forward * input.y + right * input.x;
        float speed = sprintAction.IsPressed() ? sprintSpeed : walkSpeed;
        Vector3 targetVelocity = moveDir * speed;

        // --- Akselerasi halus ---
        horizontalVelocity = Vector3.MoveTowards(horizontalVelocity, targetVelocity, acceleration * dt);

        // --- Putar badan ke arah gerak ---
        if (horizontalVelocity.sqrMagnitude > 0.05f)
        {
            Quaternion targetRot = Quaternion.LookRotation(horizontalVelocity.normalized, Vector3.up);
            transform.rotation = Quaternion.RotateTowards(transform.rotation, targetRot, turnSpeed * dt);
        }

        // --- Gravitasi ---
        if (controller.isGrounded && verticalVelocity < 0f)
            verticalVelocity = -2f;
        verticalVelocity += gravity * dt;

        // --- Gerak ---
        Vector3 velocity = horizontalVelocity + Vector3.up * verticalVelocity;
        controller.Move(velocity * dt);
    }
}