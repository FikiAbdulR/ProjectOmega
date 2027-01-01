using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class FlareUI : MonoBehaviour
{
    public FlareDispenser dispenser;

    [Header("UI")]
    public Slider slider;
    public TMP_Text nameText;
    public TMP_Text statusText;
    //public TMP_Text countText;  // opsional, contoh "3 / 4"

    [Header("Warna")]
    public Image fillImage;     // opsional
    public Color readyColor = Color.green;
    public Color reloadingColor = Color.yellow;
    public Color emptyColor = Color.red;

    void Start()
    {
        if (slider != null)
        {
            slider.minValue = 0f;
            slider.maxValue = 1f;
            slider.interactable = false;
        }
    }

    void Update()
    {
        if (dispenser == null) return;

        WeaponStatus status = dispenser.Status;
        Color color = status == WeaponStatus.Ready ? readyColor
                    : status == WeaponStatus.Reloading ? reloadingColor
                    : emptyColor;

        if (slider != null) slider.value = dispenser.SliderValue;
        if (nameText != null) nameText.text = dispenser.DispenserName;

        if (statusText != null)
        {
            statusText.text = status.ToString().ToUpper();
            statusText.color = color;
        }

        if (fillImage != null) fillImage.color = color;

        //if (countText != null)
        //    countText.text = dispenser.CurrentCharges + " / " + dispenser.MaxCharges;
    }
}