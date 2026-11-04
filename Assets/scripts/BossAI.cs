using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

// The boss's body and senses. The FSM itself lives in Boss.controller: its
// states and transitions decide what happens, and the behaviours on each state
// (Assets/scripts/BossStates) call the actions here and set the Animator
// parameters that the transitions read. Open the Animator window with the Boss
// selected to see it. There is no transition back to Idle, so waking is final.
// A second layer, Mood, runs alongside combat and decides when to enrage.
[RequireComponent(typeof(CharacterController))]
[RequireComponent(typeof(Animator))]
public class BossAI : MonoBehaviour
{
    public enum AttackType { Slash, Overhead, Rising }

    [System.Serializable]
    public class Attack
    {
        [Tooltip("Time spent raising the sword. The boss keeps turning toward the player.")]
        [Min(0f)] public float windup = 0.5f;
        [Tooltip("Time the swing takes. Only now can the blade hit.")]
        [Min(0.02f)] public float active = 0.15f;
        [Tooltip("Time spent returning the sword to rest before chasing again.")]
        [Min(0f)] public float recovery = 0.6f;
        [Tooltip("Sword pivot rotation (local Euler angles) at the end of the windup.")]
        public Vector3 windupPose;
        [Tooltip("Sword pivot rotation (local Euler angles) at the end of the swing.")]
        public Vector3 strikePose;
        [Tooltip("How close to the blade's centre line the player must be to get hit.")]
        [Min(0f)] public float hitRadius = 0.3f;
        [Min(0f)] public float damage = 10f;
        [Tooltip("Distance stepped forward during the swing. Stops short of the player.")]
        [Min(0f)] public float stepDistance = 0f;
        public Color telegraphColor = Color.yellow;

        public float Duration => windup + active + recovery;
    }

    [Header("References")]
    public Transform player;
    [Tooltip("Volume the player must enter to wake the boss.")]
    public Collider arena;

    [Header("Chase")]
    public float moveSpeed = 3f;
    public float turnSpeed = 6f;
    [Tooltip("Distance at which the boss stops chasing and starts an attack.")]
    public float attackRange = 2.2f;
    [Tooltip("Closest the boss will step toward the player during a swing.")]
    public float minStepDistance = 1.4f;
    public float gravity = -25f;

    [Header("Pathfinding")]
    [Tooltip("Seconds between path recalculations while chasing.")]
    [Min(0.05f)] public float repathInterval = 0.25f;
    [Tooltip("How far the boss or player may be from the NavMesh and still be placed on it.")]
    [Min(0.1f)] public float navMeshSearchRadius = 3f;

    [Header("Hunger")]
    [Tooltip("Health lost per second while awake. Starving is why the boss needs to eat.")]
    [Min(0f)] public float starvationPerSecond = 2f;
    [Tooltip("Starvation stops at this fraction of max health, so it can't kill the boss.")]
    [Range(0f, 1f)] public float starvationFloor = 0.1f;

    [Header("Hunger Decisions")]
    [Tooltip("How tempting the player is. Higher than food, because the player tastes better.")]
    [Min(0f)] public float playerDeliciousness = 2f;
    [Min(0f)] public float foodDeliciousness = 1f;
    [Tooltip("Extra metres counted when judging the player, because prey runs away and food doesn't. Higher makes the boss go for food more often.")]
    [Min(0f)] public float preyChaseEffort = 12f;
    [Tooltip("How much distance puts the boss off a meal at full health. Low, so it usually chases what tastes best.")]
    [Min(0f)] public float distanceCautionHealthy = 0.15f;
    [Tooltip("How much distance puts the boss off a meal near death. High, so it takes the easiest meal.")]
    [Min(0f)] public float distanceCautionStarving = 0.5f;
    [Tooltip("Score bonus for the current target, so the boss doesn't dither between two meals.")]
    [Min(1f)] public float targetStickiness = 1.1f;
    [Min(0.05f)] public float decisionInterval = 0.4f;
    [Tooltip("A player this close to the food is treated as going for it, so the boss races or attacks.")]
    [Min(0f)] public float foodThreatRadius = 6f;
    [Tooltip("A player this close to the food always makes the boss stop and attack.")]
    [Min(0f)] public float foodContestRadius = 2.5f;
    [Tooltip("At low health the boss risks races it might lose. It will try for food when it takes up to this many times as long as the player needs.")]
    [Min(1f)] public float starvingRaceMargin = 1.5f;

