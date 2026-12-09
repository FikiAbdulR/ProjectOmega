using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Connects actions from your Input Actions asset (e.g. PlayerControls) to Weapon.
/// Drag the "Attack" action into Fire Action. Aim Action is optional, because
/// Weapon normally takes its aim state from ThirdPersonMovement.
///
/// Add this component to the same GameObject as Weapon (or assign Weapon manually).
/// </summary>
public class WeaponInput : MonoBehaviour
{
    public Weapon weapon;

    [Tooltip("Action that fires the weapon, e.g. PlayerControls/Player/Attack")]
    public InputActionReference fireAction;

    [Tooltip("Optional. Leave empty if aiming is handled by ThirdPersonMovement")]
    public InputActionReference aimAction;

    void Awake()
    {
        if (weapon == null)
            weapon = GetComponent<Weapon>();

        if (fireAction == null)
            Debug.LogError("WeaponInput: Fire Action is not assigned. Drag the Attack action from your Input Actions asset into it.", this);
    }

    void OnEnable()
    {
        if (fireAction != null)
        {
            fireAction.action.performed += OnFirePressed;
            fireAction.action.canceled += OnFireReleased;
            fireAction.action.Enable(); // safe to call even if a PlayerInput already enabled it
        }

        if (aimAction != null)
        {
            aimAction.action.performed += OnAimPressed;
            aimAction.action.canceled += OnAimReleased;
            aimAction.action.Enable();
        }
    }

    void OnDisable()
    {
        // Only unsubscribe. We don't Disable() the actions because other scripts
        // (PlayerInput, melee, etc.) may be using the same action.
        if (fireAction != null)
        {
            fireAction.action.performed -= OnFirePressed;
            fireAction.action.canceled -= OnFireReleased;
        }

        if (aimAction != null)
        {
            aimAction.action.performed -= OnAimPressed;
            aimAction.action.canceled -= OnAimReleased;
        }

        // Make sure the weapon isn't left firing if this component is turned off
        if (weapon != null)
            weapon.ReleaseTrigger();
    }

    void OnAimPressed(InputAction.CallbackContext ctx) => weapon.PressAim();
    void OnAimReleased(InputAction.CallbackContext ctx) => weapon.ReleaseAim();
    void OnFirePressed(InputAction.CallbackContext ctx) => weapon.PullTrigger();
    void OnFireReleased(InputAction.CallbackContext ctx) => weapon.ReleaseTrigger();
}