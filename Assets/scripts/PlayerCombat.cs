using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

// The player's attack: input, hit detection and damage. It doesn't care what
// moves the weapon. With placeholderSwing empty it fires the Animator's "Attack"
// trigger, and Animation Events on the attack clips call OpenHitWindow,
// CloseHitWindow and FinishAttack. Hits are checked along the line from
// bladeStart to bladeEnd, along the sword's blade.
//
// The attack is a two-part combo. A click plays the first attack; clicking
// again before it ends carries straight on into the second. The first clip's
// ComboPoint event decides which: chain on, or finish.
public class PlayerCombat : MonoBehaviour
{
    [Header("Weapon")]
    [Tooltip("Hit detection runs along the line from bladeStart to bladeEnd.")]
    public Transform bladeStart;
    public Transform bladeEnd;
    [Min(0f)] public float damage = 15f;
    [Tooltip("How close to the blade's centre line a target must be to get hit.")]
    [Min(0.01f)] public float hitRadius = 0.3f;

    [Header("Attack Assist")]
    [Tooltip("When an enemy is in front and just out of reach, the attack steps toward it by up to this far. 0 turns the assist off.")]
    [Min(0f)] public float lungeDistance = 0.8f;
    [Tooltip("Only an enemy whose body is within this distance pulls the attack, so swings at far-off enemies still miss.")]
    [Min(0f)] public float lungeRange = 2f;
    [Tooltip("Only an enemy within this many degrees of straight ahead pulls the attack.")]
    [Range(0f, 180f)] public float lungeAngle = 60f;
    [Tooltip("The step stops this far from the enemy's body.")]
    [Min(0f)] public float lungeStopDistance = 0.4f;
    [Min(0f)] public float lungeSpeed = 4f;

    [Header("Swing")]
    [Tooltip("Plays the swing without an animation clip. Leave empty to use the Animator instead.")]
    public PlaceholderSwordSwing placeholderSwing;
    [Tooltip("Animator trigger for the swing when there's no placeholder.")]
    public string attackTrigger = "Attack";
    [Tooltip("Animator trigger that carries the first attack on into the second.")]
    public string comboTrigger = "Attack2";
    [Tooltip("Seconds after which an animated attack counts as finished even if its FinishAttack event never fired, for example because the clip was interrupted.")]
    [Min(0.1f)] public float attackTimeout = 2.5f;

    [Header("Movement While Attacking")]
    [Tooltip("Running speed during an attack, as a fraction of normal. Attacking commits the player.")]
    [Range(0f, 1f)] public float attackMoveMultiplier = 0.25f;
    [Tooltip("Stand still while the blade can hit, so the blows feel planted.")]
    public bool rootDuringStrikes = true;
    [Tooltip("No jumping until the attack finishes.")]
    public bool lockJumpWhileAttacking = true;

    // A fast swing moves far between frames, so the check sweeps from last
    // frame's blade position to this one.
    private const int SweepSteps = 4;

    private readonly HashSet<BossHealth> hitThisSwing = new HashSet<BossHealth>();
    // Reused by the overlap checks so swinging doesn't allocate every frame.
    private readonly Collider[] touched = new Collider[16];
    public event System.Action<BossHealth, bool> HitConfirmed;
    public event System.Action<BossHealth, HitstopManager.ImpactKind, Vector3> ImpactConfirmed;
    [Header("Impact classification")]
    [Tooltip("Classify the existing attack as heavy. A future heavy animation can call TryStartHeavyAttack instead.")]
    [SerializeField] private bool defaultAttackIsHeavy;
    private HitstopManager.ImpactKind impactThisSwing;
    private CursorLockController cursorLock;
    private PlayerFoodPickup food;
    private PlayerMovement movement;
    private CharacterController controller;
    private Collider lungeTarget;
    private float lungeLeft;
    private Animator animator;
    private PlayerHealth health;
    private bool attacking;
    // 1 during the first attack, 2 during the second.
    private int comboStage;
    private bool comboQueued;
    private float attackStartedAt;
    private bool hitWindowOpen;
    private Vector3 lastBladeStart;
    private Vector3 lastBladeEnd;