    [Header("Eating")]
    [Tooltip("How close to the food the boss must be to start eating.")]
    [Min(0f)] public float eatDistance = 1.8f;
    [Tooltip("Seconds spent eating, during which the player can interrupt.")]
    [Min(0f)] public float eatDuration = 1.5f;
    public Color eatColor = new Color(0.35f, 0.75f, 0.3f);

    [Header("Enrage Effects")]
    [Tooltip("Seconds an enrage lasts.")]
    [Min(0f)] public float enrageDuration = 6f;
    [Tooltip("Seconds after an enrage before the boss can consider another.")]
    [Min(0f)] public float enrageCooldown = 12f;
    [Tooltip("Walking speed multiplier while enraged.")]
    [Min(1f)] public float enrageMoveMultiplier = 1.5f;
    [Tooltip("How much faster attacks play while enraged.")]
    [Min(1f)] public float enrageAttackMultiplier = 1.6f;
    [Tooltip("Extra health lost per second while enraged, on top of starvation. Stops at the starvation floor.")]
    [Min(0f)] public float enrageHealthCostPerSecond = 3f;
    public Color enrageColor = new Color(0.55f, 0.05f, 0.05f);

    [Header("Enrage Decisions")]
    [Tooltip("The value an enrage must have before health cost is counted. Higher means it enrages less.")]
    [Min(0f)] public float enrageThreshold = 0.6f;
    [Tooltip("How much the boss minds spending health. The cost is the health an enrage burns, as a fraction of its current health, times this.")]
    [Min(0f)] public float enrageCostAversion = 1f;
    [Tooltip("Value added for a chance to finish off the player, so a low-health boss can still gamble on the kill.")]
    [Min(0f)] public float killOpportunityBonus = 0.5f;
    [Tooltip("Seconds between enrage decisions.")]
    [Min(0.05f)] public float enrageDecisionInterval = 0.5f;
    [Tooltip("Below this health fraction, a boss heading for food stays focused on eating.")]
    [Range(0f, 1f)] public float starvingFocusFraction = 0.25f;

    [Header("Enrage Metric: No Hits Landed")]
    [Tooltip("Seconds of hunting without landing a hit for this metric to reach full.")]
    [Min(0.1f)] public float frustrationFullSeconds = 15f;
    [Tooltip("Extra seconds of frustration added by each swing that misses.")]
    [Min(0f)] public float missFrustrationSeconds = 3f;
    [Range(0f, 1f)] public float frustrationWeight = 0.9f;

    [Header("Enrage Metric: Taking Hits")]
    [Tooltip("Recent damage, as a fraction of max health, for this metric to reach full.")]
    [Min(0.01f)] public float punishmentFullFraction = 0.15f;
    [Tooltip("How fast recent damage is forgotten, as a fraction of max health per second.")]
    [Min(0f)] public float punishmentDecayPerSecond = 0.02f;
    [Range(0f, 1f)] public float punishmentWeight = 0.9f;

    [Header("Enrage Metric: Player Nearly Dead")]
    [Tooltip("Player health fraction below which this metric starts rising.")]
    [Range(0f, 1f)] public float finishStartFraction = 0.4f;
    [Tooltip("Player health fraction at which this metric is full.")]
    [Range(0f, 1f)] public float finishFullFraction = 0.15f;
    [Range(0f, 1f)] public float finishWeight = 0.9f;

    [Header("Body")]
    [Tooltip("Renderers tinted for attack warnings, eating and enrage. Leave empty to tint this object's own renderer.")]
    public Renderer[] tintRenderers;

    [Header("Sword")]
    [Tooltip("Rotated to animate the swings. The blade points along its local forward.")]
    public Transform swordPivot;
    [Tooltip("Hit detection runs along the line from bladeStart to bladeEnd.")]
    public Transform bladeStart;
    public Transform bladeEnd;
    [Tooltip("Sword pivot rotation (local Euler angles) while not attacking.")]
    public Vector3 restPose = new Vector3(55f, 25f, 0f);

