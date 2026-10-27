using UnityEngine;

// Placeholder boss brain. Idle until the player enters the arena, then chases
// and picks one of three attacks when in range. Aware never returns to Idle.
[RequireComponent(typeof(CharacterController))]
public class BossAI : MonoBehaviour
{
    public enum BossState { Idle, Aware, AttackJab, AttackSlam, AttackLunge }

    [System.Serializable]
    public class Attack
    {
        [Tooltip("Telegraph time before the hit lands. The boss keeps turning toward the player.")]
        [Min(0f)] public float windup = 0.5f;
        [Tooltip("Time the hit is live. Lunge movement happens here.")]
        [Min(0.02f)] public float active = 0.15f;
        [Tooltip("Pause after the hit before chasing again.")]
        [Min(0f)] public float recovery = 0.6f;
        [Tooltip("Distance in front of the boss where the hit is centred.")]
        public float reach = 1.5f;
        [Min(0f)] public float hitRadius = 1f;
        [Min(0f)] public float damage = 10f;
        [Tooltip("Distance travelled forward during the active window. 0 stays in place.")]
        [Min(0f)] public float lungeDistance = 0f;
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
    public float attackRange = 2.5f;
    public float gravity = -25f;

    [Header("Attacks")]
    public Attack jab = new Attack
    {
        windup = 0.35f, active = 0.1f, recovery = 0.4f,
        reach = 1.4f, hitRadius = 0.9f, damage = 10f,
        telegraphColor = new Color(1f, 0.85f, 0.2f)
    };
    public Attack slam = new Attack
    {
        windup = 0.9f, active = 0.15f, recovery = 1f,
        reach = 1.2f, hitRadius = 1.8f, damage = 25f,
        telegraphColor = new Color(1f, 0.4f, 0.1f)
    };
    public Attack lunge = new Attack
    {
        windup = 0.6f, active = 0.3f, recovery = 0.8f,
        reach = 1f, hitRadius = 1f, damage = 15f, lungeDistance = 4f,
        telegraphColor = new Color(0.6f, 0.3f, 1f)
    };
    public Color hitColor = Color.red;

    [Header("Debug")]
    [SerializeField] private BossState state = BossState.Idle;
    public BossState State => state;

    private CharacterController controller;
    private Collider playerCollider;
    private PlayerHealth playerHealth;
    private Material bodyMaterial;
    private Color baseColor;
    private float stateTime;
    private bool hitLanded;
    private float verticalVelocity;
    private BossState lastAttack;

    void Awake()
    {
        controller = GetComponent<CharacterController>();
        Renderer body = GetComponentInChildren<Renderer>();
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
                FacePlayer(deltaTime);
                if (FlatToPlayer().magnitude <= attackRange)
                    ChangeState(PickAttack());
                else
                    horizontal = FlatToPlayer().normalized * moveSpeed;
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

    // Windup telegraphs while tracking the player, active commits to the hit,
    // recovery leaves an opening, then the boss resumes chasing.
    Vector3 UpdateAttack(Attack attack, float deltaTime)
    {
        if (stateTime < attack.windup)
        {
            FacePlayer(deltaTime);
            float t = attack.windup > 0f ? stateTime / attack.windup : 1f;
            SetColor(Color.Lerp(baseColor, attack.telegraphColor, t));
            return Vector3.zero;
        }

        if (stateTime < attack.windup + attack.active)
        {
            SetColor(hitColor);
            if (!hitLanded && PlayerInHitArea(attack))
            {
                hitLanded = true;
                if (playerHealth != null)
                    playerHealth.TakeDamage(attack.damage);
            }
            return transform.forward * (attack.lungeDistance / attack.active);
        }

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
        Debug.Log($"Boss: {next}");
    }

    BossState PickAttack()
    {
        // Never the same attack twice in a row, so the pattern stays readable.
        BossState next;
        do
            next = (BossState)Random.Range((int)BossState.AttackJab, (int)BossState.AttackLunge + 1);
        while (next == lastAttack);
        lastAttack = next;
        return next;
    }

    Attack CurrentAttack()
    {
        switch (state)
        {
            case BossState.AttackJab: return jab;
            case BossState.AttackSlam: return slam;
            default: return lunge;
        }
    }

    bool PlayerInHitArea(Attack attack)
    {
        Vector3 centre = transform.position + transform.forward * attack.reach;
        Vector3 closest = playerCollider != null ? playerCollider.bounds.ClosestPoint(centre) : player.position;
        return (closest - centre).sqrMagnitude <= attack.hitRadius * attack.hitRadius;
    }

    void FacePlayer(float deltaTime)
    {
        Vector3 toPlayer = FlatToPlayer();
        if (toPlayer.sqrMagnitude < 0.001f)
            return;
        transform.rotation = Quaternion.Slerp(transform.rotation,
            Quaternion.LookRotation(toPlayer), turnSpeed * deltaTime);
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
        DrawHitArea(jab);
        DrawHitArea(slam);
        DrawHitArea(lunge);
    }

    void DrawHitArea(Attack attack)
    {
        Gizmos.color = attack.telegraphColor;
        Gizmos.DrawWireSphere(transform.position + transform.forward * attack.reach, attack.hitRadius);
    }
}
