using UnityEngine;

public class DamageReceiver : MonoBehaviour
{
    public HealthSystem health;

    [Header("AP")]
    public float maxAP = 100f;
    public float invincibleTime = 0.3f;

    // Awake jalan sebelum Start milik HealthSystem
    void Awake()
    {
        if (health != null)
            health.Setup(maxAP, invincibleTime);
    }
}