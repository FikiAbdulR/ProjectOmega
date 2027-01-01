using UnityEngine;

public class SprintEffect : MonoBehaviour
{
    [Header("References (isi salah satu)")]
    public ThirdPersonMovement playerMovement; // isi kalau dipakai player
    public EnemyAI enemyAI;                    // isi kalau dipakai AI
    public ParticleSystem dustParticles;       // Loop = true, Play On Awake = false

    [Header("Trigger Conditions")]
    public bool requireGrounded = true;
    public bool allowDuringAimSlowMovement = true;

    bool particlesActive;

    void Awake()
    {
        // Auto-cari kalau dua-duanya kosong
        if (playerMovement == null && enemyAI == null)
        {
            playerMovement = GetComponentInParent<ThirdPersonMovement>();
            if (playerMovement == null)
                enemyAI = GetComponentInParent<EnemyAI>();
        }

        //if (playerMovement == null && enemyAI == null)
        //    Debug.LogWarning("SprintEffect: isi playerMovement atau enemyAI.", this);
    }

    void Update()
    {
        if (dustParticles == null) return;

        bool sprinting, grounded, aiming, aimSlow;

        if (playerMovement != null)
        {
            sprinting = playerMovement.IsSprinting;
            grounded = playerMovement.IsGrounded;
            aiming = playerMovement.IsAiming;
            aimSlow = playerMovement.IsAimMovingSlow;
        }
        else if (enemyAI != null)
        {
            sprinting = enemyAI.IsSprinting;
            grounded = enemyAI.IsGrounded;
            aiming = enemyAI.IsAiming;
            aimSlow = false;
        }
        else return;

        bool groundedOk = !requireGrounded || grounded;
        bool aimSlowBlocked = !allowDuringAimSlowMovement && aiming && aimSlow;
        bool wantActive = sprinting && groundedOk && !aimSlowBlocked;

        if (wantActive == particlesActive) return;
        particlesActive = wantActive;

        if (particlesActive)
            dustParticles.Play();
        else
            dustParticles.Stop(true, ParticleSystemStopBehavior.StopEmitting);
    }
}