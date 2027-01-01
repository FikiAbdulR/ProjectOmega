using UnityEngine;
using UnityEngine.Animations.Rigging;

/// <summary>
/// Drives two IK foot targets with a procedural walk cycle. Attach to the
/// rig GameObject.
///
/// STEPPING MECHANISM (from ProceduralWalker): each foot is a simple state
/// machine - either "planted" (locked to a real world position) or
/// "stepping" (animating from that locked position to a freshly predicted
/// landing spot, over a FIXED duration). Feet alternate one at a time. This
/// replaces the old phase/dutyFactor system, whose foot excursion (strideLength)
/// was a fixed distance disconnected from how far the body actually travels
/// per cycle (governed by strideFrequency) - at higher speeds this made the
/// anchored foot look dragged/pulled behind the body. Here, landing is
/// predicted directly from current body velocity every frame while swinging,
/// so stride distance always matches actual travel, at any speed, with no
/// extra tuning between two interacting parameters.
///
/// The rest of the original feature set is preserved as-is: grounded/airborne
/// handling, sprint (blends the Animation Rigging leg Rig's weight to 0 so a
/// run animation/root motion takes over), and a body-bob effect.
///
/// Setup:
/// - Your TwoBoneIKConstraint's "Target" field should point at leftFootTarget /
///   rightFootTarget (empty GameObjects you create, one per foot).
/// - restPose transforms mark where each foot sits when idle/standing
///   (usually just placed at the foot's neutral position on the ground).
///   They should be children of "body" so they naturally follow it - foot
///   landing spots are predicted relative to these.
/// - This script must run in Update() (not LateUpdate), since RigBuilder
///   evaluates constraints in LateUpdate and needs the target already moved.
///
/// Grounded state:
/// - If "characterController" is assigned, its .isGrounded is used automatically.
/// - Otherwise, call SetGrounded(bool) from your own movement script every
///   frame (e.g. from a custom Rigidbody/ground-check controller) to tell
///   this script whether the character is airborne.
/// </summary>
public class ProceduralWalkCycle : MonoBehaviour
{
    [Header("References")]
    public Transform body;              // hips/root - used for forward dir & speed
    public Transform leftFootTarget;    // transform the Left TwoBoneIKConstraint targets
    public Transform rightFootTarget;   // transform the Right TwoBoneIKConstraint targets
    public Transform leftFootRestPose;  // empty marking foot's idle/neutral world position (should be a child of body)
    public Transform rightFootRestPose;

    [Header("Grounding State")]
    public CharacterController characterController; // optional: auto-reads .isGrounded if assigned
    public UnityEngine.AI.NavMeshAgent navAgent; // optional: auto-reads .isOnNavMesh if assigned

    public float airborneBlendTime = 0.08f;          // fast - jump liftoff/landing should feel snappy, not laggy like idle
    public float airborneFootLift = 0.12f;           // how much feet tuck upward relative to restPose while airborne

    [Header("Sprint (disables procedural IK)")]
    public Rig legIKRig;                 // the Animation Rigging "Rig" whose .weight drives the leg TwoBoneIKConstraints
    public float sprintRigWeightSpeed = 6f; // weight units per second - how fast weight blends toward 0 (sprint) / 1 (normal)
    [Range(0f, 1f)]
    public float sprintBobAmplitudeMultiplier = 0.5f; // bob amplitude is multiplied by this while sprinting (0.5 = half)
    public float sprintBlendTime = 0.15f; // smoothing time for the bob-amplitude transition in/out of sprint

    [Header("Deteksi Gerak")]
    [Tooltip("Kecepatan (m/s) di atas mana kaki mulai melangkah bergantian")]
    public float moveSpeedThreshold = 0.1f;
    [Tooltip("Perubahan rotasi body (derajat/detik) di atas mana kaki mulai melangkah, walau tidak bergeser (berputar di tempat)")]
    public float turnSpeedThreshold = 20f;
    [Tooltip("Kehalusan sampel kecepatan/rotasi body")]
    public float velocitySmoothing = 15f;