    [Header("Attacks")]
    [Tooltip("Fast sweep from right to left.")]
    public Attack slash = new Attack
    {
        windup = 0.45f, active = 0.14f, recovery = 0.45f,
        windupPose = new Vector3(25f, 110f, 0f), strikePose = new Vector3(30f, -90f, 0f),
        hitRadius = 0.3f, damage = 10f, stepDistance = 0.5f,
        telegraphColor = new Color(1f, 0.85f, 0.2f)
    };
    [Tooltip("Slow, heavy chop from above the head down to the ground.")]
    public Attack overhead = new Attack
    {
        windup = 0.9f, active = 0.16f, recovery = 0.9f,
        windupPose = new Vector3(-120f, 5f, 0f), strikePose = new Vector3(55f, 0f, 0f),
        hitRadius = 0.35f, damage = 25f, stepDistance = 0.8f,
        telegraphColor = new Color(1f, 0.4f, 0.1f)
    };
    [Tooltip("Diagonal upswing from low right to high left.")]
    public Attack rising = new Attack
    {
        windup = 0.6f, active = 0.18f, recovery = 0.6f,
        windupPose = new Vector3(80f, 60f, 0f), strikePose = new Vector3(-35f, -70f, 0f),
        hitRadius = 0.3f, damage = 15f, stepDistance = 0.6f,
        telegraphColor = new Color(0.6f, 0.3f, 1f)
    };
    public Color hitColor = Color.red;

    [Header("Debug")]
    [SerializeField] private FoodItem targetFood;
    [SerializeField] private float frustrationMetric;
    [SerializeField] private float punishmentMetric;
    [SerializeField] private float finishMetric;
    [SerializeField] private float angerScore;
    [SerializeField] private float enrageValue;
    [SerializeField] private float enrageRequired;

    public bool IsAwake { get; private set; }
    public bool IsEnraged { get; private set; }
    public bool IsDefeated { get; private set; }
    public bool PlayerIsDead => playerHealth != null && playerHealth.IsDead;
    public bool HasFoodTarget => targetFood != null && targetFood.isActiveAndEnabled;

    // Animator parameters read by the transitions in Boss.controller.
    private static readonly int PlayerInArenaParam = Animator.StringToHash("PlayerInArena");
    private static readonly int WantsFoodParam = Animator.StringToHash("WantsFood");
    private static readonly int AtFoodParam = Animator.StringToHash("AtFood");
    private static readonly int StartAttackParam = Animator.StringToHash("StartAttack");
    private static readonly int AttackIndexParam = Animator.StringToHash("AttackIndex");
    private static readonly int AttackFinishedParam = Animator.StringToHash("AttackFinished");
    private static readonly int StartEnrageParam = Animator.StringToHash("StartEnrage");
    private static readonly int EnrageEndedParam = Animator.StringToHash("EnrageEnded");
    private static readonly int EnrageReadyParam = Animator.StringToHash("EnrageReady");
    private static readonly int DiedParam = Animator.StringToHash("Died");

    // Blade samples per frame. Fast swings move far between frames, so the
    // check also sweeps from last frame's blade position to this one.
    private const int BladeSamples = 8;
    private const int SweepSteps = 4;

    private CharacterController controller;
    private Animator animator;
    private Collider playerCollider;
    private PlayerHealth playerHealth;
    private readonly List<Material> bodyMaterials = new List<Material>();
    private Color baseColor;
    private Color normalColor;
    private float stateTime;
    private bool hitLanded;
    private float verticalVelocity;
    private int lastAttackIndex = -1;
    private Vector3 lastBladeStart;
    private Vector3 lastBladeEnd;
    private NavMeshPath path;
    private Vector3[] corners = new Vector3[0];
    private int pathCorner;
    private float nextRepathTime;
    private float nextDecisionTime;
    private BossHealth health;
    private float playerSpeed = 5f;
    private Vector3 desiredMove;
    private float frustrationSeconds;
    private float recentDamage;
    private float moodTime;
    private float nextEnrageDecisionTime;
    private bool loggedEnrageDeclined;

