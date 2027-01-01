using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class WeaponUI : MonoBehaviour
{
    public Weapon weapon;

    [Header("UI")]
    public Slider ammoSlider;
    public TMP_Text nameText;
    public TMP_Text statusText;
    //public TMP_Text ammoText;   // opsional, contoh "12 / 90"

    [Header("Warna")]
    public Image fillImage;     // opsional
    public Color readyColor = Color.green;
    public Color reloadingColor = Color.yellow;
    public Color emptyColor = Color.red;

    void Start()
    {
        if (ammoSlider != null)
        {
            ammoSlider.minValue = 0f;
            ammoSlider.maxValue = 1f;
            ammoSlider.interactable = false;
        }
    }

    void Update()
    {
        if (weapon == null) return;

        WeaponStatus status = weapon.Status;

        // Saat reload slider mengisi sesuai waktu, selain itu menunjukkan sisa peluru
        if (ammoSlider != null)
            ammoSlider.value = status == WeaponStatus.Reloading
                ? weapon.ReloadProgress
                : (float)weapon.CurrentAmmo / weapon.magazineSize;

        Color color = status == WeaponStatus.Ready ? readyColor
                    : status == WeaponStatus.Reloading ? reloadingColor
                    : emptyColor;

        if (nameText != null) nameText.text = weapon.weaponName;

        if (statusText != null)
        {
            statusText.text = status.ToString().ToUpper();
            statusText.color = color;
        }

        if (fillImage != null) fillImage.color = color;

        //if (ammoText != null)
        //{
        //    string reserve = weapon.infiniteReserve ? "INF" : weapon.reserveAmmo.ToString();
        //    ammoText.text = weapon.CurrentAmmo + " / " + reserve;
        //}
    }

    /// <summary>Panggil ini saat player ganti senjata.</summary>
    public void SetWeapon(Weapon newWeapon)
    {
        weapon = newWeapon;
    }
}