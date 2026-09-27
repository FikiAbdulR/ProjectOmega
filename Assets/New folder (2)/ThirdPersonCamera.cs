using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering.PostProcessing;

/// <summary>
/// Third-person orbit camera: follows a target, rotates based on mouse
/// movement (new Input System), and smooths that rotation so the camera
/// doesn't snap instantly to raw mouse input.
///
/// Attach this directly to the Camera GameObject.
/// </summary>
public class ThirdPersonCamera : MonoBehaviour
{
    [Header("Target")]
    public Transform target;                                   // the player's root/body
    public Vector3 targetOffset = new Vector3(0f, 1.5f, 0f);    // pivot point (e.g. chest height)
    public ThirdPersonMovement movement;                        // read-only source of IsSprinting state

    [Header("Sprint FX")]
    public PostProcessVolume sprintVolume;              // URP/HDRP Volume - weight is set to 1 while sprinting, 0 otherwise
    public float sprintVolumeSmoothTime = 0.15f;
    public Camera cam;                       // auto-fills from this GameObject if left empty
    public float baseFov = 60f;
    public float sprintFovMultiplier = 1.15f; // FOV = baseFov * this while sprinting
    public float sprintFovSmoothTime = 0.15f;

    float volumeWeightVelocity;
    float fovVelocity;

    [Header("Mouse Look")]
    public float mouseSensitivity = 2f;
    public float minPitch = -30f;
    public float maxPitch = 60f;

    [Header("Smoothing")]
    public float rotationSmoothTime = 0.08f; // higher = laggier/smoother follow, lower = snappier

    [Header("Distance")]
    public float distance = 4f;
    public bool useCollision = true;
    public LayerMask collisionMask;
    public float collisionRadius = 0.2f;

    float yaw, pitch;                 // current, smoothed values actually applied
    float targetYaw, targetPitch;     // raw values accumulated straight from mouse input
    float yawVelocity, pitchVelocity; // SmoothDampAngle internal state

    void Start()
    {
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;

        Vector3 angles = transform.eulerAngles;
        yaw = targetYaw = angles.y;
        pitch = targetPitch = angles.x;

        if (cam == null)
            cam = GetComponent<Camera>();
        if (cam != null)
            cam.fieldOfView = baseFov;
    }

    void LateUpdate()
    {
        if (target == null) return;

        var mouse = Mouse.current;
        if (mouse != null)
        {
            Vector2 mouseDelta = mouse.delta.ReadValue();
            targetYaw += mouseDelta.x * mouseSensitivity * 0.1f;
            targetPitch -= mouseDelta.y * mouseSensitivity * 0.1f;
            targetPitch = Mathf.Clamp(targetPitch, minPitch, maxPitch);
        }

        // Smoothly chase the raw mouse-driven yaw/pitch instead of snapping
        // straight to it - this is what makes the camera feel lagged/smooth.
        yaw = Mathf.SmoothDampAngle(yaw, targetYaw, ref yawVelocity, rotationSmoothTime);
        pitch = Mathf.SmoothDampAngle(pitch, targetPitch, ref pitchVelocity, rotationSmoothTime);

        Quaternion rotation = Quaternion.Euler(pitch, yaw, 0f);
        Vector3 pivot = target.position + targetOffset;

        float finalDistance = distance;
        if (useCollision)
        {
            Vector3 dir = (pivot - rotation * Vector3.forward * distance - pivot).normalized;
            if (Physics.SphereCast(pivot, collisionRadius, dir, out RaycastHit hit, distance, collisionMask))
                finalDistance = hit.distance;
        }

        transform.position = pivot - rotation * Vector3.forward * finalDistance;
        transform.rotation = rotation;

        ApplySprintFx();
    }

    void ApplySprintFx()
    {
        bool sprinting = movement != null && movement.IsSprinting;

        if (sprintVolume != null)
        {
            float targetWeight = sprinting ? 1f : 0f;
            sprintVolume.weight = Mathf.SmoothDamp(sprintVolume.weight, targetWeight, ref volumeWeightVelocity, sprintVolumeSmoothTime);
        }

        if (cam != null)
        {
            float targetFov = sprinting ? baseFov * sprintFovMultiplier : baseFov;
            cam.fieldOfView = Mathf.SmoothDamp(cam.fieldOfView, targetFov, ref fovVelocity, sprintFovSmoothTime);
        }
    }
}