    void Awake()
    {
        controller = GetComponent<CharacterController>();
        animator = GetComponent<Animator>();
        health = GetComponent<BossHealth>();
        if (health != null)
            health.Damaged += OnDamaged;
        path = new NavMeshPath();
        Renderer[] bodies = tintRenderers != null && tintRenderers.Length > 0
            ? tintRenderers
            : new[] { GetComponent<Renderer>() };
        foreach (Renderer body in bodies)
        {
            if (body != null)
                bodyMaterials.AddRange(body.materials);
        }
        if (bodyMaterials.Count > 0)
        {
            baseColor = bodyMaterials[0].color;
            normalColor = baseColor;
        }
        if (player != null)
        {
            playerCollider = player.GetComponent<Collider>();
            playerHealth = player.GetComponent<PlayerHealth>();
            PlayerMovement movement = player.GetComponent<PlayerMovement>();
            if (movement != null)
                playerSpeed = movement.moveSpeed;
        }
        if (player == null)
            Debug.LogWarning("BossAI: player not set, so the boss will never act.", this);
        if (arena == null)
            Debug.LogWarning("BossAI: arena not set, so the boss will never wake.", this);
        if (bladeStart == null || bladeEnd == null)
            Debug.LogWarning("BossAI: bladeStart/bladeEnd not set, so swings cannot hit.", this);
        SetPose(restPose);
    }

    void Update()
    {
        float deltaTime = Time.deltaTime;

        if (IsDefeated)
            return;
        if (health != null && health.IsDead)
        {
            Defeat();
            return;
        }

        if (IsAwake)
            Starve(deltaTime);
        if (health != null)
            recentDamage = Mathf.Max(0f, recentDamage - punishmentDecayPerSecond * health.MaxHealth * deltaTime);

        if (controller.isGrounded && verticalVelocity <= 0f)
            verticalVelocity = -2f;
        else
            verticalVelocity += gravity * deltaTime;

        // States set desiredMove during the Animator update, and it lasts one frame.
        controller.Move((desiredMove + Vector3.up * verticalVelocity) * deltaTime);
        desiredMove = Vector3.zero;
    }

    void Defeat()
    {
        IsDefeated = true;
        IsEnraged = false;
        animator.SetTrigger(DiedParam);
        baseColor = new Color(0.2f, 0.2f, 0.2f);
        SetColor(baseColor);
        SetPose(restPose);
        controller.enabled = false;
        // Placeholder for a death animation: the capsule tips over.
        transform.rotation = Quaternion.Euler(90f, transform.eulerAngles.y, 0f);
        Debug.Log("Boss: defeated");
    }

    // ----- Called by the Animator state behaviours -----

    public void BeginState(string stateName)
    {
        stateTime = 0f;
        hitLanded = false;
        nextRepathTime = 0f;
        SetColor(baseColor);
        RecordBlade();
        Debug.Log($"Boss: {stateName}");
    }

    public void CheckForPlayerInArena()
    {
        if (arena != null && player != null && arena.bounds.Contains(PlayerCenter))
        {
            IsAwake = true;
            animator.SetBool(PlayerInArenaParam, true);
        }
    }

    public void RestSword()
    {
        SetPose(restPose);
    }

    public void UpdateFoodChoice()
    {
        if (Time.time >= nextDecisionTime)
        {
            nextDecisionTime = Time.time + decisionInterval;
            FoodItem choice = ChooseFood();
            if (choice != targetFood)
                nextRepathTime = 0f;
            targetFood = choice;
        }
        animator.SetBool(WantsFoodParam, HasFoodTarget);
    }

    public void HuntPlayer()
    {
        if (PlayerIsDead)
            return;
        frustrationSeconds += Time.deltaTime;
        if (FlatToPlayer().magnitude <= attackRange && HasClearLineToPlayer())
        {
            FaceDirection(FlatToPlayer());
            RequestAttack();
        }
        else
        {
            WalkToward(player.position);
        }
    }

    public void SeekFood()
    {
        if (!HasFoodTarget)
            return;
        if (FlatTo(targetFood.transform.position).magnitude <= eatDistance)
            animator.SetBool(AtFoodParam, true);
        else
            WalkToward(targetFood.transform.position);
    }

