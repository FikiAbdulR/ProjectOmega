using UnityEngine;

/// <summary>
/// Procedural walking untuk mecha 2 kaki.
/// Pasang di GameObject root (yang bergerak). Kaki bergantian: Kanan -> Kiri -> Kanan ...
/// Ritme langkah (durasi) selalu tetap, hanya JARAK langkah yang memanjang saat body makin cepat,
/// sehingga saat lari mecha seperti berjalan di gravitasi rendah: langkah standar, jarak jauh,
/// dan setiap kaki tetap menapak tanah.
/// </summary>
public class ProceduralWalker : MonoBehaviour
{
    [System.Serializable]
    public class Foot
    {
        [Tooltip("Transform IK target kaki (bukan bone-nya)")]
        public Transform target;

        [Tooltip("Offset posisi tapak (lokal terhadap body): X = samping (+kanan), Y = tinggi dari tanah, Z = depan/belakang")]
        public Vector3 footOffset = Vector3.zero;

        [HideInInspector] public Vector3 localHome;   // posisi 'rest' relatif terhadap body
        [HideInInspector] public Vector3 planted;     // posisi kaki saat menapak (world)
        [HideInInspector] public Vector3 stepStart;
        [HideInInspector] public Vector3 stepEnd;
        [HideInInspector] public float progress;      // 0..1
        [HideInInspector] public float duration;      // durasi langkah ini
        [HideInInspector] public bool stepping;
    }

    [Header("Kaki (urutan: kanan dulu, lalu kiri)")]
    public Foot rightFoot;
    public Foot leftFoot;

    [Header("Deteksi gerak")]
    [Tooltip("Di atas kecepatan ini, kaki langsung melangkah bergantian")]
    public float moveSpeedThreshold = 0.1f;
    [Tooltip("Makin besar, makin cepat kecepatan terdeteksi (kaki lebih responsif)")]
    public float velocitySmoothing = 25f;

    [Header("Langkah")]
    [Tooltip("Durasi ayunan satu kaki. TETAP di semua kecepatan (jalan maupun lari)")]
    public float stepDuration = 0.3f;
    public float stepHeight = 0.35f;
    [Tooltip("0 = gerak kaki linear (cepat sejak awal), 1 = ease in-out penuh (pelan di awal/akhir)")]
    [Range(0f, 1f)] public float easeAmount = 0.4f;
    [Tooltip("Kaki mendarat di depan posisi rest sejauh (kecepatan x durasi x nilai ini). 0.5 = simetris, kaki mendarat di depan lalu berakhir di belakang body")]
    [Range(0f, 1f)] public float strideLeadFactor = 0.5f;
    [Tooltip("Batas jarak maksimum pendaratan dari posisi rest (naikkan kalau ingin langkah lari lebih jauh)")]
    public float maxStepDistance = 2.5f;
    [Tooltip("Saat berhenti, kaki merapat kalau jaraknya dari rest melebihi ini")]
    public float idleThreshold = 0.1f;
    [Tooltip("Toleransi ekstra jangkauan kaki di luar jarak normal langkah. Kalau terlewati, kaki dipaksa melangkah walau bukan gilirannya")]
    public float maxFootDistance = 0.8f;

    [Header("Ground (opsional)")]
    public LayerMask groundMask = ~0;
    public float raycastUp = 1.5f;
    public float raycastDown = 4f;

    Foot[] feet;
    int nextFoot = 0;          // 0 = kanan, 1 = kiri
    Vector3 lastPos;
    Vector3 velocity;

    void Start()
    {
        feet = new[] { rightFoot, leftFoot };
        foreach (var f in feet)
        {
            f.localHome = transform.InverseTransformPoint(f.target.position);
            f.planted = f.target.position;
        }
        lastPos = transform.position;
    }

