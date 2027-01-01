using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Simple camera-relative third person movement using CharacterController,
/// using Unity's new Input System package (polled via Keyboard.current /
/// Mouse.current, no .inputactions asset required).
/// WASD to move, Space to jump, Shift to sprint, hold Right Mouse to aim.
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
    public float rotationSpeed = 10f; // higher = snappier turning to face movement direction (non-aiming)

    [Header("Sprint")]
    public EnergyMeter energyMeter;
    public float sprintMultiplier = 1.8f; // moveSpeed is multiplied by this while sprinting
    public bool sprintOnlyWhenGrounded = true; // if true, holding Shift mid-air does nothing (no air-sprint)

    [Header("Aim")]
    public bool sprintDisabledWhileAiming = false; // false: sprint still allowed while aiming, but at aimSprintMultiplier instead of the full sprintMultiplier. true: sprint fully blocked while aiming (old behavior).
    public float aimSprintMultiplier = 1.3f; // used INSTEAD OF sprintMultiplier when sprinting while aiming - should be lower than sprintMultiplier for a "slightly faster than walk, not full sprint" ADS-sprint feel
    public float aimRotationSpeed = 15f; // how fast the body snaps to face the camera's yaw while aiming - higher = snappier
    [Range(0.1f, 1f)]
    public float aimStrafeSpeedMultiplier = 0.6f; // speed multiplier while aiming and moving backward/sideways (not purely forward) - typical shooter "can't backpedal as fast while ADS"
    public float aimSlowThreshold = 0.6f; // how much "non-forward" input (0-1) counts as "moving slow" for IsAimMovingSlow - see ComputeAimSpeedMultiplier

    [Header("Jump")]
    public float jumpHeight = 1.2f;

    [Header("Gravity")]
    public float gravity = -9.81f;
    public float groundedStickForce = -2f; // small downward force to keep controller grounded

    CharacterController controller;
    Vector3 velocity;

    public bool IsSprinting { get; private set; } // exposed in case other scripts (animator, FOV kick, VFX, etc.) want it too
    public bool IsGrounded { get; private set; }   // exposed the same way, so other scripts don't need their own ground check
    public bool IsAiming { get; private set; }     // exposed for arm IK aim scripts, animator, camera FOV, etc.
    public bool IsAimMovingSlow { get; private set; } // true while aiming AND moving backward/sideways enough to be speed-reduced - for VFX/animation to react to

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

        var mouse = Mouse.current;
        IsAiming = mouse != null && mouse.rightButton.isPressed;

        float h = (kb.dKey.isPressed ? 1f : 0f) - (kb.aKey.isPressed ? 1f : 0f);
        float v = (kb.wKey.isPressed ? 1f : 0f) - (kb.sKey.isPressed ? 1f : 0f);
        Vector3 inputDir = new Vector3(h, 0f, v);
        if (inputDir.sqrMagnitude > 1f) inputDir.Normalize();

        bool isMoving = inputDir.sqrMagnitude >= 0.01f;
        bool shiftHeld = kb.leftShiftKey.isPressed || kb.rightShiftKey.isPressed;

        // Sprint only counts while actually moving (holding Shift while
        // standing still shouldn't flip any sprint-only visuals/logic), and
        // optionally only while grounded (no air-sprint by default). Most
        // shooters also block sprinting while aiming down sights.
        bool grounded = controller.isGrounded;
        IsGrounded = grounded;
        bool sprintBlockedByAim = sprintDisabledWhileAiming && IsAiming;
        bool wantsSprint = shiftHeld && isMoving && !sprintBlockedByAim && (!sprintOnlyWhenGrounded || grounded);
        IsSprinting = wantsSprint && (energyMeter == null || energyMeter.CanBoost);

        if (energyMeter != null)
            energyMeter.Tick(IsSprinting, Time.deltaTime);

        // Aim directional speed: while aiming, forward (W) input keeps full
        // speed, but backward (S) and sideways (A/D) input is slowed - the
        // typical "can't backpedal/strafe as fast while ADS" shooter feel.
        // Diagonal input blends smoothly between the two based on how much
        // of the input is "not purely forward".
        float aimSpeedMultiplier = 1f;
        IsAimMovingSlow = false;
        if (IsAiming && isMoving)
        {
            float forwardWeight = Mathf.Max(v, 0f) / (Mathf.Abs(h) + Mathf.Abs(v));
            float nonForwardWeight = 1f - forwardWeight; // 0 = pure forward, 1 = pure backward/strafe
            aimSpeedMultiplier = Mathf.Lerp(1f, aimStrafeSpeedMultiplier, nonForwardWeight);
            IsAimMovingSlow = nonForwardWeight >= aimSlowThreshold;
        }

        float currentSpeed = moveSpeed * aimSpeedMultiplier;
        if (IsSprinting)
            currentSpeed *= IsAiming ? aimSprintMultiplier : sprintMultiplier;

        float camYaw = cameraTransform != null ? cameraTransform.eulerAngles.y : 0f;
        Vector3 horizontalMove = Vector3.zero;

        if (isMoving)
        {
            // Convert input to camera-relative world direction (ignore camera pitch)
            Vector3 moveDir = Quaternion.Euler(0f, camYaw, 0f) * inputDir;
            moveDir.Normalize();

            if (!IsAiming)
            {
                // Normal mode: rotate the body to face the direction it's moving.
                Quaternion targetRot = Quaternion.LookRotation(moveDir);
                transform.rotation = Quaternion.Slerp(transform.rotation, targetRot, rotationSpeed * Time.deltaTime);
            }
            // While aiming, rotation is handled below instead (always faces
            // camera yaw), so movement here becomes strafing - moving
            // sideways/backwards without turning the body away from the aim.

            horizontalMove = moveDir * currentSpeed;
        }

        if (IsAiming && cameraTransform != null)
        {
            // Force the body to match the camera's yaw - even while standing
            // still - so the arm's aim-IK target stays within a natural
            // rotation range relative to the body. Without this, the body
            // can keep facing an old movement direction while the camera
            // (and therefore the aim point) swings far to the side, forcing
            // the IK to twist the arm hard to reach it - which is what
            // causes the constraint to pop/glitch at extreme angles.
            Quaternion aimRot = Quaternion.Euler(0f, camYaw, 0f);
            transform.rotation = Quaternion.Slerp(transform.rotation, aimRot, aimRotationSpeed * Time.deltaTime);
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