    [Header("Langkah")]
    [Tooltip("Durasi ayunan satu kaki. TETAP di semua kecepatan (jalan maupun lari)")]
    public float stepDuration = 0.3f;
    public float stepHeight = 0.05f;
    [Tooltip("0 = gerak kaki linear (cepat sejak awal), 1 = ease in-out penuh (pelan di awal/akhir)")]
    [Range(0f, 1f)] public float easeAmount = 0.4f;
    [Tooltip("Kaki mendarat di depan restPose sejauh (kecepatan x stepDuration x nilai ini). 0.5 = simetris (mendarat di depan lalu SAMA JAUH tertinggal di belakang sebelum melangkah lagi). Naikkan menuju 1.0 kalau kaki terasa terlalu jauh tertinggal di belakang; di 1.0 kaki mendarat cukup jauh di depan sehingga TIDAK PERNAH tertinggal di belakang body, hanya menyusul pas sampai netral")]
    [Range(0f, 1.5f)] public float strideLeadFactor = 0.9f;
    [Tooltip("Batas jarak maksimum pendaratan dari restPose (naikkan kalau ingin langkah lari lebih jauh)")]
    public float maxStepDistance = 2.5f;
    [Tooltip("Toleransi ekstra jangkauan kaki di luar jarak normal langkah. Kalau terlewati, kaki dipaksa melangkah walau bukan gilirannya (mencegah kaki terlalu tertarik/renggang)")]
    public float maxFootDistance = 0.8f;

    [Header("Grounding (opsional)")]
    public bool useGroundRaycast = true;
    public LayerMask groundMask;
    public float raycastUpOffset = 0.4f;
    public float raycastDistance = 1.0f;
    public float footGroundOffset = 0.04f; // raise foot target above the hit point (sole thickness / pivot offset)

    [Header("Idle")]
    public float idleSpeedThreshold = 0.05f;   // meters/second (kept for reference; actual gating uses moveSpeedThreshold above)
    public float idleEnterDelay = 0.12f;       // must stay under threshold this long before considered "stopped"
    public float idleBlendSmoothTime = 0.35f;  // ease time for feet settling to/from rest pose

    [Header("Body Bob (weight feel)")]
    public Transform bodyVisual;              // mesh/rig transform to bob - a CHILD of the movement root, NOT "body" itself
    public float bobAmplitude = 0.05f;
    public float bobFrequencyMultiplier = 2f; // oscillations per full L/R step pair
    public float walkingSinkAmount = 0.04f;

    [Header("Gizmo Debug (Scene view, saat dipilih)")]
    public bool showRestPose = true;           // kuning - restPose/home per kaki
    public bool showPlanted = true;            // hijau - posisi kaki yang terkunci (planted)
    public bool showSwingPath = true;          // magenta - lintasan ayunan (stepStart -> stepEnd) + puncak stepHeight
    public bool showMaxStepRange = true;       // cyan - lingkaran radius maxStepDistance
    public bool showSafetyReach = true;        // merah - lingkaran radius "reach" (maxFootDistance + prediksi jarak langkah)
    public bool showLeadPrediction = true;     // ungu - offset pendaratan dari strideLeadFactor
    public bool showAirborneTarget = true;     // oranye - target tuck saat airborne
    public bool showGroundedRest = true;       // putih - target idle (restPose + raycast tanah)
    public bool showBodyVelocity = true;       // biru - vektor kecepatan body

    // --- Per-foot state (ProceduralWalker mechanism) ------------------------
    class FootState
    {
        public Transform target;
        public Transform restPose;
        public Vector3 planted;    // locked world position while not stepping
        public Vector3 stepStart;
        public Vector3 stepEnd;
        public float progress;     // 0..1
        public bool stepping;
    }

    FootState left, right;
    FootState[] feet;
    int nextFoot; // 0 = left, 1 = right