    void LateUpdate()
    {
        float dt = Mathf.Max(Time.deltaTime, 0.0001f);

        // Kecepatan body (horizontal), dihaluskan sedikit
        Vector3 raw = (transform.position - lastPos) / dt;
        raw.y = 0f;
        velocity = Vector3.Lerp(velocity, raw, 1f - Mathf.Exp(-velocitySmoothing * dt));
        lastPos = transform.position;
        bool moving = velocity.magnitude > moveSpeedThreshold;

        // 1) Update kaki yang sedang melangkah
        bool anyStepping = false;
        foreach (var f in feet)
        {
            if (!f.stepping) continue;

            f.progress += dt / f.duration;
            float t = Mathf.Clamp01(f.progress);

            // Titik pendaratan terus diperbarui mengikuti body -> tidak tertinggal
            f.stepEnd = GetLanding(f, (1f - t) * f.duration);

            float eased = Mathf.Lerp(t, Mathf.SmoothStep(0f, 1f, t), easeAmount);
            Vector3 pos = Vector3.Lerp(f.stepStart, f.stepEnd, eased);
            pos.y += Mathf.Sin(t * Mathf.PI) * stepHeight;
            f.target.position = pos;

            if (t >= 1f)
            {
                f.stepping = false;
                f.planted = f.stepEnd;
                f.target.position = f.planted;
            }
            else anyStepping = true;
        }

        // 2) Kaki yang menapak dikunci di posisi dunia
        foreach (var f in feet)
            if (!f.stepping) f.target.position = f.planted;

        // 3) Mulai langkah baru (bergantian, satu kaki dalam satu waktu)
        if (!anyStepping)
        {
            Foot f = feet[nextFoot];
            bool start;

            if (moving)
            {
                start = true; // sedang bergerak -> langsung melangkah
            }
            else
            {
                Vector3 diff = GetHome(f) - f.planted;
                diff.y = 0f;
                start = diff.magnitude > idleThreshold; // diam -> rapatkan kalau melenceng
            }

            if (start) StartStep(f);
        }

        // 4) Pengaman: kaki yang sudah terlalu jauh (kaki 'melayang' / kaki tertarik)
        //    dipaksa melangkah walau bukan gilirannya
        //    Jangkauan normal ikut membesar sesuai panjang langkah pada kecepatan saat ini
        float reach = maxFootDistance + velocity.magnitude * stepDuration * strideLeadFactor;
        foreach (var f in feet)
        {
            if (f.stepping) continue;
            Vector3 diff = GetHome(f) - f.planted;
            diff.y = 0f;
            if (diff.magnitude > reach) StartStep(f);
        }
    }

    void StartStep(Foot f)
    {
        f.duration = stepDuration;
        f.stepStart = f.planted;
        f.stepEnd = GetLanding(f, f.duration);
        f.progress = 0f;
        f.stepping = true;
        nextFoot = (f == rightFoot) ? 1 : 0; // giliran kaki satunya
    }

    // Posisi rest kaki di dunia + offset X/Z (mengikuti rotasi body)
    Vector3 GetHome(Foot f)
    {
        Vector3 planar = new Vector3(f.footOffset.x, 0f, f.footOffset.z);
        return transform.TransformPoint(f.localHome) + transform.TransformDirection(planar);
    }

    // Titik pendaratan: posisi rest kaki pada saat mendarat + sedikit di depan
    Vector3 GetLanding(Foot f, float timeLeft)
    {
        Vector3 p = GetHome(f);
        Vector3 offset = velocity * (timeLeft + stepDuration * strideLeadFactor);
        p += Vector3.ClampMagnitude(offset, maxStepDistance);

        if (Physics.Raycast(p + Vector3.up * raycastUp, Vector3.down, out RaycastHit hit,
                            raycastUp + raycastDown, groundMask))
            p.y = hit.point.y;

        p.y += f.footOffset.y; // tinggi tapak dari permukaan tanah
        return p;
    }

    void OnDrawGizmosSelected()
    {
        if (!Application.isPlaying || feet == null) return;
        Gizmos.color = Color.yellow;
        foreach (var f in feet)
            Gizmos.DrawWireSphere(GetHome(f), 0.08f);
    }
}