    void Awake()
    {
        animator = GetComponentInChildren<Animator>();
        cursorLock = GetComponent<CursorLockController>();
        health = GetComponent<PlayerHealth>();
        food = GetComponent<PlayerFoodPickup>();
        movement = GetComponent<PlayerMovement>();
        controller = GetComponent<CharacterController>();
    }

    // Read by enemies: an attacking player makes noise and is busy.
    public bool IsAttacking => attacking;

    void Update()
    {
        if (Time.deltaTime <= 0f) return;
        if (attacking && Time.time - attackStartedAt > attackTimeout)
            FinishAttack();
        if (!attacking && AttackPressed() && (health == null || !health.IsDead))
            StartAttack(defaultAttackIsHeavy ? HitstopManager.ImpactKind.Heavy : HitstopManager.ImpactKind.Normal);
        // A click during the first attack asks for the second.
        else if (attacking && comboStage == 1 && !comboQueued && AttackPressed())
            comboQueued = true;
        if (attacking)
            Lunge(Time.deltaTime);
        if (hitWindowOpen)
            CheckBladeHits();
    }

    // The nearest living enemy in front whose body is within lungeRange.
    Collider FindLungeTarget()
    {
        if (lungeDistance <= 0f)
            return null;
        Vector3 centre = transform.position;
        int count = Physics.OverlapSphereNonAlloc(centre, lungeRange + 3f, touched, Physics.AllLayers, QueryTriggerInteraction.Collide);
        Collider best = null;
        float bestGap = float.MaxValue;
        for (int i = 0; i < count; i++)
        {
            Collider c = touched[i];
            // ClosestPoint works on these shapes, and enemies' hurtboxes are one of them.
            if (!(c is BoxCollider || c is SphereCollider || c is CapsuleCollider))
                continue;
            BossHealth target = c.GetComponentInParent<BossHealth>();
            if (target == null || target.IsDead)
                continue;
            Vector3 to = c.ClosestPoint(centre) - centre;
            to.y = 0f;
            float gap = to.magnitude;
            if (gap > lungeRange || gap >= bestGap)
                continue;
            if (gap > 0.01f && Vector3.Angle(transform.forward, to) > lungeAngle)
                continue;
            best = c;
            bestGap = gap;
        }
        return best;
    }

    // Steps toward the target, a little each frame, until close enough or out of budget.
    void Lunge(float deltaTime)
    {
        if (lungeTarget == null || lungeLeft <= 0f || controller == null || !controller.enabled)
            return;
        Vector3 centre = transform.position;
        Vector3 to = lungeTarget.ClosestPoint(centre) - centre;
        to.y = 0f;
        float gap = to.magnitude - lungeStopDistance;
        if (gap <= 0f)
        {
            lungeLeft = 0f;
            return;
        }
        float step = Mathf.Min(lungeSpeed * deltaTime, lungeLeft, gap);
        controller.Move(to.normalized * step);
        lungeLeft -= step;
    }

    bool AttackPressed()
    {
        if (!Application.isFocused || (cursorLock != null && !cursorLock.GameplayInputAllowed)) return false;
        // Both hands are full while eating, and a dodge has to finish first.
        if (food != null && food.IsEating) return false;
        if (movement != null && movement.IsDodging) return false;
        if (Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame)
            return true;
        return Gamepad.current != null && Gamepad.current.buttonWest.wasPressedThisFrame;
    }

    // Reuses the configured swing until a dedicated heavy animation/input exists.
    public void TryStartHeavyAttack() => TryStartImpactAttack(HitstopManager.ImpactKind.Heavy);

    // Explicit designation only: ordinary heavy attacks never become critical.
    public void TryStartCriticalAttack() => TryStartImpactAttack(HitstopManager.ImpactKind.Critical);

    void TryStartImpactAttack(HitstopManager.ImpactKind kind)
    {
        if (!attacking && Time.deltaTime > 0f && Application.isFocused && (food == null || !food.IsEating) &&
            (cursorLock == null || cursorLock.GameplayInputAllowed) &&
            (health == null || !health.IsDead)) StartAttack(kind);
    }

    void StartAttack(HitstopManager.ImpactKind kind)
    {
        impactThisSwing = kind;
        attacking = true;
        comboStage = 1;
        comboQueued = false;
        attackStartedAt = Time.time;
        hitThisSwing.Clear();
        if (placeholderSwing != null && placeholderSwing.isActiveAndEnabled)
            placeholderSwing.Play(this);
        else if (animator != null)
            animator.SetTrigger(attackTrigger);
        else
            attacking = false;
        if (attacking)
        {
            RestrictMovement(attackMoveMultiplier);
            lungeTarget = FindLungeTarget();
            lungeLeft = lungeDistance;
        }
    }

