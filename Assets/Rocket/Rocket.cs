using System.Collections.Generic;
using UnityEngine;

[RequireComponent(typeof(Rigidbody))]
public class Rocket : MonoBehaviour
{
    // Semua rocket yang sedang aktif, dipakai oleh MissileWarningUI
    public static readonly List<Rocket> Active = new List<Rocket>();

    [Header("Phase 1 - Scatter (flies in its launch direction)")]
    public float launchSpeed = 8f;
    public float scatterDuration = 0.8f;

    [Header("Phase 2 - Homing + speed up")]
    public float maxSpeed = 30f;
    public float speedUpDuration = 1.5f;
    public float turnSpeed = 120f;

    [Header("Last Known Position")]
    public float trackUpdateInterval = 1f;

    [Header("Heat Seeker")]
    public float seekerRange = 80f;
    [Range(1f, 180f)]
    public float seekerFOV = 60f;

    [Header("Decoy")]
    public float decoyRange = 25f;     // flare hanya bisa mengecoh dalam jarak ini
    public float arriveDistance = 3f;  // jarak ke posisi flare yang dianggap "sudah sampai"

    [Header("General")]
    public float lifetime = 10f;

    [Header("Explosion")]
    public float explosionRadius = 4f;
    public GameObject explosionEffect;
    public float effectLifetime = 3f;

    Transform target;
    Transform owner;
    Transform lockedTransform; // apa yang sedang dikunci
    Vector3 lastKnownPosition;
    float updateTimer;
    float age;
    bool homingStarted;
    bool decoyed;   // pernah mengunci flare, tidak scan lagi
    bool ballistic; // sudah melewati flare, terbang lurus tanpa kendali
    Rigidbody rb;
    MissilePool pool;
    TrailRenderer[] trails;

    void Awake()
    {
        rb = GetComponent<Rigidbody>();
        rb.isKinematic = true;
        trails = GetComponentsInChildren<TrailRenderer>(true);

        foreach (var col in GetComponentsInChildren<Collider>())
            col.isTrigger = true;
    }

    void OnEnable() { Active.Add(this); }
    void OnDisable() { Active.Remove(this); }

    public bool IsLockedOn(Transform player)
    {
        return !decoyed && lockedTransform != null && lockedTransform.IsChildOf(player);
    }

    public void Init(Transform player, Transform launcher)
    {
        target = player;
        owner = launcher;
    }

    public void SetPool(MissilePool missilePool) => pool = missilePool;

    // Reset semua state sebelum missile dipakai ulang
    public void Spawn(Vector3 position, Quaternion rotation)
    {
        transform.SetPositionAndRotation(position, rotation);

        age = 0f;
        updateTimer = 0f;
        homingStarted = false;
        decoyed = false;
        ballistic = false;
        lockedTransform = null;
        lastKnownPosition = position;

        gameObject.SetActive(true);
        rb.position = position;
        rb.rotation = rotation;

        foreach (var trail in trails) trail.Clear();
    }

    void ReturnToPool()
    {
        if (pool != null) pool.Return(this);
        else Destroy(gameObject); // pool sudah tidak ada
    }

