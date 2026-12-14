using System.Collections;
using UnityEngine;

public class FlareDispenser : MonoBehaviour
{
    [Header("Referensi")]
    [SerializeField] private GameObject flarePrefab;
    [SerializeField] private Transform spawnPoint;
    [SerializeField] private CharacterController playerController; // ganti dari Rigidbody aircraftRb

    [Header("Jumlah & Waktu")]
    [SerializeField, Min(1)] private int flareCount = 6;
    [SerializeField] private float delayBetweenFlares = 0.05f; // 0 = muncul bersamaan
    [SerializeField] private float cooldown = 2f;

    [Header("Arah Semburan")]
    [SerializeField, Range(0f, 90f)] private float spreadAngle = 35f;
    [SerializeField] private float ejectSpeedMin = 8f;
    [SerializeField] private float ejectSpeedMax = 14f;

    [Header("Rotasi Acak")]
    [SerializeField] private float randomSpin = 360f; // derajat/detik maksimum

    [Header("Umur")]
    [SerializeField] private float flareLifetime = 6f;

    private bool onCooldown;

    void Update()
    {
        if (Input.GetKeyDown(KeyCode.F))
            Dispense();
    }

    public void Dispense()
    {
        if (onCooldown) return;
        StartCoroutine(DispenseRoutine());
    }

    private IEnumerator DispenseRoutine()
    {
        onCooldown = true;

        for (int i = 0; i < flareCount; i++)
        {
            SpawnOne();
            if (delayBetweenFlares > 0f)
                yield return new WaitForSeconds(delayBetweenFlares);
        }

        yield return new WaitForSeconds(cooldown);
        onCooldown = false;
    }

    private void SpawnOne()
    {
        // 1. Arah acak di dalam kerucut yang menghadap ke atas spawnPoint
        Vector3 dir = RandomDirectionInCone(spawnPoint.up, spreadAngle);

        // 2. Rotasi awal acak (supaya tiap flare tampak berbeda)
        Quaternion rot = Random.rotation;

        GameObject flare = Instantiate(flarePrefab, spawnPoint.position, rot);
        Rigidbody rb = flare.GetComponent<Rigidbody>();

        // 3. Kecepatan = kecepatan pesawat + dorongan keluar
        Vector3 inherited = playerController != null ? playerController.velocity : Vector3.zero;
        float speed = Random.Range(ejectSpeedMin, ejectSpeedMax);
        rb.linearVelocity = inherited + dir * speed;

        // 4. Putaran acak
        rb.angularVelocity = Random.insideUnitSphere * randomSpin * Mathf.Deg2Rad;

        Destroy(flare, flareLifetime);
    }

    // Arah acak di dalam kerucut dengan sudut setengah = maxAngle
    private Vector3 RandomDirectionInCone(Vector3 axis, float maxAngle)
    {
        Quaternion tilt = Quaternion.AngleAxis(Random.Range(0f, maxAngle), Vector3.right);
        Quaternion around = Quaternion.AngleAxis(Random.Range(0f, 360f), Vector3.up);
        Quaternion toAxis = Quaternion.FromToRotation(Vector3.up, axis);
        return toAxis * (around * (tilt * Vector3.up));
    }
}