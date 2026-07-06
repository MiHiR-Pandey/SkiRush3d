using UnityEngine;
using System.Collections;

/// <summary>
/// ══════════════════════════════════════════════════════════════
///  SKATE / SNOWBOARD RUSH CONTROLLER  v7.0
/// ══════════════════════════════════════════════════════════════
///
///  HOW THE MOVEMENT WORKS
///  ─────────────────────────────────────────────────────────────
///  The character ALWAYS moves along transform.forward × speed.
///  A / D rotates the body (bodyYaw), which changes where
///  transform.forward points. The velocity direction follows
///  using Vector3.RotateTowards — so the path curves smoothly,
///  exactly like a real snowboard carve. No lateral sliding.
///
///  The body yaw is CLAMPED ±maxCarveAngle from the spawn
///  direction, so the player can never do a 360.
///
///  BOARD VISUAL
///  ─────────────────────────────────────────────────────────────
///  boardBaseLocalRot stores the initial local rotation of the
///  boardVisual GO — including any 90° Y you set in the scene.
///  It is NEVER overwritten. All lean / tilt / wobble are applied
///  in WORLD SPACE on top of this base, so the coordinate frame
///  of the board's initial setup is irrelevant.
///
///  CONTROLS
///  ─────────────────────────────────────────────────────────────
///  PC:      A / D = carve left / right
///           Space = jump
///           Left Ctrl = crouch (hold)
///
///  Mobile:  Swipe Left / Right = carve
///           Swipe Up           = jump
///           Swipe Down         = crouch (auto-release 0.45s)
///
///  UNITY SETUP — READ THIS CAREFULLY
///  ─────────────────────────────────────────────────────────────
///  1. Root GO: Rigidbody + CapsuleCollider + THIS SCRIPT
///     Rigidbody:
///       Mass = 70
///       Drag = 0          (MUST be 0)
///       Angular Drag = 0  (MUST be 0)
///       Freeze Rotation: X = ON, Y = ON, Z = ON  (all three)
///       Interpolate = Interpolate
///       Collision Detection = Continuous Dynamic
///     CapsuleCollider:
///       Height = 1.8,  Radius = 0.3,  Center Y = 0.9
///       PhysicMaterial: DynamicFriction=0, StaticFriction=0, Bounce=0
///
///  2. Child empty "GroundCheck" at local Y = -0.85
///     Assign in Inspector → groundCheck field
///
///  3. Child "boardVisual" = your skateboard + character mesh
///     Set its local rotation however you need (e.g. Y = 90)
///     The script will PRESERVE this rotation.
///     REMOVE all Collider components from boardVisual children.
///     Assign in Inspector → boardVisual field
///
///  4. (Optional) Child "characterVisual" = separate character body
///     If assigned, receives its own tilt separate from the board.
///
///  5. Ground/floor objects → assign their layer to groundMask
/// </summary>

[RequireComponent(typeof(Rigidbody))]
[RequireComponent(typeof(CapsuleCollider))]
public class SkateboardController : MonoBehaviour
{
    // ═══════════════════════════════════════
    //  INSPECTOR — SPEED
    // ═══════════════════════════════════════

    [Header("─── Auto Forward ───")]

    [Tooltip("Speed at game start (m/s).")]
    public float startSpeed = 10f;

    [Tooltip("Maximum speed the game ramps up to (m/s).")]
    public float maxAutoSpeed = 30f;

    [Tooltip("Speed added per second passively.")]
    public float speedRampRate = 0.8f;

    // ═══════════════════════════════════════
    //  INSPECTOR — TURNING
    // ═══════════════════════════════════════

    [Header("─── Turning (A / D) ───")]

    [Tooltip("Degrees per second the body rotates when A or D is held. " +
             "Higher = sharper turns.")]
    public float bodyTurnSpeed = 110f;

    [Tooltip("Degrees per second the velocity direction follows the body turn. " +
             "High = grippy carve (recommended). Low = drifty slide.")]
    public float carveSteerRate = 280f;

    [Tooltip("Maximum degrees the body can rotate away from spawn direction. " +
             "Prevents 360° spinning. 50–65 is the sweet spot.")]
    public float maxCarveAngle = 55f;

    [Tooltip("How fast the body auto-straightens when no input.")]
    public float turnReturnSpeed = 45f;

    [Tooltip("Input smoothing time. 0.05 = snappy, 0.12 = sluggish. " +
             "Sweet spot is 0.06–0.09.")]
    public float inputSmoothTime = 0.07f;

    // ═══════════════════════════════════════
    //  INSPECTOR — JUMP
    // ═══════════════════════════════════════

    [Header("─── Jump ───")]

    [Tooltip("Upward force on jump.")]
    public float jumpForce = 12.5f;

    [Tooltip("Seconds after walking off a ledge that jump still fires.")]
    public float coyoteTime = 0.12f;

    [Tooltip("Seconds before landing that a jump press is remembered.")]
    public float jumpBufferTime = 0.14f;

