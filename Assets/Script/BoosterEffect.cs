using UnityEngine;
using UnityEngine.InputSystem;

public class BoosterEffect : MonoBehaviour
{
    [Header("References")]
    public ThirdPersonMovement playerMovement; // auto-cari di parent kalau kosong

    [Header("Particle Systems (Loop = true, Play On Awake = false)")]
    public ParticleSystem[] mainBoosters;   // aktif di mode Booster
    public ParticleSystem[] leftBoosters;   // aktif di mode Hover
    public ParticleSystem[] rightBoosters;  // aktif di mode Hover

    [Header("Input")]
    public Key forwardKey = Key.W;
    public Key backwardKey = Key.S;
    public Key leftKey = Key.A;
    public Key rightKey = Key.D;

    [Header("Hover / Strafe")]
    [Tooltip("true: A -> leftBoosters. false: A -> rightBoosters (arah dorong berlawanan).")]
    public bool sameSideAsKey = true;

    [Tooltip("Booster samping hanya menyala saat A/D ditekan. Kalau false, menyala saat hover meski hanya W/S.")]
    public bool sideOnlyOnStrafeKeys = true;

    [Header("Perilaku Particle")]
    public bool affectChildren = true;
    public bool clearOnStop = false;

    [Header("Debug")]
    public bool logStates = false;

    bool mainActive, leftActive, rightActive;
    bool lastMain, lastLeft, lastRight;

    public bool IsBoosting { get; private set; } // Shift + bergerak
    public bool IsHovering { get; private set; } // Shift + bergerak + aim

    void Awake()
    {
        if (playerMovement == null)
            playerMovement = GetComponentInParent<ThirdPersonMovement>();
    }

    void Update()
    {
        var kb = Keyboard.current;
        var mouse = Mouse.current;

        bool shift = false, left = false, right = false, fwd = false, back = false;
        if (kb != null)
        {
            shift = kb.leftShiftKey.isPressed || kb.rightShiftKey.isPressed;
            left = kb[leftKey].isPressed;
            right = kb[rightKey].isPressed;
            fwd = kb[forwardKey].isPressed;
            back = kb[backwardKey].isPressed;
        }

        // Aim: pakai dari ThirdPersonMovement kalau ada, kalau tidak baca mouse langsung
        bool aiming = playerMovement != null
            ? playerMovement.IsAiming
            : (mouse != null && mouse.rightButton.isPressed);

        bool moving = fwd || back || left || right;

        // Tentukan mode
        IsBoosting = shift && moving && !aiming;  // mode Booster
        IsHovering = shift && moving && aiming;   // mode Hover/Strafe

        // Booster utama: hanya di mode Booster, otomatis mati saat hover
        bool wantMain = IsBoosting;

        // Booster samping: hanya di mode Hover
        bool wantLeft = false, wantRight = false;
        if (IsHovering)
        {
            bool strafing = left ^ right; // A+D bersamaan saling membatalkan

            if (strafing)
            {
                wantLeft = sameSideAsKey ? left : !left;
                wantRight = !wantLeft;
            }
            else if (!sideOnlyOnStrafeKeys)
            {
                wantLeft = wantRight = true;
            }
        }

        if (logStates && (wantMain != lastMain || wantLeft != lastLeft || wantRight != lastRight))
        {
            Debug.Log($"Booster -> main:{wantMain} left:{wantLeft} right:{wantRight} | shift:{shift} aim:{aiming} moving:{moving}", this);
            lastMain = wantMain; lastLeft = wantLeft; lastRight = wantRight;
        }

        Apply(mainBoosters, ref mainActive, wantMain);
        Apply(leftBoosters, ref leftActive, wantLeft);
        Apply(rightBoosters, ref rightActive, wantRight);
    }

    void Apply(ParticleSystem[] group, ref bool current, bool want)
    {
        if (want == current) return;
        current = want;
        if (group == null) return;

        foreach (var ps in group)
        {
            if (ps == null) continue;

            if (current)
                ps.Play(affectChildren);
            else
                ps.Stop(affectChildren, clearOnStop
                    ? ParticleSystemStopBehavior.StopEmittingAndClear
                    : ParticleSystemStopBehavior.StopEmitting);
        }
    }

    void OnDisable()
    {
        Apply(mainBoosters, ref mainActive, false);
        Apply(leftBoosters, ref leftActive, false);
        Apply(rightBoosters, ref rightActive, false);
    }
}