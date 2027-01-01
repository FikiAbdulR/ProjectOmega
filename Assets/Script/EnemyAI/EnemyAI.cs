using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Events;

/// <summary>
/// Simple 4-state AI: Wandering -> Alert (approach target) -> Attack, plus Flee when health is low.
/// Uses NavMeshAgent for movement; ProceduralWalkCycle animates the feet by
/// reading the body's position/rotation delta, so no extra hookup is needed
/// besides SetGrounded/SetSprinting below.
///
/// Senjata: assign Weapon (atau otomatis dicari di child). Saat Attack, AI menembak
/// dalam burst: tiap attackCooldown detik AI menembak shotsPerBurst kali,
/// kecepatan antar tembakan diatur oleh Weapon.fireRate.
///
/// AimIK: assign (atau otomatis dicari di child). AI hanya memanggil aimIK.SetAiming() saat Attack
/// (on/off). Arah bidik diatur sepenuhnya oleh rig di sisi AimIK. "Use Own Input" dimatikan otomatis di Awake.
///
/// Sprint: aktif selama Alert (jika sprintWhileApproaching). Setelah masuk Attack, sprint
/// tetap aktif sampai kecepatan NYATA agent turun ke level strafe, lalu mati dan tidak
/// menyala lagi sampai kembali ke Alert.
///
/// Health: proyektil memanggil TakeDamage(). Di bawah fleeHealthPercent AI kabur,
/// saat health habis AI berhenti dan event onDeath dipanggil.
///
/// Attach to the SAME root GameObject that "body" points to in ProceduralWalkCycle.
/// Do NOT put a CharacterController / ThirdPersonMovement on the AI
/// (it conflicts with NavMeshAgent).
/// </summary>
[RequireComponent(typeof(NavMeshAgent))]
public class EnemyAI : MonoBehaviour
{
    public enum State { Wandering, Alert, Attack, Flee }

    [Header("References")]
    public Transform target;                 // leave empty to auto-find by targetTag
    public string targetTag = "Player";
    public ProceduralWalkCycle walkCycle;
    public Transform eyes;                   // optional, vision origin. Falls back to transform.position + up * 1.6
    public Weapon weapon;                    // senjata AI. Kosong = dicari di child
    public AimIK aimIK;                      // IK aim (lengan/torso). Kosong = dicari di child
    public string aimPointChildName = "AimPoint"; // child of the target used as aim point for the IK constraints (e.g. chest). Falls back to the target itself
    public bool waitForAimReady = true;      // tahan tembakan sampai IK selesai blend
    public bool debugLogs = true;            // log state & status AimIK ke Console untuk mencari masalah

    [Header("Health")]
    public float maxHealth = 100f;
    public UnityEvent onDeath;

    [Header("Wandering")]
    public float wanderRadius = 10f;         // random point picked within this radius of the current position
    public float wanderSpeed = 1.5f;
    public Vector2 idleTimeRange = new Vector2(1f, 3f); // pause at each wander point
    public float arriveThreshold = 0.4f;

    [Header("Detection")]
    public float sightRange = 28f;
    [Range(1f, 360f)] public float fieldOfView = 110f;
    public float closeAwarenessRadius = 3f;  // detects target within this radius regardless of FOV (still needs line of sight)
    public LayerMask obstacleMask = ~0;      // layers that block vision (walls etc). Exclude the target's own layer if possible
    public float targetEyeHeight = 1.2f;     // aim point on the target for line-of-sight

    [Header("Alert (approach)")]
    public float alertSpeed = 3.5f;
    public bool sprintWhileApproaching = false; // true = walkCycle.SetSprinting(true) while chasing (hands legs to animation)
    public float sprintExitMargin = 0.3f;    // sprint mati saat kecepatan nyata <= strafeSpeed + nilai ini (hanya di Attack)
    public float repathInterval = 0.2f;
    public float loseTargetTime = 4f;        // seconds searching last known position before giving up
    public float alertTurnSpeed = 8f;        // used when facing target while standing still