    [Tooltip("Extra downward gravity while falling. Higher = snappier arc.")]
    public float fallGravityMultiplier = 3.0f;

    [Tooltip("Extra gravity at jump peak when Space not held (short-hop feel).")]
    public float lowJumpMultiplier = 2.0f;

    // ═══════════════════════════════════════
    //  INSPECTOR — CROUCH
    // ═══════════════════════════════════════

    [Header("─── Crouch ───")]

    [Tooltip("Speed bonus while crouching. Rewards timing on ramps.")]
    public float crouchSpeedBonus = 8f;

    [Tooltip("Degrees the board/character leans backward when crouching.")]
    public float crouchLeanAngle = 28f;

    [Tooltip("Seconds to fully transition into / out of crouch.")]
    public float crouchTransitionTime = 0.12f;

    // ═══════════════════════════════════════
    //  INSPECTOR — GROUND
    // ═══════════════════════════════════════

    [Header("─── Ground Detection ───")]

    public LayerMask groundMask;

    [Tooltip("Empty child GO placed at local Y = -0.85 (just below feet).")]
    public Transform groundCheck;

    public float groundCheckRadius = 0.25f;

    // ═══════════════════════════════════════
    //  INSPECTOR — BOARD VISUAL
    // ═══════════════════════════════════════

    [Header("─── Board Visual ───")]

    [Tooltip("Child GO with your board + character mesh. " +
             "NO Collider on it. Set local rotation however you need — " +
             "the script preserves it.")]
    public Transform boardVisual;

    [Tooltip("(Optional) Separate character body mesh for tilt effects. " +
             "If null, boardVisual handles everything.")]
    public Transform characterVisual;

    [Tooltip("Vertical offset of board below character pivot. " +
             "Adjust until board sits under character feet.")]
    public float boardYOffset = -0.9f;

    [Tooltip("Max degrees the board rolls left/right on carve turns.")]
    public float boardLeanAngle = 28f;

    [Tooltip("Max degrees the character body tilts on carve turns.")]
    public float bodyTiltRoll = 10f;

    [Tooltip("How quickly lean/tilt follows input. Higher = snappier.")]
    public float leanSmoothing = 6f;

    [Tooltip("Subtle speed-wobble intensity. 0 = off.")]
    public float speedWobbleAmount = 1.6f;

    // ═══════════════════════════════════════
    //  INSPECTOR — FEEL
    // ═══════════════════════════════════════

    [Header("─── Feel ───")]

    [Tooltip("Camera shake intensity on landing (read by SkateCamera).")]
    public float landShakeIntensity = 0.20f;

    // ═══════════════════════════════════════
    //  INSPECTOR — MOBILE
    // ═══════════════════════════════════════

    [Header("─── Mobile Swipe ───")]

    public float swipeThreshold  = 50f;
    public float swipeMaxTime    = 0.4f;
    public float doubleTapWindow = 0.28f;

    // ═══════════════════════════════════════
    //  INSPECTOR — SCORE
    // ═══════════════════════════════════════

    [Header("─── Score / Combo ───")]

    public float comboDuration    = 4f;
    public int   feverStreakCount = 5;

    [Tooltip("Score added per second while moving at high speed.")]
    public float momentumScoreRate = 10f;

    public float minMoveSpeed = 0.1f; // threshold to count as moving

    // ═══════════════════════════════════════
    //  COMPONENTS
    // ═══════════════════════════════════════

    private Rigidbody       rb;
    private CapsuleCollider col;

    // ═══════════════════════════════════════
    //  SPEED
    // ═══════════════════════════════════════

    private float currentAutoSpeed;

    // ═══════════════════════════════════════
    //  TURNING
    // ═══════════════════════════════════════

    // spawnYaw   = body Y angle at game start (the "straight ahead" axis)
    // carveOffset= how many degrees we have rotated from spawnYaw
    //              clamped to ±maxCarveAngle
    // bodyYaw    = spawnYaw + carveOffset
    //
    // The physics body always moves along transform.forward.
    // Changing carveOffset → changes transform.forward → curves the path.

    private float spawnYaw;
    private float carveOffset;
    private float bodyYaw;
    private float smoothedH;      // smoothed A/D input  (−1 to +1)
    private float smoothHVel;     // SmoothDamp internal ref
    private float rawH;           // set in Update, read in FixedUpdate

    // ═══════════════════════════════════════
    //  GROUND / JUMP
    // ═══════════════════════════════════════

    private bool    isGrounded;
    private bool    wasGrounded;
    private Vector3 groundNormal = Vector3.up;
    private float   coyoteTimer;
    private float   jumpBufferTimer;
    private float   airTime;

    // justJumped prevents CheckGround from immediately re-detecting
    // the floor in the first physics frames after a jump
    private bool  justJumped;
    private float justJumpedTimer;

    // ═══════════════════════════════════════
    //  CROUCH
    // ═══════════════════════════════════════