    Vector3 lastPos;
    Quaternion lastRot;
    Vector3 bodyVelocity;      // smoothed horizontal body velocity
    float angularSpeed;        // smoothed, degrees/second

    float idleBlend;
    float idleBlendVelocity;
    float belowThresholdTimer;
    Vector3 bodyVisualRestLocalPos;

    float airborneBlend;
    float airborneBlendVelocity;
    bool externalGrounded = true;
    bool isSprinting;
    float sprintBlend;
    float sprintBlendVelocity;

    float bobPhase; // 0..1, KONTINU - dari progress kaki yang sedang mengayun, bukan dari lompatan diskrit

    public event System.Action FootLanded;
    [Tooltip("Langkah yang lebih pendek dari ini tidak bersuara")]
    public float minStepSoundDistance = 0.08f;
    public void SetGrounded(bool grounded) => externalGrounded = grounded;
    public void SetSprinting(bool sprinting) => isSprinting = sprinting;

    bool IsGrounded
    {
        get
        {
            if (characterController != null) return characterController.isGrounded;
            if (navAgent != null) return navAgent.isOnNavMesh;
            return externalGrounded;
        }
    }

    void Start()
    {
        left = new FootState { target = leftFootTarget, restPose = leftFootRestPose, planted = leftFootTarget.position };
        right = new FootState { target = rightFootTarget, restPose = rightFootRestPose, planted = rightFootTarget.position };
        feet = new[] { left, right };

        lastPos = body.position;
        lastRot = body.rotation;

        if (bodyVisual != null)
            bodyVisualRestLocalPos = bodyVisual.localPosition;
    }

