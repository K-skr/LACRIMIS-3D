using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

// The player's attack: input, hit detection and damage. It doesn't care what
// moves the weapon. With placeholderSwing empty it fires the Animator's "Attack"
// trigger, and Animation Events on the attack clip call OpenHitWindow,
// CloseHitWindow and FinishAttack. Hits are checked along the line from
// bladeStart to bladeEnd, which today runs between the player's fists.
public class PlayerCombat : MonoBehaviour
{
    [Header("Weapon")]
    [Tooltip("Hit detection runs along the line from bladeStart to bladeEnd.")]
    public Transform bladeStart;
    public Transform bladeEnd;
    [Min(0f)] public float damage = 15f;
    [Tooltip("How close to the blade's centre line a target must be to get hit.")]
    [Min(0.01f)] public float hitRadius = 0.2f;

    [Header("Swing")]
    [Tooltip("Plays the swing without an animation clip. Leave empty to use the Animator instead.")]
    public PlaceholderSwordSwing placeholderSwing;
    [Tooltip("Animator trigger for the swing when there's no placeholder.")]
    public string attackTrigger = "Attack";
    [Tooltip("Seconds after which an animated attack counts as finished even if its FinishAttack event never fired, for example because the clip was interrupted.")]
    [Min(0.1f)] public float attackTimeout = 2.5f;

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
    private Animator animator;
    private PlayerHealth health;
    private bool attacking;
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
        if (hitWindowOpen)
            CheckBladeHits();
    }

    bool AttackPressed()
    {
        if (!Application.isFocused || (cursorLock != null && !cursorLock.GameplayInputAllowed)) return false;
        // Both hands are full while eating.
        if (food != null && food.IsEating) return false;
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
        attackStartedAt = Time.time;
        hitThisSwing.Clear();
        if (placeholderSwing != null && placeholderSwing.isActiveAndEnabled)
            placeholderSwing.Play(this);
        else if (animator != null)
            animator.SetTrigger(attackTrigger);
        else
            attacking = false;
    }

    // These three are called by the placeholder, or by Animation Events on a real clip.
    public void OpenHitWindow()
    {
        hitWindowOpen = true;
        RecordBlade();
    }

    public void CloseHitWindow()
    {
        hitWindowOpen = false;
    }

    public void FinishAttack()
    {
        hitWindowOpen = false;
        attacking = false;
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
