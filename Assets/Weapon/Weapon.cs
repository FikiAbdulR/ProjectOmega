using UnityEngine;

/// <summary>
/// Script senjata: definisi posisi muzzle (ujung laras), gizmo arah tembak,
/// serta logika menembak proyektil memakai ProjectilePool dan muzzle flash.
///
/// Bisa dipakai PLAYER (input / ThirdPersonMovement) maupun AI (aiControlled = true,
/// ditembakkan lewat TryFireAt() dari script AI).
/// </summary>
public class Weapon : MonoBehaviour
{
    [Header("Control")]
    [Tooltip("true = senjata dikendalikan script AI (EnemyAI). Input player, aim state, dan requireAimToFire diabaikan.")]
    public bool aiControlled = false;
    [Tooltip("Penyimpangan tambahan (derajat) khusus AI, supaya AI tidak 100% akurat")]
    public float aiExtraSpread = 2f;

    [Header("Muzzle")]
    [Tooltip("Posisi ujung laras, LOKAL terhadap transform ini (mengikuti posisi & rotasi senjata)")]
    public Vector3 muzzleOffset = new Vector3(0f, 0f, 0.5f);

    [Header("Firing")]
    public ProjectilePool projectilePool;
    [Tooltip("Jumlah tembakan per detik")]
    public float fireRate = 10f;
    [Tooltip("true = tahan tombol untuk terus menembak, false = satu klik satu tembakan (hanya player)")]
    public bool automatic = true;
    [Tooltip("Penyimpangan acak arah tembak (derajat). 0 = lurus sempurna")]
    public float spreadAngle = 0.5f;
    [Tooltip("Jumlah proyektil tiap tembakan (isi lebih dari 1 untuk shotgun)")]
    [Min(1)] public int projectilesPerShot = 1;

    [Header("Aiming (player only)")]
    [Tooltip("If assigned (or found on a parent), the aim state is taken from ThirdPersonMovement.IsAiming, so the weapon and the arm IK always use the same aim state")]
    public ThirdPersonMovement aimSource;
    [Tooltip("true = weapon can only shoot while aiming (right click)")]
    public bool requireAimToFire = true;
    [Tooltip("false = hold right click to aim, true = right click toggles aim on/off")]
    public bool toggleAim = false;

    [Header("Muzzle Flash")]
    [Tooltip("Particle System one-shot (Looping dan Play On Awake dimatikan)")]
    public ParticleSystem muzzleFlash;

    [Header("Debug")]
    [Tooltip("Print messages to the Console explaining why the weapon did or did not shoot")]
    public bool debugLogs = true;

    [Header("Gizmo")]
    [Tooltip("Panjang garis arah tembak yang digambar dari muzzle")]
    public float rayLength = 50f;
    public bool alwaysShowGizmo = false; // true = tampil terus, false = hanya saat GameObject dipilih
    public Color muzzlePointColor = Color.red;
    public Color rayColor = new Color(1f, 1f, 0f); // kuning
    public float muzzlePointRadius = 0.03f;

    /// <summary>Posisi muzzle di world space saat ini (ikut posisi & rotasi senjata).</summary>
    public Vector3 MuzzlePosition => transform.TransformPoint(muzzleOffset);

    /// <summary>Arah tembak saat ini (forward senjata di world space).</summary>
    public Vector3 MuzzleDirection => transform.forward;

    /// <summary>True while the player is aiming. Use this for camera zoom, crosshair, etc.</summary>
    public bool IsAiming { get; private set; }

    /// <summary>True jika fire rate sudah terpenuhi dan pool tersedia (berguna untuk AI).</summary>
    public bool IsReady => projectilePool != null && Time.time >= nextFireTime;

    /// <summary>Raised whenever aiming starts (true) or stops (false).</summary>
    public event System.Action<bool> AimChanged;

    float nextFireTime;
    bool triggerHeld;

    void Awake()
    {
        // Jika pool belum di-assign, cari di GameObject yang sama
        if (projectilePool == null)
            projectilePool = GetComponent<ProjectilePool>();

        // Hanya player yang butuh aim source
        if (!aiControlled && aimSource == null)
            aimSource = GetComponentInParent<ThirdPersonMovement>();

        if (projectilePool == null)
            Debug.LogError("Weapon: Projectile Pool is not assigned and no ProjectilePool was found on this GameObject, so nothing can be shot.", this);
    }

    void Update()
    {
        // AI mengendalikan senjata lewat TryFireAt(), tidak perlu input/aim
        if (aiControlled) return;

        // Follow the player's aim state (same one that drives steady/rest arm mode)
        if (aimSource != null)
            SetAiming(aimSource.IsAiming);

#if ENABLE_LEGACY_INPUT_MANAGER && !ENABLE_INPUT_SYSTEM
        // (Only used with the old Input Manager. With the New Input System, use WeaponInput.cs)
        // Right click = aim
        if (Input.GetMouseButtonDown(1)) PressAim();
        if (Input.GetMouseButtonUp(1)) ReleaseAim();

        // Left click = shoot
        if (Input.GetMouseButtonDown(0)) PullTrigger();
        if (Input.GetMouseButtonUp(0)) ReleaseTrigger();
#endif

        if (triggerHeld && automatic)
            TryFire();
    }