    public void TickEating()
    {
        stateTime += Time.deltaTime;

        // Eating leaves the boss exposed, so a player closing in interrupts it.
        if (!HasFoodTarget || PlayerContests(targetFood))
        {
            DropFoodTarget();
            return;
        }
        FaceDirection(FlatTo(targetFood.transform.position));
        SetColor(Color.Lerp(baseColor, eatColor, eatDuration > 0f ? stateTime / eatDuration : 1f));
        if (stateTime >= eatDuration)
        {
            if (health != null)
                health.Heal(targetFood.healAmount);
            targetFood.Consume();
            DropFoodTarget();
        }
    }

    public void StopEating()
    {
        animator.SetBool(AtFoodParam, false);
    }

    public Attack GetAttack(AttackType type)
    {
        switch (type)
        {
            case AttackType.Slash: return slash;
            case AttackType.Overhead: return overhead;
            default: return rising;
        }
    }

    // Windup raises the sword while tracking the player, the swing is the only
    // part that can hit, and recovery lowers the sword before chasing resumes.
    public void TickAttack(Attack attack)
    {
        float speed = IsEnraged ? enrageAttackMultiplier : 1f;
        float previousTime = stateTime;
        stateTime += Time.deltaTime * speed;

        if (stateTime < attack.windup)
        {
            FaceDirection(FlatToPlayer());
            float t = stateTime / attack.windup;
            SetPose(Vector3.Lerp(restPose, attack.windupPose, Smooth(t)));
            SetColor(Color.Lerp(baseColor, attack.telegraphColor, t));
            RecordBlade();
            return;
        }

        if (stateTime < attack.windup + attack.active)
        {
            float t = (stateTime - attack.windup) / attack.active;
            SetPose(Vector3.Lerp(attack.windupPose, attack.strikePose, EaseOut(t)));
            SetColor(hitColor);
            CheckBladeHit(attack);
            // The swing plays faster when enraged, so step faster to cover the same distance.
            if (FlatToPlayer().magnitude > minStepDistance)
                desiredMove = transform.forward * (attack.stepDistance / attack.active * speed);
            return;
        }

        // A slow frame can jump past the swing, or past its last stretch. Finish
        // it at the strike pose so the blade still sweeps the whole arc.
        if (previousTime < attack.windup + attack.active)
        {
            SetPose(attack.strikePose);
            CheckBladeHit(attack);
        }

        float r =attack.recovery > 0f ? (stateTime - attack.windup - attack.active) / attack.recovery : 1f;
        SetPose(Vector3.Lerp(attack.strikePose, restPose, Smooth(r)));
        SetColor(baseColor);
        if (stateTime >= attack.Duration)
        {
            if (!hitLanded)
                frustrationSeconds += missFrustrationSeconds;
            animator.SetTrigger(AttackFinishedParam);
        }
    }

    // Called on a timer by the Calm state of the Mood layer in Boss.controller.
    public void ConsiderEnrage()
    {
        UpdateAngerMetrics();
        if (!IsAwake || IsDefeated || PlayerIsDead || Time.time < nextEnrageDecisionTime)
            return;
        nextEnrageDecisionTime = Time.time + enrageDecisionInterval;

        // It won't abandon a meal it's in the middle of, or that it badly needs.
        if (animator.GetBool(AtFoodParam))
            return;
        if (HasFoodTarget && health != null && health.Fraction < starvingFocusFraction)
            return;

        // Is it worth it? What the enrage would gain against what it would cost.
        enrageValue = EstimateEnrageValue();
        enrageRequired = EstimateEnrageCost();
        if (enrageValue < enrageRequired)
        {
            if (angerScore >= enrageThreshold && !loggedEnrageDeclined)
            {
                loggedEnrageDeclined = true;
                Debug.Log($"Boss: angry but not worth enraging (value {enrageValue:F2} < needed {enrageRequired:F2}, " +
                    $"anger {angerScore:F2}, health {(health != null ? health.Fraction : 1f):P0}, player {FlatToPlayer().magnitude:F1}m away)");
            }
            return;
        }
        // The angrier it is the sooner it snaps, so the moment isn't predictable.
        if (Random.value > angerScore)
            return;

        loggedEnrageDeclined = false;
        Debug.Log($"Boss: enraging because {AngerReason()} (value {enrageValue:F2} >= needed {enrageRequired:F2}: " +
            $"no hits {frustrationMetric:F2}, taking hits {punishmentMetric:F2}, player nearly dead {finishMetric:F2})");
        animator.SetTrigger(StartEnrageParam);
    }

