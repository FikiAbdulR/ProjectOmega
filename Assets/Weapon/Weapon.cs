using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

public enum WeaponStatus { Ready, Reloading, Empty }

/// <summary>
/// Script senjata: muzzle, gizmo arah tembak, menembak proyektil memakai ProjectilePool,
/// muzzle flash, amunisi, dan reload.
///
/// Bisa dipakai PLAYER (input / ThirdPersonMovement) maupun AI (aiControlled = true,
/// ditembakkan lewat TryFire() atau TryFireAt() dari script AI).
/// </summary>
public class Weapon : MonoBehaviour
{
    [Header("Info")]
    public string weaponName = "Rifle";

    [Header("Control")]
    [Tooltip("true = senjata dikendalikan script AI (EnemyAI). Input player, aim state, dan requireAimToFire diabaikan.")]
    public bool aiControlled = false;
    [Tooltip("Penyimpangan tambahan (derajat) khusus AI, supaya AI tidak 100% akurat")]
    public float aiExtraSpread = 2f;

    [Header("Ammo")]
    [Min(1)] public int magazineSize = 30;
    [Tooltip("Peluru cadangan di luar magazine")]
    [Min(0)] public int reserveAmmo = 90;
    public bool infiniteReserve = false; // cocok untuk AI
    [Tooltip("Lama reload dalam detik")]
    public float reloadTime = 2f;
    public bool autoReload = true;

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

    [Header("Audio")]
    public AudioSource audioSource;
    public AudioClip shootClip;
    public AudioClip reloadClip;
    public AudioClip emptyClip; // opsional, bunyi "klik"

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

    public int CurrentAmmo { get; private set; }
    public bool IsReloading { get; private set; }

    public WeaponStatus Status =>
        IsReloading ? WeaponStatus.Reloading :
        CurrentAmmo <= 0 ? WeaponStatus.Empty : WeaponStatus.Ready;

    /// <summary>0..1 selama reload.</summary>
    public float ReloadProgress =>
        IsReloading ? Mathf.Clamp01((Time.time - reloadStartTime) / Mathf.Max(0.01f, reloadTime)) : 0f;

    /// <summary>True jika bisa menembak sekarang (berguna untuk AI).</summary>
    public bool IsReady => projectilePool != null && Time.time >= nextFireTime && Status == WeaponStatus.Ready;

    /// <summary>Raised whenever aiming starts (true) or stops (false).</summary>
    public event System.Action<bool> AimChanged;

    float nextFireTime;
    float reloadStartTime;
    bool triggerHeld;

    void Awake()
    {
        CurrentAmmo = magazineSize;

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
        // Reload berjalan untuk player maupun AI
        if (IsReloading && ReloadProgress >= 1f)
            FinishReload();

        // AI mengendalikan senjata lewat TryFire(), tidak perlu input/aim
        if (aiControlled) return;

        // Follow the player's aim state (same one that drives steady/rest arm mode)
        if (aimSource != null)
            SetAiming(aimSource.IsAiming);

#if ENABLE_INPUT_SYSTEM
        if (Keyboard.current != null && Keyboard.current.rKey.wasPressedThisFrame)
            Reload();
#endif

#if ENABLE_LEGACY_INPUT_MANAGER && !ENABLE_INPUT_SYSTEM
        // (Only used with the old Input Manager. With the New Input System, use WeaponInput.cs)
        // Right click = aim
        if (Input.GetMouseButtonDown(1)) PressAim();
        if (Input.GetMouseButtonUp(1)) ReleaseAim();

        // Left click = shoot
        if (Input.GetMouseButtonDown(0)) PullTrigger();
        if (Input.GetMouseButtonUp(0)) ReleaseTrigger();

        if (Input.GetKeyDown(KeyCode.R)) Reload();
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
        if (Status == WeaponStatus.Empty && audioSource != null && emptyClip != null)
            audioSource.PlayOneShot(emptyClip);
    }

    /// <summary>Lepas pelatuk.</summary>
    public void ReleaseTrigger()
    {
        triggerHeld = false;
    }

    // ---------- Ammo ----------

    public void Reload()
    {
        if (IsReloading || CurrentAmmo >= magazineSize) return;
        if (!infiniteReserve && reserveAmmo <= 0) return;

        IsReloading = true;
        reloadStartTime = Time.time;

        if (audioSource != null && reloadClip != null)
        {
            audioSource.pitch = 1f;
            audioSource.PlayOneShot(reloadClip);
        }
    }

    /// <summary>Untuk pickup amunisi.</summary>
    public void AddAmmo(int amount)
    {
        reserveAmmo += Mathf.Max(0, amount);
        if (autoReload && CurrentAmmo <= 0) Reload();
    }

    void FinishReload()
    {
        int needed = magazineSize - CurrentAmmo;
        int loaded = infiniteReserve ? needed : Mathf.Min(needed, reserveAmmo);

        CurrentAmmo += loaded;
        if (!infiniteReserve) reserveAmmo -= loaded;
        IsReloading = false;
    }

    // ---------- Firing ----------

    /// <summary>Menembak lurus searah senjata. Menghormati requireAimToFire untuk player.</summary>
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

        if (audioSource != null && shootClip != null)
        {
            audioSource.pitch = Random.Range(0.95f, 1.05f); // supaya tidak monoton
            audioSource.PlayOneShot(shootClip);
        }

        // Satu tembakan = satu peluru (termasuk shotgun)
        CurrentAmmo--;
        if (CurrentAmmo <= 0 && autoReload) Reload();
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