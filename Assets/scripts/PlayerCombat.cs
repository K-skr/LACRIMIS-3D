using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

// The player's attack: input, hit detection and damage. It doesn't care what
// moves the weapon. Today that's PlaceholderSwordSwing. To use a real animation:
//   1. Put the real weapon on the hand bone, and point bladeStart and bladeEnd at
//      empty objects at its base and tip.
//   2. Delete the placeholder sword and leave placeholderSwing empty.
//   3. Add an "Attack" trigger and swing state to the Animator, and add Animation
//      Events to the clip calling OpenHitWindow, CloseHitWindow and FinishAttack.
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

    // A fast swing moves far between frames, so the check sweeps from last
    // frame's blade position to this one.
    private const int SweepSteps = 4;

    private readonly HashSet<BossHealth> hitThisSwing = new HashSet<BossHealth>();
    private Animator animator;
    private PlayerHealth health;
    private bool attacking;
    private bool hitWindowOpen;
    private Vector3 lastBladeStart;
    private Vector3 lastBladeEnd;

    void Awake()
    {
        animator = GetComponentInChildren<Animator>();
        health = GetComponent<PlayerHealth>();
    }

    void Update()
    {
        if (!attacking && AttackPressed() && (health == null || !health.IsDead))
            StartAttack();
        if (hitWindowOpen)
            CheckBladeHits();
    }

    static bool AttackPressed()
    {
        if (Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame)
            return true;
        return Gamepad.current != null && Gamepad.current.buttonWest.wasPressedThisFrame;
    }

    void StartAttack()
    {
        attacking = true;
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
        if (bladeStart == null || bladeEnd == null)
            return;

        for (int s = 1; s <= SweepSteps; s++)
        {
            float k = s / (float)SweepSteps;
            Collider[] touched = Physics.OverlapCapsule(
                Vector3.Lerp(lastBladeStart, bladeStart.position, k),
                Vector3.Lerp(lastBladeEnd, bladeEnd.position, k),
                hitRadius, Physics.AllLayers, QueryTriggerInteraction.Ignore);
            foreach (Collider collider in touched)
            {
                BossHealth target = collider.GetComponentInParent<BossHealth>();
                if (target != null && hitThisSwing.Add(target))
                    target.TakeDamage(damage);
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

    void OnDrawGizmosSelected()
    {
        if (bladeStart == null || bladeEnd == null)
            return;
        Gizmos.color = Color.red;
        Gizmos.DrawLine(bladeStart.position, bladeEnd.position);
    }
}