    // Anger, plus a bonus for a possible kill, scaled by how much of the enrage
    // would be left once it reaches the player. Time spent walking is wasted.
    float EstimateEnrageValue()
    {
        float reachTime = FlatToPlayer().magnitude / Mathf.Max(moveSpeed * enrageMoveMultiplier, 0.01f);
        float usable = enrageDuration > 0f ? Mathf.Clamp01(1f - reachTime / enrageDuration) : 0f;
        return (angerScore + finishMetric * killOpportunityBonus) * usable;
    }

    // The same health is a bigger price when the boss has less of it, so a
    // weaker boss needs a better reason.
    float EstimateEnrageCost()
    {
        if (health == null)
            return enrageThreshold;
        float cost = enrageHealthCostPerSecond * enrageDuration;
        return enrageThreshold + cost / Mathf.Max(health.CurrentHealth, 1f) * enrageCostAversion;
    }

    public void BeginEnrage()
    {
        IsEnraged = true;
        moodTime = 0f;
        baseColor = enrageColor;
        SetColor(baseColor);
    }

    public void TickEnrage()
    {
        if (IsDefeated)
            return;
        moodTime += Time.deltaTime;
        if (health != null)
        {
            float floor = health.MaxHealth * starvationFloor;
            if (health.CurrentHealth > floor)
                health.Starve(Mathf.Min(enrageHealthCostPerSecond * Time.deltaTime, health.CurrentHealth - floor));
        }
        if (moodTime >= enrageDuration)
            animator.SetTrigger(EnrageEndedParam);
    }

    public void EndEnrage()
    {
        IsEnraged = false;
        moodTime = 0f;
        baseColor = normalColor;
        SetColor(baseColor);
        // It has vented, so this anger doesn't carry into the next decision.
        frustrationSeconds = 0f;
        recentDamage = 0f;
        Debug.Log("Boss: enrage over, cooling down");
    }

    public void TickEnrageCooldown()
    {
        moodTime += Time.deltaTime;
        if (moodTime >= enrageCooldown)
            animator.SetTrigger(EnrageReadyParam);
    }

    // ----- Decisions -----

    void UpdateAngerMetrics()
    {
        frustrationMetric = Mathf.Clamp01(frustrationSeconds / frustrationFullSeconds);

        punishmentMetric = 0f;
        if (health != null)
            punishmentMetric = Mathf.Clamp01(recentDamage / (health.MaxHealth * punishmentFullFraction));

        finishMetric = 0f;
        if (playerHealth != null && !playerHealth.IsDead)
        {
            float playerFraction = playerHealth.CurrentHealth / playerHealth.MaxHealth;
            finishMetric = Mathf.InverseLerp(finishStartFraction, finishFullFraction, playerFraction);
        }

        // Any one metric at full can pass the threshold alone, and several
        // moderate ones add up to the same anger.
        angerScore = 1f - (1f - frustrationMetric * frustrationWeight)
            * (1f - punishmentMetric * punishmentWeight)
            * (1f - finishMetric * finishWeight);
    }

    string AngerReason()
    {
        float frustration = frustrationMetric * frustrationWeight;
        float punishment = punishmentMetric * punishmentWeight;
        float finish = finishMetric * finishWeight;
        if (finish >= frustration && finish >= punishment)
            return "the player is nearly dead";
        return punishment >= frustration ? "it's taking too many hits" : "it hasn't landed a hit in a while";
    }

    void OnDamaged(float amount)
    {
        recentDamage += amount;
    }

