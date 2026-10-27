using UnityEngine;
using UnityEngine.AI;

// Placeholder boss brain. Idle until the player enters the arena, then chases
// along the NavMesh and picks one of three sword swings when in range with a
// clear line to the player. Aware never returns to Idle.
[RequireComponent(typeof(CharacterController))]
public class BossAI : MonoBehaviour
{
    public enum BossState { Idle, Aware, AttackSlash, AttackOverhead, AttackRising }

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
    [SerializeField] private BossState state = BossState.Idle;
    public BossState State => state;

    // Blade samples per frame. Fast swings move far between frames, so the
    // check also sweeps from last frame's blade position to this one.
    private const int BladeSamples = 8;
    private const int SweepSteps = 4;

    private CharacterController controller;
    private Collider playerCollider;
    private PlayerHealth playerHealth;
    private Material bodyMaterial;
    private Color baseColor;
    private float stateTime;
    private bool hitLanded;
    private float verticalVelocity;
    private BossState lastAttack;
    private Vector3 lastBladeStart;
    private Vector3 lastBladeEnd;
    private NavMeshPath path;
    private int pathCorner;
    private float nextRepathTime;

    void Awake()
    {
        controller = GetComponent<CharacterController>();
        path = new NavMeshPath();
        Renderer body = GetComponent<Renderer>();
        if (body != null)
        {
            bodyMaterial = body.material;
            baseColor = bodyMaterial.color;
        }
        if (player != null)
        {
            playerCollider = player.GetComponent<Collider>();
            playerHealth = player.GetComponent<PlayerHealth>();
        }
        if (bladeStart == null || bladeEnd == null)
            Debug.LogWarning("BossAI: bladeStart/bladeEnd not set, so swings cannot hit.", this);
        SetPose(restPose);
    }

    void Update()
    {
        if (player == null)
            return;

        float deltaTime = Time.deltaTime;
        stateTime += deltaTime;
        Vector3 horizontal = Vector3.zero;

        switch (state)
        {
            case BossState.Idle:
                if (arena != null && arena.bounds.Contains(PlayerCenter))
                    ChangeState(BossState.Aware);
                break;

            case BossState.Aware:
                // Stand over a dead player instead of attacking forever.
                if (playerHealth != null && playerHealth.IsDead)
                    break;
                if (FlatToPlayer().magnitude <= attackRange && HasClearLineToPlayer())
                {
                    FacePlayer(deltaTime);
                    ChangeState(PickAttack());
                }
                else
                {
                    Vector3 direction = ChaseDirection();
                    FaceDirection(direction, deltaTime);
                    horizontal = direction * moveSpeed;
                }
                break;

            default:
                horizontal = UpdateAttack(CurrentAttack(), deltaTime);
                break;
        }

        if (controller.isGrounded && verticalVelocity <= 0f)
            verticalVelocity = -2f;
        else
            verticalVelocity += gravity * deltaTime;

        controller.Move((horizontal + Vector3.up * verticalVelocity) * deltaTime);
    }

    // Windup raises the sword while tracking the player, the swing is the only
    // part that can hit, and recovery lowers the sword before chasing resumes.
    Vector3 UpdateAttack(Attack attack, float deltaTime)
    {
        if (stateTime < attack.windup)
        {
            FacePlayer(deltaTime);
            float t = stateTime / attack.windup;
            SetPose(Vector3.Lerp(restPose, attack.windupPose, Smooth(t)));
            SetColor(Color.Lerp(baseColor, attack.telegraphColor, t));
            RecordBlade();
            return Vector3.zero;
        }

        if (stateTime < attack.windup + attack.active)
        {
            float t = (stateTime - attack.windup) / attack.active;
            SetPose(Vector3.Lerp(attack.windupPose, attack.strikePose, EaseOut(t)));
            SetColor(hitColor);
            CheckBladeHit(attack);
            bool roomToStep = FlatToPlayer().magnitude > minStepDistance;
            return roomToStep ? transform.forward * (attack.stepDistance / attack.active) : Vector3.zero;
        }

        float r = attack.recovery > 0f ? (stateTime - attack.windup - attack.active) / attack.recovery : 1f;
        SetPose(Vector3.Lerp(attack.strikePose, restPose, Smooth(r)));
        SetColor(baseColor);
        if (stateTime >= attack.Duration)
            ChangeState(BossState.Aware);
        return Vector3.zero;
    }

