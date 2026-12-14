using UnityEngine;

/// <summary>
/// Menembakkan ray dari tengah layar (arah kamera, karena cursor terkunci)
/// dan menempatkan sebuah Transform acuan (aimPoint) di titik yang terkena ray.
/// Jika ray tidak mengenai apa pun dalam jarak maxDistance (misal mengarah ke
/// langit), aimPoint tetap diberi posisi di ujung ray sejauh maxDistance,
/// sehingga posisinya selalu valid.
///
/// Tempatkan script ini di GameObject yang sama dengan Camera
/// (satu GameObject dengan ThirdPersonCamera).
/// </summary>
[RequireComponent(typeof(Camera))]
public class AimTarget : MonoBehaviour
{
    [Header("References")]
    public Transform aimPoint;          // Empty object acuan aim, di-assign di Inspector
    public LayerMask aimMask = ~0;      // Layer yang bisa dideteksi ray (default: semua)

    [Header("Ray Settings")]
    public float maxDistance = 50f;     // Batas panjang ray kalau tidak ada yang terkena
    public float sphereRadius = 0f;     // 0 = pakai Raycast biasa, >0 = pakai SphereCast (lebih toleran)

    [Header("Smoothing (opsional)")]
    public bool smoothFollow = true;
    public float followSmoothTime = 0.05f;

    Camera cam;
    Vector3 followVelocity;

    // Info tambahan yang berguna untuk script lain (misal: apakah sedang menembak permukaan nyata atau cuma "udara")
    public bool HasHit { get; private set; }
    public Vector3 HitNormal { get; private set; }

    void Awake()
    {
        cam = GetComponent<Camera>();
    }

    void LateUpdate()
    {
        if (aimPoint == null || cam == null) return;

        // Karena cursor locked, tengah layar = arah pandang kamera.
        Ray ray = new Ray(cam.transform.position, cam.transform.forward);

        Vector3 desiredPos;
        RaycastHit hit;

        bool didHit = sphereRadius > 0f
            ? Physics.SphereCast(ray, sphereRadius, out hit, maxDistance, aimMask)
            : Physics.Raycast(ray, out hit, maxDistance, aimMask);

        if (didHit)
        {
            desiredPos = hit.point;
            HasHit = true;
            HitNormal = hit.normal;
        }
        else
        {
            // Tidak kena apa pun (misal ke langit) -> fallback ke titik terjauh ray
            desiredPos = ray.origin + ray.direction * maxDistance;
            HasHit = false;
            HitNormal = -ray.direction; // fallback normal menghadap balik ke kamera
        }

        aimPoint.position = smoothFollow
            ? Vector3.SmoothDamp(aimPoint.position, desiredPos, ref followVelocity, followSmoothTime)
            : desiredPos;
    }

    // Bantu visualisasi ray di Scene view saat objek dipilih
    void OnDrawGizmosSelected()
    {
        if (cam == null) cam = GetComponent<Camera>();
        if (cam == null) return;

        Gizmos.color = HasHit ? Color.green : Color.yellow;
        Gizmos.DrawLine(cam.transform.position, cam.transform.position + cam.transform.forward * maxDistance);
        if (aimPoint != null)
            Gizmos.DrawWireSphere(aimPoint.position, 0.15f);
    }
}