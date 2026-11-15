
using UnityEngine;
using UnityEngine.InputSystem;

[RequireComponent(typeof(CharacterController))]
public class PlayerMovement : MonoBehaviour
{
    [Header("Movement")]
    public float moveSpeed = 5f;
    public float rotationSpeed = 10f;
    [Tooltip("Face the camera's forward direction while moving, so A/D sidestep instead of turning.")]
    public bool strafeMovement = true;
    [Tooltip("How quickly horizontal speed builds toward the input direction (m/s²).")]
    [Min(0f)] public float acceleration = 40f;
    [Tooltip("How quickly horizontal speed falls away when input is released (m/s²).")]
    [Min(0f)] public float deceleration = 50f;
    [Tooltip("Fraction of acceleration and deceleration available while airborne.")]
    [Range(0f, 1f)] public float airControl = 0.6f;

    private Vector3 horizontalVelocity;
    public event System.Action<float> Landed;
    public float PlanarSpeed { get; private set; }
    // Set while the player is busy with something that roots them, such as eating.
    public bool MovementLocked { get; set; }
    // Scales running speed, for example while attacking. 1 is normal, 0 roots the player.
    public float SpeedMultiplier { get; set; } = 1f;
    // Blocks new jumps, for example until an attack finishes.
    public bool JumpLocked { get; set; }
    public bool IsDodging => dodgeTimeLeft > 0f;
    private CursorLockController cursorLock;

    [Header("Dodge")]
    [Tooltip("Key that dodges. On a gamepad it's the east button.")]
    public Key dodgeKey = Key.LeftShift;
    [Tooltip("Distance covered by a dodge. Sideways input dodges to that side; anything else steps back.")]
    [Min(0f)] public float dodgeDistance = 2.4f;
    [Min(0.05f)] public float dodgeDuration = 0.4f;
    [Tooltip("Seconds from the start of a dodge during which hits do nothing.")]
    [Min(0f)] public float dodgeInvulnerability = 0.3f;
    [Tooltip("Seconds after a dodge ends before the next can start.")]
    [Min(0f)] public float dodgeCooldown = 0.5f;
    [Tooltip("Seconds from the start of a jump during which hits do nothing. 0 for none. The forest turns this on so a jump works as a dodge.")]
    [Min(0f)] public float jumpInvulnerability = 0f;

    [Header("Idle")]
    [Tooltip("Seconds standing still before the long idle fidget plays. 0 turns it off.")]
    [Min(0f)] public float longIdleDelay = 8f;

    private Vector3 dodgeVelocity;
    private float dodgeTimeLeft;
    private float nextDodgeTime;
    private float idleTime;
    private PlayerCombat combat;

    [Header("Gravity")]
    public float gravity = -25f;
    [Tooltip("Gravity multiplier while falling. Above 1 makes jumps rise slower than they fall.")]
    [Min(1f)] public float fallGravityMultiplier = 1.6f;
    [Min(0f)] public float maxFallSpeed = 30f;
    private float verticalVelocity = 0f;

    [Header("Jump")]
    public float jumpHeight = 2.5f;
    [Tooltip("Grace period for jumping after leaving confirmed ground contact.")]
    [Min(0f)] public float coyoteTime = 0.12f;
    [Tooltip("How long a new jump press waits for landing. A valid landing request waits through recovery.")]
    [Min(0f)] public float jumpBufferTime = 0.15f;
    [Tooltip("Upward velocity retained when jump is released early. 1 disables jump cutting.")]
    [Range(0f, 1f)] public float jumpCutMultiplier = 0.5f;

    private float coyoteTimeRemaining;
    private float jumpBufferTimeRemaining;
    private bool jumpAvailable;
    private bool bufferedJumpReady;
    private bool jumpCutAvailable;

    [Header("Landing Recovery")]
    [Min(0f)] public float landingRecoveryDuration = 0.15f;
    [Tooltip("Fraction of move speed allowed during landing recovery. 0 stops the player.")]
    [Range(0f, 1f)] public float landingMoveMultiplier = 0.4f;
    [Min(0f)] public float minimumLandingAirTime = 0.1f;
    [Min(0f)] public float minimumLandingFallSpeed = 2f;

    private bool groundStateInitialized;
    private bool wasGroundedAfterMove;
    private float airborneTime;
    private float maximumFallSpeed;
    [Tooltip("Minimum vertical drop from the airborne peak for camera feedback. Filters stairs and contact jitter without changing jump recovery.")]
    [Min(0f)] public float minimumFeedbackDrop = 0.35f;
    private float airbornePeakY;
    private float lastAirborneFallSpeed;
    private float landingRecoveryRemaining;