    // Called by an Animation Event near the end of the first attack. Carries on
    // into the second attack if the player clicked again, or else finishes.
    public void ComboPoint()
    {
        if (!attacking || comboStage != 1)
            return;
        if (!comboQueued || animator == null)
        {
            FinishAttack();
            return;
        }
        comboStage = 2;
        comboQueued = false;
        hitWindowOpen = false;
        // A new swing: it can hit the same enemy again, and gets its own step in.
        hitThisSwing.Clear();
        attackStartedAt = Time.time;
        animator.SetTrigger(comboTrigger);
        RestrictMovement(attackMoveMultiplier);
        lungeTarget = FindLungeTarget();
        lungeLeft = lungeDistance;
    }

    // These three are called by the placeholder, or by Animation Events on a real clip.
    public void OpenHitWindow()
    {
        hitWindowOpen = true;
        RecordBlade();
        // The enemy may have moved since the swing began: look again, sharing
        // what's left of the step so the reach stays capped.
        if (lungeTarget == null)
            lungeTarget = FindLungeTarget();
        if (rootDuringStrikes)
            RestrictMovement(0f);
    }

    public void CloseHitWindow()
    {
        hitWindowOpen = false;
        if (attacking)
            RestrictMovement(attackMoveMultiplier);
    }

    public void FinishAttack()
    {
        hitWindowOpen = false;
        attacking = false;
        comboStage = 0;
        comboQueued = false;
        if (animator != null && !string.IsNullOrEmpty(comboTrigger))
            animator.ResetTrigger(comboTrigger);
        lungeTarget = null;
        lungeLeft = 0f;
        if (movement != null)
        {
            movement.SpeedMultiplier = 1f;
            movement.JumpLocked = false;
        }
    }

    void RestrictMovement(float speed)
    {
        if (movement == null)
            return;
        movement.SpeedMultiplier = speed;
        movement.JumpLocked = lockJumpWhileAttacking;
    }

    void CheckBladeHits()
    {
        if (bladeStart == null || bladeEnd == null || damage <= 0f ||
            (health != null && health.IsDead)) return;

        for (int s = 1; s <= SweepSteps; s++)
        {
            float k = s / (float)SweepSteps;
            int count = Physics.OverlapCapsuleNonAlloc(
                Vector3.Lerp(lastBladeStart, bladeStart.position, k),
                Vector3.Lerp(lastBladeEnd, bladeEnd.position, k),
                // Triggers count, so a boss can have a hurtbox shaped to its body
                // that doesn't change how it collides.
                hitRadius, touched, Physics.AllLayers, QueryTriggerInteraction.Collide);
            for (int i = 0; i < count; i++)
            {
                BossHealth target = touched[i].GetComponentInParent<BossHealth>();
                if (target != null && !target.IsDead && hitThisSwing.Add(target))
                {
                    float before = target.CurrentHealth;
                    target.TakeDamage(damage);
                    if (target.CurrentHealth < before)
                    {
                        Vector3 direction = (bladeStart.position + bladeEnd.position - lastBladeStart - lastBladeEnd) * 0.5f;
                        if (direction.sqrMagnitude < 0.0001f) direction = target.transform.position - transform.position;
                        ImpactConfirmed?.Invoke(target, impactThisSwing, direction.normalized);
                        HitConfirmed?.Invoke(target, impactThisSwing != HitstopManager.ImpactKind.Normal);
                    }
                }
            }
        }
        RecordBlade();
    }

    void RecordBlade()
    {
        if (bladeStart == null || bladeEnd == null)
            return;
        lastBladeStart = bladeStart.position;
        lastBladeEnd = bladeEnd.position;
    }

    void OnDisable() { FinishAttack(); hitThisSwing.Clear(); }

    void OnDrawGizmosSelected()
    {
        if (bladeStart == null || bladeEnd == null)
            return;
        Gizmos.color = Color.red;
        Gizmos.DrawLine(bladeStart.position, bladeEnd.position);
    }
}
