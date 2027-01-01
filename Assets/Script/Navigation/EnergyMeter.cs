using UnityEngine;
using UnityEngine.UI;

public class EnergyMeter : MonoBehaviour
{
    [Header("Energy")]
    public float maxEnergy = 100f;
    public float drainPerSecond = 25f;   // 100 energi = 4 detik boost
    public float regenPerSecond = 20f;   // isi ulang biasa
    public float cooldownRegenPerSecond = 15f; // isi ulang setelah habis total
    public float regenDelay = 0.5f;      // jeda sebelum mulai mengisi

    [Header("UI")]
    public Slider energySlider;
    public Image fillImage;              // opsional, untuk ganti warna
    public Color normalColor = Color.cyan;
    public Color cooldownColor = Color.red;

    public float CurrentEnergy { get; private set; }
    public bool IsCoolingDown { get; private set; }
    public bool CanBoost => !IsCoolingDown && CurrentEnergy > 0f;

    float delayTimer;

    void Awake()
    {
        CurrentEnergy = maxEnergy;
        if (energySlider != null)
        {
            energySlider.minValue = 0f;
            energySlider.maxValue = 1f;
            energySlider.interactable = false;
        }
        UpdateUI();
    }

    // Dipanggil sekali per frame oleh ThirdPersonMovement
    public void Tick(bool isBoosting, float deltaTime)
    {
        if (isBoosting)
        {
            CurrentEnergy = Mathf.Max(0f, CurrentEnergy - drainPerSecond * deltaTime);
            delayTimer = regenDelay;

            if (CurrentEnergy <= 0f)
                IsCoolingDown = true;
        }
        else if (delayTimer > 0f)
        {
            delayTimer -= deltaTime;
        }
        else
        {
            float rate = IsCoolingDown ? cooldownRegenPerSecond : regenPerSecond;
            CurrentEnergy = Mathf.Min(maxEnergy, CurrentEnergy + rate * deltaTime);

            if (CurrentEnergy >= maxEnergy)
                IsCoolingDown = false;
        }

        UpdateUI();
    }

    void UpdateUI()
    {
        if (energySlider != null)
            energySlider.value = CurrentEnergy / maxEnergy;

        if (fillImage != null)
            fillImage.color = IsCoolingDown ? cooldownColor : normalColor;
    }
}