    [Header("Ground Check")]
    public Transform groundCheck;
    public float groundCheckDistance = 0.2f;
    public LayerMask groundMask;

    private bool isGrounded;

    [Header("References")]
    public Transform cameraTransform;
    public Camerapivotscript cameraOrbit;

    private bool hadMovementInput;
    private float movementReferenceYaw;

    private CharacterController controller;
    private Animator animator;
    private PlayerHealth health;

    void Awake()
    {
        controller = GetComponent<CharacterController>();
        cursorLock = GetComponent<CursorLockController>();
        animator = GetComponentInChildren<Animator>();
        health = GetComponent<PlayerHealth>();
        combat = GetComponent<PlayerCombat>();

        // FIX: Prevent null reference if Main Camera is missing
        if (cameraTransform == null && Camera.main != null)
            cameraTransform = Camera.main.transform;
    }

    void OnDisable()
    {
        // A disabled/re-enabled controller must not replay an old press or coyote window.
        coyoteTimeRemaining = 0f;
        jumpBufferTimeRemaining = 0f;
        landingRecoveryRemaining = 0f;
        jumpAvailable = false;
        bufferedJumpReady = false;
        jumpCutAvailable = false;
        groundStateInitialized = false;
        wasGroundedAfterMove = false;
        airborneTime = 0f;
        maximumFallSpeed = 0f;
        lastAirborneFallSpeed = 0f;
        airbornePeakY = transform.position.y;
        hadMovementInput = false;
        horizontalVelocity = Vector3.zero;
        PlanarSpeed = 0f;
        dodgeTimeLeft = 0f;
        idleTime = 0f;
    }

