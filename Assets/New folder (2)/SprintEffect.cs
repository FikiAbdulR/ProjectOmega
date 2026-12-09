using UnityEngine;

/// <summary>
/// Plays a ParticleSystem (or any effect) while the character is sprinting,
/// optionally requiring it to also be grounded, and stops it (letting
/// already-emitted particles finish naturally) otherwise. Kept fully
/// separate from ThirdPersonMovement: this script only READS its public
/// IsSprinting/IsGrounded state, so movement logic stays free of any
/// VFX/ParticleSystem concerns, and this component can be disabled, swapped
/// out, or reused elsewhere without touching movement code.
///
/// Attach to whatever GameObject you like (the particle system's own object,
/// or the player root) and assign both references in the Inspector.
/// </summary>
public class SprintEffect : MonoBehaviour
{
    [Header("References")]
    public ThirdPersonMovement movement;   // read-only source of truth for sprint/ground state
    public ParticleSystem dustParticles;   // Loop = true, Play On Awake = false (this script controls start/stop)

    [Header("Trigger Conditions")]
    public bool requireGrounded = true; // true: effect only plays while sprinting AND grounded (e.g. ground dust).
                                        // false: effect plays whenever sprinting, regardless of ground state
                                        // (e.g. a wind/speed-line effect that should keep going through a jump).
    public bool allowDuringAimSlowMovement = true; // false: force the effect OFF while aiming and moving
                                                   // backward/sideways (the reduced-speed state) - even if
                                                   // other conditions would otherwise trigger it. Useful if
                                                   // e.g. this effect looks wrong/too strong at the slower
                                                   // ADS strafe speed and you'd rather suppress it there.

    bool particlesActive; // tracks last Play/Stop state so we only call them on transitions, not every frame

    void Update()
    {
        if (movement == null || dustParticles == null) return;

        bool groundedOk = !requireGrounded || movement.IsGrounded;
        bool aimSlowBlocked = !allowDuringAimSlowMovement && movement.IsAiming && movement.IsAimMovingSlow;
        bool wantActive = movement.IsSprinting && groundedOk && !aimSlowBlocked;

        if (wantActive == particlesActive) return; // no state change -> do nothing, avoid re-triggering Play() every frame

        particlesActive = wantActive;

        if (particlesActive)
        {
            dustParticles.Play();
        }
        else
        {
            // StopEmitting (not StopEmittingAndClear): stop spawning new
            // particles, but let ones already in flight fade out on their
            // own lifetime instead of vanishing the instant the condition
            // flips - looks far less abrupt.
            dustParticles.Stop(true, ParticleSystemStopBehavior.StopEmitting);
        }
    }
}