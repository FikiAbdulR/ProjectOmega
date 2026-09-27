using UnityEngine;
using UnityEngine.Animations.Rigging;

/// <summary>
/// Drives two IK foot targets with a procedural walk cycle synced to the
/// character's movement DISTANCE (not time), so leg speed always matches
/// body speed automatically. Attach to the rig GameObject.
///
/// Setup:
/// - Your TwoBoneIKConstraint's "Target" field should point at leftFootTarget /
///   rightFootTarget (empty GameObjects you create, one per foot).
/// - restPose transforms mark where each foot sits when idle/standing
///   (usually just placed at the foot's neutral position on the ground).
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
    public Transform leftFootRestPose;  // empty marking foot's idle/neutral world position
    public Transform rightFootRestPose;

    [Header("Grounding State")]
    public CharacterController characterController; // optional: auto-reads .isGrounded if assigned
    public float airborneBlendTime = 0.08f;          // fast - jump liftoff/landing should feel snappy, not laggy like idle
    public float airborneFootLift = 0.12f;           // how much feet tuck upward relative to restPose while airborne

    [Header("Sprint (disables procedural IK)")]
    public Rig legIKRig;                 // the Animation Rigging "Rig" whose .weight drives the leg TwoBoneIKConstraints
    public float sprintRigWeightSpeed = 6f; // weight units per second - how fast weight blends toward 0 (sprint) / 1 (normal)
    [Range(0f, 1f)]
    public float sprintBobAmplitudeMultiplier = 0.5f; // bob amplitude is multiplied by this while sprinting (0.5 = half)
    public float sprintBlendTime = 0.15f; // smoothing time for the bob-amplitude transition in/out of sprint

    [Header("Gait")]
    public float strideLength = 0.7f;     // forward/back swing distance - wider stride for a big/heavy body
    public float stepHeight = 0.05f;      // how high the foot lifts mid-swing (kept low - heavy feet drag, don't lift high)
    public float strideFrequency = 0.1f;  // steps per meter - fewer, slower steps for a heavy gait
    public float turnStrideFactor = 0.03f; // how much turning in place contributes to phase - bigger shuffle when heavy
    [Range(0.5f, 0.9f)]
    public float dutyFactor = 0.8f;       // fraction of cycle foot stays planted (~0.6 = natural walk, raise for heavier/slower feel)
    public float weightSink = 0.035f;     // slight downward press mid-stance, sells body weight
    public float liftEasePower = 3f;      // >1 = smoother liftoff/landing (less sudden touchdown), 1 = original sharp sine
    [Range(0.01f, 0.2f)]
    public float phaseBlendWidth = 0.06f; // crossfade window (in phase units) around dutyFactor between stance/swing - prevents flicker at the boundary

    [Header("Grounding (optional)")]
    public bool useGroundRaycast = true;
    public LayerMask groundMask;
    public float raycastUpOffset = 0.4f;
    public float raycastDistance = 1.0f;
    public float footGroundOffset = 0.04f; // raise foot target above the hit point (sole thickness / pivot offset)

    [Header("Idle")]
    public float idleSpeedThreshold = 0.05f;   // meters/second - frame-rate independent (was per-frame distance before)
    public float idleEnterDelay = 0.12f;       // must stay under threshold this long before considered "stopped" - prevents flicker mid-stride
    public float idleBlendSmoothTime = 0.35f;  // ease time for feet settling to/from rest pose (higher = smoother, laggier - heavier feel)

    [Header("Body Bob (weight feel)")]
    public Transform bodyVisual;              // mesh/rig transform to bob - a CHILD of the movement root, NOT "body" itself
    public float bobAmplitude = 0.05f;        // how much the body rises/dips per step
    public float bobFrequencyMultiplier = 2f; // oscillations per full phase cycle (2 = one dip per footstep, matches L/R alternation)
    public float walkingSinkAmount = 0.04f;   // how much lower the body sits overall while walking vs standing tall when idle

    float phase;
    Vector3 lastPos;
    Quaternion lastRot;
    float idleBlend; // 0 = fully procedural, 1 = fully settled at rest pose
    float idleBlendVelocity; // SmoothDamp internal state
    float belowThresholdTimer; // how long speed has been under idleSpeedThreshold, for debounce
    Vector3 bodyVisualRestLocalPos;

    float airborneBlend; // 0 = grounded, 1 = fully airborne (feet tucked)
    float airborneBlendVelocity;
    bool externalGrounded = true; // used when no CharacterController is assigned; set via SetGrounded()
    bool isSprinting;             // set via SetSprinting() from your movement script
    float sprintBlend;            // 0 = normal bob, 1 = fully sprint-reduced bob (smoothed)
    float sprintBlendVelocity;

    /// <summary>
    /// Call this every frame from your own movement/jump script if you are
    /// NOT assigning "characterController" above (e.g. custom Rigidbody
    /// movement). If "characterController" IS assigned, this is ignored -
    /// the controller's own .isGrounded is used instead.
    /// </summary>
    public void SetGrounded(bool grounded)
    {
        externalGrounded = grounded;
    }

    /// <summary>
    /// Call this every frame from your movement script (e.g. when Shift is
    /// held and the character is actually moving). While sprinting, the
    /// assigned "legIKRig" weight is blended down to 0 so the leg IK stops
    /// fighting whatever full-body run animation/root-motion takes over,
    /// and blended back to 1 when sprinting stops.
    /// </summary>
    public void SetSprinting(bool sprinting)
    {
        isSprinting = sprinting;
    }

    bool IsGrounded => characterController != null ? characterController.isGrounded : externalGrounded;

    void Start()
    {
        lastPos = body.position;
        lastRot = body.rotation;

        if (bodyVisual != null)
            bodyVisualRestLocalPos = bodyVisual.localPosition;
    }

    void Update()
    {
        bool grounded = IsGrounded;

        // Distance-driven phase: only advances when the body actually moves.
        // Uses a SIGNED distance (projected onto body.forward) so moving
        // backward reverses the cycle instead of stepping forward in place.
        Vector3 delta = body.position - lastPos;
        delta.y = 0f;
        float signedDistance = Vector3.Dot(delta, body.forward);
        lastPos = body.position;

        // Angular delta since last frame (degrees) so turning in place
        // also advances the walk cycle, not just moving forward/back.
        float angleDelta = Quaternion.Angle(lastRot, body.rotation);
        lastRot = body.rotation;

        // --- Airborne gating -------------------------------------------------
        // While airborne, horizontal air-control movement would otherwise keep
        // feeding "distance traveled" into the walk cycle, making legs keep
        // stepping mid-air (looks like walking on air). Freeze the cycle
        // entirely while ungrounded: don't advance phase, don't touch the
        // idle timer either (that timer is for standing still on the ground,
        // not for airborne state - the two must stay independent).
        if (grounded)
        {
            float totalPhaseDelta = (signedDistance * strideFrequency)
                                   + (angleDelta * turnStrideFactor);
            phase = Mathf.Repeat(phase + totalPhaseDelta, 1f);

            // Ease feet down to their grounded rest pose when not moving/turning,
            // instead of freezing wherever the cycle happened to stop.
            // Uses SPEED (distance/deltaTime), not raw per-frame distance, so the
            // check doesn't depend on frame rate - and only counts as "stopped"
            // after staying below threshold for idleEnterDelay seconds, so one
            // slow frame mid-stride doesn't briefly yank the feet toward rest.
            float speed = Mathf.Abs(signedDistance) / Mathf.Max(Time.deltaTime, 0.0001f);
            bool belowThreshold = speed < idleSpeedThreshold && angleDelta < 0.05f;
            belowThresholdTimer = belowThreshold ? belowThresholdTimer + Time.deltaTime : 0f;
        }
        // else: phase and belowThresholdTimer simply hold their last value
        // while airborne, so landing resumes the cycle right where it left off.

        bool moving = belowThresholdTimer < idleEnterDelay;
        idleBlend = Mathf.SmoothDamp(idleBlend, moving ? 0f : 1f, ref idleBlendVelocity, idleBlendSmoothTime);

        // Fast, independent blend for airborne tuck (separate from idleBlend,
        // which is intentionally slow/heavy - jumping should not feel laggy).
        airborneBlend = Mathf.SmoothDamp(airborneBlend, grounded ? 0f : 1f, ref airborneBlendVelocity, airborneBlendTime);

        UpdateFoot(leftFootTarget, leftFootRestPose, phase, grounded);
        UpdateFoot(rightFootTarget, rightFootRestPose, Mathf.Repeat(phase + 0.5f, 1f), grounded);

        // Sprint -> hand full control of the legs back to whatever
        // animation/root motion plays during sprint (weight 0 = IK has no
        // effect at all, even though this script keeps computing targets
        // above - that's fine, they're just ignored while weight is 0).
        if (legIKRig != null)
        {
            float targetWeight = isSprinting ? 0f : 1f;
            legIKRig.weight = Mathf.MoveTowards(legIKRig.weight, targetWeight, sprintRigWeightSpeed * Time.deltaTime);
        }

        // Smoothed separately from rig weight (different feel/timing) - drives
        // the body-bob amplitude reduction in ApplyBodyBob(). Computed before
        // that call so the bob this frame already reflects the current blend,
        // instead of lagging one frame behind.
        sprintBlend = Mathf.SmoothDamp(sprintBlend, isSprinting ? 1f : 0f, ref sprintBlendVelocity, sprintBlendTime);

        ApplyBodyBob();
    }

    void ApplyBodyBob()
    {
        if (bodyVisual == null) return;

        // Reuses idleBlend (already smoothed via SmoothDamp) so the bob fades
        // in/out with the exact same easing as the feet settling - moving
        // less as the character slows, and returning fully to the rest pose
        // once idleBlend reaches 1. Also fades out with airborneBlend so the
        // body doesn't keep bobbing mid-air.
        float walkAmount = (1f - idleBlend) * (1f - airborneBlend);

        // Halve (or whatever sprintBobAmplitudeMultiplier is set to) the bob
        // amplitude while sprinting - full-body run animation/root motion
        // already supplies most of the up/down motion at that point, so the
        // procedural bob on top of it should be more subtle, not doubled up.
        float effectiveBobAmplitude = Mathf.Lerp(bobAmplitude, bobAmplitude * sprintBobAmplitudeMultiplier, sprintBlend);

        float angle = phase * Mathf.PI * 2f * bobFrequencyMultiplier;
        float bob = Mathf.Sin(angle) * effectiveBobAmplitude * walkAmount;
        float sink = walkingSinkAmount * walkAmount;

        Vector3 offset = new Vector3(0f, bob - sink, 0f);
        bodyVisual.localPosition = bodyVisualRestLocalPos + offset;
    }

    void UpdateFoot(Transform footTarget, Transform restPose, float legPhase, bool grounded)
    {
        // Compute BOTH stance and swing candidate positions, then crossfade
        // between them across a small window around dutyFactor, instead of a
        // hard branch switch exactly at legPhase == dutyFactor. A hard switch
        // can flicker rapidly between two very different poses if phase moves
        // very slowly (e.g. low strideFrequency) and sits near that boundary
        // for a long stretch, where tiny per-frame jitter keeps nudging it
        // back and forth across the line.
        float halfBlend = phaseBlendWidth * 0.5f;

        // STANCE candidate
        float stanceT = Mathf.Clamp01(legPhase / dutyFactor);
        float sink = Mathf.Sin(stanceT * Mathf.PI) * weightSink;
        Vector3 stancePos = restPose.position - Vector3.up * sink;

        // SWING candidate
        float swingT = Mathf.Clamp01((legPhase - dutyFactor) / (1f - dutyFactor));
        float eased = swingT * swingT * (3f - 2f * swingT); // smoothstep ease in/out
        float forwardPos = Mathf.Lerp(-strideLength * 0.5f, strideLength * 0.5f, eased);
        float liftShape = Mathf.Pow(Mathf.Sin(swingT * Mathf.PI), liftEasePower);
        float lift = liftShape * stepHeight;
        Vector3 swingPos = restPose.position + body.forward * forwardPos + Vector3.up * lift;

        // 0 = fully stance, 1 = fully swing, eased smoothly across the boundary
        float blendT = Mathf.InverseLerp(dutyFactor - halfBlend, dutyFactor + halfBlend, legPhase);
        blendT = Mathf.SmoothStep(0f, 1f, blendT);
        Vector3 targetPos = Vector3.Lerp(stancePos, swingPos, blendT);

        float plantedAmount = 1f - blendT; // 1 = fully grounded, 0 = fully airborne mid-swing

        // Grounded rest position (feet flat, both down) used when idle.
        Vector3 groundedRest = restPose.position;

        // Skip ground snapping entirely while airborne: raycasting down from
        // a foot target that's mid-jump can snap onto ground far below/beside
        // the character (e.g. stepping off a ledge), which looks worse than
        // just letting the tuck pose take over.
        if (useGroundRaycast && grounded)
        {
            Vector3 restOrigin = groundedRest + Vector3.up * raycastUpOffset;
            if (Physics.Raycast(restOrigin, Vector3.down, out RaycastHit restHit, raycastDistance, groundMask))
                groundedRest.y = restHit.point.y + footGroundOffset;

            if (plantedAmount > 0.01f)
            {
                Vector3 origin = targetPos + Vector3.up * raycastUpOffset;
                if (Physics.Raycast(origin, Vector3.down, out RaycastHit hit, raycastDistance, groundMask))
                {
                    float groundedY = hit.point.y + footGroundOffset;
                    targetPos.y = Mathf.Lerp(targetPos.y, groundedY, plantedAmount);
                }
            }
        }

        // Ease toward the grounded rest pose as idleBlend rises (character stopped).
        targetPos = Vector3.Lerp(targetPos, groundedRest, idleBlend);

        // Finally, ease toward a tucked-up airborne pose as airborneBlend rises
        // (character jumped/fell off ground). This wins over everything above
        // since it's applied last, and is intentionally a separate, faster
        // blend from idleBlend so jumps feel snappy rather than heavy.
        Vector3 airbornePos = restPose.position + Vector3.up * airborneFootLift;
        targetPos = Vector3.Lerp(targetPos, airbornePos, airborneBlend);

        footTarget.position = targetPos;
    }
}