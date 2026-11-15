using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

// A rat mini boss. As with the main boss, the FSM lives in an Animator
// Controller (Assets/Rat/Rat.controller): its states and transitions decide
// what happens, and the RatState behaviour on each state calls into this
// script. Select a rat in Play mode with the Animator window open to watch it.
//
//   Roam -> Investigate (heard or glimpsed something) -> Detected (saw the player)
//   -> Stalk <-> Hide (the player looked its way) -> Attack (a good opening)
//   -> Flee (after a bite, or when hurt) -> Stalk again, or Roam if it gives up
//   Any state -> Dead
//
// This script holds the senses (sight and hearing), the decisions, and the
// movement. It sets the Animator parameters that the transitions read.
[RequireComponent(typeof(NavMeshAgent))]
[RequireComponent(typeof(Animator))]
public class RatAI : MonoBehaviour
{
    public enum State { Roam, Investigate, Detected, Stalk, Hide, Attack, Flee, Dead }

    [Header("References")]
    [Tooltip("Found automatically when left empty.")]
    public Transform player;
    [Tooltip("The model, bobbed while it runs. Optional.")]
    public Transform model;

    [Header("Roaming")]
    [Tooltip("Centre of its territory. The spawner sets it; otherwise it's where the rat starts.")]
    public Vector3 home;
    [Min(0f)] public float roamRadius = 7f;
    [Min(0f)] public float roamSpeed = 1.3f;
    [Tooltip("Seconds it sniffs around at each spot, between these two.")]
    public Vector2 roamPause = new Vector2(1f, 3f);

    [Header("Sight")]
    [Range(0f, 360f)] public float viewAngle = 160f;
    [Min(0f)] public float viewRange = 14f;
    [Tooltip("Seconds of a clear look at point blank before it's sure it saw the player. Takes up to three times as long at the edge of its range.")]
    [Min(0.05f)] public float timeToDetect = 0.6f;
    [Tooltip("Layers that block its view, such as trees and rocks.")]
    public LayerMask sightBlockers = (1 << 0) | (1 << 6);
    public float eyeHeight = 0.25f;

    [Header("Hearing")]
    [Tooltip("How far the player's footsteps carry at full running speed.")]
    [Min(0f)] public float footstepNoise = 7f;
    [Tooltip("How far a jump landing carries.")]
    [Min(0f)] public float landingNoise = 10f;
    [Tooltip("How far the player's attacks carry.")]
    [Min(0f)] public float attackNoise = 8f;
    [Tooltip("How far the player's chewing carries.")]
    [Min(0f)] public float eatingNoise = 7f;
    [Tooltip("Seconds it spends sniffing around where it heard something.")]
    [Min(0f)] public float investigateTime = 3f;
    [Min(0f)] public float investigateSpeed = 2.2f;

    [Header("Awareness")]
    [Tooltip("Seconds without seeing or hearing the player before it loses track and goes back to roaming.")]
    [Min(0f)] public float memorySeconds = 10f;
    [Tooltip("When it spots the player, rats within this distance come to look.")]
    [Min(0f)] public float packCallRadius = 20f;
    [Tooltip("Seconds it freezes when it first spots the player.")]
    [Min(0f)] public float detectedPause = 0.6f;
    [Tooltip("It always notices a player this close.")]
    [Min(0f)] public float touchRange = 1.5f;

    [Header("Stalking")]
    [Tooltip("Distance it keeps from the player while waiting for an opening.")]
    [Min(0f)] public float stalkDistance = 7f;
    [Min(0f)] public float stalkSpeed = 2.8f;
    [Tooltip("Speed when it has fallen behind while stalking. A little faster than the player runs, so they can't just leave it behind.")]
    [Min(0f)] public float catchUpSpeed = 5.5f;
    [Tooltip("The player is looking at it when it's within this many degrees of where the camera faces.")]
    [Range(0f, 180f)] public float exposedAngle = 40f;
    [Tooltip("Beyond this distance it doesn't mind being looked at.")]
    [Min(0f)] public float exposedRange = 12f;
    [Min(0f)] public float hideSpeed = 5.5f;
    [Tooltip("How far it looks for a tree or rock to hide behind.")]
    [Min(0f)] public float coverSearchRadius = 9f;
    [Tooltip("Seconds it stays out of sight before creeping back out.")]
    [Min(0f)] public float hideHoldTime = 1.2f;