    void Update()
    {
        float dt = Mathf.Max(Time.deltaTime, 0.0001f);
        bool grounded = IsGrounded;

        // --- Body velocity & angular speed (smoothed) ------------------------
        Vector3 delta = body.position - lastPos;
        delta.y = 0f;
        bodyVelocity = Vector3.Lerp(bodyVelocity, delta / dt, 1f - Mathf.Exp(-velocitySmoothing * dt));
        lastPos = body.position;

        float angleDelta = Quaternion.Angle(lastRot, body.rotation);
        lastRot = body.rotation;
        angularSpeed = Mathf.Lerp(angularSpeed, angleDelta / dt, 1f - Mathf.Exp(-velocitySmoothing * dt));

        bool moving = grounded && (bodyVelocity.magnitude > moveSpeedThreshold || angularSpeed > turnSpeedThreshold);

        // Idle debounce (separate from the raw "moving" bool above so a
        // single slow frame mid-stride doesn't yank feet toward rest).
        belowThresholdTimer = moving ? 0f : belowThresholdTimer + dt;
        bool settled = belowThresholdTimer >= idleEnterDelay;
        idleBlend = Mathf.SmoothDamp(idleBlend, settled ? 1f : 0f, ref idleBlendVelocity, idleBlendSmoothTime);
        airborneBlend = Mathf.SmoothDamp(airborneBlend, grounded ? 0f : 1f, ref airborneBlendVelocity, airborneBlendTime);

        // --- 1) Advance feet currently stepping -------------------------------
        bool anyStepping = false;
        if (grounded)
        {
            foreach (var f in feet)
            {
                if (!f.stepping) continue;

                f.progress += dt / stepDuration;
                float t = Mathf.Clamp01(f.progress);

                // Landing keeps refreshing while swinging, so a change in
                // body speed/direction mid-step doesn't leave the foot
                // heading toward a stale target.
                f.stepEnd = GetLanding(f, (1f - t) * stepDuration);

                float eased = Mathf.Lerp(t, Mathf.SmoothStep(0f, 1f, t), easeAmount);
                Vector3 pos = Vector3.Lerp(f.stepStart, f.stepEnd, eased);
                pos.y += Mathf.Sin(t * Mathf.PI) * stepHeight;
                f.target.position = pos;

                if (t >= 1f)
                {
                    f.stepping = false;
                    f.planted = f.stepEnd;
                    f.target.position = f.planted;

                    // tambahan: beri tahu bahwa kaki mendarat
                    Vector3 move = f.stepEnd - f.stepStart;
                    move.y = 0f;
                    if (move.magnitude > minStepSoundDistance) FootLanded?.Invoke();
                }
                else anyStepping = true;
            }
        }

        // Bob phase: KONTINU, langsung dari progress kaki yang sedang
        // mengayun sekarang - bukan lompatan diskrit seperti versi
        // sebelumnya (yang kebetulan melompat tepat 2*PI setiap langkah,
        // sehingga sin() menghasilkan nilai yang sama persis dan bob
        // terlihat nyaris diam). Kiri mengisi setengah pertama siklus
        // (0 - 0.5), kanan mengisi setengah kedua (0.5 - 1). Saat kedua
        // kaki sama-sama planted (baru saja mendarat / idle), bobPhase
        // dibiarkan diam di nilai terakhirnya.
        if (left.stepping) bobPhase = Mathf.Clamp01(left.progress) * 0.5f;
        else if (right.stepping) bobPhase = 0.5f + Mathf.Clamp01(right.progress) * 0.5f;

        // --- 2) Lock non-stepping feet to their planted world position -------
        foreach (var f in feet)
            if (!f.stepping) f.target.position = f.planted;

        // --- 3) Start a new step (alternating, one foot at a time) -----------
        if (grounded && !anyStepping)
        {
            FootState f = feet[nextFoot];

            bool start;
            if (moving)
            {
                start = true;
            }
            else
            {
                Vector3 diff = GetHome(f) - f.planted;
                diff.y = 0f;
                start = diff.magnitude > 0.02f; // re-center only if actually off from rest
            }

            if (start) StartStep(f);
        }

        // --- 4) Safety: a foot stretched too far is forced to step -----------
        if (grounded)
        {
            float reach = maxFootDistance + bodyVelocity.magnitude * stepDuration * strideLeadFactor;
            foreach (var f in feet)
            {
                if (f.stepping) continue;
                Vector3 diff = GetHome(f) - f.planted;
                diff.y = 0f;
                if (diff.magnitude > reach) StartStep(f);
            }
        }

        // --- 5) Idle: ease planted foot toward the grounded rest pose --------
        if (idleBlend > 0.001f)
        {
            float lerpFactor = Mathf.Clamp01(dt / Mathf.Max(idleBlendSmoothTime, 0.0001f)) * idleBlend;
            foreach (var f in feet)
            {
                if (f.stepping) continue;
                Vector3 groundedRest = GetGroundedRest(f);
                f.planted = Vector3.Lerp(f.planted, groundedRest, lerpFactor);
                f.target.position = f.planted;
            }
        }

        // --- 6) Airborne: tuck feet up, and keep the anchor in sync ----------
        if (airborneBlend > 0.001f)
        {
            foreach (var f in feet)
            {
                Vector3 airbornePos = GetHome(f) + Vector3.up * airborneFootLift;
                f.target.position = Vector3.Lerp(f.target.position, airbornePos, airborneBlend);
                if (!f.stepping) f.planted = Vector3.Lerp(f.planted, airbornePos, airborneBlend);
            }
        }

        // --- Sprint: hand legs over to animation/root motion ------------------
        if (legIKRig != null)
        {
            float targetWeight = isSprinting ? 0f : 1f;
            legIKRig.weight = Mathf.MoveTowards(legIKRig.weight, targetWeight, sprintRigWeightSpeed * dt);
        }
        sprintBlend = Mathf.SmoothDamp(sprintBlend, isSprinting ? 1f : 0f, ref sprintBlendVelocity, sprintBlendTime);

        ApplyBodyBob();
    }

    void StartStep(FootState f)
    {
        f.stepStart = f.planted;
        f.stepEnd = GetLanding(f, stepDuration);
        f.progress = 0f;
        f.stepping = true;
        nextFoot = (f == left) ? 1 : 0;
    }