    [Header("Attack")]
    public float attackRange = 20f;           // jarak masuk state Attack
    public float attackExitBuffer = 3f;       // jarak ekstra sebelum keluar dari Attack
    public float preferredDistance = 14f;     // jarak ideal dari player
    public float tooCloseDistance = 6f;       // di bawah ini AI mundur menjauh
    public float strafeSpeed = 2f;            // kecepatan saat mengitari player
    public float retreatSpeed = 3.5f;         // kecepatan saat mundur
    public float strafeStep = 2.5f;           // seberapa jauh titik tujuan strafe per repath
    public float retreatStep = 3f;            // seberapa jauh titik tujuan mundur
    public Vector2 strafeSwitchTime = new Vector2(1.5f, 4f); // interval acak ganti arah kiri/kanan
    public float attackRepathInterval = 0.25f;
    public float attackTurnSpeed = 10f;

    [Header("Attack - Weapon")]
    public float attackCooldown = 1.5f;       // jeda antar burst
    public int shotsPerBurst = 3;             // jumlah tembakan per burst
    public float maxFireAngle = 25f;          // AI hanya menembak jika menghadap player dalam sudut ini (derajat)
    public bool useDirector = true;           // true = giliran tembak diatur AIDirector (otomatis, tanpa assign)

    [Header("Flee")]
    [Range(0f, 1f)] public float fleeHealthPercent = 0.2f;
    public float fleeSpeed = 4.5f;
    public float fleeSafeDistance = 22f;      // berhenti kabur jika sudah sejauh ini
    public float fleeStep = 6f;               // jarak tiap titik tujuan
    public float fleeZigzagAngle = 35f;       // besar manuver zigzag (derajat)
    public float fleeZigzagInterval = 0.8f;   // ganti arah zigzag tiap sekian detik
    public float fleeRepathInterval = 0.3f;

    public State CurrentState { get; private set; } = State.Wandering;
    public float CurrentHealth => Mathf.Max(0f, maxHealth - damageTaken);
    public bool IsDead { get; private set; }

    // --- Dibaca oleh SprintEffect / walk cycle ---
    public bool IsSprinting => sprintActive;
    public bool IsGrounded => agent != null && agent.isOnNavMesh;
    public bool IsAiming => CurrentState == State.Attack;

    NavMeshAgent agent;
    float idleTimer;
    bool waitingAtPoint;
    float repathTimer;
    float timeSinceSeen;
    Vector3 lastKnownPos;
    float strafeDir = 1f;       // +1 = kanan, -1 = kiri
    float strafeTimer;
    float attackTimer;
    int burstRemaining;
    bool sprintActive;
    float damageTaken;
    bool fleeResting;

    void Awake()
    {
        agent = GetComponent<NavMeshAgent>();
        if (walkCycle == null) walkCycle = GetComponent<ProceduralWalkCycle>();

        if (weapon == null) weapon = GetComponentInChildren<Weapon>();
        if (weapon != null) weapon.aiControlled = true; // matikan input player pada senjata ini

        // Cari AimIK: di objek ini / child (termasuk yang nonaktif), lalu di parent
        if (aimIK == null) aimIK = GetComponentInChildren<AimIK>(true);
        if (aimIK == null) aimIK = GetComponentInParent<AimIK>();
        if (aimIK != null)
            aimIK.TakeExternalControl();                // AI yang mengontrol status aim
        else
            Debug.LogWarning("EnemyAI: AimIK tidak ditemukan. Drag komponen AimIK enemy ini ke field 'Aim IK'.", this);
    }

    void OnEnable()
    {
        if (useDirector) AIDirector.Instance?.Register(this);
    }

    void OnDisable()
    {
        AIDirector.Existing?.Unregister(this);
    }

    void Start()
    {
        if (target == null)
        {
            var go = GameObject.FindGameObjectWithTag(targetTag);
            if (go != null) target = go.transform;
        }
        ApplyAimTarget();
        EnterState(State.Wandering);
    }

