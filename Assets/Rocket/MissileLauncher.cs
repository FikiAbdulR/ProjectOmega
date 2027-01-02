using UnityEngine;

public class MissileLauncher : MonoBehaviour
{
    [Header("References")]
    public MissilePool missilePool;   // child "HomingMissilePool"
    public Transform muzzle;          // where rockets spawn (empty child, Z axis pointing out)
    public Transform target;          // the player
    public AudioSource audioSource;
    public AudioClip salvoClip;

    [Header("Salvo")]
    public int missilesPerSalvo = 4;     // how many rockets spawn at once
    public float salvoCooldown = 3f;     // delay before the next salvo while player stays in range
    [Range(0f, 180f)]
    public float spreadAngle = 180f;     // random launch spread in degrees (180 = every direction, 0 = straight)

    [Header("Targeting")]
    public float detectionRange = 40f;       // salvo triggers when player is inside this range

    float nextSalvoTime;

    void Awake()
    {
        if (missilePool == null) missilePool = GetComponentInChildren<MissilePool>();
    }

    void Update()
    {
        if (target == null || missilePool == null) return;
        if (Time.time < nextSalvoTime) return;

        if (Vector3.Distance(transform.position, target.position) <= detectionRange)
        {
            FireSalvo();
        }
    }

    void FireSalvo()
    {
        Transform spawn = muzzle != null ? muzzle : transform;

        for (int i = 0; i < missilesPerSalvo; i++)
        {
            // Random launch direction inside the spread cone (180 = full sphere)
            Vector3 dir = Vector3.Slerp(spawn.forward, Random.onUnitSphere, spreadAngle / 180f);

            Rocket rocket = missilePool.Get(spawn.position, Quaternion.LookRotation(dir));
            if (rocket != null) rocket.Init(target, transform);
        }

        if (audioSource != null && salvoClip != null)
            audioSource.PlayOneShot(salvoClip);

        nextSalvoTime = Time.time + salvoCooldown;
    }

    void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.red;
        Gizmos.DrawWireSphere(transform.position, detectionRange);
    }
}