    [Header("Attack Decisions")]
    [Tooltip("How good an opening must be before it attacks.")]
    [Min(0f)] public float attackThreshold = 0.6f;
    [Tooltip("Furthest from the player it will start an attack.")]
    [Min(0f)] public float attackDecisionRange = 9f;
    [Tooltip("The player is eating: rooted, and drops the food when bitten.")]
    [Min(0f)] public float eatingBonus = 0.7f;
    [Tooltip("The player is facing away from it.")]
    [Min(0f)] public float backTurnedBonus = 0.35f;
    [Tooltip("The player is low on health. Full bonus at 10% health.")]
    [Min(0f)] public float weakPlayerBonus = 0.3f;
    [Tooltip("The player is busy swinging.")]
    [Min(0f)] public float busyPlayerBonus = 0.2f;
    [Tooltip("Per other rat closing in on the player, up to three.")]
    [Min(0f)] public float packBonus = 0.1f;
    [Tooltip("Added per second of stalking, up to maxImpatience, so it doesn't wait forever.")]
    [Min(0f)] public float impatiencePerSecond = 0.08f;
    [Tooltip("The most impatience can add. At or above the attack threshold, a rat attacks on impatience alone.")]
    [Min(0f)] public float maxImpatience = 0.45f;
    [Tooltip("Lost when the player is looking straight at it.")]
    [Min(0f)] public float seenPenalty = 0.3f;
    [Tooltip("Lost at zero health, scaled by how hurt it is.")]
    [Min(0f)] public float hurtPenalty = 0.4f;
    [Tooltip("Lost when the player is running at full speed, scaled by how fast they're going. A moving target is hard to catch.")]
    [Min(0f)] public float runningPenalty = 0.35f;
    [Tooltip("At most this many rats attack at once, across the whole pack.")]
    [Min(1)] public int maxAttackers = 2;
    [Tooltip("Seconds after an attack before this rat can attack again.")]
    [Min(0f)] public float attackCooldown = 4f;

    [Header("Attack")]
    [Tooltip("Seconds it crouches before lunging, so the player can react.")]
    [Min(0f)] public float attackWindup = 0.35f;
    [Min(0f)] public float dashSpeed = 7.5f;
    [Tooltip("It bites when this close to the player's centre.")]
    [Min(0f)] public float biteRange = 0.9f;
    [Min(0f)] public float biteDamage = 6f;
    [Tooltip("Seconds of chasing before it gives up on a lunge.")]
    [Min(0f)] public float attackTimeout = 2.5f;

    [Header("Fleeing")]
    [Min(0f)] public float fleeDistance = 12f;
    [Min(0f)] public float fleeSpeed = 6.5f;
    [Tooltip("Hurt below this fraction of its health, it gives up on the player after fleeing.")]
    [Range(0f, 1f)] public float giveUpHealthFraction = 0.5f;
    [Tooltip("Seconds its body stays after dying.")]
    [Min(0f)] public float corpseSeconds = 6f;

    [Header("Look")]
    public Color alertColor = new Color(1f, 0.45f, 0.2f);
    public Color attackColor = new Color(1f, 0.1f, 0.1f);
    public Color deadColor = new Color(0.25f, 0.25f, 0.25f);

    [Header("Debug")]
    [SerializeField] private State current;
    [SerializeField] private float awareness;
    [SerializeField] private string lastDecision;

    public static readonly List<RatAI> All = new List<RatAI>();
    private static int attackersNow;

    public State Current => current;
    public bool IsAlerted { get; private set; }
    public bool IsDead { get; private set; }

    private static readonly int AlertedParam = Animator.StringToHash("Alerted");
    private static readonly int SuspiciousParam = Animator.StringToHash("Suspicious");
    private static readonly int ExposedParam = Animator.StringToHash("Exposed");
    private static readonly int ScaredParam = Animator.StringToHash("Scared");
    private static readonly int DetectDoneParam = Animator.StringToHash("DetectDone");
    private static readonly int StartAttackParam = Animator.StringToHash("StartAttack");
    private static readonly int AttackFinishedParam = Animator.StringToHash("AttackFinished");
    private static readonly int RegroupParam = Animator.StringToHash("Regroup");
    private static readonly int DiedParam = Animator.StringToHash("Died");