    // Rest position in world space (restPose is a child of body, so this
    // automatically follows body position AND rotation - turning in place
    // shifts this too, which is why turning alone can trigger a step).
    Vector3 GetHome(FootState f) => f.restPose.position;

    Vector3 GetGroundedRest(FootState f)
    {
        Vector3 p = GetHome(f);
        if (useGroundRaycast)
        {
            Vector3 origin = p + Vector3.up * raycastUpOffset;
            if (Physics.Raycast(origin, Vector3.down, out RaycastHit hit, raycastDistance, groundMask))
                p.y = hit.point.y + footGroundOffset;
        }
        return p;
    }

    // Predicted landing point: restPose position led forward by the body's
    // current velocity, so stride distance always matches actual travel
    // instead of a fixed constant.
    Vector3 GetLanding(FootState f, float timeLeft)
    {
        Vector3 p = GetHome(f);
        Vector3 offset = bodyVelocity * (timeLeft + stepDuration * strideLeadFactor);
        p += Vector3.ClampMagnitude(offset, maxStepDistance);

        if (useGroundRaycast)
        {
            Vector3 origin = p + Vector3.up * raycastUpOffset;
            if (Physics.Raycast(origin, Vector3.down, out RaycastHit hit, raycastDistance, groundMask))
                p.y = hit.point.y + footGroundOffset;
        }
        return p;
    }

    void ApplyBodyBob()
    {
        if (bodyVisual == null) return;

        float walkAmount = (1f - idleBlend) * (1f - airborneBlend);
        float effectiveBobAmplitude = Mathf.Lerp(bobAmplitude, bobAmplitude * sprintBobAmplitudeMultiplier, sprintBlend);

        float angle = bobPhase * Mathf.PI * 2f * bobFrequencyMultiplier;
        float bob = Mathf.Sin(angle) * effectiveBobAmplitude * walkAmount;
        float sink = walkingSinkAmount * walkAmount;

        bodyVisual.localPosition = bodyVisualRestLocalPos + new Vector3(0f, bob - sink, 0f);
    }

