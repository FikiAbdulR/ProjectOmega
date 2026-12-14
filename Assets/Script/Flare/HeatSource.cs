using System.Collections.Generic;
using UnityEngine;

public class HeatSource : MonoBehaviour
{
    // Global list so missiles never need to search the scene
    public static readonly List<HeatSource> All = new List<HeatSource>();

    [Tooltip("Player = 1, Flare = 5")]
    public float heat = 1f;

    [Tooltip("0 = heat never fades. >0 = heat source turns off after this many seconds (flare burn time)")]
    public float burnTime = 0f;

    // NEW
    [Tooltip("Centang untuk flare. Rudal yang mengunci ini akan kehilangan kendali")]
    public bool isDecoy = false;

    float timer;

    void OnEnable()
    {
        timer = 0f;
        All.Add(this);
    }

    void OnDisable()
    {
        All.Remove(this);
    }

    void Update()
    {
        if (burnTime <= 0f) return;

        timer += Time.deltaTime;
        if (timer >= burnTime)
            enabled = false; // OnDisable removes it from the list, rockets can no longer see it
    }
}