    private bool  isCrouching;
    private float crouchT;   // 0 = standing, 1 = fully crouched (visual-only lerp)

    // ═══════════════════════════════════════
    //  BOARD VISUAL
    //
    //  boardBaseLocalRot = initial local rotation stored in Awake.
    //                      Never overwritten — preserves your 90° Y setup.
    //
    //  All lean/tilt/wobble are applied in WORLD SPACE on top:
    //    boardVisual.rotation = leanWorld * crouchWorld * wobbleWorld * baseWorldRot
    //  where baseWorldRot = transform.rotation * boardBaseLocalRot
    // ═══════════════════════════════════════

    private Quaternion boardBaseLocalRot  = Quaternion.identity;
    private Vector3    boardBaseLocalPos  = Vector3.zero;
    private Vector3    boardBaseLocalScale = Vector3.one;
    private Quaternion charBaseLocalRot   = Quaternion.identity;
    private Collider[] boardChildCols;

    private float currentBoardLean;   // smoothed side lean angle
    private float currentBodyTilt;    // smoothed character tilt
    private float bodyTiltVel;
    private float wobbleTime;

    // ═══════════════════════════════════════
    //  BOARD SCALE  (squash / stretch)
    // ═══════════════════════════════════════

    private Vector3 boardAnimScale = Vector3.one;
    private Vector3 boardScaleVel;

    // ═══════════════════════════════════════
    //  SCORE / COMBO / FEVER
    // ═══════════════════════════════════════

    public  int   Score        { get; private set; }
    public  int   ComboMult    { get; private set; } = 1;
    private float comboTimer;
    private int   trickStreak;
    private bool  feverMode;
    private float feverTimer;
    private const float kFeverDuration = 6f;

    // ═══════════════════════════════════════
    //  MOBILE
    // ═══════════════════════════════════════

    private Vector2 touchStartPos;
    private float   touchStartTime;
    private float   lastTapTime;
    private bool    touchActive;
    private float   mobileH;

    // ═══════════════════════════════════════
    //  PUBLIC OUTPUTS  →  Camera / UI / VFX
    // ═══════════════════════════════════════

    public float TargetFOV       { get; private set; } = 72f;
    public float LandShake       { get; private set; }
    public float SpeedLineAlpha  { get; private set; }
    public float CameraRollSway  { get; private set; }
    public bool  FeverMode       => feverMode;
    public float FeverTimer      => feverTimer;

    // Speed milestones — fires once each when crossing 50/75/100%
    private bool ms50, ms75, ms100;

    // ═══════════════════════════════════════
    //  EVENTS
    // ═══════════════════════════════════════

    public System.Action              OnJump;
    public System.Action              OnCrouchStart;
    public System.Action              OnCrouchEnd;
    public System.Action<float>       OnLand;              // (airTime)
    public System.Action              OnFeverStart;
    public System.Action              OnFeverEnd;
    public System.Action<int, float>  OnSpeedMilestone;    // (pct 50/75/100, speed)
    public System.Action<float>       OnSpeedUpdate;

    // ═══════════════════════════════════════
    //  AWAKE
    // ═══════════════════════════════════════

    void Awake()
    {
        rb  = GetComponent<Rigidbody>();
        col = GetComponent<CapsuleCollider>();

        // ── Rigidbody ───────────────────────────────────────
        rb.mass                   = 70f;
        rb.drag                   = 0f;         // MUST be 0
        rb.angularDrag            = 0f;         // MUST be 0
        rb.useGravity             = true;
        // Freeze ALL rotations — this script sets transform.rotation directly
        rb.constraints            = RigidbodyConstraints.FreezeRotationX
                                  | RigidbodyConstraints.FreezeRotationY
                                  | RigidbodyConstraints.FreezeRotationZ;
        rb.interpolation          = RigidbodyInterpolation.Interpolate;
        rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;

        // ── State ────────────────────────────────────────────
        currentAutoSpeed = startSpeed;
        spawnYaw         = transform.eulerAngles.y;
        bodyYaw          = spawnYaw;
        ComboMult        = 1;

        // ── Board visual — store initial rotation (PRESERVES 90° Y) ──
        if (boardVisual != null)
        {
            boardBaseLocalRot   = boardVisual.localRotation;  // ← the 90° Y lives here
            boardBaseLocalPos   = boardVisual.localPosition;
            boardBaseLocalScale = boardVisual.localScale;

            // Disable every collider under boardVisual
            // The board is purely visual — the root CapsuleCollider handles all physics
            boardChildCols = boardVisual.GetComponentsInChildren<Collider>(true);
            foreach (Collider c in boardChildCols)
            {
                c.enabled = false;
                Physics.IgnoreCollision(col, c, true);
            }
        }

        if (characterVisual != null)
            charBaseLocalRot = characterVisual.localRotation;
    }

    // ═══════════════════════════════════════
    //  UPDATE
    // ═══════════════════════════════════════