    void FixedUpdate()
    {
        age += Time.fixedDeltaTime;
        if (age >= lifetime)
        {
            ReturnToPool();
            return;
        }

        // ---------- Phase 1: scatter ----------
        if (age < scatterDuration)
        {
            rb.MovePosition(rb.position + transform.forward * launchSpeed * Time.fixedDeltaTime);
            return;
        }

        // ---------- Phase 2: homing ----------
        // First lock ignores the FOV (the launcher aimed it)
        if (!homingStarted)
        {
            homingStarted = true;

            if (!ScanForHeat(false) && target != null)
            {
                lastKnownPosition = target.position;
                lockedTransform = target;
            }

            updateTimer = Mathf.Max(0.01f, trackUpdateInterval);
        }

        // Hanya scan ulang jika belum terkecoh
        if (!decoyed)
        {
            updateTimer -= Time.fixedDeltaTime;
            if (updateTimer <= 0f)
            {
                ScanForHeat(true);
                updateTimer = Mathf.Max(0.01f, trackUpdateInterval);
            }
        }

        float t = Mathf.Clamp01((age - scatterDuration) / Mathf.Max(0.01f, speedUpDuration));
        float speed = Mathf.Lerp(launchSpeed, maxSpeed, t);

        // Tanpa kendali, terbang lurus ke arah hadap terakhir
        if (ballistic)
        {
            rb.MovePosition(rb.position + rb.rotation * Vector3.forward * speed * Time.fixedDeltaTime);
            return;
        }

        Quaternion rot = rb.rotation;
        Vector3 dir = lastKnownPosition - rb.position;

        // Terkecoh: jika sudah sampai/melewati posisi flare maka lepas kendali
        if (decoyed)
        {
            bool arrived = dir.sqrMagnitude < arriveDistance * arriveDistance;
            bool passed = Vector3.Dot(rb.rotation * Vector3.forward, dir) < 0f;
            if (arrived || passed)
            {
                ballistic = true;
                return;
            }
        }

        if (dir.sqrMagnitude > 0.001f)
        {
            Quaternion wanted = Quaternion.LookRotation(dir);
            rot = Quaternion.RotateTowards(rb.rotation, wanted, turnSpeed * Time.fixedDeltaTime);
            rb.MoveRotation(rot);
        }

        rb.MovePosition(rb.position + rot * Vector3.forward * speed * Time.fixedDeltaTime);
    }

    // Picks the highest heat source. Ties are broken by distance (closest wins).
    bool ScanForHeat(bool useFOV)
    {
        HeatSource best = null;
        float bestHeat = float.MinValue;
        float bestDistSqr = float.MaxValue;

        Vector3 forward = rb.rotation * Vector3.forward;
        float rangeSqr = seekerRange * seekerRange;
        float decoyRangeSqr = decoyRange * decoyRange;

        var sources = HeatSource.All;
        for (int i = 0; i < sources.Count; i++)
        {
            HeatSource src = sources[i];
            Vector3 toSrc = src.transform.position - rb.position;
            float distSqr = toSrc.sqrMagnitude;

            if (distSqr > rangeSqr) continue;

            // Flare di luar radius decoy tidak dianggap sama sekali
            if (src.isDecoy && distSqr > decoyRangeSqr) continue;

            if (useFOV && Vector3.Angle(forward, toSrc) > seekerFOV) continue;

            bool hotter = src.heat > bestHeat;
            bool sameHeatButCloser = Mathf.Approximately(src.heat, bestHeat) && distSqr < bestDistSqr;

            if (hotter || sameHeatButCloser)
            {
                best = src;
                bestHeat = src.heat;
                bestDistSqr = distSqr;
            }
        }

        if (best == null)
        {
            return false;
        }

        lockedTransform = best.transform;
        lastKnownPosition = best.transform.position;

        // Terkecoh, tidak akan mengunci player lagi
        if (best.isDecoy)
            decoyed = true;

        return true;
    }

    void OnTriggerEnter(Collider other)
    {
        if (!gameObject.activeSelf) return; // sudah meledak
        if (owner != null && other.transform.IsChildOf(owner)) return;
        if (other.GetComponentInParent<Rocket>() != null) return;

        Explode();
    }

    void Explode()
    {
        if (explosionEffect != null)
        {
            GameObject fx = Instantiate(explosionEffect, transform.position, Quaternion.identity);
            Destroy(fx, effectLifetime);
        }

        Collider[] hits = Physics.OverlapSphere(transform.position, explosionRadius);
        foreach (var hit in hits)
        {
            // hit.GetComponent<PlayerHealth>()?.TakeDamage(25);
        }

        ReturnToPool();
    }

    void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.yellow;
        Gizmos.DrawWireSphere(transform.position, explosionRadius);

        Gizmos.color = Color.red;
        Gizmos.DrawWireSphere(transform.position, seekerRange);
        Vector3 left = Quaternion.AngleAxis(-seekerFOV, transform.up) * transform.forward;
        Vector3 right = Quaternion.AngleAxis(seekerFOV, transform.up) * transform.forward;
        Gizmos.DrawRay(transform.position, left * seekerRange);
        Gizmos.DrawRay(transform.position, right * seekerRange);

        // Radius decoy
        Gizmos.color = Color.cyan;
        Gizmos.DrawWireSphere(transform.position, decoyRange);
    }
}