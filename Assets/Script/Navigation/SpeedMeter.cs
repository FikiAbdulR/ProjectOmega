using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class SpeedMeter : MonoBehaviour
{
    public CharacterController Controller;
    public RawImage SpeedImage; // boleh kosong kalau hanya ingin teks
    public TMP_Text SpeedText;

    [Tooltip("Aktif: km/h. Nonaktif: m/s")]
    public bool UseKmh = true;

    [Tooltip("Nilai kecepatan yang diwakili oleh satu tinggi penuh texture")]
    public float UnitsPerTexture = 20f;

    [Tooltip("Waktu penghalusan dalam detik")]
    public float SmoothTime = 0.1f;

    float displaySpeed;
    float smoothVelocity;

    // LateUpdate: dibaca setelah Controller.Move() dipanggil di Update
    void LateUpdate()
    {
        Vector3 velocity = Controller.velocity;
        velocity.y = 0f; // hanya kecepatan horizontal

        float speed = velocity.magnitude;
        if (UseKmh) speed *= 3.6f;

        displaySpeed = Mathf.SmoothDamp(displaySpeed, speed, ref smoothVelocity, SmoothTime);
        displaySpeed = Mathf.Max(0f, displaySpeed);

        if (SpeedImage != null)
        {
            float offset = Mathf.Repeat(displaySpeed / UnitsPerTexture - 0.5f, 1f);
            SpeedImage.uvRect = new Rect(0f, offset, 1f, 1f);
        }

        SpeedText.text = Mathf.RoundToInt(displaySpeed) + (UseKmh ? " km/h" : " m/s");
    }
}