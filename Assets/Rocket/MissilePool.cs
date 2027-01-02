using System.Collections.Generic;
using UnityEngine;

// Pasang di child launcher bernama "HomingMissilePool"
public class MissilePool : MonoBehaviour
{
    public Rocket rocketPrefab;
    [Min(0)] public int initialSize = 12;
    public bool expandable = true; // tambah missile baru kalau pool kosong

    readonly Queue<Rocket> available = new Queue<Rocket>();

    void Awake()
    {
        for (int i = 0; i < initialSize; i++)
            available.Enqueue(Create());
    }

    void Start()
    {
        // Pool dilepas dari enemy, supaya missile yang sedang terbang tidak ikut terseret
        transform.SetParent(null);
    }

    Rocket Create()
    {
        Rocket rocket = Instantiate(rocketPrefab, transform);
        rocket.gameObject.SetActive(false);
        rocket.SetPool(this);
        return rocket;
    }

    public Rocket Get(Vector3 position, Quaternion rotation)
    {
        Rocket rocket;
        if (available.Count > 0) rocket = available.Dequeue();
        else if (expandable) rocket = Create();
        else return null;

        rocket.Spawn(position, rotation);
        return rocket;
    }

    public void Return(Rocket rocket)
    {
        rocket.gameObject.SetActive(false);
        available.Enqueue(rocket);
    }
}