    private NavMeshAgent agent;
    private Animator animator;
    private BossHealth health;
    private Collider[] colliders;
    private readonly List<Material> materials = new List<Material>();
    private Color baseColor;
    private Camera viewCamera;

    private PlayerHealth playerHealth;
    private PlayerMovement playerMovement;
    private PlayerCombat playerCombat;
    private PlayerFoodPickup playerFood;
    private Collider playerCollider;
    private float lastLandingTime = -99f;

    private bool suspicious;
    private bool scared;
    private Vector3 investigatePoint;
    private Vector3 lastKnownPlayer;
    private float lastSensedTime = -99f;
    private float stateTime;
    private float waitUntil;
    private bool waiting;
    private float stalkTime;
    private float stalkAngle;
    private float nextRepath;
    private float nextDecision;
    private float nextAttackTime;
    private bool countedAsAttacker;
    private bool lunging;
    private bool exposed;
    private float exposedTime;
    private float hiddenTime;
    private Vector3 modelBase;

    void Awake()
    {
        agent = GetComponent<NavMeshAgent>();
        animator = GetComponent<Animator>();
        health = GetComponent<BossHealth>();
        colliders = GetComponentsInChildren<Collider>();
        foreach (Renderer r in GetComponentsInChildren<Renderer>())
        {
            if (r.GetComponentInParent<Canvas>() == null)
                materials.AddRange(r.materials);
        }
        if (materials.Count > 0)
            baseColor = materials[0].color;
        if (model != null)
            modelBase = model.localPosition;
        home = transform.position;
        // Each rat stalks from its own side, so a pack spreads around the player.
        stalkAngle = Random.Range(-70f, 70f);
    }

    void Start()
    {
        if (player == null)
        {
            PlayerHealth found = FindAnyObjectByType<PlayerHealth>();
            if (found != null)
                player = found.transform;
        }
        if (player != null)
        {
            playerHealth = player.GetComponent<PlayerHealth>();
            playerMovement = player.GetComponent<PlayerMovement>();
            playerCombat = player.GetComponent<PlayerCombat>();
            playerFood = player.GetComponent<PlayerFoodPickup>();
            playerCollider = player.GetComponent<Collider>();
            if (playerMovement != null)
                playerMovement.Landed += OnPlayerLanded;
        }
        if (health != null)
            health.Damaged += OnHurt;
        viewCamera = Camera.main;
    }

    void OnEnable()
    {
        All.Add(this);
    }

    void OnDisable()
    {
        All.Remove(this);
        ReleaseAttackSlot();
    }

    void OnDestroy()
    {
        if (playerMovement != null)
            playerMovement.Landed -= OnPlayerLanded;
        if (health != null)
            health.Damaged -= OnHurt;
    }

    void Update()
    {
        if (IsDead)
            return;
        if (health != null && health.IsDead)
        {
            IsDead = true;
            animator.SetTrigger(DiedParam);
            return;
        }
        if (player == null)
            return;
        Perceive(Time.deltaTime);
        Bob();
    }

    // ----- Senses -----

    void Perceive(float deltaTime)
    {
        if (PlayerIsDead)
        {
            if (IsAlerted)
                LoseTrack("the player is dead");
            suspicious = false;
            SetSenseParams();
            return;
        }

        float distance = FlatTo(player.position).magnitude;
        bool sees = CanSeePlayer();
        if (sees || distance <= touchRange)
        {
            lastKnownPlayer = player.position;
            lastSensedTime = Time.time;
            // Closer is quicker to be sure of. Up close it's instant.
            float slowness = Mathf.Lerp(1f, 3f, distance / Mathf.Max(viewRange, 0.01f));
            awareness += distance <= touchRange ? 1f : deltaTime / (timeToDetect * slowness);
            if (awareness >= 1f)
                BecomeAlerted(distance <= touchRange ? "the player is right next to it" : "it saw the player");
            else if (awareness >= 0.4f && !IsAlerted)
                Investigate(player.position);
        }
        else if (!IsAlerted)
        {
            awareness = Mathf.Max(0f, awareness - deltaTime * 0.25f);
        }

        float noise = PlayerNoise();
        if (noise > 0f && distance <= noise)
        {
            lastSensedTime = Time.time;
            if (IsAlerted)
                lastKnownPlayer = player.position;
            else
            {
                awareness = Mathf.Max(awareness, 0.4f);
                Investigate(player.position);
            }
        }

        if (IsAlerted && Time.time - lastSensedTime > memorySeconds)
            LoseTrack("it lost track of the player");

        SetSenseParams();
    }

