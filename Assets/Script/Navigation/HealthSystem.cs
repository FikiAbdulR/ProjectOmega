using System.Collections;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.InputSystem;
using UnityEngine.UI;

public class HealthSystem : MonoBehaviour
{
    float maxAP = 100f;
    float invincibleTime = 0.3f;

    public void Setup(float newMaxAP, float newInvincibleTime)
    {
        maxAP = newMaxAP;
        invincibleTime = newInvincibleTime;
    }

    [Header("Bar")]
    public Slider apSlider;

    [Header("Hit Effect")]
    public Image hitImage;              // image merah full screen
    [Range(0f, 1f)] public float hitAlpha = 0.5f;
    public float fadeInTime = 0.05f;
    public float fadeOutTime = 0.3f;
    public int blinkCount = 1;          // jumlah kedipan per hit

    [Header("Events")]
    public UnityEvent onDeath;

    public float CurrentAP { get; private set; }
    public bool IsDead { get; private set; }

    float invincibleTimer;
    Coroutine flashRoutine;

    void Start()
    {
        CurrentAP = maxAP;
        SetupSlider(apSlider);
        SetImageAlpha(0f);
    }

    void Update()
    {
        invincibleTimer -= Time.deltaTime;

        // Untuk testing: K = damage, H = heal. Hapus kalau sudah tidak perlu.
        var kb = Keyboard.current;
        if (kb != null)
        {
            if (kb.kKey.wasPressedThisFrame) TakeDamage(15f);
            if (kb.hKey.wasPressedThisFrame) Heal(20f);
        }
    }

    public void TakeDamage(float amount)
    {
        if (IsDead || invincibleTimer > 0f || amount <= 0f) return;

        CurrentAP = Mathf.Max(0f, CurrentAP - amount);
        invincibleTimer = invincibleTime;

        if (apSlider != null) apSlider.value = CurrentAP / maxAP;

        if (flashRoutine != null) StopCoroutine(flashRoutine);
        flashRoutine = StartCoroutine(Flash());

        if (CurrentAP <= 0f)
        {
            IsDead = true;
            onDeath?.Invoke();
        }
    }

    public void Heal(float amount)
    {
        if (IsDead || amount <= 0f) return;

        CurrentAP = Mathf.Min(maxAP, CurrentAP + amount);
        if (apSlider != null) apSlider.value = CurrentAP / maxAP;
    }

    IEnumerator Flash()
    {
        for (int i = 0; i < blinkCount; i++)
        {
            yield return Fade(hitAlpha, fadeInTime);
            yield return Fade(0f, fadeOutTime);
        }
    }

    IEnumerator Fade(float target, float duration)
    {
        if (hitImage == null) yield break;

        float start = hitImage.color.a;
        for (float t = 0f; t < duration; t += Time.deltaTime)
        {
            SetImageAlpha(Mathf.Lerp(start, target, t / duration));
            yield return null;
        }
        SetImageAlpha(target);
    }

    void SetupSlider(Slider slider)
    {
        if (slider == null) return;
        slider.minValue = 0f;
        slider.maxValue = 1f;
        slider.value = 1f;
        slider.interactable = false;
    }

    void SetImageAlpha(float alpha)
    {
        if (hitImage == null) return;
        Color c = hitImage.color;
        c.a = alpha;
        hitImage.color = c;
    }
}