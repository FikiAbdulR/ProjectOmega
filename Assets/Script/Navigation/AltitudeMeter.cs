using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class AltitudeMeter : MonoBehaviour
{
    public RawImage AltitudeImage;
    public Transform Player;
    public TMP_Text AltitudeText;

    public float GroundLevel = 0f;

    public float MetersPerTexture = 100f;

    public int Step = 5;

    void Update()
    {
        float altitude = Player.position.y - GroundLevel;
        float offset = Mathf.Repeat(altitude / MetersPerTexture - 0.5f, 1f);
        AltitudeImage.uvRect = new Rect(0f, offset, 1f, 1f);
        int displayAltitude = Step * Mathf.RoundToInt(altitude / Step);
        AltitudeText.text = displayAltitude + " m";
    }
}