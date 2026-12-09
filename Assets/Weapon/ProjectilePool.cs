using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Object pool untuk Projectile. Semua proyektil dibuat di awal (Awake), lalu
/// dipakai ulang: Get() untuk mengambil, Return() untuk mengembalikan.
/// Pasang di GameObject mana pun (misalnya di senjata yang sama dengan Weapon).
/// </summary>
public class ProjectilePool : MonoBehaviour
{
    public Projectile prefab;
    [Min(1)] public int initialSize = 30;
    [Tooltip("Jika true, pool membuat proyektil baru saat kehabisan. Jika false, tembakan diabaikan")]
    public bool expandable = true;

    readonly Queue<Projectile> available = new Queue<Projectile>();
    Transform container;

    void Awake()
    {
        // Wadah di root scene agar hierarchy rapi dan proyektil tidak ikut
        // bergerak/ter-scale mengikuti senjata
        container = new GameObject($"{name} - Projectiles").transform;

        for (int i = 0; i < initialSize; i++)
            Create();
    }

    void OnDestroy()
    {
        if (container != null) Destroy(container.gameObject);
    }

    Projectile Create()
    {
        Projectile p = Instantiate(prefab, container);
        p.gameObject.SetActive(false);
        available.Enqueue(p);
        return p;
    }

    /// <summary>Ambil satu proyektil dari pool. Return null jika habis dan tidak expandable.</summary>
    public Projectile Get()
    {
        if (available.Count == 0)
        {
            if (!expandable) return null;
            Create();
        }

        return available.Dequeue();
    }

    /// <summary>Kembalikan proyektil ke pool (dipanggil otomatis oleh Projectile).</summary>
    public void Return(Projectile projectile)
    {
        projectile.gameObject.SetActive(false);
        available.Enqueue(projectile);
    }
}