    void SetSenseParams()
    {
        animator.SetBool(AlertedParam, IsAlerted);
        animator.SetBool(SuspiciousParam, suspicious);
        animator.SetBool(ScaredParam, scared);
    }

    public bool CanSeePlayer()
    {
        Vector3 eye = transform.position + Vector3.up * eyeHeight;
        Vector3 target = PlayerCenter;
        Vector3 toPlayer = target - eye;
        if (toPlayer.magnitude > viewRange)
            return false;
        Vector3 flat = toPlayer;
        flat.y = 0f;
        if (flat.sqrMagnitude > 0.0001f && Vector3.Angle(transform.forward, flat) > viewAngle * 0.5f)
            return false;
        return LineIsClear(eye, target);
    }

    // Nothing but the player (and rats, which have only trigger colliders) in the way.
    bool LineIsClear(Vector3 from, Vector3 to)
    {
        if (!Physics.Linecast(from, to, out RaycastHit hit, sightBlockers, QueryTriggerInteraction.Ignore))
            return true;
        return hit.collider.transform.IsChildOf(player);
    }

    // How far the player's noise carries this frame. Standing still is silent.
    float PlayerNoise()
    {
        float noise = 0f;
        if (playerMovement != null && playerMovement.moveSpeed > 0f)
            noise = footstepNoise * Mathf.Clamp01(playerMovement.PlanarSpeed / playerMovement.moveSpeed);
        if (Time.time - lastLandingTime < 0.3f)
            noise = Mathf.Max(noise, landingNoise);
        if (playerCombat != null && playerCombat.IsAttacking)
            noise = Mathf.Max(noise, attackNoise);
        if (playerFood != null && playerFood.IsEating)
            noise = Mathf.Max(noise, eatingNoise);
        return noise;
    }

    void OnPlayerLanded(float fallSpeed)
    {
        lastLandingTime = Time.time;
    }

    void Investigate(Vector3 point)
    {
        investigatePoint = point;
        if (!suspicious)
        {
            suspicious = true;
            stateTime = 0f;
        }
    }

    void BecomeAlerted(string reason)
    {
        awareness = 1f;
        lastKnownPlayer = player.position;
        lastSensedTime = Time.time;
        if (IsAlerted)
            return;
        IsAlerted = true;
        suspicious = false;
        Debug.Log($"{name}: spotted the player because {reason}");
        // Squeak to the pack: nearby rats come to look.
        foreach (RatAI other in All)
        {
            if (other != this && !other.IsDead && !other.IsAlerted &&
                (other.transform.position - transform.position).sqrMagnitude <= packCallRadius * packCallRadius)
            {
                other.awareness = Mathf.Max(other.awareness, 0.5f);
                other.lastSensedTime = Time.time;
                other.Investigate(player.position);
            }
        }
    }

    void LoseTrack(string reason)
    {
        if (!IsAlerted && !suspicious)
            return;
        IsAlerted = false;
        suspicious = false;
        awareness = 0f;
        Debug.Log($"{name}: gave up because {reason}");
    }

    void OnHurt(float amount)
    {
        if (IsDead || player == null)
            return;
        // A hit gives the player away, and sends it running.
        BecomeAlerted("it was hit");
        scared = true;
        SetSenseParams();
    }

    // ----- Called by the RatState behaviours on Rat.controller -----

