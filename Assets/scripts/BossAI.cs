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
    public enum AttackType { Slash, Overhead, Rising, Sweep }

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
        [Tooltip("Degrees the whole body spins during the swing, so the blade covers every side. 0 for a normal swing.")]
        [Min(0f)] public float spinDegrees = 0f;
        public Color telegraphColor = Color.yellow;

        [Header("Animation")]
        [Tooltip("State on the body's Animator that plays this attack. Leave empty for no animation.")]
        public string animationState;
        [Tooltip("Seconds into the clip where the attack starts playing.")]
        [Min(0f)] public float clipStart;
        [Tooltip("Seconds into the clip where the blow starts and ends. The clip is sped up or slowed down so these line up with the windup and active times above.")]
        [Min(0f)] public float strikeStart;
        [Min(0f)] public float strikeEnd;
        [Tooltip("Seconds into the clip where the recovery has finished.")]
        [Min(0f)] public float clipEnd;
        [Tooltip("Hits are checked along this line instead of the sword's, for a blow with something else, such as the free hand. Leave empty to use the sword.")]
        public Transform hitFrom;
        public Transform hitTo;

        public float Duration => windup + active + recovery;
    }

    [Header("References")]
    public Transform player;
    [Tooltip("The boss's territory. It only notices a player it can see inside this volume. Leave empty to notice them anywhere.")]
    public Collider arena;

    [Header("Chase")]
    public float moveSpeed = 3f;
    public float turnSpeed = 6f;
    [Tooltip("Distance at which the boss stops chasing and starts an attack.")]
    public float attackRange = 2.2f;
    [Tooltip("Closest the boss will step toward the player during a swing.")]
    public float minStepDistance = 1.4f;
    public float gravity = -25f;

    [Header("Vision")]
    [Tooltip("Total field of view in degrees. 310 leaves a 50 degree blind spot directly behind.")]
    [Range(0f, 360f)] public float visionAngle = 310f;
    [Tooltip("How far it can see the player from.")]
    [Min(0f)] public float visionRange = 20f;
    [Tooltip("Layers that block its line of sight, such as walls and blocks.")]
    public LayerMask visionBlockers = 1 << 6;
    [Tooltip("Height above its feet that it looks from.")]
    public float eyeHeight = 2.2f;

    [Header("Facing")]
    [Tooltip("The player must be within this many degrees of straight ahead before a front attack starts.")]
    [Range(0f, 180f)] public float attackFacingAngle = 30f;
    [Tooltip("Degrees per second the boss can track the player while winding up an attack.")]
    [Min(0f)] public float windupTurnRate = 200f;
    [Tooltip("Degrees per second it can still turn once a swing is committed. Low, so the swing can be dodged.")]
    [Min(0f)] public float swingTurnRate = 30f;
    [Tooltip("Degrees per second it turns to face a player on its flank. Faster than the player can circle at close range.")]
    [Min(0f)] public float repositionTurnRate = 270f;
    [Tooltip("Speed it backs off at while repositioning, if the player is hugging it. A wider circle is slower to run around.")]
    [Min(0f)] public float repositionBackoffSpeed = 1.5f;
    [Tooltip("How far past attack range the player can drift before the boss stops repositioning and chases instead.")]
    [Min(0f)] public float repositionLeash = 1f;
    [Tooltip("Seconds the player can stay on a flank before the boss answers with a sweep.")]
    [Min(0f)] public float flankSweepDelay = 0.5f;
    [Tooltip("Beyond this many degrees the player counts as behind, and the boss sweeps without waiting.")]
    [Range(0f, 180f)] public float behindAngle = 110f;
    [Tooltip("Seconds between sweeps, so it doesn't spin on every flank.")]
    [Min(0f)] public float sweepCooldown = 3f;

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
    [Tooltip("Below this health fraction food starts to outweigh the player, because only food heals it.")]
    [Range(0f, 1f)] public float hungryHealthFraction = 0.6f;
    [Tooltip("Extra appetite for food at the starvation floor. 8 makes food nine times as tempting as at full health.")]
    [Min(0f)] public float starvingFoodBonus = 8f;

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

    [Header("Attack Decisions")]
    [Tooltip("Score lost by the attack it just used, so it doesn't repeat itself.")]
    [Min(0f)] public float repeatPenalty = 0.45f;
    [Tooltip("Score lost by the attack it used before that.")]
    [Min(0f)] public float secondRepeatPenalty = 0.15f;
    [Tooltip("How much it favours attacks that hit recently and avoids ones the player dodged.")]
    [Min(0f)] public float memoryWeight = 0.4f;
    [Tooltip("Seconds for its memory of hits and misses to fade by about two thirds.")]
    [Min(0.1f)] public float memorySeconds = 20f;
    [Tooltip("Seconds after taking a hit during which it answers with fast attacks.")]
    [Min(0f)] public float retaliateWindow = 1.5f;

    [Header("Ground Slam")]
    [Tooltip("It only leaps at a player at least this far away. Closer, it uses its sword.")]
    [Min(0f)] public float slamMinRange = 4f;
    [Tooltip("The furthest it can leap.")]
    [Min(0f)] public float slamMaxRange = 10f;
    [Tooltip("Seconds after a slam before it can slam again, at the player or at food.")]
    [Min(0f)] public float slamCooldown = 10f;
    [Tooltip("Other attacks it must make between two slams at the player. Waived once twice the cooldown has passed, so a player who only runs still gets slammed.")]
    [Min(0)] public int slamAttacksBetween = 2;
    [Tooltip("How good a slam must look before it commits. Higher means fewer slams.")]
    [Min(0f)] public float slamScoreThreshold = 0.6f;
    [Tooltip("Seconds crouching with the sword raised, while the landing spot follows the target.")]
    [Min(0f)] public float slamWindup = 0.75f;
    [Tooltip("Seconds in the air.")]
    [Min(0.1f)] public float slamLeapTime = 0.6f;
    [Tooltip("Seconds stuck after landing. This is the window to punish it.")]
    [Min(0f)] public float slamRecovery = 1.3f;
    [Tooltip("Radius of the shockwave on landing.")]
    [Min(0f)] public float slamRadius = 3.5f;
    [Min(0f)] public float slamDamage = 28f;
    [Tooltip("A player whose feet are higher than this above the ground when it lands jumps clear of the shockwave.")]
    [Min(0f)] public float slamHitHeight = 0.8f;
    [Tooltip("How far short of the player it lands, so it doesn't land on them.")]
    [Min(0f)] public float slamLandOffset = 2f;
    public Vector3 slamWindupPose = new Vector3(-100f, -35f, 0f);
    public Vector3 slamStrikePose = new Vector3(75f, -40f, 0f);
    public Color slamColor = new Color(1f, 0.25f, 0.1f);
    [Tooltip("Material for the ring that marks where it will land. Leave empty to use Sprites/Default.")]
    public Material slamIndicatorMaterial;
    [Tooltip("State on the body's Animator that plays the slam.")]
    public string slamAnimationState = "Ground Slam";
    [Tooltip("Seconds into the slam clip where it starts playing, leaves the ground, lands, and has recovered. The clip is stretched to fit the windup, leap and recovery times.")]
    [Min(0f)] public float slamClipStart = 0.8f;
    [Min(0f)] public float slamClipTakeoff = 1.85f;
    [Min(0f)] public float slamClipLanding = 2.65f;
    [Min(0f)] public float slamClipEnd = 4.6f;

    [Header("Ground Slam: Food")]
    [Tooltip("Slams it may use to reach food in one fight.")]
    [Min(0)] public int maxFoodSlams = 2;
    [Tooltip("Food must be at least this far away to be worth leaping to.")]
    [Min(0f)] public float foodSlamMinDistance = 6f;
    [Tooltip("How good a leap to food must look before it commits. Lower than for the player, so it leaps to food readily.")]
    [Min(0f)] public float foodSlamScoreThreshold = 0.35f;

    [Header("Body")]
    [Tooltip("Renderers tinted for attack warnings, eating and enrage. Leave empty to tint this object's own renderer.")]
    public Renderer[] tintRenderers;

    [Header("Body Animation")]
    [Tooltip("Animator on the model that plays the boss's clips. This is separate from the FSM Animator on this object. Leave empty for no animation.")]
    public Animator bodyAnimator;
    [Tooltip("State that blends idle and walk by the Speed parameter.")]
    public string locomotionState = "Locomotion";
    public string deathState = "Death";
    [Tooltip("Seconds to blend from one clip to the next.")]
    [Min(0f)] public float crossFade = 0.15f;
    [Tooltip("Ground speed the walk clip was made for. Faster movement plays the walk faster, so the feet keep pace.")]
    [Min(0.01f)] public float walkClipSpeed = 0.4f;
    [Tooltip("Fastest the walk clip plays. Past this the feet slide rather than the legs blurring.")]
    [Min(1f)] public float maxWalkRate = 2.5f;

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
    [Tooltip("Spinning sweep that covers every side. Its answer to a player on its flank or behind it.")]
    public Attack sweep = new Attack
    {
        windup = 0.35f, active = 0.4f, recovery = 0.7f,
        windupPose = new Vector3(25f, 120f, 0f), strikePose = new Vector3(35f, 90f, 0f),
        hitRadius = 0.4f, damage = 12f, stepDistance = 0f, spinDegrees = 360f,
        telegraphColor = new Color(0.2f, 0.85f, 1f)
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
    [SerializeField] private string lastDecision;
    [SerializeField] private int foodSlamsUsed;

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
    private static readonly int PlayerOnFlankParam = Animator.StringToHash("PlayerOnFlank");
    private const int SweepAttackIndex = 3;
    private const int SlamAttackIndex = 4;
    private static readonly string[] AttackNames = { "Slash", "Overhead", "Rising", "Sweep", "Ground Slam" };
    private static readonly int StartEnrageParam = Animator.StringToHash("StartEnrage");
    private static readonly int EnrageEndedParam = Animator.StringToHash("EnrageEnded");
    private static readonly int EnrageReadyParam = Animator.StringToHash("EnrageReady");
    private static readonly int DiedParam = Animator.StringToHash("Died");
    // On the body's Animator.
    private static readonly int SpeedParam = Animator.StringToHash("Speed");
    private static readonly int WalkRateParam = Animator.StringToHash("WalkRate");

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
    private int lastAttack = -1;
    private int secondLastAttack = -1;
    private int currentAttack = -1;
    // Per attack, from -1 (keeps getting dodged) to 1 (keeps landing). Fades over time.
    private readonly float[] effectiveness = new float[5];
    private Vector3 lastPlayerPosition;
    private Vector3 playerVelocity;
    private float lastDamagedTime = -999f;
    private float nextSlamDecisionTime;
    private float nextSlamTime;
    private float lastSlamTime = -999f;
    private int attacksSinceSlam = 999;
    private bool slamAtFood;
    private FoodItem slamFood;
    private Vector3 slamLanding;
    private Vector3 slamVelocity;
    private bool slamLaunched;
    private bool slamLanded;
    private float slamLeapDuration;
    private float slamAirTime;
    private float slamRecoveryStart;
    private Transform slamIndicator;
    private LineRenderer slamOuterRing;
    private LineRenderer slamInnerRing;
    private CameraFeedback cameraFeedback;
    private const int RingSegments = 48;
    // The line hits are checked along for the current attack: the sword, or the attack's own.
    private Transform hitFrom;
    private Transform hitTo;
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
    private bool spinStarted;
    private float spinDirection = 1f;
    private float spunSoFar;
    private float nextSweepTime;
    private float flankSeconds;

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
        if (player != null)
            lastPlayerPosition = player.position;
        cameraFeedback = FindAnyObjectByType<CameraFeedback>();
        BuildSlamIndicator();
        SetPose(restPose);
    }

    void OnDestroy()
    {
        if (slamIndicator != null)
            Destroy(slamIndicator.gameObject);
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

        TrackPlayer(deltaTime);
        float fade = Mathf.Exp(-deltaTime / memorySeconds);
        for (int i = 0; i < effectiveness.Length; i++)
            effectiveness[i] *= fade;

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

        if (bodyAnimator != null)
        {
            Vector3 velocity = controller.velocity;
            velocity.y = 0f;
            float speed = velocity.magnitude;
            // 0 standing, 1 walking. Any real movement walks.
            bodyAnimator.SetFloat(SpeedParam, Mathf.Clamp01(speed / 0.5f), 0.15f, deltaTime);
            bodyAnimator.SetFloat(WalkRateParam, Mathf.Clamp(speed / walkClipSpeed, 1f, maxWalkRate));
        }
    }

    // ----- Body animation -----

    // Plays a clip on the model, starting this many seconds in, at this speed.
    void PlayBody(string state, float clipTime, float speed)
    {
        if (bodyAnimator == null || string.IsNullOrEmpty(state))
            return;
        bodyAnimator.speed = Mathf.Max(0f, speed);
        bodyAnimator.CrossFadeInFixedTime(state, crossFade, 0, clipTime);
    }

    // Speed that plays a stretch of clip in the given number of seconds.
    void SetBodySpeed(float clipSeconds, float realSeconds)
    {
        if (bodyAnimator != null && realSeconds > 0.0001f)
            bodyAnimator.speed = Mathf.Max(0f, clipSeconds / realSeconds);
    }

    void PlayLocomotion()
    {
        if (bodyAnimator == null)
            return;
        bodyAnimator.speed = 1f;
        AnimatorStateInfo info = bodyAnimator.GetCurrentAnimatorStateInfo(0);
        if (!info.IsName(locomotionState) || bodyAnimator.IsInTransition(0))
            bodyAnimator.CrossFadeInFixedTime(locomotionState, crossFade * 2f, 0);
    }

    void Defeat()
    {
        IsDefeated = true;
        IsEnraged = false;
        HideSlamIndicator();
        animator.SetTrigger(DiedParam);
        baseColor = new Color(0.2f, 0.2f, 0.2f);
        SetColor(baseColor);
        SetPose(restPose);
        controller.enabled = false;
        if (bodyAnimator != null)
        {
            bodyAnimator.speed = 1f;
            bodyAnimator.CrossFadeInFixedTime(deathState, crossFade, 0);
        }
        else
        {
            // No death animation: tip the body over instead.
            transform.rotation = Quaternion.Euler(90f, transform.eulerAngles.y, 0f);
        }
        Debug.Log("Boss: defeated");
    }

    // ----- Called by the Animator state behaviours -----

    public void BeginState(string stateName)
    {
        stateTime = 0f;
        hitLanded = false;
        nextRepathTime = 0f;
        spinStarted = false;
        spunSoFar = 0f;
        SetColor(baseColor);
        hitFrom = bladeStart;
        hitTo = bladeEnd;
        RecordBlade();
        // Attacks and the slam start their own clips on their first tick.
        if (!stateName.StartsWith("Attack") && stateName != "Dead")
            PlayLocomotion();
        Debug.Log($"Boss: {stateName}");
    }

    // Called by the Idle state. It wakes when it sees the player, or when hit.
    public void CheckForPlayerInArena()
    {
        if (player != null && (arena == null || arena.bounds.Contains(PlayerCenter)) && CanSeePlayer())
            Wake("it saw the player");
    }

    // Inside its field of view, within range, and not behind a wall.
    public bool CanSeePlayer()
    {
        if (player == null)
            return false;
        Vector3 eye = transform.position;
        eye.y = controller.bounds.min.y + eyeHeight;
        Vector3 toPlayer = PlayerCenter - eye;
        if (toPlayer.magnitude > visionRange)
            return false;
        if (Mathf.Abs(SignedAngleToPlayer()) > visionAngle * 0.5f)
            return false;
        return !Physics.Linecast(eye, PlayerCenter, visionBlockers, QueryTriggerInteraction.Ignore);
    }

    void Wake(string reason)
    {
        if (IsAwake)
            return;
        IsAwake = true;
        animator.SetBool(PlayerInArenaParam, true);
        Debug.Log($"Boss: woke up because {reason}");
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
            {
                nextRepathTime = 0f;
                if (choice != null && targetFood == null && health != null)
                    Debug.Log($"Boss: going for food ({health.Fraction:P0} health, appetite x{FoodAppetite():F1}, " +
                        $"{FlatTo(choice.transform.position).magnitude:F1}m away)");
            }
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
            // Front attacks only start with the player in front. Otherwise the
            // Reposition state turns to face them, or sweeps if they keep flanking.
            if (Mathf.Abs(SignedAngleToPlayer()) <= attackFacingAngle)
                RequestAttack();
            else
                animator.SetBool(PlayerOnFlankParam, true);
        }
        else if (!TrySlamAtPlayer())
        {
            WalkToward(player.position);
        }
    }

    // Called each frame by the Reposition state while the player is on a flank.
    public void TickReposition()
    {
        stateTime += Time.deltaTime;
        frustrationSeconds += Time.deltaTime;

        float distance = FlatToPlayer().magnitude;
        float angle = SignedAngleToPlayer();
        // Gone, or back in front: let Aware chase or attack as usual. The leash
        // keeps it here when the player drifts just past attack range while circling.
        if (PlayerIsDead || distance > attackRange + repositionLeash || !HasClearLineToPlayer() ||
            Mathf.Abs(angle) <= attackFacingAngle)
        {
            animator.SetBool(PlayerOnFlankParam, false);
            return;
        }

        // Flank time builds up until it attacks, so stepping in and out of
        // the flank can't keep resetting it.
        flankSeconds += Time.deltaTime;
        bool flankHeld = flankSeconds >= flankSweepDelay || Mathf.Abs(angle) >= behindAngle;
        if (flankHeld && distance <= attackRange && Time.time >= nextSweepTime)
        {
            nextSweepTime = Time.time + sweepCooldown;
            BeginAttack(SweepAttackIndex, Mathf.Abs(angle) >= behindAngle
                ? "the player got behind it" : "the player stayed on its flank");
            return;
        }

        TurnToward(FlatToPlayer(), repositionTurnRate);
        // Back off only when the player is hugging it, so circling takes longer.
        if (distance < minStepDistance + 0.25f)
            desiredMove = -FlatToPlayer().normalized * repositionBackoffSpeed;
        else if (distance > attackRange)
            desiredMove = FlatToPlayer().normalized * moveSpeed;
    }

    public void SeekFood()
    {
        if (!HasFoodTarget)
            return;
        if (FlatTo(targetFood.transform.position).magnitude <= eatDistance)
            animator.SetBool(AtFoodParam, true);
        else if (!TrySlamToFood())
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
            case AttackType.Sweep: return sweep;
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
        if (previousTime == 0f)
        {
            animator.SetBool(PlayerOnFlankParam, false);
            flankSeconds = 0f;
            if (attack.hitFrom != null && attack.hitTo != null)
            {
                hitFrom = attack.hitFrom;
                hitTo = attack.hitTo;
                RecordBlade();
            }
            // The clip is stretched to fit each phase, so the blow lands in the active window.
            PlayBody(attack.animationState, attack.clipStart, 0f);
            SetBodySpeed(attack.strikeStart - attack.clipStart, attack.windup / speed);
        }
        else if (previousTime < attack.windup && stateTime >= attack.windup)
            SetBodySpeed(attack.strikeEnd - attack.strikeStart, attack.active / speed);
        else if (previousTime < attack.windup + attack.active && stateTime >= attack.windup + attack.active)
            SetBodySpeed(attack.clipEnd - attack.strikeEnd, attack.recovery / speed);

        if (stateTime < attack.windup)
        {
            // Tracks the player, but only so fast, so circling during the windup can still work.
            TurnToward(FlatToPlayer(), windupTurnRate);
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
            if (attack.spinDegrees > 0f)
                Spin(attack, EaseOut(t));
            else
                TurnToward(FlatToPlayer(), swingTurnRate);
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
            if (attack.spinDegrees > 0f)
                Spin(attack, 1f);
            CheckBladeHit(attack);
        }

        float r =attack.recovery > 0f ? (stateTime - attack.windup - attack.active) / attack.recovery : 1f;
        SetPose(Vector3.Lerp(attack.strikePose, restPose, Smooth(r)));
        SetColor(baseColor);
        if (stateTime >= attack.Duration)
        {
            if (!hitLanded)
                frustrationSeconds += missFrustrationSeconds;
            RecordOutcome(currentAttack, hitLanded);
            animator.SetTrigger(AttackFinishedParam);
        }
    }

    // Turns the whole body through the sweep. The sword is held out to the right,
    // so spin whichever way reaches the player first; the full turn covers every side.
    void Spin(Attack attack, float progress)
    {
        if (!spinStarted)
        {
            spinStarted = true;
            spunSoFar = 0f;
            spinDirection = Mathf.DeltaAngle(90f, SignedAngleToPlayer()) < 0f ? -1f : 1f;
        }
        float target = attack.spinDegrees * progress * spinDirection;
        transform.Rotate(0f, target - spunSoFar, 0f);
        spunSoFar = target;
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
        lastDamagedTime = Time.time;
        // A hit from the blind spot gives the player away.
        Wake("it was attacked");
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
            float score = MealScore(foodDeliciousness * FoodAppetite(), FlatTo(foods[i].transform.position).magnitude, caution);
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
            float bossDistance = FlatTo(bestFood.transform.position).magnitude;
            float bossTime = bossDistance / moveSpeed;
            // A leap gets it there far faster than walking, if it has one left.
            if (FoodLeapAvailable && bossDistance >= foodSlamMinDistance)
                bossTime = Mathf.Min(bossTime, slamWindup + slamLeapTime *
                    Mathf.Sqrt(Mathf.Max(1f, bossDistance / Mathf.Max(slamMaxRange, 0.1f))));
            float playerTime = playerToFood / Mathf.Max(playerSpeed, 0.01f);
            return bossTime <= playerTime * Mathf.Lerp(1f, starvingRaceMargin, need) ? bestFood : null;
        }

        float preyScore = MealScore(playerDeliciousness, FlatToPlayer().magnitude + preyChaseEffort, caution);
        if (targetFood == null)
            preyScore *= targetStickiness;
        return preyScore > bestScore ? null : bestFood;
    }

    // Fighting the player can't heal it and food can, so below hungryHealthFraction
    // food grows more tempting, up to (1 + starvingFoodBonus) times at the starvation floor.
    float FoodAppetite()
    {
        if (health == null)
            return 1f;
        return 1f + starvingFoodBonus * Mathf.InverseLerp(hungryHealthFraction, starvationFloor, health.Fraction);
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

    // ----- Attack choice -----

    // Picks the front attack that suits what the player is doing, instead of at
    // random. Each attack scores points for the situations it is good in:
    //   Slash    - fast and wide: catches a strafing player, answers a hit quickly,
    //              and finishes off a weak player before they can heal.
    //   Overhead - slow and heavy: only worth it against a player standing still
    //              at the end of its reach, or when enraged makes the windup quick.
    //   Rising   - upswing from low: punishes a player hugging its legs.
    // Then memory: attacks that keep landing score more, ones the player keeps
    // dodging score less, and the last two attacks it used lose points.
    void RequestAttack()
    {
        Vector3 toPlayer = FlatToPlayer();
        float distance = toPlayer.magnitude;
        Vector3 direction = distance > 0.001f ? toPlayer / distance : transform.forward;
        float speed = Mathf.Max(playerSpeed, 0.01f);
        float strafing = Mathf.Clamp01(Mathf.Abs(Vector3.Cross(direction, playerVelocity).y) / speed);
        float still = 1f - Mathf.Clamp01(playerVelocity.magnitude / speed);
        float hugging = Mathf.InverseLerp(attackRange, minStepDistance, distance);
        float reach = 1f - hugging;
        float playerWeak = PlayerHealthFraction < 1f ? 1f - PlayerHealthFraction : 0f;
        float retaliate = Time.time - lastDamagedTime <= retaliateWindow ? 1f : 0f;

        float[] scores = new float[3];
        scores[0] = 0.5f + 0.5f * strafing + 0.4f * retaliate + 0.3f * playerWeak;
        scores[1] = 0.3f + 0.7f * still + 0.3f * reach + (IsEnraged ? 0.3f : 0f) - 0.4f * strafing;
        scores[2] = 0.4f + 0.7f * hugging + 0.2f * retaliate;

        int best = 0;
        for (int i = 0; i < scores.Length; i++)
        {
            scores[i] += memoryWeight * effectiveness[i];
            if (i == lastAttack)
                scores[i] -= repeatPenalty;
            else if (i == secondLastAttack)
                scores[i] -= secondRepeatPenalty;
            if (scores[i] > scores[best])
                best = i;
        }

        BeginAttack(best, $"{FrontReason(best, strafing, still, hugging, retaliate, playerWeak)} " +
            $"(Slash {scores[0]:F2}, Overhead {scores[1]:F2}, Rising {scores[2]:F2})");
    }

    string FrontReason(int attack, float strafing, float still, float hugging, float retaliate, float playerWeak)
    {
        switch (attack)
        {
            case 0:
                if (retaliate > 0f) return "it was just hit and answers fast";
                if (strafing >= 0.5f) return "the player is strafing";
                if (playerWeak >= 0.5f) return "the player is weak";
                return "it is the safest quick option";
            case 1:
                if (still >= 0.5f) return "the player is standing still";
                if (IsEnraged) return "enrage makes the heavy windup quick";
                return "the player is at the end of its reach";
            default:
                if (hugging >= 0.5f) return "the player is hugging it";
                return "the other attacks were used or dodged";
        }
    }

    void BeginAttack(int index, string reason)
    {
        if (index != SlamAttackIndex)
            attacksSinceSlam++;
        secondLastAttack = lastAttack;
        lastAttack = index;
        currentAttack = index;
        lastDecision = $"{AttackNames[index]}: {reason}";
        Debug.Log($"Boss: chose {AttackNames[index]} because {reason}");
        animator.SetInteger(AttackIndexParam, index);
        animator.SetTrigger(StartAttackParam);
    }

    void RecordOutcome(int index, bool hit)
    {
        if (index < 0 || index >= effectiveness.Length)
            return;
        effectiveness[index] = Mathf.Clamp(effectiveness[index] + (hit ? 0.5f : -0.5f), -1f, 1f);
    }

    float PlayerHealthFraction => playerHealth != null && playerHealth.MaxHealth > 0f
        ? playerHealth.CurrentHealth / playerHealth.MaxHealth : 1f;

    // Smoothed player velocity, so it can tell strafing, retreating and standing still.
    void TrackPlayer(float deltaTime)
    {
        if (player == null || deltaTime <= 0f)
            return;
        Vector3 velocity = (player.position - lastPlayerPosition) / deltaTime;
        velocity.y = 0f;
        lastPlayerPosition = player.position;
        // A teleport or respawn isn't movement.
        if (velocity.sqrMagnitude > 2500f)
            velocity = Vector3.zero;
        playerVelocity = Vector3.Lerp(playerVelocity, velocity, 1f - Mathf.Exp(-deltaTime * 8f));
    }

    // ----- Ground slam -----

    // Cooldown first, so it can never chain slams. Slams at the player also need
    // a few other attacks in between, unless the player has done nothing but run.
    bool SlamReady(bool atPlayer)
    {
        if (Time.time < nextSlamTime)
            return false;
        if (atPlayer && attacksSinceSlam < slamAttacksBetween && Time.time < lastSlamTime + slamCooldown * 2f)
            return false;
        return true;
    }

    // Leaps at a player who keeps out of sword range. It likes the slam more the
    // more the player is running away, the longer it has gone without landing a
    // hit, the further away they are, and the weaker they are.
    bool TrySlamAtPlayer()
    {
        if (Time.time < nextSlamDecisionTime || PlayerIsDead || !SlamReady(true))
            return false;
        nextSlamDecisionTime = Time.time + decisionInterval;

        Vector3 toPlayer = FlatToPlayer();
        float distance = toPlayer.magnitude;
        if (distance < slamMinRange || distance > slamMaxRange || !HasClearLineToPlayer())
            return false;

        float speed = Mathf.Max(playerSpeed, 0.01f);
        float retreating = Mathf.Clamp01(Vector3.Dot(playerVelocity, toPlayer / distance) / speed);
        float frustration = Mathf.Clamp01(frustrationSeconds / frustrationFullSeconds);
        float far = Mathf.InverseLerp(slamMinRange, slamMaxRange, distance);
        float playerWeak = 1f - PlayerHealthFraction;
        float score = 0.2f + 0.6f * retreating + 0.5f * frustration + 0.3f * far + 0.3f * playerWeak
            + (IsEnraged ? 0.2f : 0f) + memoryWeight * effectiveness[SlamAttackIndex];
        if (score < slamScoreThreshold)
            return false;

        string reason = retreating >= 0.5f ? "the player is running away"
            : frustration >= 0.5f ? "it hasn't landed a hit in a while"
            : "the player is keeping their distance";
        StartSlam(null, $"{reason} (score {score:F2}, {distance:F1}m away)");
        return true;
    }

    bool FoodLeapAvailable => foodSlamsUsed < maxFoodSlams && Time.time >= nextSlamTime;

    // Leaps to food that is far away, when it is hungry enough or would lose a
    // race for it on foot. Limited to a few times a fight.
    bool TrySlamToFood()
    {
        if (foodSlamsUsed >= maxFoodSlams || Time.time < nextSlamDecisionTime || !SlamReady(false))
            return false;
        nextSlamDecisionTime = Time.time + decisionInterval;

        Vector3 foodPosition = targetFood.transform.position;
        float distance = FlatTo(foodPosition).magnitude;
        // No upper limit: it lands right on the fruit wherever it is.
        if (distance < foodSlamMinDistance)
            return false;

        float need = health != null ? 1f - health.Fraction : 0f;
        float far = Mathf.InverseLerp(foodSlamMinDistance, slamMaxRange, distance);
        bool losingRace = false;
        if (!PlayerIsDead)
        {
            float playerToFood = Vector3.Distance(player.position, foodPosition);
            float bossTime = distance / Mathf.Max(moveSpeed, 0.01f);
            float playerTime = playerToFood / Mathf.Max(playerSpeed, 0.01f);
            losingRace = playerToFood <= foodThreatRadius && bossTime > playerTime * 0.8f;
        }
        float score = 0.8f * need + 0.3f * far + (losingRace ? 0.6f : 0f);
        if (score < foodSlamScoreThreshold)
            return false;

        string reason = losingRace ? "the player would reach the food first" : "it is hungry and the food is far";
        StartSlam(targetFood, $"{reason} (score {score:F2}, food slam {foodSlamsUsed + 1}/{maxFoodSlams})");
        return true;
    }

    void StartSlam(FoodItem food, string reason)
    {
        slamAtFood = food != null;
        slamFood = food;
        if (slamAtFood)
            foodSlamsUsed++;
        lastSlamTime = Time.time;
        nextSlamTime = Time.time + slamCooldown;
        attacksSinceSlam = 0;
        BeginAttack(SlamAttackIndex, (slamAtFood ? "leap to food: " : "") + reason);
    }

    // Crouch while the ring marks the landing spot, leap, then a shockwave on
    // landing that a jump can clear. Stuck in the ground for a moment afterwards.
    public void TickSlam()
    {
        float speed = IsEnraged ? enrageAttackMultiplier : 1f;
        float previousTime = stateTime;
        stateTime += Time.deltaTime * speed;
        if (previousTime == 0f)
        {
            animator.SetBool(PlayerOnFlankParam, false);
            flankSeconds = 0f;
            slamLaunched = false;
            slamLanded = false;
            slamLanding = SlamLandingSpot();
            PlayBody(slamAnimationState, slamClipStart, 0f);
            SetBodySpeed(slamClipTakeoff - slamClipStart, slamWindup / speed);
        }

        if (stateTime < slamWindup)
        {
            slamLanding = SlamLandingSpot();
            TurnToward(FlatTo(slamLanding), windupTurnRate);
            float t = stateTime / slamWindup;
            SetPose(Vector3.Lerp(restPose, slamWindupPose, Smooth(t)));
            SetColor(Color.Lerp(baseColor, slamColor, t));
            ShowSlamIndicator(slamLanding, t * 0.5f, t);
            return;
        }

        if (!slamLaunched)
        {
            // The landing spot locks here, so moving after the jump dodges it.
            slamLaunched = true;
            slamAirTime = 0f;
            Vector3 flat = slamLanding - transform.position;
            flat.y = 0f;
            // Leaps past its normal range (only ever to food) take longer and arc
            // higher, so it doesn't shoot across the arena.
            float stretch = Mathf.Sqrt(Mathf.Max(1f, flat.magnitude / Mathf.Max(slamMaxRange, 0.1f)));
            slamLeapDuration = slamLeapTime * stretch / speed;
            slamVelocity = flat / slamLeapDuration;
            verticalVelocity = -gravity * slamLeapDuration * 0.5f;
            SetBodySpeed(slamClipLanding - slamClipTakeoff, slamLeapDuration);
        }

        if (!slamLanded)
        {
            slamAirTime += Time.deltaTime;
            float t = Mathf.Clamp01(slamAirTime / slamLeapDuration);
            desiredMove = slamVelocity;
            FaceDirection(slamVelocity);
            SetPose(Vector3.Lerp(slamWindupPose, slamStrikePose, t * t));
            SetColor(hitColor);
            ShowSlamIndicator(slamLanding, 0.5f + 0.5f * t, 1f);
            bool down = slamAirTime >= slamLeapDuration &&
                (controller.isGrounded || slamAirTime >= slamLeapDuration + 0.4f);
            if (!down)
                return;
            slamLanded = true;
            slamRecoveryStart = stateTime;
            SetBodySpeed(slamClipEnd - slamClipLanding, slamRecovery / speed);
            SlamImpact();
            return;
        }

        float r = slamRecovery > 0f ? (stateTime - slamRecoveryStart) / slamRecovery : 1f;
        // The sword stays buried for the first half, then comes back up.
        SetPose(Vector3.Lerp(slamStrikePose, restPose, Smooth(Mathf.InverseLerp(0.5f, 1f, r))));
        SetColor(baseColor);
        FadeSlamIndicator(1f - Mathf.Clamp01(r * 3f));
        if (r >= 1f)
        {
            HideSlamIndicator();
            if (!slamAtFood)
            {
                if (!hitLanded)
                    frustrationSeconds += missFrustrationSeconds;
                RecordOutcome(SlamAttackIndex, hitLanded);
            }
            animator.SetTrigger(AttackFinishedParam);
        }
    }

    public void EndSlam()
    {
        HideSlamIndicator();
    }

    Vector3 SlamLandingSpot()
    {
        if (slamAtFood)
        {
            // Straight onto the fruit, however far.
            if (slamFood == null || !slamFood.isActiveAndEnabled)
                return slamLanding;
            Vector3 food = slamFood.transform.position;
            Vector3 onFood = new Vector3(food.x, transform.position.y, food.z);
            if (NavMesh.SamplePosition(food, out NavMeshHit foodHit, navMeshSearchRadius, NavMesh.AllAreas))
                onFood = new Vector3(foodHit.position.x, transform.position.y, foodHit.position.z);
            return onFood;
        }

        Vector3 target = player.position;
        float shortBy = slamLandOffset;
        Vector3 flat = FlatTo(target);
        float distance = Mathf.Min(Mathf.Max(flat.magnitude - shortBy, 0f), slamMaxRange);
        Vector3 landing = transform.position + (flat.sqrMagnitude > 0.001f ? flat.normalized : transform.forward) * distance;
        // Stay on the NavMesh, and stop at any wall in the way.
        if (TryGetNavPositions(landing, out Vector3 from, out Vector3 to))
        {
            landing = NavMesh.Raycast(from, to, out NavMeshHit hit, NavMesh.AllAreas) ? hit.position : to;
            landing.y = transform.position.y;
        }
        return landing;
    }

    void SlamImpact()
    {
        float feet = playerCollider != null ? playerCollider.bounds.min.y : player.position.y;
        float ground = controller.bounds.min.y;
        float distance = FlatToPlayer().magnitude;
        bool hit = !PlayerIsDead && distance <= slamRadius && feet - ground <= slamHitHeight;
        if (hit)
        {
            hitLanded = true;
            frustrationSeconds = 0f;
            if (playerHealth != null)
                playerHealth.TakeDamage(slamDamage);
        }
        if (cameraFeedback != null)
        {
            float strength = Mathf.Clamp01(1f - distance / (slamRadius * 4f));
            if (strength > 0f)
                cameraFeedback.Play(new CameraFeedback.Shake(0.5f * strength, 16f, 0.35f));
        }
        ShowSlamIndicator(slamLanding, 1f, 1f);
        Debug.Log(hit ? $"Boss: ground slam hit the player for {slamDamage}"
            : $"Boss: ground slam missed ({distance:F1}m away, {feet - ground:F1}m up)");
    }

    // ----- Slam telegraph: a fixed outer ring, and an inner ring that grows to
    // meet it at the moment of impact. -----

    void BuildSlamIndicator()
    {
        Material material = slamIndicatorMaterial;
        if (material == null)
        {
            Shader shader = Shader.Find("Sprites/Default");
            if (shader == null)
            {
                Debug.LogWarning("BossAI: no slam indicator material, so the slam has no ground marker.", this);
                return;
            }
            material = new Material(shader);
        }
        slamIndicator = new GameObject("Slam Telegraph").transform;
        slamOuterRing = MakeRing("Outer", material, 0.12f);
        slamInnerRing = MakeRing("Inner", material, 0.2f);
        slamIndicator.gameObject.SetActive(false);
    }

    LineRenderer MakeRing(string name, Material material, float width)
    {
        GameObject ring = new GameObject(name);
        ring.transform.SetParent(slamIndicator, false);
        LineRenderer line = ring.AddComponent<LineRenderer>();
        line.useWorldSpace = false;
        line.loop = true;
        line.positionCount = RingSegments;
        line.widthMultiplier = width;
        line.sharedMaterial = material;
        line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        line.receiveShadows = false;
        return line;
    }

    static void SetRing(LineRenderer line, float radius, Color color)
    {
        for (int i = 0; i < RingSegments; i++)
        {
            float a = i / (float)RingSegments * Mathf.PI * 2f;
            line.SetPosition(i, new Vector3(Mathf.Cos(a) * radius, 0f, Mathf.Sin(a) * radius));
        }
        line.startColor = line.endColor = color;
    }

    void ShowSlamIndicator(Vector3 landing, float progress, float alpha)
    {
        if (slamIndicator == null)
            return;
        slamIndicator.gameObject.SetActive(true);
        Vector3 position = landing;
        position.y = controller.bounds.min.y;
        if (Physics.Raycast(landing + Vector3.up * 3f, Vector3.down, out RaycastHit hit, 8f,
                visionBlockers, QueryTriggerInteraction.Ignore))
            position.y = hit.point.y;
        slamIndicator.position = position + Vector3.up * 0.05f;
        Color color = slamColor;
        color.a = Mathf.Lerp(0.25f, 0.9f, alpha);
        SetRing(slamOuterRing, slamRadius, color);
        SetRing(slamInnerRing, slamRadius * Mathf.Clamp01(progress), color);
    }

    void FadeSlamIndicator(float alpha)
    {
        if (slamIndicator == null || !slamIndicator.gameObject.activeSelf)
            return;
        Color color = slamColor;
        color.a = 0.9f * alpha;
        slamOuterRing.startColor = slamOuterRing.endColor = color;
        slamInnerRing.startColor = slamInnerRing.endColor = color;
    }

    void HideSlamIndicator()
    {
        if (slamIndicator != null)
            slamIndicator.gameObject.SetActive(false);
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
        if (hitFrom == null || hitTo == null)
            return;

        Vector3 start = hitFrom.position;
        Vector3 end = hitTo.position;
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
        if (hitFrom == null || hitTo == null)
            return;
        lastBladeStart = hitFrom.position;
        lastBladeEnd = hitTo.position;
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

    // Turn toward a direction at no more than the given degrees per second.
    void TurnToward(Vector3 direction, float degreesPerSecond)
    {
        direction.y = 0f;
        if (direction.sqrMagnitude < 0.001f)
            return;
        transform.rotation = Quaternion.RotateTowards(transform.rotation,
            Quaternion.LookRotation(direction), degreesPerSecond * Time.deltaTime);
    }

    // Positive when the player is to the boss's right, negative to its left.
    float SignedAngleToPlayer()
    {
        return Vector3.SignedAngle(transform.forward, FlatToPlayer(), Vector3.up);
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
        // The edges of the blind spot behind it.
        Gizmos.color = Color.yellow;
        float half = visionAngle * 0.5f;
        Gizmos.DrawLine(transform.position, transform.position + Quaternion.Euler(0f, half, 0f) * transform.forward * visionRange);
        Gizmos.DrawLine(transform.position, transform.position + Quaternion.Euler(0f, -half, 0f) * transform.forward * visionRange);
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
