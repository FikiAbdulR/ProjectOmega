using UnityEngine;

// Pasang di object yang selalu aktif (misalnya Canvas), bukan di warningSprite.
public class MissileWarningUI : MonoBehaviour
{
    public Transform player;          // sama dengan "target" di MissileLauncher
    public GameObject warningSprite;  // sprite / image peringatan

    [Header("Kedip")]
    public float blinkInterval = 0.2f;

    [Header("Beep (opsional)")]
    public AudioSource audioSource;
    public AudioClip beepClip;
    public float beepInterval = 0.3f; // makin kecil, makin cepat

    float blinkTimer;
    float beepTimer;

    void Start()
    {
        warningSprite.SetActive(false);
    }

    void Update()
    {
        if (!IsPlayerLocked())
        {
            warningSprite.SetActive(false);
            blinkTimer = 0f;
            beepTimer = 0f;
            return;
        }

        blinkTimer -= Time.deltaTime;
        if (blinkTimer <= 0f)
        {
            warningSprite.SetActive(!warningSprite.activeSelf);
            blinkTimer = blinkInterval;
        }

        beepTimer -= Time.deltaTime;
        if (beepTimer <= 0f)
        {
            if (audioSource != null && beepClip != null)
                audioSource.PlayOneShot(beepClip);
            beepTimer = beepInterval;
        }
    }

    bool IsPlayerLocked()
    {
        if (player == null) return false;

        foreach (Rocket rocket in Rocket.Active)
        {
            if (rocket.IsLockedOn(player)) return true;
        }
        return false;
    }
}