    void Update()
    {
        LandShake = 0f;

        SmoothInput();          // ← SmoothDamp lives ONLY here
        ReadPCInput();
        ReadMobileInput();
        TickTimers();
        RampSpeed();
        UpdateCrouchT();
        UpdateCombo();
        UpdateFever();
        UpdateOutputs();
        UpdateMomentumScore();
        UpdateSpeedMilestones();
        UpdateBoardScale();

        OnSpeedUpdate?.Invoke(currentAutoSpeed);
    }

    // ═══════════════════════════════════════
    //  LATE UPDATE  — visuals only, after physics
    // ═══════════════════════════════════════

    void LateUpdate()
    {
        DrawBoardVisual();
        DrawCharacterVisual();
    }

    // ═══════════════════════════════════════
    //  SMOOTH INPUT  (Update — the ONE place SmoothDamp is called)
    // ═══════════════════════════════════════

    void SmoothInput()
    {
        float kb = Input.GetAxisRaw("Horizontal");   // raw A/D: -1, 0, +1
        rawH     = Mathf.Abs(kb) > 0.02f ? kb : mobileH;
        smoothedH = Mathf.SmoothDamp(smoothedH, rawH, ref smoothHVel, inputSmoothTime);
    }

    // ═══════════════════════════════════════
    //  PC INPUT  (Update)
    // ═══════════════════════════════════════

    void ReadPCInput()
    {
        // Jump buffer — player presses Space, we remember it for jumpBufferTime seconds
        if (Input.GetKeyDown(KeyCode.Space))
            jumpBufferTimer = jumpBufferTime;

        // Crouch: hold Left Ctrl
        bool wantsCrouch = Input.GetKey(KeyCode.LeftControl);
        if  ( wantsCrouch && !isCrouching) StartCrouch();
        if  (!wantsCrouch &&  isCrouching) EndCrouch();
    }

    // ═══════════════════════════════════════
    //  MOBILE INPUT  (Update)
    // ═══════════════════════════════════════

    void ReadMobileInput()
    {
        if (Input.touchCount == 0)
        {
            mobileH     = Mathf.MoveTowards(mobileH, 0f, Time.deltaTime * 10f);
            touchActive = false;
            return;
        }

        Touch t = Input.GetTouch(0);

        if (t.phase == TouchPhase.Began)
        {
            touchStartPos  = t.position;
            touchStartTime = Time.time;
            touchActive    = true;
            lastTapTime    = Time.time;
        }

        // Live turning while finger slides horizontally
        if (t.phase == TouchPhase.Moved && touchActive)
        {
            float dx = t.position.x - touchStartPos.x;
            float dy = t.position.y - touchStartPos.y;
            if (Mathf.Abs(dx) > Mathf.Abs(dy) * 0.5f)
                mobileH = Mathf.Clamp(dx / (Screen.width * 0.22f), -1f, 1f);
        }

        // Classify swipe on lift
        if (t.phase == TouchPhase.Ended && touchActive)
        {
            touchActive   = false;
            Vector2 delta = t.position - touchStartPos;
            float elapsed = Time.time - touchStartTime;

            if (elapsed <= swipeMaxTime && delta.magnitude >= swipeThreshold)
            {
                if (Mathf.Abs(delta.x) > Mathf.Abs(delta.y))
                    StartCoroutine(SwipeTurnFlick(delta.x > 0f ? 1f : -1f));
                else if (delta.y > 0f)
                    jumpBufferTimer = jumpBufferTime;
                else
                    StartCoroutine(MobileCrouchPulse());
            }
            mobileH = 0f;
        }
    }

    // Swipe turn gives a brief flick of directional input then fades
    IEnumerator SwipeTurnFlick(float dir)
    {
        float t = 0f, dur = 0.20f;
        while (t < dur)
        {
            t      += Time.deltaTime;
            mobileH = dir * (1f - t / dur);
            yield return null;
        }
        mobileH = 0f;
    }

    // Swipe down = crouch for 0.45 seconds
    IEnumerator MobileCrouchPulse()
    {
        StartCrouch();
        yield return new WaitForSeconds(0.45f);
        EndCrouch();
    }

    // ═══════════════════════════════════════
    //  TIMERS  (Update)
    // ═══════════════════════════════════════

    void TickTimers()
    {
        if (!isGrounded)
        {
            coyoteTimer = Mathf.Max(0f, coyoteTimer - Time.deltaTime);
            airTime    += Time.deltaTime;
        }

        if (jumpBufferTimer > 0f) jumpBufferTimer -= Time.deltaTime;

        // justJumped timer: prevents immediate re-grounding after jump
        if (justJumped)
        {
            justJumpedTimer -= Time.deltaTime;
            if (justJumpedTimer <= 0f) justJumped = false;
        }
    }

    // ═══════════════════════════════════════
    //  SPEED RAMP  (Update)
    // ═══════════════════════════════════════

    void RampSpeed()
    {
        currentAutoSpeed = Mathf.MoveTowards(
            currentAutoSpeed, maxAutoSpeed, speedRampRate * Time.deltaTime);
    }