    void Update()
    {
        UpdateSprintState();

        // Walk cycle needs to know we're grounded (no CharacterController here).
        if (walkCycle != null)
        {
            walkCycle.SetGrounded(IsGrounded);
            walkCycle.SetSprinting(IsSprinting);
        }

        // Keep the MultiAimConstraint source objects pointed at the current target
        if (target != aimTargetOwner) ApplyAimTarget();

        // Aim IK: aktif selama Attack (hanya on/off)
        if (aimIK != null) aimIK.SetAiming(CurrentState == State.Attack);

        bool canSee = CanSeeTarget();
        if (canSee)
        {
            lastKnownPos = target.position;
            timeSinceSeen = 0f;
        }
        else timeSinceSeen += Time.deltaTime;

        switch (CurrentState)
        {
            case State.Wandering: UpdateWandering(canSee); break;
            case State.Alert: UpdateAlert(canSee); break;
            case State.Attack: UpdateAttack(canSee); break;
            case State.Flee: UpdateFlee(); break;
        }
    }

    // ---------------------------------------------------------------- Health

    public void TakeDamage(float amount)
    {
        if (IsDead || amount <= 0f) return;

        damageTaken += amount;

        if (CurrentHealth <= 0f) { Die(); return; }
        if (CurrentState == State.Flee) return;

        if (CurrentHealth < maxHealth * fleeHealthPercent)
        {
            EnterState(State.Flee);
        }
        else if (CurrentState == State.Wandering && target != null)
        {
            // Ditembak saat belum sadar: datangi posisi player
            lastKnownPos = target.position;
            timeSinceSeen = 0f;
            EnterState(State.Alert);
        }
    }

    void Die()
    {
        IsDead = true;

        if (agent.isOnNavMesh)
        {
            agent.ResetPath();
            agent.isStopped = true;
        }
        if (aimIK != null) aimIK.SetAiming(false);
        if (walkCycle != null) walkCycle.SetSprinting(false);

        enabled = false; // AI berhenti, OnDisable melepas dari AIDirector
        onDeath?.Invoke();
    }

    // ---------------------------------------------------------------- Sprint

    /// <summary>
    /// Alert: sprint aktif (jika diizinkan). Attack: sprint dipertahankan sampai kecepatan
    /// nyata agent turun ke level strafe, lalu mati dan tidak menyala lagi (termasuk saat
    /// mundur dengan retreatSpeed) sampai kembali ke Alert.
    /// </summary>
    void UpdateSprintState()
    {
        if (!sprintWhileApproaching) { sprintActive = false; return; }

        switch (CurrentState)
        {
            case State.Alert:
                sprintActive = true;
                break;

            case State.Attack:
                if (sprintActive && agent.velocity.magnitude <= strafeSpeed + sprintExitMargin)
                    sprintActive = false;
                break;

            default:
                sprintActive = false;
                break;
        }
    }

    // ---------------------------------------------------------------- States

    void EnterState(State s)
    {
        CurrentState = s;
        burstRemaining = 0; // batalkan burst yang sedang berjalan
        AIDirector.Existing?.ReleaseTurn(this); // serahkan giliran tembak

        if (debugLogs)
            Debug.Log($"EnemyAI: state -> {s} (aimIK = {(aimIK != null ? aimIK.name : "NULL")})", this);

        switch (s)
        {
            case State.Wandering:
                agent.isStopped = false;
                agent.updateRotation = true;
                agent.autoBraking = true;
                agent.speed = wanderSpeed;
                agent.stoppingDistance = 0f;
                PickWanderPoint();
                break;

            case State.Alert:
                agent.isStopped = false;
                agent.updateRotation = true;
                agent.autoBraking = true;
                agent.speed = alertSpeed;
                agent.stoppingDistance = attackRange * 0.8f; // stop just inside attack range
                repathTimer = 0f;
                break;

            case State.Attack:
                agent.isStopped = false;
                agent.updateRotation = false;   // rotasi diatur manual, selalu menghadap player
                agent.autoBraking = false;      // supaya tidak melambat/berhenti di tiap titik
                agent.stoppingDistance = 0f;
                agent.speed = strafeSpeed;
                strafeDir = Random.value < 0.5f ? -1f : 1f;
                strafeTimer = Random.Range(strafeSwitchTime.x, strafeSwitchTime.y);
                repathTimer = 0f;
                attackTimer = 0.3f;             // sedikit jeda reaksi sebelum burst pertama
                break;

            case State.Flee:
                agent.isStopped = false;
                agent.updateRotation = true;    // hadap ke arah lari
                agent.autoBraking = false;
                agent.stoppingDistance = 0f;
                agent.speed = fleeSpeed;
                strafeDir = Random.value < 0.5f ? -1f : 1f;
                strafeTimer = fleeZigzagInterval;
                repathTimer = 0f;
                fleeResting = false;
                break;
        }
    }