    // ==========================================================================
    // GIZMOS - satu warna per parameter, supaya gampang menghubungkan angka di
    // Inspector dengan bentuk yang muncul di Scene view. Hanya tampil saat
    // Play Mode (karena butuh state runtime: planted, stepStart/End, dll.)
    // dan GameObject-nya sedang dipilih.
    // ==========================================================================
    void OnDrawGizmosSelected()
    {
        if (!Application.isPlaying || feet == null) return;

        if (showBodyVelocity) DrawVelocityGizmo();

        foreach (var f in feet)
        {
            Vector3 home = GetHome(f);

            // --- Kuning: restPose / home (posisi rest kaki, ikut body) -------
            if (showRestPose)
            {
                Gizmos.color = Color.yellow;
                Gizmos.DrawWireSphere(home, 0.08f);
            }

            // --- Hijau: planted (posisi kaki yang benar-benar terkunci) ------
            if (showPlanted)
            {
                Gizmos.color = Color.green;
                Gizmos.DrawSphere(f.planted, 0.06f);
            }

            // --- Putih: grounded rest / target idle (restPose + raycast) -----
            if (showGroundedRest)
            {
                Gizmos.color = Color.white;
                Vector3 rest = GetGroundedRest(f);
                Gizmos.DrawWireCube(rest, Vector3.one * 0.08f);
            }

            // --- Cyan: batas maksimum jarak pendaratan (maxStepDistance) -----
            if (showMaxStepRange)
                DrawFlatCircle(home, maxStepDistance, new Color(0f, 1f, 1f, 0.6f));

            // --- Merah: radius aman (safety reach) sebelum kaki dipaksa
            //     melangkah walau bukan gilirannya (maxFootDistance) ---------
            if (showSafetyReach)
            {
                float reach = maxFootDistance + bodyVelocity.magnitude * stepDuration * strideLeadFactor;
                DrawFlatCircle(home, reach, new Color(1f, 0f, 0f, 0.6f));
            }

            // --- Ungu: offset pendaratan hasil strideLeadFactor, dihitung
            //     persis seperti di GetLanding() saat kaki baru mendarat -----
            if (showLeadPrediction)
            {
                Vector3 leadOffset = Vector3.ClampMagnitude(
                    bodyVelocity * (stepDuration * strideLeadFactor), maxStepDistance);
                Vector3 leadPoint = home + leadOffset;
                Gizmos.color = new Color(0.6f, 0.2f, 1f); // ungu
                Gizmos.DrawLine(home, leadPoint);
                Gizmos.DrawSphere(leadPoint, 0.05f);
            }

            // --- Oranye: target tuck saat airborne ---------------------------
            if (showAirborneTarget)
            {
                Gizmos.color = new Color(1f, 0.5f, 0f);
                Vector3 airbornePos = home + Vector3.up * airborneFootLift;
                Gizmos.DrawLine(home, airbornePos);
                Gizmos.DrawWireSphere(airbornePos, 0.05f);
            }

            // --- Magenta: lintasan ayunan aktif (stepStart -> stepEnd) +
            //     busur menunjukkan puncak stepHeight ---------------------
            if (showSwingPath && f.stepping)
            {
                Gizmos.color = Color.magenta;
                Gizmos.DrawLine(f.stepStart, f.stepEnd);
                Gizmos.DrawWireSphere(f.stepStart, 0.05f);
                Gizmos.DrawSphere(f.stepEnd, 0.05f);

                // Busur ketinggian: sampel beberapa titik sepanjang kurva
                // Lerp+sin yang sama persis dipakai saat animasi berjalan,
                // supaya bentuknya benar-benar merepresentasikan stepHeight.
                const int samples = 12;
                Vector3 prev = f.stepStart;
                for (int i = 1; i <= samples; i++)
                {
                    float t = i / (float)samples;
                    float eased = Mathf.Lerp(t, Mathf.SmoothStep(0f, 1f, t), easeAmount);
                    Vector3 p = Vector3.Lerp(f.stepStart, f.stepEnd, eased);
                    p.y += Mathf.Sin(t * Mathf.PI) * stepHeight;
                    Gizmos.DrawLine(prev, p);
                    prev = p;
                }
            }
        }
    }

    // Biru: vektor kecepatan body saat ini, digambar sebagai panah dari
    // posisi body. Panjang panah = magnitude kecepatan (m/s), jadi bisa
    // dipakai untuk melihat seberapa besar velocity yang dipakai GetLanding().
    void DrawVelocityGizmo()
    {
        if (bodyVelocity.sqrMagnitude < 0.0001f) return;
        Gizmos.color = Color.blue;
        Vector3 start = body.position + Vector3.up * 0.1f;
        Vector3 end = start + bodyVelocity;
        Gizmos.DrawLine(start, end);

        // kepala panah sederhana
        Vector3 dir = bodyVelocity.normalized;
        Vector3 right = Vector3.Cross(Vector3.up, dir).normalized * 0.1f;
        Gizmos.DrawLine(end, end - dir * 0.15f + right);
        Gizmos.DrawLine(end, end - dir * 0.15f - right);
    }

    // Lingkaran datar (bidang XZ) di sekitar 'center', dipakai untuk radius
    // seperti maxStepDistance dan safety reach - lebih jelas dibanding wire
    // sphere karena kaki bergerak di bidang tanah, bukan ke segala arah.
    void DrawFlatCircle(Vector3 center, float radius, Color color)
    {
        if (radius <= 0f) return;
        Gizmos.color = color;
        const int segments = 32;
        Vector3 prev = center + new Vector3(radius, 0f, 0f);
        for (int i = 1; i <= segments; i++)
        {
            float angle = (i / (float)segments) * Mathf.PI * 2f;
            Vector3 next = center + new Vector3(Mathf.Cos(angle) * radius, 0f, Mathf.Sin(angle) * radius);
            Gizmos.DrawLine(prev, next);
            prev = next;
        }
    }

}