    // ═══════════════════════════════════════
    //  CROUCH T  (Update) — purely visual lerp, no collider changes
    // ═══════════════════════════════════════

    void UpdateCrouchT()
    {
        float target = isCrouching ? 1f : 0f;
        float step   = Time.deltaTime / Mathf.Max(crouchTransitionTime, 0.001f);
        crouchT      = Mathf.MoveTowards(crouchT, target, step);
    }

    void StartCrouch()
    {
        if (isCrouching) return;
        isCrouching = true;
        OnCrouchStart?.Invoke();
    }

    void EndCrouch()
    {
        if (!isCrouching) return;
        isCrouching = false;
        OnCrouchEnd?.Invoke();
    }

    // ═══════════════════════════════════════
    //  FIXED UPDATE  — ALL PHYSICS HERE
    // ═══════════════════════════════════════

    void FixedUpdate()
    {
        // Defensive: physics collisions must never spin the player
        rb.angularVelocity = Vector3.zero;

        CheckGround();
        HandleLanding();
        HandleJumpBuffer();
        ApplyBodyRotation();

        if (isGrounded) PhysicsGround();
        else            PhysicsAir();

        // Override transform rotation to our controlled yaw
        // This is done AFTER physics so collisions cannot spin the body
        transform.rotation = Quaternion.Euler(0f, bodyYaw, 0f);

        wasGrounded = isGrounded;
    }

    // ═══════════════════════════════════════
    //  GROUND CHECK  (FixedUpdate)
    // ═══════════════════════════════════════

    void CheckGround()
    {
        // Skip for a brief window after jumping — prevents immediate re-grounding
        // (SphereCast can still detect the floor 1–2 frames after taking off)
        if (justJumped)
        {
            isGrounded = false;
            return;
        }

        Vector3 origin = groundCheck != null
            ? groundCheck.position
            : transform.position + Vector3.down * 0.82f;

        RaycastHit hit;
        bool hit2 = Physics.SphereCast(
            origin, groundCheckRadius, Vector3.down, out hit, 0.28f, groundMask);

        if (hit2)
        {
            float slopeAngle = Vector3.Angle(hit.normal, Vector3.up);
            isGrounded   = slopeAngle < 60f;
            groundNormal = hit.normal;
        }
        else
        {
            isGrounded   = false;
            groundNormal = Vector3.up;
        }

        if (isGrounded)
            coyoteTimer = coyoteTime;
    }

    // ═══════════════════════════════════════
    //  JUMP BUFFER  (FixedUpdate)
    // ═══════════════════════════════════════

    void HandleJumpBuffer()
    {
        if (jumpBufferTimer > 0f && (isGrounded || coyoteTimer > 0f))
            DoJump();
    }

    // ═══════════════════════════════════════
    //  LANDING  (FixedUpdate)
    // ═══════════════════════════════════════

    void HandleLanding()
    {
        if (!isGrounded || wasGrounded) return;

        // Feed shake amount to camera
        LandShake = landShakeIntensity * Mathf.Clamp01(airTime / 1.2f);
        OnLand?.Invoke(airTime);

        // Air-time score bonus
        if (airTime > 0.4f)
        {
            int bonus = Mathf.RoundToInt(airTime * 50f * ComboMult);
            Score    += bonus;
            comboTimer = comboDuration;

            // Consecutive big air builds combo
            ComboMult = Mathf.Min(ComboMult + 1, 8);
        }

        airTime = 0f;
        StartCoroutine(LandSquash());
    }

    // ═══════════════════════════════════════
    //  BODY ROTATION  (FixedUpdate)
    //
    //  Updates carveOffset (clamped ±maxCarveAngle).
    //  bodyYaw = spawnYaw + carveOffset is written here.
    //  transform.rotation is set at the END of FixedUpdate.
    // ═══════════════════════════════════════

    void ApplyBodyRotation()
    {
        float dt = Time.fixedDeltaTime;

        // Accumulate turn from smoothed input
        carveOffset = Mathf.Clamp(
            carveOffset + smoothedH * bodyTurnSpeed * dt,
            -maxCarveAngle,
            maxCarveAngle);

        // Auto-straighten when no input
        if (Mathf.Abs(smoothedH) < 0.02f)
            carveOffset = Mathf.MoveTowards(carveOffset, 0f, turnReturnSpeed * dt);

        bodyYaw = spawnYaw + carveOffset;
    }

    // ═══════════════════════════════════════
    //  GROUND PHYSICS  (FixedUpdate)
    //
    //  ★ KEY DESIGN ★
    //  No lateral velocity component at all.
    //  Velocity is always fwd * speed where fwd = transform.forward
    //  projected onto the slope.
    //  Vector3.RotateTowards steers current velocity toward the
    //  new forward direction at carveSteerRate °/s.
    //  This creates smooth carving curves, not lateral floating.
    // ═══════════════════════════════════════

