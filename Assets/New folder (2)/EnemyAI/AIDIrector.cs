using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// AI Director: mengatur GILIRAN TEMBAK semua EnemyAI di field supaya tidak semua musuh
/// menembak bersamaan. Sistemnya berbasis "turn token":
///   - Maksimal maxActiveShooters musuh boleh menembak (satu burst) pada saat yang sama.
///   - Musuh yang ingin menembak meminta giliran lewat RequestTurn(); Director memilih
///     musuh dengan prioritas tertinggi (menunggu paling lama + paling dekat dengan target).
///   - Setelah burst selesai musuh memanggil ReleaseTurn(), giliran berpindah ke musuh lain.
///
/// TIDAK PERLU di-assign / diletakkan manual:
///   - Dibuat otomatis (GameObject "AIDirector") saat scene dimuat atau saat musuh pertama butuh.
///   - EnemyAI mendaftar sendiri di OnEnable dan keluar di OnDisable.
/// Kalau ingin mengubah angka-angkanya, taruh satu AIDirector di scene dan atur di Inspector.
/// </summary>
[DefaultExecutionOrder(-50)] // jalan sebelum EnemyAI, supaya giliran sudah dibagi saat musuh Update
public class AIDirector : MonoBehaviour
{
    [Header("Turns")]
    [Tooltip("Jumlah musuh yang boleh menembak (satu burst) secara bersamaan")]
    [Min(1)] public int maxActiveShooters = 2;
    [Tooltip("Jeda minimum (detik) antara dua pemberian giliran, supaya musuh tidak mulai tembak tepat bersamaan")]
    public float minGapBetweenTurns = 0.4f;
    [Tooltip("Batas waktu (detik) satu musuh memegang giliran. Lewat dari ini giliran dicabut paksa")]
    public float maxTurnDuration = 4f;
    [Tooltip("Permintaan giliran dianggap basi kalau tidak diperbarui selama ini (detik)")]
    public float requestTimeout = 0.3f;

    [Header("Priority")]
    [Tooltip("Bobot lama menunggu giliran (makin lama menunggu, makin diprioritaskan)")]
    public float waitWeight = 1f;
    [Tooltip("Bobot jarak (makin dekat ke target, makin diprioritaskan)")]
    public float distanceWeight = 0.15f;

    [Header("Debug")]
    public bool debugLogs = false;

    class Entry
    {
        public EnemyAI enemy;
        public bool requesting;
        public float requestStart;
        public float lastRequest;
        public float distance;
        public bool hasTurn;
        public float turnStart;
    }

    static AIDirector instance;
    static bool quitting;

    readonly Dictionary<EnemyAI, Entry> entries = new Dictionary<EnemyAI, Entry>();
    readonly List<EnemyAI> toRemove = new List<EnemyAI>();
    float nextGrantTime;

    /// <summary>Director aktif. Dibuat otomatis kalau belum ada. Null hanya saat aplikasi ditutup.</summary>
    public static AIDirector Instance
    {
        get
        {
            if (instance == null && !quitting)
            {
#if UNITY_2022_2_OR_NEWER
                instance = FindFirstObjectByType<AIDirector>();
#else
                instance = FindObjectOfType<AIDirector>();
#endif
                if (instance == null)
                    instance = new GameObject("AIDirector").AddComponent<AIDirector>();
            }
            return instance;
        }
    }

    /// <summary>Director kalau sudah ada, TANPA membuatnya (aman dipanggil dari OnDisable).</summary>
    public static AIDirector Existing => instance;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        instance = null;
        quitting = false;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void AutoCreate()
    {
        var _ = Instance; // pastikan ada sejak scene dimuat
    }

    void Awake()
    {
        if (instance != null && instance != this)
        {
            Destroy(this); // sudah ada Director lain
            return;
        }
        instance = this;
    }

    void OnApplicationQuit() => quitting = true;

    void OnDestroy()
    {
        if (instance == this) instance = null;
    }

    // ------------------------------------------------------------ API (dipakai EnemyAI)

    public void Register(EnemyAI enemy)
    {
        if (enemy == null || entries.ContainsKey(enemy)) return;
        entries.Add(enemy, new Entry { enemy = enemy });
    }

    public void Unregister(EnemyAI enemy)
    {
        if (enemy != null) entries.Remove(enemy);
    }

    /// <summary>
    /// Minta giliran menembak. Panggil terus tiap frame selama musuh ingin menembak.
    /// Return true kalau musuh SEKARANG memegang giliran.
    /// </summary>
    public bool RequestTurn(EnemyAI enemy, float distanceToTarget)
    {
        if (!entries.TryGetValue(enemy, out Entry e))
        {
            Register(enemy);
            e = entries[enemy];
        }

        if (e.hasTurn) return true;

        if (!e.requesting)
        {
            e.requesting = true;
            e.requestStart = Time.time;
        }
        e.lastRequest = Time.time;
        e.distance = distanceToTarget;
        return false;
    }

    /// <summary>True kalau musuh ini sedang memegang giliran.</summary>
    public bool HasTurn(EnemyAI enemy)
    {
        return entries.TryGetValue(enemy, out Entry e) && e.hasTurn;
    }

    /// <summary>Serahkan giliran (burst selesai / keluar dari state Attack / mati).</summary>
    public void ReleaseTurn(EnemyAI enemy)
    {
        if (enemy == null || !entries.TryGetValue(enemy, out Entry e)) return;
        e.hasTurn = false;
        e.requesting = false;
    }

    // ------------------------------------------------------------ Scheduling

    void Update()
    {
        float now = Time.time;
        int active = 0;
        toRemove.Clear();

        foreach (var kv in entries)
        {
            Entry e = kv.Value;

            // Musuh sudah dihancurkan
            if (e.enemy == null) { toRemove.Add(kv.Key); continue; }

            if (e.hasTurn)
            {
                if (now - e.turnStart > maxTurnDuration)
                {
                    // Terlalu lama memegang giliran (mis. target tertutup) -> cabut
                    e.hasTurn = false;
                    e.requesting = false;
                    if (debugLogs) Debug.Log($"AIDirector: turn of {e.enemy.name} revoked (timeout)", e.enemy);
                }
                else active++;
            }
            else if (e.requesting && now - e.lastRequest > requestTimeout)
            {
                e.requesting = false; // permintaan basi
            }
        }

        foreach (var key in toRemove) entries.Remove(key);

        // Bagikan giliran ke peminta dengan prioritas tertinggi
        while (active < maxActiveShooters && now >= nextGrantTime)
        {
            Entry best = null;
            float bestScore = float.NegativeInfinity;

            foreach (var kv in entries)
            {
                Entry e = kv.Value;
                if (!e.requesting || e.hasTurn) continue;

                float score = (now - e.requestStart) * waitWeight - e.distance * distanceWeight;
                if (score > bestScore) { bestScore = score; best = e; }
            }

            if (best == null) break;

            best.hasTurn = true;
            best.requesting = false;
            best.turnStart = now;
            active++;
            nextGrantTime = now + minGapBetweenTurns;

            if (debugLogs) Debug.Log($"AIDirector: turn granted to {best.enemy.name} ({active}/{maxActiveShooters} active)", best.enemy);
        }
    }
}