    void ChangeState(BossState next)
    {
        state = next;
        stateTime = 0f;
        hitLanded = false;
        SetColor(baseColor);
        if (next == BossState.Aware)
            SetPose(restPose);
        RecordBlade();
        Debug.Log($"Boss: {next}");
    }

    BossState PickAttack()
    {
        // Never the same attack twice in a row, so the pattern stays readable.
        BossState next;
        do
            next = (BossState)Random.Range((int)BossState.AttackSlash, (int)BossState.AttackRising + 1);
        while (next == lastAttack);
        lastAttack = next;
        return next;
    }

    Attack CurrentAttack()
    {
        switch (state)
        {
            case BossState.AttackSlash: return slash;
            case BossState.AttackOverhead: return overhead;
            default: return rising;
        }
    }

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

    // Steer toward the next corner of a NavMesh path to the player. Falls back
    // to walking straight at the player when either is off the NavMesh.
    Vector3 ChaseDirection()
    {
        if (Time.time >= nextRepathTime)
        {
            nextRepathTime = Time.time + repathInterval;
            RecalculatePath();
        }

        Vector3[] corners = path.corners;
        while (pathCorner < corners.Length)
        {
            Vector3 toCorner = corners[pathCorner] - transform.position;
            toCorner.y = 0f;
            if (toCorner.sqrMagnitude > 0.25f)
                return toCorner.normalized;
            pathCorner++;
        }
        return FlatToPlayer().normalized;
    }

    void RecalculatePath()
    {
        // Corner 0 is the start point, so steering begins at corner 1.
        pathCorner = 1;
        if (!TryGetNavPositions(out Vector3 from, out Vector3 to) ||
            !NavMesh.CalculatePath(from, to, NavMesh.AllAreas, path))
        {
            path.ClearCorners();
        }
    }

    bool HasClearLineToPlayer()
    {
        // A NavMesh raycast hits walls but not the player, so a block in
        // between stops the swing. Off the NavMesh, assume the line is clear.
        if (!TryGetNavPositions(out Vector3 from, out Vector3 to))
            return true;
        return !NavMesh.Raycast(from, to, out _, NavMesh.AllAreas);
    }

    bool TryGetNavPositions(out Vector3 from, out Vector3 to)
    {
        from = to = Vector3.zero;
        Vector3 feet = transform.position;
        feet.y = controller.bounds.min.y;
        if (!NavMesh.SamplePosition(feet, out NavMeshHit bossHit, navMeshSearchRadius, NavMesh.AllAreas) ||
            !NavMesh.SamplePosition(player.position, out NavMeshHit playerHit, navMeshSearchRadius, NavMesh.AllAreas))
            return false;
        from = bossHit.position;
        to = playerHit.position;
        return true;
    }

    void FacePlayer(float deltaTime)
    {
        FaceDirection(FlatToPlayer(), deltaTime);
    }

    void FaceDirection(Vector3 direction, float deltaTime)
    {
        direction.y = 0f;
        if (direction.sqrMagnitude < 0.001f)
            return;
        transform.rotation = Quaternion.Slerp(transform.rotation,
            Quaternion.LookRotation(direction), turnSpeed * deltaTime);
    }

    Vector3 FlatToPlayer()
    {
        Vector3 toPlayer = player.position - transform.position;
        toPlayer.y = 0f;
        return toPlayer;
    }

    Vector3 PlayerCenter => playerCollider != null ? playerCollider.bounds.center : player.position;

    void SetColor(Color color)
    {
        if (bodyMaterial != null)
            bodyMaterial.color = color;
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