    public void EnterState(State state)
    {
        current = state;
        stateTime = 0f;
        waiting = false;
        nextRepath = 0f;
        // A request left over from the last state must not fire in this one.
        animator.ResetTrigger(DetectDoneParam);
        animator.ResetTrigger(StartAttackParam);
        animator.ResetTrigger(AttackFinishedParam);
        animator.ResetTrigger(RegroupParam);
        if (agent.isOnNavMesh)
            agent.isStopped = false;
        switch (state)
        {
            case State.Roam:
                agent.speed = roamSpeed;
                SetColor(baseColor);
                PickRoamPoint();
                break;
            case State.Investigate:
                agent.speed = investigateSpeed;
                MoveTo(investigatePoint);
                break;
            case State.Detected:
                Stop();
                SetColor(alertColor);
                break;
            case State.Stalk:
                agent.speed = stalkSpeed;
                SetColor(Color.Lerp(baseColor, alertColor, 0.4f));
                break;
            case State.Hide:
                agent.speed = hideSpeed;
                hiddenTime = 0f;
                MoveTo(FindCover());
                break;
            case State.Attack:
                countedAsAttacker = true;
                attackersNow++;
                lunging = false;
                Stop();
                break;
            case State.Flee:
                agent.speed = fleeSpeed;
                SetColor(baseColor);
                MoveTo(FleePoint());
                break;
            case State.Dead:
                Die();
                break;
        }
    }

    public void TickState(State state)
    {
        if (player == null || IsDead && state != State.Dead)
            return;
        stateTime += Time.deltaTime;
        switch (state)
        {
            case State.Roam: TickRoam(); break;
            case State.Investigate: TickInvestigate(); break;
            case State.Detected: TickDetected(); break;
            case State.Stalk: TickStalk(); break;
            case State.Hide: TickHide(); break;
            case State.Attack: TickAttack(); break;
            case State.Flee: TickFlee(); break;
        }
    }

    public void ExitState(State state)
    {
        switch (state)
        {
            case State.Attack:
                ReleaseAttackSlot();
                nextAttackTime = Time.time + attackCooldown;
                SetColor(baseColor);
                break;
            case State.Flee:
                scared = false;
                break;
            case State.Stalk:
            case State.Hide:
                SetColor(baseColor);
                break;
        }
    }

    // ----- States -----

    void TickRoam()
    {
        if (!Arrived())
            return;
        if (!waiting)
        {
            waiting = true;
            waitUntil = Time.time + Random.Range(roamPause.x, roamPause.y);
        }
        else if (Time.time >= waitUntil)
        {
            waiting = false;
            PickRoamPoint();
        }
    }

    void TickInvestigate()
    {
        if (Time.time >= nextRepath)
        {
            nextRepath = Time.time + 0.5f;
            MoveTo(investigatePoint);
        }
        if (!Arrived())
            return;
        // Sniff around, turning to look, then forget it.
        transform.Rotate(0f, 120f * Time.deltaTime, 0f);
        if (!waiting)
        {
            waiting = true;
            waitUntil = Time.time + investigateTime;
        }
        else if (Time.time >= waitUntil)
        {
            suspicious = false;
            awareness = Mathf.Min(awareness, 0.3f);
            SetSenseParams();
        }
    }

    void TickDetected()
    {
        FacePlayer(540f);
        if (stateTime >= detectedPause)
            animator.SetTrigger(DetectDoneParam);
    }

    void TickStalk()
    {
        stalkTime += Time.deltaTime;
        if (Time.time >= nextRepath)
        {
            nextRepath = Time.time + 0.3f;
            MoveTo(StalkPoint());
        }
        // Creep when in position, sprint when the player is getting away.
        float behind = agent.isOnNavMesh && !agent.pathPending ? agent.remainingDistance : 0f;
        agent.speed = Mathf.Lerp(stalkSpeed, catchUpSpeed, Mathf.InverseLerp(2f, 8f, behind));
        if (Arrived())
            FacePlayer(360f);

        UpdateExposed();
        animator.SetBool(ExposedParam, exposed);
        ConsiderAttack();
    }