    void UpdateWandering(bool canSee)
    {
        if (canSee) { EnterState(State.Alert); return; }

        if (waitingAtPoint)
        {
            idleTimer -= Time.deltaTime;
            if (idleTimer <= 0f)
            {
                waitingAtPoint = false;
                PickWanderPoint();
            }
            return;
        }

        if (!agent.pathPending && agent.remainingDistance <= arriveThreshold + agent.stoppingDistance)
        {
            waitingAtPoint = true;
            idleTimer = Random.Range(idleTimeRange.x, idleTimeRange.y);
        }
    }

    void UpdateAlert(bool canSee)
    {
        float dist = target != null ? FlatDistance(transform.position, target.position) : float.MaxValue;

        if (canSee)
        {
            if (dist <= attackRange) { EnterState(State.Attack); return; }

            repathTimer -= Time.deltaTime;
            if (repathTimer <= 0f)
            {
                repathTimer = repathInterval;
                agent.SetDestination(target.position);
            }
            return;
        }

        // Lost sight: head to the last known position, then give up after a while.
        agent.stoppingDistance = 0.3f;
        if (repathTimer <= 0f) { agent.SetDestination(lastKnownPos); repathTimer = 1f; }
        repathTimer -= Time.deltaTime;

        if (timeSinceSeen >= loseTargetTime)
            EnterState(State.Wandering);
    }

    void UpdateAttack(bool canSee)
    {
        if (target == null) { EnterState(State.Wandering); return; }

        Vector3 toTarget = target.position - transform.position;
        toTarget.y = 0f;
        float dist = toTarget.magnitude;
        Vector3 dirToTarget = dist > 0.001f ? toTarget / dist : transform.forward;

        // Selalu menghadap player
        transform.rotation = Quaternion.Slerp(
            transform.rotation,
            Quaternion.LookRotation(dirToTarget),
            attackTurnSpeed * Time.deltaTime);

        // Ganti arah strafe secara acak
        strafeTimer -= Time.deltaTime;
        if (strafeTimer <= 0f)
        {
            strafeDir = Random.value < 0.5f ? -1f : 1f;
            strafeTimer = Random.Range(strafeSwitchTime.x, strafeSwitchTime.y);
        }

        // Repath berkala ke titik strafe/mundur
        repathTimer -= Time.deltaTime;
        if (repathTimer <= 0f)
        {
            repathTimer = attackRepathInterval;
            UpdateStrafeDestination(dirToTarget, dist);
        }

        // Logika serangan (dipanggil sambil tetap bergerak)
        UpdateWeapon(canSee, dirToTarget, dist);

        // Keluar dari Attack kalau player terlalu jauh / hilang dari pandangan
        if (dist > attackRange + attackExitBuffer || (!canSee && timeSinceSeen > 1f))
            EnterState(State.Alert);
    }

    // ---------------------------------------------------------------- Flee