    void PhysicsGround()
    {
        float dt = Time.fixedDeltaTime;

        // Forward direction = where the body faces, projected on slope
        Vector3 fwd = Vector3.ProjectOnPlane(transform.forward, groundNormal).normalized;

        // Target forward speed
        float targetSpd = currentAutoSpeed + (isCrouching ? crouchSpeedBonus * crouchT : 0f);

        // Current flat speed
        Vector3 flatVel = Vector3.ProjectOnPlane(rb.velocity, Vector3.up);
        float   currSpd = flatVel.magnitude;

        // Smoothly build up to target speed
        float newSpd = Mathf.MoveTowards(currSpd, targetSpd, 80f * dt);

        // Steer velocity direction toward facing direction
        // carveSteerRate = 280°/s → velocity turns up to 280° per second
        // Since bodyTurnSpeed = 110°/s, velocity always catches up → grippy carve
        Vector3 newDir;
        if (flatVel.sqrMagnitude > 0.01f)
            newDir = Vector3.RotateTowards(
                flatVel.normalized, fwd,
                carveSteerRate * Mathf.Deg2Rad * dt, 0f);
        else
            newDir = fwd;

        // Apply — preserve Y for gravity/jump
        rb.velocity = newDir * newSpd + Vector3.up * rb.velocity.y;

        // Slope gravity (so ramps feel physical)
        if (Vector3.Angle(groundNormal, Vector3.up) > 2f)
            rb.AddForce(
                Vector3.ProjectOnPlane(Physics.gravity, groundNormal) * 2.0f,
                ForceMode.Acceleration);
    }

    // ═══════════════════════════════════════
    //  AIR PHYSICS  (FixedUpdate)
    // ═══════════════════════════════════════

    void PhysicsAir()
    {
        float dt = Time.fixedDeltaTime;

        // Maintain forward momentum in air (no speed ramp, just hold it)
        Vector3 flatVel = Vector3.ProjectOnPlane(rb.velocity, Vector3.up);
        float   currSpd = flatVel.magnitude;

        // Slight directional correction in air (25% of ground steer rate)
        Vector3 newDir;
        if (flatVel.sqrMagnitude > 0.01f)
            newDir = Vector3.RotateTowards(
                flatVel.normalized, transform.forward,
                (carveSteerRate * 0.25f) * Mathf.Deg2Rad * dt, 0f);
        else
            newDir = transform.forward;

        float newSpd = Mathf.MoveTowards(currSpd, currentAutoSpeed, 25f * dt);
        rb.velocity  = newDir * newSpd + Vector3.up * rb.velocity.y;

        // Extra fall gravity for snappy arc
        float vy = rb.velocity.y;
        if (vy < 0f)
            rb.AddForce(
                Vector3.down * Physics.gravity.magnitude * (fallGravityMultiplier - 1f),
                ForceMode.Acceleration);
        else if (vy > 0f && !Input.GetKey(KeyCode.Space))
            rb.AddForce(
                Vector3.down * Physics.gravity.magnitude * (lowJumpMultiplier - 1f),
                ForceMode.Acceleration);
    }

    // ═══════════════════════════════════════
    //  JUMP  (FixedUpdate)
    // ═══════════════════════════════════════

    void DoJump()
    {
        // Clear downward velocity for consistent jump height every time
        rb.velocity = new Vector3(
            rb.velocity.x,
            Mathf.Max(rb.velocity.y, 0f),
            rb.velocity.z);

        rb.AddForce(Vector3.up * jumpForce, ForceMode.VelocityChange);

        isGrounded      = false;
        coyoteTimer     = 0f;
        jumpBufferTimer = 0f;
        airTime         = 0f;

        // Grace window so SphereCast doesn't immediately re-ground us
        justJumped      = true;
        justJumpedTimer = 0.18f;

        OnJump?.Invoke();
        StartCoroutine(PopTiltAnim());
    }

    // Quick board pop tilt animation on jump
    IEnumerator PopTiltAnim()
    {
        // This only drives the landing squash — actual board rotation
        // is composed in DrawBoardVisual via crouchT / lean layers
        float t = 0f, dur = 0.12f;
        while (t < dur)
        {
            t += Time.deltaTime;
            yield return null;
        }
    }

    // ═══════════════════════════════════════
    //  COMBO / FEVER  (Update)
    // ═══════════════════════════════════════

    void UpdateCombo()
    {
        if (comboTimer <= 0f) return;
        comboTimer -= Time.deltaTime;
        if (comboTimer <= 0f) { ComboMult = 1; trickStreak = 0; }
    }

    void UpdateFever()
    {
        if (!feverMode) return;
        feverTimer -= Time.deltaTime;
        if (feverTimer <= 0f) { feverMode = false; OnFeverEnd?.Invoke(); }
    }

    public void ResetCombo()
    {
        ComboMult   = 1;
        comboTimer  = 0f;
        trickStreak = 0;
    }

    // ═══════════════════════════════════════
    //  MOMENTUM SCORE  (Update)
    // ═══════════════════════════════════════