    void TickHide()
    {
        UpdateExposed();
        if (Arrived())
            FacePlayer(360f);
        // Out of sight long enough: creep back out.
        hiddenTime = exposed ? 0f : hiddenTime + Time.deltaTime;
        if (hiddenTime >= hideHoldTime)
        {
            exposed = false;
            animator.SetBool(ExposedParam, false);
        }
        // Still being watched after a while: find a better spot.
        else if (exposed && stateTime > 3f && Arrived())
        {
            stateTime = 0f;
            MoveTo(FindCover());
        }
        ConsiderAttack();
    }

    void TickAttack()
    {
        if (!lunging)
        {
            // Crouch and stare: a short warning before it lunges.
            FacePlayer(720f);
            float t = attackWindup > 0f ? stateTime / attackWindup : 1f;
            SetColor(Color.Lerp(alertColor, attackColor, t));
            if (stateTime < attackWindup)
                return;
            lunging = true;
            agent.speed = dashSpeed;
            agent.acceleration = 40f;
            if (agent.isOnNavMesh)
                agent.isStopped = false;
        }

        MoveTo(player.position);
        if (FlatTo(player.position).magnitude <= biteRange)
        {
            bool dodged = playerHealth != null && playerHealth.IsInvulnerable;
            if (playerHealth != null)
                playerHealth.TakeDamage(biteDamage);
            Debug.Log(dodged ? $"{name}: the player dodged its bite" : $"{name}: bit the player for {biteDamage}");
            FinishAttack();
        }
        else if (stateTime >= attackWindup + attackTimeout || PlayerIsDead)
        {
            Debug.Log($"{name}: missed its lunge");
            FinishAttack();
        }
    }

    void FinishAttack()
    {
        agent.acceleration = 12f;
        animator.SetTrigger(AttackFinishedParam);
    }

    void TickFlee()
    {
        if (!Arrived() && stateTime < 5f)
            return;
        // Safe for now: calm down before deciding what next, or the Scared
        // transitions would send it straight back here.
        scared = false;
        bool hurt = health != null && health.Fraction < giveUpHealthFraction;
        if (hurt || !IsAlerted)
        {
            // Badly hurt: it's had enough, and slinks off to a new patch.
            LoseTrack(hurt ? "it's badly hurt" : "it lost the player");
            home = transform.position;
            SetSenseParams();
        }
        else
        {
            SetSenseParams();
            animator.SetTrigger(RegroupParam);
        }
    }

    void Die()
    {
        IsDead = true;
        ReleaseAttackSlot();
        if (agent.isOnNavMesh)
            agent.isStopped = true;
        agent.enabled = false;
        foreach (Collider c in colliders)
            c.enabled = false;
        SetColor(deadColor);
        if (model != null)
            model.localRotation = Quaternion.Euler(0f, 0f, 180f) * model.localRotation;
        Debug.Log($"{name}: died");
        Destroy(gameObject, corpseSeconds);
    }

    // ----- Decisions -----

