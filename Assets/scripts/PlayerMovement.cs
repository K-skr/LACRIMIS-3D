
using UnityEngine;
using UnityEngine.InputSystem;

[RequireComponent(typeof(CharacterController))]
public class PlayerMovement : MonoBehaviour
{
    [Header("Movement")]
    public float moveSpeed = 5f;
    public float rotationSpeed = 10f;

    [Header("Gravity")]
    public float gravity = -9.81f;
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
    [Min(0f)] public float minimumLandingAirTime = 0.1f;
    [Min(0f)] public float minimumLandingFallSpeed = 2f;

    private bool groundStateInitialized;
    private bool wasGroundedAfterMove;
    private float airborneTime;
    private float maximumFallSpeed;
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

    void Awake()
    {
        controller = GetComponent<CharacterController>();
        animator = GetComponentInChildren<Animator>();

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
        hadMovementInput = false;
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

        bool jumpPressed = Keyboard.current.spaceKey.wasPressedThisFrame;
        bool jumpHeld = Keyboard.current.spaceKey.isPressed;
        if (jumpPressed)
            jumpBufferTimeRemaining = Mathf.Max(0f, jumpBufferTime);

        isGrounded = verticalVelocity <= 0f && Physics.Raycast(
            groundCheck.position,
            Vector3.down,
            groundCheckDistance,
            groundMask
        );

        bool recoveringFromLanding = landingRecoveryRemaining > 0f;

        Vector2 input = Vector2.zero;

        if (Keyboard.current.wKey.isPressed) input.y += 1;
        if (Keyboard.current.sKey.isPressed) input.y -= 1;
        if (Keyboard.current.aKey.isPressed) input.x -= 1;
        if (Keyboard.current.dKey.isPressed) input.x += 1;

        input = input.normalized;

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
        if (recoveringFromLanding)
            move = Vector3.zero;

        // Gravity
        if (isGrounded)
        {
            if (verticalVelocity < 0)
                verticalVelocity = -2f;
        }
        else
        {
            verticalVelocity += gravity * Time.deltaTime;
        }

        // The ray above still controls gravity. Only confirmed Move contact can
        // replenish a jump, so the ray cannot launch a buffered jump above the floor.
        bool hasJumpRequest = jumpPressed || jumpBufferTimeRemaining > 0f || bufferedJumpReady;
        bool canJump = jumpAvailable && (wasGroundedAfterMove || coyoteTimeRemaining > 0f);
        bool jumpedThisFrame = hasJumpRequest && canJump && !recoveringFromLanding;
        if (jumpedThisFrame)
        {
            verticalVelocity = Mathf.Sqrt(jumpHeight * -2f * gravity);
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
        Vector3 velocity = move * moveSpeed;
        velocity.y = verticalVelocity;

        controller.Move(velocity * Time.deltaTime);

        // Use this move's contact, not the ground ray's anticipation of a landing.
        bool groundedAfterMove = verticalVelocity <= 0f && controller.isGrounded;
        if (groundStateInitialized && groundedAfterMove && !wasGroundedAfterMove &&
            airborneTime >= minimumLandingAirTime &&
            maximumFallSpeed >= minimumLandingFallSpeed)
        {
            landingRecoveryRemaining = Mathf.Max(0f, landingRecoveryDuration);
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
        }
        else
        {
            airborneTime += Time.deltaTime;
            maximumFallSpeed = Mathf.Max(maximumFallSpeed, -verticalVelocity);
        }

        // Rotate toward movement
        if (move.sqrMagnitude > 0.01f)
        {
            Quaternion targetRotation = Quaternion.LookRotation(move);

            transform.rotation = Quaternion.Slerp(
                transform.rotation,
                targetRotation,
                rotationSpeed * Time.deltaTime
            );
        }

        // Animator
        // FIX: Prevent errors if Animator is missing
        if (animator != null)
        {
            animator.SetFloat("Horizontal", input.x, 0.1f, Time.deltaTime);
            animator.SetFloat("Vertical", input.y, 0.1f, Time.deltaTime);
            animator.SetBool("Grounded", groundedAfterMove);
            animator.SetFloat("VerticalVelocity", verticalVelocity);
        }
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