    // ---------- Input (player) ----------
    // With the New Input System, add the WeaponInput component, which calls these methods.

    /// <summary>Right mouse button pressed.</summary>
    public void PressAim()
    {
        if (aiControlled || aimSource != null) return; // aim state comes from ThirdPersonMovement
        if (toggleAim) SetAiming(!IsAiming);
        else SetAiming(true);
    }

    /// <summary>Right mouse button released (ignored in toggle mode).</summary>
    public void ReleaseAim()
    {
        if (aiControlled || aimSource != null) return; // aim state comes from ThirdPersonMovement
        if (!toggleAim) SetAiming(false);
    }

    public void SetAiming(bool aiming)
    {
        if (IsAiming == aiming) return;
        IsAiming = aiming;
        AimChanged?.Invoke(aiming);
    }

    /// <summary>Tekan pelatuk. Pada mode semi-auto langsung menembak satu kali.</summary>
    public void PullTrigger()
    {
        if (aiControlled) return;
        triggerHeld = true;
        if (debugLogs) Debug.Log($"Weapon: trigger pulled (aiming = {IsAiming})", this);
        if (!automatic) TryFire();
    }

    /// <summary>Lepas pelatuk.</summary>
    public void ReleaseTrigger()
    {
        triggerHeld = false;
    }

    // ---------- Firing ----------

    /// <summary>Menembak lurus searah senjata (dipakai player). Menghormati requireAimToFire.</summary>
    public bool TryFire()
    {
        if (!aiControlled && requireAimToFire && !IsAiming)
        {
            if (debugLogs && !automatic) Debug.Log("Weapon: blocked - not aiming (hold right click first).", this);
            return false;
        }
        if (!IsReady) return false;

        nextFireTime = Time.time + 1f / Mathf.Max(0.01f, fireRate);
        Fire(MuzzleDirection, spreadAngle);
        return true;
    }

    /// <summary>
    /// Menembak ke sebuah titik di world space (dipakai AI). Arah dihitung dari muzzle ke titik
    /// tersebut, ditambah spreadAngle + aiExtraSpread. Mengabaikan aim state & input.
    /// </summary>
    public bool TryFireAt(Vector3 worldPoint)
    {
        if (!IsReady) return false;

        Vector3 dir = worldPoint - MuzzlePosition;
        if (dir.sqrMagnitude < 0.0001f) dir = MuzzleDirection;

        nextFireTime = Time.time + 1f / Mathf.Max(0.01f, fireRate);
        Fire(dir.normalized, spreadAngle + aiExtraSpread);
        return true;
    }

    void Fire(Vector3 baseDirection, float spreadDeg)
    {
        Vector3 origin = MuzzlePosition;
        Quaternion baseRot = Quaternion.LookRotation(baseDirection, Vector3.up);

        for (int i = 0; i < projectilesPerShot; i++)
        {
            // Arah tembak + spread acak
            Quaternion spread = Quaternion.Euler(
                Random.Range(-spreadDeg, spreadDeg),
                Random.Range(-spreadDeg, spreadDeg),
                0f);
            Vector3 dir = baseRot * spread * Vector3.forward;

            Projectile p = projectilePool.Get();
            if (p != null)
                p.Launch(projectilePool, origin, dir);
            else if (debugLogs)
                Debug.LogWarning("Weapon: pool returned no projectile (is the prefab assigned? is Expandable off and the pool empty?)", this);
        }

        PlayMuzzleFlash(origin, baseRot);
    }

    void PlayMuzzleFlash(Vector3 position, Quaternion rotation)
    {
        if (muzzleFlash == null) return;

        // Pindahkan ke muzzle dan arahkan searah tembakan
        muzzleFlash.transform.SetPositionAndRotation(position, rotation);

        // Stop + Play supaya efek restart bersih walau menembak cepat
        muzzleFlash.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        muzzleFlash.Play(true);
    }

    // ---------- Gizmo ----------

    void OnDrawGizmos()
    {
        if (alwaysShowGizmo) DrawMuzzleGizmo();
    }

    void OnDrawGizmosSelected()
    {
        if (!alwaysShowGizmo) DrawMuzzleGizmo();
    }

    void DrawMuzzleGizmo()
    {
        Vector3 muzzlePos = MuzzlePosition;

        // Titik muzzle
        Gizmos.color = muzzlePointColor;
        Gizmos.DrawSphere(muzzlePos, muzzlePointRadius);

        // Garis arah tembak lurus ke depan sejauh rayLength
        Gizmos.color = rayColor;
        Vector3 rayEnd = muzzlePos + MuzzleDirection * rayLength;
        Gizmos.DrawLine(muzzlePos, rayEnd);
    }
}