    // Weighs how good an opening the player is giving, and lunges when it's good
    // enough. The reasons go to the Console and the Debug field.
    void ConsiderAttack()
    {
        if (Time.time < nextDecision)
            return;
        nextDecision = Time.time + 0.25f;
        if (PlayerIsDead || Time.time < nextAttackTime || attackersNow >= maxAttackers)
            return;
        float distance = FlatTo(player.position).magnitude;
        if (distance > attackDecisionRange)
            return;

        float score = 0f;
        var reasons = new List<string>();
        if (playerFood != null && playerFood.IsEating)
        {
            score += eatingBonus;
            reasons.Add("the player is eating");
        }
        if (PlayerFacingAngle() > 110f)
        {
            score += backTurnedBonus;
            reasons.Add("the player's back is turned");
        }
        float playerFraction = playerHealth != null ? playerHealth.CurrentHealth / playerHealth.MaxHealth : 1f;
        float weak = Mathf.InverseLerp(0.4f, 0.1f, playerFraction);
        if (weak > 0f)
        {
            score += weakPlayerBonus * weak;
            reasons.Add("the player is weak");
        }
        if (playerCombat != null && playerCombat.IsAttacking)
        {
            score += busyPlayerBonus;
            reasons.Add("the player is mid-swing");
        }
        int pack = 0;
        foreach (RatAI other in All)
        {
            if (other != this && !other.IsDead &&
                (other.current == State.Stalk || other.current == State.Hide || other.current == State.Attack) &&
                (other.transform.position - player.position).sqrMagnitude <= 100f)
                pack++;
        }
        if (pack > 0)
        {
            score += packBonus * Mathf.Min(pack, 3);
            reasons.Add($"{pack} other rat{(pack == 1 ? " is" : "s are")} closing in");
        }
        float impatience = Mathf.Min(maxImpatience, stalkTime * impatiencePerSecond);
        score += impatience;
        // Being watched only matters if the player can do something about it.
        bool eating = playerFood != null && playerFood.IsEating;
        if (exposed && !eating)
            score -= seenPenalty;
        if (health != null)
            score -= hurtPenalty * (1f - health.Fraction);
        if (playerMovement != null && playerMovement.moveSpeed > 0f)
            score -= runningPenalty * Mathf.Clamp01(playerMovement.PlanarSpeed / playerMovement.moveSpeed);

        if (score < attackThreshold)
            return;
        if (impatience >= 0.2f)
            reasons.Add("it's tired of waiting");
        stalkTime = 0f;
        lastDecision = $"attack (score {score:F2}): {string.Join(", ", reasons)}";
        Debug.Log($"{name}: attacks because {(reasons.Count > 0 ? string.Join(", ", reasons) : "it got impatient")} (score {score:F2})");
        animator.SetTrigger(StartAttackParam);
    }

    // The player is looking at it: close enough, near the middle of the view,
    // and nothing in between.
    void UpdateExposed()
    {
        bool looking = PlayerFacingAngle() <= exposedAngle &&
            FlatTo(player.position).magnitude <= exposedRange &&
            LineIsClear(PlayerCenter, transform.position + Vector3.up * eyeHeight);
        exposedTime = looking ? exposedTime + Time.deltaTime : 0f;
        // A glance isn't enough to send it into hiding.
        if (current == State.Stalk)
            exposed = exposedTime > 0.2f;
        else
            exposed = looking;
    }

    // Degrees between where the player is looking and the direction to this rat.
    float PlayerFacingAngle()
    {
        Vector3 forward = viewCamera != null ? viewCamera.transform.forward : player.forward;
        forward.y = 0f;
        Vector3 toRat = transform.position - player.position;
        toRat.y = 0f;
        if (forward.sqrMagnitude < 0.0001f || toRat.sqrMagnitude < 0.0001f)
            return 0f;
        return Vector3.Angle(forward, toRat);
    }

    // ----- Places to go -----

    void PickRoamPoint()
    {
        Vector2 offset = Random.insideUnitCircle * roamRadius;
        MoveTo(home + new Vector3(offset.x, 0f, offset.y));
    }

    // Behind the player at stalking distance, each rat from its own angle.
    Vector3 StalkPoint()
    {
        Vector3 target = IsAlerted ? lastKnownPlayer : investigatePoint;
        Vector3 back = viewCamera != null ? -viewCamera.transform.forward : -player.forward;
        back.y = 0f;
        if (back.sqrMagnitude < 0.0001f)
            back = -FlatTo(target);
        back = Quaternion.Euler(0f, stalkAngle, 0f) * back.normalized;
        return target + back * stalkDistance;
    }

    // Behind the nearest tree or rock, as seen from the player. Falls back to
    // backing away out of reach.
    Vector3 FindCover()
    {
        Vector3 best = Vector3.zero;
        float bestCost = float.MaxValue;
        Collider[] nearby = Physics.OverlapSphere(transform.position, coverSearchRadius, sightBlockers & ~(1 << 6), QueryTriggerInteraction.Ignore);
        foreach (Collider c in nearby)
        {
            if (c.transform.IsChildOf(player))
                continue;
            Vector3 centre = c.bounds.center;
            Vector3 away = centre - player.position;
            away.y = 0f;
            if (away.sqrMagnitude < 0.01f)
                continue;
            float size = Mathf.Max(c.bounds.extents.x, c.bounds.extents.z);
            Vector3 spot = centre + away.normalized * (size + 0.6f);
            spot.y = transform.position.y;
            if (!NavMesh.SamplePosition(spot, out NavMeshHit hit, 1.5f, AgentFilter))
                continue;
            if (LineIsClear(PlayerCenter, hit.position + Vector3.up * eyeHeight))
                continue;
            float cost = (hit.position - transform.position).magnitude;
            if (cost < bestCost)
            {
                bestCost = cost;
                best = hit.position;
            }
        }
        if (bestCost < float.MaxValue)
            return best;
        Vector3 back = FlatTo(player.position);
        return transform.position - back.normalized * Mathf.Max(0f, exposedRange + 1f - back.magnitude);
    }

