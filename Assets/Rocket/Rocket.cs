using UnityEngine;

[RequireComponent(typeof(Rigidbody))]
public class Rocket : MonoBehaviour
{
    [Header("Phase 1 - Scatter (flies in its launch direction)")]
    public float launchSpeed = 8f;        // slow speed while scattering
    public float scatterDuration = 0.8f;  // seconds before it starts homing

    [Header("Phase 2 - Homing + speed up")]
    public float maxSpeed = 30f;          // final speed
    public float speedUpDuration = 1.5f;  // seconds to go from launchSpeed to maxSpeed (starts when homing starts)
    public float turnSpeed = 120f;        // degrees per second (lower = wider turns, easier to dodge)

    [Header("Last Known Position")]
    public float trackUpdateInterval = 1f; // how often (seconds) the rocket refreshes the player's last known position

    [Header("General")]
    public float lifetime = 10f;

    [Header("Explosion")]
    public float explosionRadius = 4f;
    public GameObject explosionEffect;    // optional particle prefab
    public float effectLifetime = 3f;     // seconds before the impact effect is removed from the scene

    Transform target;
    Transform owner;
    Vector3 lastKnownPosition;
    float updateTimer;
    float age;
    Rigidbody rb;

    void Awake()
    {
        rb = GetComponent<Rigidbody>();
        rb.isKinematic = true; // we move it ourselves

        // Make every collider on the rocket (including children) a trigger
        foreach (var col in GetComponentsInChildren<Collider>())
            col.isTrigger = true;
    }

    public void Init(Transform player, Transform launcher)
    {
        target = player;
        owner = launcher;
        Destroy(gameObject, lifetime);
    }

    void FixedUpdate()
    {
        age += Time.fixedDeltaTime;

        // ---------- Phase 1: scatter ----------
        if (age < scatterDuration)
        {
            rb.MovePosition(rb.position + transform.forward * launchSpeed * Time.fixedDeltaTime);
            return;
        }

        // ---------- Phase 2: homing ----------
        // First frame of homing: take the first snapshot of the player's position
        if (age - Time.fixedDeltaTime < scatterDuration && target != null)
        {
            lastKnownPosition = target.position;
            updateTimer = Mathf.Max(0.01f, trackUpdateInterval);
        }

        // Refresh the "last known position" only every updateInterval seconds
        updateTimer -= Time.fixedDeltaTime;
        if (updateTimer <= 0f && target != null)
        {
            lastKnownPosition = target.position;
            updateTimer = Mathf.Max(0.01f, trackUpdateInterval);
        }

        // Speed ramps up from launchSpeed to maxSpeed
        float t = Mathf.Clamp01((age - scatterDuration) / Mathf.Max(0.01f, speedUpDuration));
        float speed = Mathf.Lerp(launchSpeed, maxSpeed, t);

        // Steer toward the last known position
        Quaternion rot = rb.rotation;
        Vector3 dir = lastKnownPosition - rb.position;
        if (dir.sqrMagnitude > 0.001f)
        {
            Quaternion wanted = Quaternion.LookRotation(dir);
            rot = Quaternion.RotateTowards(rb.rotation, wanted, turnSpeed * Time.fixedDeltaTime);
            rb.MoveRotation(rot);
        }

        rb.MovePosition(rb.position + rot * Vector3.forward * speed * Time.fixedDeltaTime);
    }

    void OnTriggerEnter(Collider other)
    {
        // Ignore the launcher and other rockets
        if (owner != null && other.transform.IsChildOf(owner)) return;
        if (other.GetComponentInParent<Rocket>() != null) return;

        Explode();
    }

    void Explode()
    {
        if (explosionEffect != null)
        {
            GameObject fx = Instantiate(explosionEffect, transform.position, Quaternion.identity);
            Destroy(fx, effectLifetime); // clean up so effects don't pile up in the level
        }

        Collider[] hits = Physics.OverlapSphere(transform.position, explosionRadius);
        foreach (var hit in hits)
        {
            // hit.GetComponent<PlayerHealth>()?.TakeDamage(25);
        }

        Destroy(gameObject);
    }

    void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.yellow;
        Gizmos.DrawWireSphere(transform.position, explosionRadius);
    }
}