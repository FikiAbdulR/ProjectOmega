using TMPro;
using UnityEngine;

public class ObjectiveNav : MonoBehaviour
{
    public Transform Player;          // sama dengan Player di CompassNav
    public Transform Objective;       // target yang dituju
    public RectTransform Bar;         // bar/penggaris di bagian atas
    public RectTransform Marker;      // ikon kuning, child dari Bar
    public TMP_Text DistanceText;     // opsional, child dari Marker

    [Tooltip("Rentang sudut yang diwakili lebar bar. 360 = sama dengan kompas kamu")]
    [Range(30f, 360f)] public float VisibleAngle = 360f;

    void LateUpdate()
    {
        bool hasObjective = Objective != null;
        Marker.gameObject.SetActive(hasObjective);
        if (!hasObjective) return;

        Vector3 forward = Player.forward;
        Vector3 toObjective = Objective.position - Player.position;
        forward.y = 0f;
        toObjective.y = 0f;

        // -180..180, negatif = kiri, positif = kanan
        float angle = Vector3.SignedAngle(forward, toObjective, Vector3.up);

        // Di luar rentang, ikon menempel di ujung bar
        float normalized = Mathf.Clamp(angle / VisibleAngle, -0.5f, 0.5f);
        Marker.anchoredPosition = new Vector2(normalized * Bar.rect.width, Marker.anchoredPosition.y);

        if (DistanceText != null)
            DistanceText.text = Mathf.RoundToInt(toObjective.magnitude) + " m";
    }

    /// <summary>Panggil untuk pindah ke objektif berikutnya. null = sembunyikan.</summary>
    public void SetObjective(Transform newObjective)
    {
        Objective = newObjective;
    }
}