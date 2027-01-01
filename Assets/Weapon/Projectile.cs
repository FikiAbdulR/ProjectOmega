using UnityEngine;

/// <summary>
/// Proyektil sederhana tanpa visual bawaan. Bergerak lurus dengan menggeser
/// transform-nya, mengecek tabrakan dengan raycast tiap frame (sweep dari posisi
/// lama ke posisi baru) supaya tidak tembus objek tipis walau kecepatannya tinggi.
/// Visual (LineRenderer, TrailRenderer, mesh, dll) ditambahkan sendiri di prefab
/// dan akan ikut bergerak bersama transform proyektil.
/// Dipakai bersama ProjectilePool: saat kena sesuatu atau melewati jarak maksimum,
/// proyektil dikembalikan ke pool, tidak di-Destroy.
/// </summary>
public class Projectile : MonoBehaviour
{
    [Header("Movement")]
    public float speed = 120f;
    public float maxDistance = 100f;

    [Header("Hit")]
    [Tooltip("Layer yang bisa kena. Jangan centang layer Player agar tidak menembak diri sendiri")]
    public LayerMask hitMask = ~0;
    public float damage = 10f;

    [Header("Debug")]
    public bool debugLogs = false; // log what the projectile hit

    ProjectilePool pool;
    Vector3 direction;
    float traveled;
    bool active;
    TrailRenderer[] trails;

    void Awake()
    {
        // Jika prefab punya TrailRenderer, garisnya perlu dibersihkan saat dipakai ulang
        trails = GetComponentsInChildren<TrailRenderer>(true);
    }

    /// <summary>Dipanggil oleh weapon setelah mengambil proyektil dari pool.</summary>
    public void Launch(ProjectilePool owner, Vector3 startPosition, Vector3 shootDirection)
    {
        pool = owner;
        direction = shootDirection.normalized;
        traveled = 0f;
        active = true;

        // Taruh di posisi muzzle dan hadapkan ke arah tembak sebelum diaktifkan
        transform.SetPositionAndRotation(startPosition, Quaternion.LookRotation(direction));
        gameObject.SetActive(true); // Awake jalan di sini jika baru pertama kali aktif

        // Hapus sisa jejak dari penggunaan sebelumnya supaya tidak ada garis dari posisi lama
        if (trails != null)
            foreach (var trail in trails)
                trail.Clear();
    }

    void Update()
    {
        if (!active) return;

        float step = speed * Time.deltaTime;
        bool reachedMax = false;

        if (traveled + step >= maxDistance)
        {
            step = maxDistance - traveled;
            reachedMax = true;
        }

        // Sweep dari posisi sekarang ke posisi berikutnya
        if (Physics.Raycast(transform.position, direction, out RaycastHit hit, step, hitMask, QueryTriggerInteraction.Ignore))
        {
            transform.position = hit.point;
            OnHit(hit);
            Despawn();
            return;
        }

        transform.position += direction * step;
        traveled += step;

        if (reachedMax) Despawn();
    }

    void OnHit(RaycastHit hit)
    {
        if (debugLogs) Debug.Log($"Projectile hit: {hit.collider.name} at distance {traveled + hit.distance:F2}", hit.collider);

        EnemyAI enemy = hit.collider.GetComponentInParent<EnemyAI>();
        if (enemy != null) { enemy.TakeDamage(damage); return; }

        DamageReceiver receiver = hit.collider.GetComponentInParent<DamageReceiver>();
        if (receiver != null && receiver.health != null)
            receiver.health.TakeDamage(damage);
    }

    void Despawn()
    {
        active = false;

        if (pool != null) pool.Return(this);
        else Destroy(gameObject); // cadangan jika proyektil dibuat tanpa pool
    }
}