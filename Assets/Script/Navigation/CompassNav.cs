using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class CompassNav : MonoBehaviour
{
    public RawImage CompassImage;
    public Transform Player;
    public TMP_Text CompassDirectionText;

    // Start is called once before the first execution of Update after the MonoBehaviour is created
    void Start()
    {
        
    }

    // Update is called once per frame
    void Update()
    {
        CompassImage.uvRect = new Rect(Player.localEulerAngles.y / 360, 0, 1, 1);
        Vector3 foward = Player.transform.forward;
        foward.y = 0;
        float headInAngle = Quaternion.LookRotation(foward).eulerAngles.y;
        headInAngle = 5 * (Mathf.RoundToInt(headInAngle / 5.0f));

        int displayAngle;
        displayAngle = Mathf.RoundToInt(headInAngle);

        switch (displayAngle)
        {
            case 0:
                CompassDirectionText.text = "N";
                break;
            case 360:
                CompassDirectionText.text = "N";
                break;
            case 45:
                CompassDirectionText.text = "NE";
                break;
            case 90:
                CompassDirectionText.text = "E";
                break;
            case 130:
                CompassDirectionText.text = "SE";
                break;
            case 180:
                CompassDirectionText.text = "S";
                break;
            case 225:
                CompassDirectionText.text = "SW";
                break;
            case 270:
                CompassDirectionText.text = "W";
                break;
            default:
                CompassDirectionText.text = headInAngle.ToString();
                break;
        }
    }
}