    void UpdateMomentumScore()
    {
        if (!isGrounded) return;

        float speedFactor = Mathf.Clamp01(currentAutoSpeed / maxAutoSpeed);
        if (speedFactor < 0.35f) return;    // only score above 35% max speed

        // Base momentum score
        Score += Mathf.RoundToInt(momentumScoreRate * speedFactor * ComboMult * Time.deltaTime);

        // Carving bonus: actively turning earns extra (rewards skill)
        if (Mathf.Abs(smoothedH) > 0.25f)
        {
            float carveBonus = momentumScoreRate * 0.6f * Mathf.Abs(smoothedH) * ComboMult;
            Score     += Mathf.RoundToInt(carveBonus * Time.deltaTime);
            comboTimer = Mathf.Max(comboTimer, 1.2f);  // keep combo alive while carving
        }
    }

    // ═══════════════════════════════════════
    //  SPEED MILESTONES  (Update)
    // ═══════════════════════════════════════

    void UpdateSpeedMilestones()
    {
        float pct = currentAutoSpeed / maxAutoSpeed;
        if (!ms50  && pct >= 0.50f) { ms50  = true; OnSpeedMilestone?.Invoke(50,  currentAutoSpeed); }
        if (!ms75  && pct >= 0.75f) { ms75  = true; OnSpeedMilestone?.Invoke(75,  currentAutoSpeed); }
        if (!ms100 && pct >= 1.00f) { ms100 = true; OnSpeedMilestone?.Invoke(100, currentAutoSpeed); }
    }

    // ═══════════════════════════════════════
    //  OUTPUTS FOR CAMERA / UI  (Update)
    // ═══════════════════════════════════════

    void UpdateOutputs()
    {
        float t   = Mathf.Clamp01(currentAutoSpeed / maxAutoSpeed);
        TargetFOV = Mathf.Lerp(isGrounded ? 70f : 74f, 95f, t * t);

        float spd = Mathf.Clamp01((currentAutoSpeed - startSpeed) / (maxAutoSpeed - startSpeed));
        SpeedLineAlpha = feverMode ? 1f : spd * spd;

        float targetRoll = -smoothedH * 4.5f * t;
        CameraRollSway   = Mathf.Lerp(CameraRollSway, targetRoll, 10f * Time.deltaTime);
    }

    // ═══════════════════════════════════════
    //  BOARD SCALE  (Update)
    // ═══════════════════════════════════════

    void SetBoardScaleAnim(Vector3 mult) => boardAnimScale = mult;

    void UpdateBoardScale()
    {
        if (boardVisual == null) return;

        Vector3 target = Vector3.Scale(boardBaseLocalScale, boardAnimScale);
        boardVisual.localScale = Vector3.SmoothDamp(
            boardVisual.localScale, target, ref boardScaleVel, 0.025f);

        // Keep child colliders disabled every frame (defensive)
        if (boardChildCols != null)
            foreach (var c in boardChildCols)
                if (c != null && c.enabled) c.enabled = false;
    }

    IEnumerator LandSquash()
    {
        float t = 0f, dur = 0.09f;
        while (t < dur)
        {
            t += Time.deltaTime;
            float s = Mathf.Sin(t / dur * Mathf.PI) * 0.14f;
            SetBoardScaleAnim(new Vector3(1f + s * 0.7f, 1f - s, 1f + s * 0.7f));
            yield return null;
        }
        SetBoardScaleAnim(Vector3.one);
    }

    // ═══════════════════════════════════════
    //  DRAW BOARD VISUAL  (LateUpdate)
    //
    //  All rotations applied in WORLD SPACE.
    //  This means the coordinate frame of boardBaseLocalRot
    //  (your 90° Y setup) does NOT affect the direction of
    //  lean / tilt / wobble — they always go the right way.
    //
    //  Final formula:
    //    boardVisual.rotation = leanWorld * crouchWorld * wobbleWorld * baseWorldRot
    //  where baseWorldRot = transform.rotation * boardBaseLocalRot
    // ═══════════════════════════════════════

