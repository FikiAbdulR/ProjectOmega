using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;

public class FlareDispenser : MonoBehaviour
{
    [Header("Info")]
    [SerializeField] private string dispenserName = "Flare";

    [Header("Referensi")]
    [SerializeField] private GameObject flarePrefab;
    [SerializeField] private Transform spawnPoint;
    [SerializeField] private CharacterController playerController;

    [Header("Audio")]
    [SerializeField] private AudioSource audioSource;
    [SerializeField] private AudioClip dispenseClip;

    [Header("Input")]
    [SerializeField] private InputActionReference flareAction; // drag action "Flare" dari Input Actions asset

    [Header("Jumlah & Waktu")]
    [SerializeField, Min(1)] private int maxCharges = 4;   // berapa kali bisa dipakai
    [SerializeField, Min(1)] private int flareCount = 6;   // flare per sekali pakai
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

    // --- Dibaca oleh UI ---
    public string DispenserName => dispenserName;
    public int CurrentCharges { get; private set; }
    public int MaxCharges => maxCharges;

    [SerializeField] private bool infiniteCharges = false;
    public bool InfiniteCharges => infiniteCharges; // bisa dibaca UI
    public WeaponStatus Status =>
        isBusy ? WeaponStatus.Reloading :
        !infiniteCharges && CurrentCharges <= 0 ? WeaponStatus.Empty : WeaponStatus.Ready;
    public float SliderValue { get; private set; } = 1f;

    private bool isBusy;

    void Awake()
    {
        CurrentCharges = maxCharges;
    }

    void OnEnable()
    {
        if (flareAction == null) return;
        flareAction.action.performed += OnFlarePerformed;
        flareAction.action.Enable();
    }

    void OnDisable()
    {
        // Coroutine berhenti saat dinonaktifkan, jadi status harus direset
        StopAllCoroutines();
        isBusy = false;
        SliderValue = CurrentCharges > 0 ? 1f : 0f;

        if (flareAction == null) return;
        flareAction.action.performed -= OnFlarePerformed;
        flareAction.action.Disable();
    }

    private void OnFlarePerformed(InputAction.CallbackContext ctx)
    {
        Dispense();
    }

    public void Dispense()
    {
        if (Status != WeaponStatus.Ready) return;
        StartCoroutine(DispenseRoutine());
    }

    /// <summary>Untuk pickup atau isi ulang.</summary>
    public void AddCharges(int amount)
    {
        CurrentCharges = Mathf.Min(maxCharges, CurrentCharges + Mathf.Max(0, amount));
        if (!isBusy && CurrentCharges > 0) SliderValue = 1f;
    }

    private IEnumerator DispenseRoutine()
    {
        isBusy = true;
        if (!infiniteCharges) CurrentCharges--;

        // Slider turun seiring flare keluar
        for (int i = 0; i < flareCount; i++)
        {
            SpawnOne();
            SliderValue = 1f - (i + 1f) / flareCount;

            if (delayBetweenFlares > 0f)
                yield return new WaitForSeconds(delayBetweenFlares);
        }

        // Cooldown: slider terisi lagi (dilewati kalau charge sudah habis)
        if (CurrentCharges > 0)
        {
            for (float t = 0f; t < cooldown; t += Time.deltaTime)
            {
                SliderValue = t / cooldown;
                yield return null;
            }
        }

        isBusy = false;
        SliderValue = CurrentCharges > 0 ? 1f : 0f;
    }

    private void SpawnOne()
    {
        Vector3 dir = RandomDirectionInCone(spawnPoint.up, spreadAngle);
        Quaternion rot = Random.rotation;

        GameObject flare = Instantiate(flarePrefab, spawnPoint.position, rot);
        Rigidbody rb = flare.GetComponent<Rigidbody>();

        Vector3 inherited = playerController != null ? playerController.velocity : Vector3.zero;
        float speed = Random.Range(ejectSpeedMin, ejectSpeedMax);
        rb.linearVelocity = inherited + dir * speed;
        rb.angularVelocity = Random.insideUnitSphere * randomSpin * Mathf.Deg2Rad;

        if (audioSource != null && dispenseClip != null)
        {
            audioSource.pitch = Random.Range(0.9f, 1.1f); // tiap "pop" sedikit berbeda
            audioSource.PlayOneShot(dispenseClip);
        }

        Destroy(flare, flareLifetime);
    }

    private Vector3 RandomDirectionInCone(Vector3 axis, float maxAngle)
    {
        Quaternion tilt = Quaternion.AngleAxis(Random.Range(0f, maxAngle), Vector3.right);
        Quaternion around = Quaternion.AngleAxis(Random.Range(0f, 360f), Vector3.up);
        Quaternion toAxis = Quaternion.FromToRotation(Vector3.up, axis);
        return toAxis * (around * (tilt * Vector3.up));
    }
}