    // The reachable spot furthest from the player, roughly fleeDistance away.
    Vector3 FleePoint()
    {
        Vector3 away = -FlatTo(player.position);
        if (away.sqrMagnitude < 0.01f)
            away = -transform.forward;
        away.Normalize();
        Vector3 best = transform.position;
        float bestDistance = -1f;
        for (int i = 0; i < 7; i++)
        {
            Vector3 direction = Quaternion.Euler(0f, (i - 3) * 25f, 0f) * away;
            if (!NavMesh.SamplePosition(transform.position + direction * fleeDistance, out NavMeshHit hit, 3f, AgentFilter))
                continue;
            float d = (hit.position - player.position).sqrMagnitude;
            if (d > bestDistance)
            {
                bestDistance = d;
                best = hit.position;
            }
        }
        return best;
    }

    // ----- Movement -----

    NavMeshQueryFilter AgentFilter => new NavMeshQueryFilter { agentTypeID = agent.agentTypeID, areaMask = NavMesh.AllAreas };

    void MoveTo(Vector3 point)
    {
        if (!agent.isOnNavMesh)
            return;
        if (NavMesh.SamplePosition(point, out NavMeshHit hit, 3f, AgentFilter))
            agent.SetDestination(hit.position);
    }

    void Stop()
    {
        if (agent.isOnNavMesh)
        {
            agent.isStopped = true;
            agent.ResetPath();
        }
    }

    bool Arrived()
    {
        return agent.isOnNavMesh && !agent.pathPending &&
            agent.remainingDistance <= agent.stoppingDistance + 0.3f;
    }

    void FacePlayer(float degreesPerSecond)
    {
        Vector3 to = FlatTo(player.position);
        if (to.sqrMagnitude < 0.0001f)
            return;
        transform.rotation = Quaternion.RotateTowards(transform.rotation,
            Quaternion.LookRotation(to), degreesPerSecond * Time.deltaTime);
    }

    void ReleaseAttackSlot()
    {
        if (!countedAsAttacker)
            return;
        countedAsAttacker = false;
        attackersNow = Mathf.Max(0, attackersNow - 1);
    }

    // The model has no animations, so it bobs as it scurries.
    void Bob()
    {
        if (model == null)
            return;
        float speed = agent.enabled ? agent.velocity.magnitude : 0f;
        float amount = Mathf.Clamp01(speed / 3f);
        model.localPosition = modelBase + Vector3.up * Mathf.Abs(Mathf.Sin(Time.time * 18f)) * 0.04f * amount;
    }

    // ----- Helpers -----

    bool PlayerIsDead => playerHealth != null && playerHealth.IsDead;

    Vector3 PlayerCenter => playerCollider != null ? playerCollider.bounds.center : player.position + Vector3.up * 0.5f;

    Vector3 FlatTo(Vector3 target)
    {
        Vector3 to = target - transform.position;
        to.y = 0f;
        return to;
    }

    void SetColor(Color color)
    {
        foreach (Material m in materials)
            m.color = color;
    }

    void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.yellow;
        float half = viewAngle * 0.5f;
        Gizmos.DrawLine(transform.position, transform.position + Quaternion.Euler(0f, half, 0f) * transform.forward * viewRange);
        Gizmos.DrawLine(transform.position, transform.position + Quaternion.Euler(0f, -half, 0f) * transform.forward * viewRange);
        Gizmos.color = new Color(0.4f, 0.8f, 1f);
        Gizmos.DrawWireSphere(Application.isPlaying ? home : transform.position, roamRadius);
    }
}