    void UpdateFlee()
    {
        if (target == null) return;

        float dist = FlatDistance(transform.position, target.position);

        // Sudah aman: diam. Kabur lagi jika player mendekat
        if (dist >= fleeSafeDistance) fleeResting = true;
        else if (dist < fleeSafeDistance * 0.8f) fleeResting = false;

        if (fleeResting)
        {
            if (agent.hasPath) agent.ResetPath();
            return;
        }

        strafeTimer -= Time.deltaTime;
        if (strafeTimer <= 0f)
        {
            strafeDir = -strafeDir;
            strafeTimer = fleeZigzagInterval;
        }

        repathTimer -= Time.deltaTime;
        if (repathTimer <= 0f)
        {
            repathTimer = fleeRepathInterval;
            PickFleeDestination();
        }
    }

    void PickFleeDestination()
    {
        Vector3 away = transform.position - target.position;
        away.y = 0f;
        away = away.sqrMagnitude > 0.001f ? away.normalized : -transform.forward;

        // Coba beberapa arah, pilih titik yang paling jauh dari player
        float[] angles = { 0f, 30f, -30f, 60f, -60f, 90f, -90f, 135f, -135f };
        NavMeshPath path = new NavMeshPath();
        Vector3 best = transform.position;
        float bestScore = float.MinValue;

        foreach (float angle in angles)
        {
            Vector3 dir = Quaternion.Euler(0f, angle + fleeZigzagAngle * strafeDir, 0f) * away;
            Vector3 candidate = transform.position + dir * fleeStep;

            if (!NavMesh.SamplePosition(candidate, out NavMeshHit hit, 2f, NavMesh.AllAreas)) continue;
            if (!agent.CalculatePath(hit.position, path) || path.status != NavMeshPathStatus.PathComplete) continue;

            float score = FlatDistance(hit.position, target.position) - Mathf.Abs(angle) * 0.02f;
            if (score > bestScore)
            {
                bestScore = score;
                best = hit.position;
            }
        }

        if (bestScore > float.MinValue) agent.SetDestination(best);
    }

    // ---------------------------------------------------------------- Weapon

    /// <summary>
    /// Algoritma tembak AI: tunggu cooldown -> mulai burst -> panggil weapon.TryFire() tiap siap
    /// selama target terlihat dan AI menghadap target. Weapon hanya diakses lewat TryFire(). Ubah di sini untuk perilaku lain
    /// (mis. tembak terus-menerus, tembak hanya saat diam, dll).
    /// </summary>
    void UpdateWeapon(bool canSee, Vector3 dirToTarget, float dist)
    {
        if (weapon == null) return;

        // Tunggu lengan selesai terangkat sebelum menembak
        if (waitForAimReady && aimIK != null && !aimIK.IsAimReady) return;

        // Sedang dalam burst
        if (burstRemaining > 0)
        {
            // Giliran dicabut Director (timeout) -> hentikan burst
            if (useDirector && AIDirector.Instance != null && !AIDirector.Instance.HasTurn(this))
            {
                burstRemaining = 0;
                attackTimer = attackCooldown;
                return;
            }

            if (!canSee) return; // tahan tembakan sampai target terlihat lagi
            if (Vector3.Angle(transform.forward, dirToTarget) > maxFireAngle) return;

            if (weapon.TryFire())
                burstRemaining--;

            if (burstRemaining <= 0)
            {
                attackTimer = attackCooldown; // cooldown dihitung setelah burst selesai
                AIDirector.Existing?.ReleaseTurn(this); // giliran berpindah ke musuh lain
            }
            return;
        }

        // Menunggu cooldown, lalu mulai burst baru
        attackTimer -= Time.deltaTime;
        if (attackTimer <= 0f && canSee)
        {
            // Minta giliran ke Director; tanpa Director langsung menembak
            var director = useDirector ? AIDirector.Instance : null;
            if (director == null || director.RequestTurn(this, dist))
                burstRemaining = Mathf.Max(1, shotsPerBurst);
        }
    }