    void DrawBoardVisual()
    {
        if (boardVisual == null) return;

        // ── Position — board at feet, rises slightly with crouch ──
        float yPos = boardBaseLocalPos.y + Mathf.Lerp(boardYOffset, boardYOffset * 0.6f, crouchT);
        boardVisual.localPosition = new Vector3(
            boardBaseLocalPos.x, yPos, boardBaseLocalPos.z);

        // ── Speed factor ──────────────────────────────────────
        float speedFactor = Mathf.Clamp01(currentAutoSpeed / 10f);

        // ── LEAN (world-space roll around character's forward axis) ──
        // When pressing A (smoothedH < 0): board leans LEFT  ✓
        // When pressing D (smoothedH > 0): board leans RIGHT ✓
        float targetLean  = smoothedH * boardLeanAngle * speedFactor;
        currentBoardLean  = Mathf.Lerp(currentBoardLean, targetLean, leanSmoothing * Time.deltaTime);
        Quaternion leanWorld = Quaternion.AngleAxis(currentBoardLean, transform.forward);

        // ── CROUCH lean (world-space tilt around character's right axis) ──
        // Negative angle = backward lean (board/character slides backward) ✓
        float crouchAngle  = -crouchT * crouchLeanAngle;
        Quaternion crouchWorld = Quaternion.AngleAxis(crouchAngle, transform.right);

        // ── SPEED WOBBLE (subtle forward/backward oscillation) ──
        wobbleTime += Time.deltaTime * (3f + speedFactor * 5f);
        float wobbleAngle = Mathf.Sin(wobbleTime) * speedWobbleAmount * speedFactor;
        Quaternion wobbleWorld = Quaternion.AngleAxis(wobbleAngle, transform.right);

        // ── SLIGHT YAW visual (board faces slightly into the turn) ──
        float   yawVisual  = carveOffset * 0.3f;  // fraction of body yaw offset
        Quaternion yawWorld = Quaternion.AngleAxis(yawVisual, Vector3.up);

        // ── BASE world rotation (parent rotation × stored initial local rot) ──
        Quaternion baseWorldRot = transform.rotation * boardBaseLocalRot;

        // ── COMPOSE all layers ────────────────────────────────
        boardVisual.rotation = yawWorld * leanWorld * crouchWorld * wobbleWorld * baseWorldRot;
    }

    // ═══════════════════════════════════════
    //  DRAW CHARACTER VISUAL  (LateUpdate)
    //
    //  If characterVisual is a SEPARATE object from boardVisual
    //  (e.g. just the character body mesh, not the board),
    //  apply body tilt to it here.
    //
    //  If characterVisual is null, DrawBoardVisual handles everything.
    // ═══════════════════════════════════════

    void DrawCharacterVisual()
    {
        if (characterVisual == null) return;

        float speedFactor = Mathf.Clamp01(currentAutoSpeed / 9f);

        // Side tilt in world space (same logic as board lean)
        float targetTilt = smoothedH * bodyTiltRoll * speedFactor;
        currentBodyTilt  = Mathf.SmoothDamp(
            currentBodyTilt, targetTilt, ref bodyTiltVel,
            1f / Mathf.Max(0.001f, leanSmoothing));

        // Backward lean on crouch (world space, around character's right axis)
        float   crouchAngle  = -crouchT * crouchLeanAngle;
        Quaternion crouchW   = Quaternion.AngleAxis(crouchAngle, transform.right);
        Quaternion leanW     = Quaternion.AngleAxis(currentBodyTilt, transform.forward);
        Quaternion baseW     = transform.rotation * charBaseLocalRot;

        characterVisual.rotation = leanW * crouchW * baseW;
    }

    // ═══════════════════════════════════════
    //  BAIL
    // ═══════════════════════════════════════

    public void BailOut()
    {
        rb.AddForce(Vector3.up * 3f, ForceMode.VelocityChange);
        EndCrouch();
        ResetCombo();
    }

    // ═══════════════════════════════════════
    //  PUBLIC GETTERS  →  Camera / UI / Audio
    // ═══════════════════════════════════════

    public bool  IsGrounded    => isGrounded;
    public bool  IsInAir       => !isGrounded;
    public bool  IsCrouching   => isCrouching;
    public float CrouchAmount  => crouchT;
    public float AirTime       => airTime;
    public float CurrentSpeed  => currentAutoSpeed;
    public float TurnOffset    => carveOffset;   // degrees, ±maxCarveAngle
    public float SmoothedInput => smoothedH;     // −1 to +1
    public float BodyYaw       => bodyYaw;
    public int   Combo         => ComboMult;
    public bool  IsFever       => feverMode;




void OnCollisionStay(Collision collision)
{
    if (collision.gameObject.layer == LayerMask.NameToLayer("Water"))
    {
        // Only play snowboard sound if player is actually moving
        if (GetComponent<Rigidbody>().velocity.magnitude > minMoveSpeed)
        {
            SoundManager.instance.StartSnowboard();
        }
        else
        {
            SoundManager.instance.StopSnowboard();
        }
    }
}

void OnCollisionExit(Collision collision)
{
    if (collision.gameObject.layer == LayerMask.NameToLayer("Water"))
    {
        SoundManager.instance.StopSnowboard();
    }
}



void OnCollisionEnter(Collision collision)
{
    if (collision.gameObject.CompareTag("Tree"))
        SoundManager.instance.PlayTreeHit(transform.position);

    if (collision.gameObject.CompareTag("Snowman"))
        SoundManager.instance.PlaySnowmanHit(transform.position);

    if (collision.gameObject.CompareTag("Stump"))
        SoundManager.instance.PlayStumpHit(transform.position);

    if (collision.gameObject.CompareTag("Bush"))
        SoundManager.instance.PlayBushHit(transform.position);

    if (collision.gameObject.CompareTag("Fence"))
        SoundManager.instance.PlayFenceHit(transform.position);
}

}