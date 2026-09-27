using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Simple camera-relative third person movement using CharacterController,
/// using Unity's new Input System package (polled via Keyboard.current, no
/// .inputactions asset required). WASD to move, Space to jump, Shift to sprint.
///
/// Requires: Project Settings > Player > Active Input Handling set to
/// "Input System Package" or "Both".
///
/// Attach to the same root GameObject that "body" points to in
/// ProceduralWalkCycle, so the walk cycle's forward/rotation stays in sync
/// with actual movement.
/// </summary>
[RequireComponent(typeof(CharacterController))]
public class ThirdPersonMovement : MonoBehaviour
{
    [Header("References")]
    public Transform cameraTransform; // assign your main camera; auto-finds Camera.main if left empty
    public ProceduralWalkCycle walkCycle; // optional but needed for grounded/sprint IK hookup - drag in Inspector

    [Header("Movement")]
    public float moveSpeed = 3.5f;
    public float rotationSpeed = 10f; // higher = snappier turning to face movement direction

    [Header("Sprint")]
    public float sprintMultiplier = 1.8f; // moveSpeed is multiplied by this while sprinting
    public bool sprintOnlyWhenGrounded = true; // if true, holding Shift mid-air does nothing (no air-sprint)

    [Header("Jump")]
    public float jumpHeight = 1.2f;

    [Header("Gravity")]
    public float gravity = -9.81f;
    public float groundedStickForce = -2f; // small downward force to keep controller grounded

    CharacterController controller;
    Vector3 velocity;

    public bool IsSprinting { get; private set; } // exposed in case other scripts (animator, FOV kick, VFX, etc.) want it too
    public bool IsGrounded { get; private set; }   // exposed the same way, so other scripts don't need their own ground check

    void Awake()
    {
        controller = GetComponent<CharacterController>();
        if (cameraTransform == null && Camera.main != null)
            cameraTransform = Camera.main.transform;
    }

    void Update()
    {
        var kb = Keyboard.current;
        if (kb == null) return; // no keyboard connected

        float h = (kb.dKey.isPressed ? 1f : 0f) - (kb.aKey.isPressed ? 1f : 0f);
        float v = (kb.wKey.isPressed ? 1f : 0f) - (kb.sKey.isPressed ? 1f : 0f);
        Vector3 inputDir = new Vector3(h, 0f, v);
        if (inputDir.sqrMagnitude > 1f) inputDir.Normalize();

        bool isMoving = inputDir.sqrMagnitude >= 0.01f;
        bool shiftHeld = kb.leftShiftKey.isPressed || kb.rightShiftKey.isPressed;

        // Sprint only counts while actually moving (holding Shift while
        // standing still shouldn't flip any sprint-only visuals/logic), and
        // optionally only while grounded (no air-sprint by default).
        bool grounded = controller.isGrounded;
        IsGrounded = grounded;
        IsSprinting = shiftHeld && isMoving && (!sprintOnlyWhenGrounded || grounded);

        float currentSpeed = moveSpeed * (IsSprinting ? sprintMultiplier : 1f);

        Vector3 horizontalMove = Vector3.zero;

        if (isMoving)
        {
            // Convert input to camera-relative world direction (ignore camera pitch)
            float camYaw = cameraTransform != null ? cameraTransform.eulerAngles.y : 0f;
            Vector3 moveDir = Quaternion.Euler(0f, camYaw, 0f) * inputDir;
            moveDir.Normalize();

            // Smoothly rotate to face movement direction
            Quaternion targetRot = Quaternion.LookRotation(moveDir);
            transform.rotation = Quaternion.Slerp(transform.rotation, targetRot, rotationSpeed * Time.deltaTime);

            horizontalMove = moveDir * currentSpeed;
        }

        // Grounded stick + jump
        if (grounded)
        {
            if (velocity.y < 0f)
                velocity.y = groundedStickForce;

            if (kb.spaceKey.wasPressedThisFrame)
                velocity.y = Mathf.Sqrt(jumpHeight * -2f * gravity);
        }

        velocity.y += gravity * Time.deltaTime;

        // Single combined Move call per frame - calling Move() twice per
        // frame makes isGrounded flicker and breaks jump/move combos.
        Vector3 finalMove = (horizontalMove + new Vector3(0f, velocity.y, 0f)) * Time.deltaTime;
        controller.Move(finalMove);

        // Keep the walk cycle's grounded/sprint state in sync. Redundant
        // with walkCycle.characterController auto-read for grounded, but
        // harmless to call anyway (ignored if that field is assigned there);
        // SetSprinting has no auto-read equivalent, so this call is required
        // for the leg-IK-disable-while-sprinting behavior to work at all.
        if (walkCycle != null)
        {
            walkCycle.SetGrounded(grounded);
            walkCycle.SetSprinting(IsSprinting);
        }
    }
}