    // Picks the food worth going for, or null if the player is the better meal.
    FoodItem ChooseFood()
    {
        // Enraged, it only wants the player.
        if (IsEnraged)
            return null;

        float need = health != null ? 1f - health.Fraction : 0f;
        float caution = Mathf.Lerp(distanceCautionHealthy, distanceCautionStarving, need);

        FoodItem bestFood = null;
        float bestScore = -1f;
        IReadOnlyList<FoodItem> foods = FoodItem.Active;
        for (int i = 0; i < foods.Count; i++)
        {
            float score = MealScore(foodDeliciousness, FlatTo(foods[i].transform.position).magnitude, caution);
            if (foods[i] == targetFood)
                score *= targetStickiness;
            if (score > bestScore)
            {
                bestScore = score;
                bestFood = foods[i];
            }
        }

        if (bestFood == null || PlayerIsDead)
            return bestFood;

        float playerToFood = Vector3.Distance(player.position, bestFood.transform.position);
        if (playerToFood <= foodContestRadius)
            return null;
        if (playerToFood <= foodThreatRadius)
        {
            // The player is going for it: grab it if the boss can get there
            // first, or else attack to stop them. Starving makes it gamble more.
            float bossTime = FlatTo(bestFood.transform.position).magnitude / moveSpeed;
            float playerTime = playerToFood / Mathf.Max(playerSpeed, 0.01f);
            return bossTime <= playerTime * Mathf.Lerp(1f, starvingRaceMargin, need) ? bestFood : null;
        }

        float preyScore = MealScore(playerDeliciousness, FlatToPlayer().magnitude + preyChaseEffort, caution);
        if (targetFood == null)
            preyScore *= targetStickiness;
        return preyScore > bestScore ? null : bestFood;
    }

    // Tastier is better and further is worse. The hungrier the boss, the more
    // distance counts, so low health favours whichever meal is easiest to reach.
    static float MealScore(float deliciousness, float distance, float caution)
    {
        return deliciousness / (1f + distance * caution);
    }

    bool PlayerContests(FoodItem food)
    {
        return !PlayerIsDead && Vector3.Distance(player.position, food.transform.position) <= foodContestRadius;
    }

    void DropFoodTarget()
    {
        targetFood = null;
        nextDecisionTime = 0f;
        animator.SetBool(WantsFoodParam, false);
    }

    void RequestAttack()
    {
        // Never the same attack twice in a row, so the pattern stays readable.
        int next;
        do
            next = Random.Range(0, 3);
        while (next == lastAttackIndex);
        lastAttackIndex = next;
        animator.SetInteger(AttackIndexParam, next);
        animator.SetTrigger(StartAttackParam);
    }

    void Starve(float deltaTime)
    {
        if (health == null)
            return;
        float floor = health.MaxHealth * starvationFloor;
        if (health.CurrentHealth > floor)
            health.Starve(Mathf.Min(starvationPerSecond * deltaTime, health.CurrentHealth - floor));
    }

    // ----- Sword -----

    void CheckBladeHit(Attack attack)
    {
        if (bladeStart == null || bladeEnd == null)
            return;

        Vector3 start = bladeStart.position;
        Vector3 end = bladeEnd.position;
        if (!hitLanded)
        {
            for (int s = 1; s <= SweepSteps && !hitLanded; s++)
            {
                float k = s / (float)SweepSteps;
                if (BladeTouchesPlayer(Vector3.Lerp(lastBladeStart, start, k),
                        Vector3.Lerp(lastBladeEnd, end, k), attack.hitRadius))
                {
                    hitLanded = true;
                    frustrationSeconds = 0f;
                    if (playerHealth != null)
                        playerHealth.TakeDamage(attack.damage);
                }
            }
        }
        lastBladeStart = start;
        lastBladeEnd = end;
    }

    bool BladeTouchesPlayer(Vector3 start, Vector3 end, float radius)
    {
        Bounds target = playerCollider != null ? playerCollider.bounds : new Bounds(player.position, Vector3.one);
        for (int i = 0; i <= BladeSamples; i++)
        {
            if (target.SqrDistance(Vector3.Lerp(start, end, i / (float)BladeSamples)) <= radius * radius)
                return true;
        }
        return false;
    }

    void RecordBlade()
    {
        if (bladeStart == null || bladeEnd == null)
            return;
        lastBladeStart = bladeStart.position;
        lastBladeEnd = bladeEnd.position;
    }