    void Update()
    {
        // FIX: Prevent errors from missing references
        if (groundCheck == null || cameraTransform == null ||
            Keyboard.current == null)
            return;

        float deltaTime = Time.deltaTime;
        if (deltaTime <= 0f)
            return;

        // Age old requests before recording this frame's new press.
        jumpBufferTimeRemaining = Mathf.Max(0f, jumpBufferTimeRemaining - deltaTime);
        landingRecoveryRemaining = Mathf.Max(0f, landingRecoveryRemaining - deltaTime);
        coyoteTimeRemaining = Mathf.Max(0f, coyoteTimeRemaining - deltaTime);
        if (!wasGroundedAfterMove)
        {
            // A request accepted on landing may only wait while still on the ground.
            bufferedJumpReady = false;
        }

        // A dead player ignores input but keeps gravity, so it never hangs in the air.
        bool dead = health != null && health.IsDead;
        bool acceptInput = !dead && !MovementLocked && Application.isFocused &&
            (cursorLock == null || cursorLock.GameplayInputAllowed);
        bool jumpPressed = acceptInput && !JumpLocked && Keyboard.current.spaceKey.wasPressedThisFrame;
        bool jumpHeld = !dead && Keyboard.current.spaceKey.isPressed;
        if (jumpPressed)
            jumpBufferTimeRemaining = Mathf.Max(0f, jumpBufferTime);

        // The centre ray misses when only the capsule edge rests on a ledge, so
        // last frame's controller contact also counts. Otherwise gravity would
        // keep building while standing there.
        isGrounded = verticalVelocity <= 0f && (wasGroundedAfterMove || Physics.Raycast(
            groundCheck.position,
            Vector3.down,
            groundCheckDistance,
            groundMask
        ));

        bool recoveringFromLanding = landingRecoveryRemaining > 0f;

        Vector2 input = Vector2.zero;

        if (Keyboard.current.wKey.isPressed) input.y += 1;
        if (Keyboard.current.sKey.isPressed) input.y -= 1;
        if (Keyboard.current.aKey.isPressed) input.x -= 1;
        if (Keyboard.current.dKey.isPressed) input.x += 1;

        input = acceptInput ? input.normalized : Vector2.zero;

        Vector3 forward = cameraTransform.forward;
        Vector3 right = cameraTransform.right;

        if (cameraOrbit != null && cameraOrbit.isActiveAndEnabled)
        {
            // Automatic camera catch-up must not steer camera-relative movement.
            // Rebase on a new movement gesture or while the user manually looks.
            if (!hadMovementInput || cameraOrbit.ManualLookActive)
                movementReferenceYaw = cameraOrbit.Yaw;

            Quaternion movementReference = Quaternion.Euler(0f, movementReferenceYaw, 0f);
            forward = movementReference * Vector3.forward;
            right = movementReference * Vector3.right;
        }
        hadMovementInput = input.sqrMagnitude > 0f;

        forward.y = 0;
        right.y = 0;

        forward.Normalize();
        right.Normalize();

        Vector3 move = forward * input.y + right * input.x;

        // Dodge: grounded, not mid-attack, and not too soon after the last one.
        bool dodgePressed = acceptInput && (Keyboard.current[dodgeKey].wasPressedThisFrame ||
            (Gamepad.current != null && Gamepad.current.buttonEast.wasPressedThisFrame));
        if (dodgePressed && !IsDodging && Time.time >= nextDodgeTime && wasGroundedAfterMove &&
            (combat == null || !combat.IsAttacking))
            StartDodge(input, right);

        // Landing recovery slows the player rather than freezing them.
        float speedScale = (recoveringFromLanding ? landingMoveMultiplier : 1f) * Mathf.Max(0f, SpeedMultiplier);
        Vector3 targetVelocity = move * moveSpeed * speedScale;
        float rate = move.sqrMagnitude > 0f ? acceleration : deceleration;
        if (!wasGroundedAfterMove)
            rate *= airControl;
        horizontalVelocity = Vector3.MoveTowards(horizontalVelocity, targetVelocity, rate * deltaTime);
        if (IsDodging)
        {
            // Fast out, easing off, covering dodgeDistance in total.
            float progress = 1f - dodgeTimeLeft / dodgeDuration;
            horizontalVelocity = dodgeVelocity * Mathf.Lerp(1.4f, 0.6f, progress);
            dodgeTimeLeft -= deltaTime;
        }

        // Capture before the anticipatory ground ray can replace falling speed
        // with the -2 ground-stick velocity. Keep it until actual Move contact.
        float beforeGroundingFallSpeed = Mathf.Max(0f, -verticalVelocity);
        if (!groundStateInitialized || wasGroundedAfterMove) airbornePeakY = transform.position.y;

        // Gravity
        if (isGrounded)
        {
            // Include zero: the ground ray reaches below the capsule, so a player
            // spawned or stalled slightly above the floor must still be pressed down
            // or it hovers with no gravity applied.
            if (verticalVelocity <= 0f)
                verticalVelocity = -2f;
        }
        else
        {
            float gravityScale = verticalVelocity <= 0f ? fallGravityMultiplier : 1f;
            verticalVelocity += gravity * gravityScale * deltaTime;
            verticalVelocity = Mathf.Max(verticalVelocity, -maxFallSpeed);
        }

        // The ray above still controls gravity. Only confirmed Move contact can
        // replenish a jump, so the ray cannot launch a buffered jump above the floor.
        bool hasJumpRequest = jumpPressed || jumpBufferTimeRemaining > 0f || bufferedJumpReady;
        bool canJump = jumpAvailable && (wasGroundedAfterMove || coyoteTimeRemaining > 0f);
        bool jumpedThisFrame = hasJumpRequest && canJump && !recoveringFromLanding && !JumpLocked && !IsDodging;
        if (jumpedThisFrame)
        {
            verticalVelocity = Mathf.Sqrt(jumpHeight * -2f * gravity);
            if (jumpInvulnerability > 0f && health != null)
                health.GrantInvulnerability(jumpInvulnerability);
            jumpAvailable = false;
            coyoteTimeRemaining = 0f;
            jumpBufferTimeRemaining = 0f;
            bufferedJumpReady = false;
            jumpCutAvailable = true;

            if (animator != null)
                animator.SetTrigger("Jump");
        }

        // Cut once per jump, including a buffered tap released before takeoff.
        if (jumpCutAvailable && verticalVelocity > 0f && !jumpHeld)
        {
            verticalVelocity *= Mathf.Clamp01(jumpCutMultiplier);
            jumpCutAvailable = false;
        }
        if (verticalVelocity <= 0f)
            jumpCutAvailable = false;

        // Movement
        Vector3 velocity = horizontalVelocity;
        velocity.y = verticalVelocity;

        float impactFallSpeed = !isGrounded ? Mathf.Max(0f, -verticalVelocity) :
            Mathf.Max(beforeGroundingFallSpeed, lastAirborneFallSpeed);
        CollisionFlags collisions = controller.Move(velocity * Time.deltaTime);

        // Hitting a ceiling ends the rise instead of pinning the player there.
        if ((collisions & CollisionFlags.Above) != 0 && verticalVelocity > 0f)
        {
            verticalVelocity = 0f;
            jumpCutAvailable = false;
        }

        // Use this move's contact, not the ground ray's anticipation of a landing.
        bool groundedAfterMove = verticalVelocity <= 0f && controller.isGrounded;
        if (groundStateInitialized && groundedAfterMove && !wasGroundedAfterMove &&
            airborneTime >= minimumLandingAirTime &&
            maximumFallSpeed >= minimumLandingFallSpeed)
        {
            landingRecoveryRemaining = Mathf.Max(0f, landingRecoveryDuration);
            if (airbornePeakY - transform.position.y >= minimumFeedbackDrop &&
                impactFallSpeed >= minimumLandingFallSpeed)
                Landed?.Invoke(impactFallSpeed);
        }

        groundStateInitialized = true;
        wasGroundedAfterMove = groundedAfterMove;
        if (groundedAfterMove)
        {
            coyoteTimeRemaining = Mathf.Max(0f, coyoteTime);
            jumpAvailable = true;
            jumpCutAvailable = false;
            // Accept only a still-valid press at real contact, then retain that
            // single request through landing recovery even if its timer expires.
            if (!jumpedThisFrame && (jumpPressed || jumpBufferTimeRemaining > 0f))
                bufferedJumpReady = true;
            airborneTime = 0f;
            maximumFallSpeed = 0f;
            lastAirborneFallSpeed = 0f;
        }
        else
        {
            airborneTime += Time.deltaTime;
            maximumFallSpeed = Mathf.Max(maximumFallSpeed, -verticalVelocity);
            airbornePeakY = Mathf.Max(airbornePeakY, transform.position.y);
            lastAirborneFallSpeed = impactFallSpeed;
        }

        // Rotate toward movement
        Vector3 facing = strafeMovement ? forward : move;
        if (move.sqrMagnitude > 0.01f && facing.sqrMagnitude > 0.01f)
        {
            Quaternion targetRotation = Quaternion.LookRotation(facing);

            transform.rotation = Quaternion.Slerp(
                transform.rotation,
                targetRotation,
                rotationSpeed * Time.deltaTime
            );
        }

        Vector3 actualVelocity = controller.velocity;
        actualVelocity.y = 0f;
        PlanarSpeed = actualVelocity.magnitude;

        // Animator
        // FIX: Prevent errors if Animator is missing
        if (animator != null)
        {
            // The player turns to face its movement, so the blend tree needs the
            // direction relative to the character, not the raw keys. Raw keys
            // played strafe and backpedal clips while the body faced the way it walked.
            Vector3 localMove = transform.InverseTransformDirection(actualVelocity) / Mathf.Max(moveSpeed, 0.01f);
            animator.SetFloat("Horizontal", localMove.x, 0.1f, Time.deltaTime);
            animator.SetFloat("Vertical", localMove.z, 0.1f, Time.deltaTime);
            animator.SetFloat("Speed", PlanarSpeed / Mathf.Max(moveSpeed, 0.01f), 0.1f, deltaTime);
            animator.SetBool("Grounded", groundedAfterMove);
            animator.SetFloat("VerticalVelocity", verticalVelocity);

            // Standing still for a while: play the long idle fidget, then wait again.
            bool resting = groundedAfterMove && move.sqrMagnitude < 0.01f && !IsDodging && !MovementLocked &&
                (combat == null || !combat.IsAttacking);
            idleTime = resting ? idleTime + deltaTime : 0f;
            if (longIdleDelay > 0f && idleTime >= longIdleDelay)
            {
                idleTime = 0f;
                animator.SetTrigger("LongIdle");
            }
        }
    }