    void UpdateStrafeDestination(Vector3 dirToTarget, float dist)
    {
        Vector3 tangent = Vector3.Cross(Vector3.up, dirToTarget) * strafeDir; // tegak lurus arah ke player
        Vector3 desired;

        if (dist < tooCloseDistance)
        {
            // Terlalu dekat: mundur sambil sedikit menyamping
            desired = transform.position - dirToTarget * retreatStep + tangent * (strafeStep * 0.5f);
            agent.speed = retreatSpeed;
        }
        else
        {
            // Mengitari player, sambil koreksi jarak ke preferredDistance
            float radialError = dist - preferredDistance; // positif = terlalu jauh
            Vector3 radial = dirToTarget * Mathf.Clamp(radialError, -retreatStep, retreatStep);
            desired = transform.position + tangent * strafeStep + radial;
            agent.speed = strafeSpeed;
        }

        if (NavMesh.SamplePosition(desired, out NavMeshHit hit, 1.5f, NavMesh.AllAreas)
            && !NavMesh.Raycast(transform.position, hit.position, out _, NavMesh.AllAreas))
        {
            agent.SetDestination(hit.position);
        }
        else
        {
            // Mentok (tembok / tepi NavMesh): balik arah strafe
            strafeDir = -strafeDir;
            strafeTimer = Random.Range(strafeSwitchTime.x, strafeSwitchTime.y);
        }
    }

    // ------------------------------------------------------------- Helpers

    Transform aimTargetOwner; // the target the aim sources were last assigned for

    /// <summary>Points every MultiAimConstraint source object of the AimIK at the current target.</summary>
    void ApplyAimTarget()
    {
        if (aimIK == null || target == null) return;
        aimTargetOwner = target;

        Transform aimPoint = target;
        if (!string.IsNullOrEmpty(aimPointChildName))
        {
            foreach (var t in target.GetComponentsInChildren<Transform>())
            {
                if (t.name == aimPointChildName) { aimPoint = t; break; }
            }
        }
        aimIK.SetAimTarget(aimPoint);
    }

    void PickWanderPoint()
    {
        // Try a few random points until one lands on the NavMesh.
        for (int i = 0; i < 10; i++)
        {
            Vector3 random = transform.position + Random.insideUnitSphere * wanderRadius;
            if (NavMesh.SamplePosition(random, out NavMeshHit hit, 2f, NavMesh.AllAreas))
            {
                agent.SetDestination(hit.position);
                waitingAtPoint = false;
                return;
            }
        }
        // No valid point found: just idle and retry.
        waitingAtPoint = true;
        idleTimer = 0.5f;
    }

    bool CanSeeTarget()
    {
        if (target == null) return false;

        Vector3 eyePos = eyes != null ? eyes.position : transform.position + Vector3.up * 1.6f;
        Vector3 targetPoint = target.position + Vector3.up * targetEyeHeight;
        Vector3 toTarget = targetPoint - eyePos;
        float dist = toTarget.magnitude;

        if (dist > sightRange) return false;

        bool inClose = dist <= closeAwarenessRadius;
        if (!inClose)
        {
            Vector3 flat = toTarget; flat.y = 0f;
            if (Vector3.Angle(transform.forward, flat) > fieldOfView * 0.5f) return false;
        }

        // Blocked by an obstacle?
        if (Physics.Linecast(eyePos, targetPoint, out RaycastHit hit, obstacleMask))
        {
            if (hit.transform != target && !hit.transform.IsChildOf(target)) return false;
        }
        return true;
    }

    static float FlatDistance(Vector3 a, Vector3 b)
    {
        a.y = 0f; b.y = 0f;
        return Vector3.Distance(a, b);
    }

    void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.yellow;
        Gizmos.DrawWireSphere(transform.position, closeAwarenessRadius);
        Gizmos.color = Color.cyan;
        Gizmos.DrawWireSphere(transform.position, sightRange);
        Gizmos.color = Color.red;
        Gizmos.DrawWireSphere(transform.position, attackRange);

        Gizmos.color = Color.green;
        Vector3 l = Quaternion.Euler(0, -fieldOfView * 0.5f, 0) * transform.forward * sightRange;
        Vector3 r = Quaternion.Euler(0, fieldOfView * 0.5f, 0) * transform.forward * sightRange;
        Gizmos.DrawLine(transform.position, transform.position + l);
        Gizmos.DrawLine(transform.position, transform.position + r);
    }
}