    void SetPose(Vector3 euler)
    {
        // Lerping Euler angles, not quaternions, keeps each swing on its
        // intended arc. A quaternion slerp would take the shortest way round.
        if (swordPivot != null)
            swordPivot.localRotation = Quaternion.Euler(euler);
    }

    static float Smooth(float t) => t * t * (3f - 2f * t);
    static float EaseOut(float t) => 1f - (1f - t) * (1f - t);

    // ----- Movement -----

    void WalkToward(Vector3 target)
    {
        Vector3 direction = ChaseDirection(target);
        FaceDirection(direction);
        desiredMove = direction * (IsEnraged ? moveSpeed * enrageMoveMultiplier : moveSpeed);
    }

    // Steer toward the next corner of a NavMesh path to the target. Falls back
    // to walking straight at it when the boss or target is off the NavMesh.
    Vector3 ChaseDirection(Vector3 target)
    {
        // NavMeshPath doesn't survive a script reload during Play mode.
        if (path == null || corners == null)
        {
            path = new NavMeshPath();
            corners = new Vector3[0];
        }

        if (Time.time >= nextRepathTime)
        {
            nextRepathTime = Time.time + repathInterval;
            RecalculatePath(target);
        }

        while (pathCorner < corners.Length)
        {
            Vector3 toCorner = corners[pathCorner] - transform.position;
            toCorner.y = 0f;
            if (toCorner.sqrMagnitude > 0.25f)
                return toCorner.normalized;
            pathCorner++;
        }
        return FlatTo(target).normalized;
    }

    void RecalculatePath(Vector3 target)
    {
        // Corner 0 is the start point, so steering begins at corner 1.
        pathCorner = 1;
        if (!TryGetNavPositions(target, out Vector3 from, out Vector3 to) ||
            !NavMesh.CalculatePath(from, to, NavMesh.AllAreas, path))
        {
            path.ClearCorners();
        }
        // path.corners allocates a new array, so read it once per repath, not every frame.
        corners = path.corners;
    }

    bool HasClearLineToPlayer()
    {
        // A NavMesh raycast hits walls but not the player, so a block in
        // between stops the swing. Off the NavMesh, assume the line is clear.
        if (!TryGetNavPositions(player.position, out Vector3 from, out Vector3 to))
            return true;
        return !NavMesh.Raycast(from, to, out _, NavMesh.AllAreas);
    }

    bool TryGetNavPositions(Vector3 target, out Vector3 from, out Vector3 to)
    {
        from = to = Vector3.zero;
        Vector3 feet = transform.position;
        feet.y = controller.bounds.min.y;
        if (!NavMesh.SamplePosition(feet, out NavMeshHit bossHit, navMeshSearchRadius, NavMesh.AllAreas) ||
            !NavMesh.SamplePosition(target, out NavMeshHit targetHit, navMeshSearchRadius, NavMesh.AllAreas))
            return false;
        from = bossHit.position;
        to = targetHit.position;
        return true;
    }

    void FaceDirection(Vector3 direction)
    {
        direction.y = 0f;
        if (direction.sqrMagnitude < 0.001f)
            return;
        transform.rotation = Quaternion.Slerp(transform.rotation,
            Quaternion.LookRotation(direction), turnSpeed * Time.deltaTime);
    }

    Vector3 FlatToPlayer()
    {
        return FlatTo(player.position);
    }

    Vector3 FlatTo(Vector3 target)
    {
        Vector3 toTarget = target - transform.position;
        toTarget.y = 0f;
        return toTarget;
    }

    Vector3 PlayerCenter => playerCollider != null ? playerCollider.bounds.center : player.position;

    void SetColor(Color color)
    {
        foreach (Material material in bodyMaterials)
            material.color = color;
    }

    void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.white;
        Gizmos.DrawWireSphere(transform.position, attackRange);
        if (bladeStart != null && bladeEnd != null)
        {
            Gizmos.color = Color.red;
            Gizmos.DrawLine(bladeStart.position, bladeEnd.position);
        }
        if (path != null && path.corners.Length > 1)
        {
            Gizmos.color = Color.cyan;
            for (int i = 1; i < path.corners.Length; i++)
                Gizmos.DrawLine(path.corners[i - 1], path.corners[i]);
        }
    }
}