    // Sideways input dodges to that side. Anything else steps back, away from
    // where the player is facing.
    void StartDodge(Vector2 input, Vector3 right)
    {
        Vector3 direction;
        string trigger;
        if (Mathf.Abs(input.x) > 0.3f && Mathf.Abs(input.x) >= Mathf.Abs(input.y))
        {
            direction = input.x > 0f ? right : -right;
            trigger = input.x > 0f ? "EvadeRight" : "EvadeLeft";
        }
        else
        {
            direction = -transform.forward;
            trigger = "Evade";
        }
        direction.y = 0f;
        dodgeVelocity = direction.normalized * (dodgeDistance / dodgeDuration);
        dodgeTimeLeft = dodgeDuration;
        nextDodgeTime = Time.time + dodgeDuration + dodgeCooldown;
        jumpBufferTimeRemaining = 0f;
        bufferedJumpReady = false;
        idleTime = 0f;
        if (health != null)
            health.GrantInvulnerability(dodgeInvulnerability);
        if (animator != null)
            animator.SetTrigger(trigger);
    }

    // FIX: Moved outside Update so Unity calls it correctly
    void OnDrawGizmosSelected()
    {
        if (groundCheck == null)
            return;

        Gizmos.color = Color.green;

        Gizmos.DrawLine(
            groundCheck.position,
            groundCheck.position + Vector3.down * groundCheckDistance
        );
    }
}
