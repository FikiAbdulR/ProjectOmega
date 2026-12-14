using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Animations.Rigging;

/// <summary>
/// Mengatur weight satu atau lebih TwoBoneIKConstraint DAN MultiAimConstraint
/// berdasarkan status aim, terpisah dari script movement. Pasang di
/// GameObject mana saja pada mecha (root, atau rig GameObject - bebas,
/// tidak bergantung pada CharacterController).
///
/// TwoBoneIKConstraint biasanya dipakai untuk menekuk lengan ke posisi
/// pegangan senjata, sedangkan MultiAimConstraint biasanya dipakai untuk
/// mengarahkan bone seperti kepala/torso/senjata agar menghadap target aim.
/// Keduanya didukung sekaligus di sini supaya satu tombol aim mengontrol
/// semuanya bersamaan.
///
/// PLAYER: useOwnInput = true -> klik kanan (atau Left Trigger gamepad) DITAHAN
/// -> weight menuju 1. Dilepas -> weight menuju 0.
/// AI: useOwnInput = false -> EnemyAI memanggil SetAiming(true/false).
/// Transisi di-blend halus, tidak snap.
/// </summary>
public class AimIK : MonoBehaviour
{
    [Header("Target Constraint")]
    [Tooltip("Satu atau lebih TwoBoneIKConstraint yang diaktifkan saat aim (mis. lengan kiri & kanan)")]
    public TwoBoneIKConstraint[] constraints;

    [Tooltip("Satu atau lebih MultiAimConstraint yang diaktifkan saat aim (mis. kepala, torso, atau senjata menghadap target)")]
    public MultiAimConstraint[] multiAimConstraints;

    [Header("Blending")]
    [Tooltip("Kecepatan transisi weight per detik (1 = butuh 1 detik dari 0 ke 1)")]
    public float weightSpeed = 8f;

    [Header("Input")]
    [Tooltip("true = baca input sendiri (klik kanan / Left Trigger) untuk player. false = status aim dikontrol dari luar lewat SetAiming() (mis. EnemyAI)")]
    public bool useOwnInput = true;

    InputAction aimAction;

    /// <summary>True selama tombol aim ditahan / AI sedang aim. Script lain (kamera FOV, animasi, dsb.) bisa membaca ini.</summary>
    public bool IsAiming { get; private set; }

    /// <summary>Weight IK saat ini (0-1), dipakai AI untuk menunggu lengan siap.</summary>
    public float CurrentWeight { get; private set; }

    /// <summary>True jika blend sudah hampir penuh (siap menembak).</summary>
    public bool IsAimReady => CurrentWeight >= 0.95f;

    void Awake()
    {
        if (!useOwnInput) return;

        aimAction = new InputAction("Aim", InputActionType.Button);
        aimAction.AddBinding("<Mouse>/rightButton");
        aimAction.AddBinding("<Gamepad>/leftTrigger");
    }

    void OnEnable()
    {
        if (useOwnInput) aimAction?.Enable();
    }
    void OnDisable() => aimAction?.Disable();
    void OnDestroy() => aimAction?.Dispose();

    void Update()
    {
        if (useOwnInput && aimAction != null)
            IsAiming = aimAction.IsPressed();

        float targetWeight = IsAiming ? 1f : 0f;
        float step = weightSpeed * Time.deltaTime;

        CurrentWeight = Mathf.MoveTowards(CurrentWeight, targetWeight, step);

        if (constraints != null)
        {
            foreach (var c in constraints)
            {
                if (c == null) continue;
                c.weight = Mathf.MoveTowards(c.weight, targetWeight, step);
            }
        }

        if (multiAimConstraints != null)
        {
            foreach (var c in multiAimConstraints)
            {
                if (c == null) continue;
                c.weight = Mathf.MoveTowards(c.weight, targetWeight, step);
            }
        }
    }

    /// <summary>
    /// Dipanggil EnemyAI saat Awake: matikan input sendiri dan serahkan kontrol aim
    /// ke script luar (SetAiming). Tidak bergantung pada urutan Awake atau checkbox Inspector.
    /// </summary>
    public void TakeExternalControl()
    {
        useOwnInput = false;
        aimAction?.Disable();
    }

    /// <summary>
    /// Panggil ini dari script lain (mis. EnemyAI / MechaMovement) kalau useOwnInput
    /// dimatikan dan status aim ingin dikontrol dari luar.
    /// </summary>
    public void SetAiming(bool aiming)
    {
        if (useOwnInput) return; // input internal yang berkuasa kalau aktif
        IsAiming = aiming;
    }

    /// <summary>
    /// Sets the given transform as the source object of every MultiAimConstraint in
    /// multiAimConstraints (each existing source entry is pointed at it; if a constraint has no
    /// source entry, one is added with weight 1). Rebuilds the rig once if anything changed.
    /// Used by EnemyAI to make all aim constraints look at the current target.
    /// </summary>
    public void SetAimTarget(Transform source)
    {
        if (source == null || multiAimConstraints == null) return;

        RigBuilder builder = null;
        bool changed = false;

        foreach (var c in multiAimConstraints)
        {
            if (c == null) continue;

            var sources = c.data.sourceObjects;
            if (sources.Count == 0)
            {
                sources.Add(new WeightedTransform(source, 1f));
            }
            else
            {
                for (int i = 0; i < sources.Count; i++)
                    sources.SetTransform(i, source);
            }
            c.data.sourceObjects = sources;
            changed = true;

            if (builder == null) builder = c.GetComponentInParent<RigBuilder>();
        }

        // Animation Rigging must rebuild its graph for new source objects to take effect
        if (changed)
        {
            if (builder == null) builder = GetComponentInParent<RigBuilder>();
            if (builder != null) builder.Build();
            else Debug.LogWarning("AimIK: no RigBuilder found, source objects were set but the rig was not rebuilt.", this);
        }
    }
}