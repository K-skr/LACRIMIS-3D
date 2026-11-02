using UnityEngine;

// One bridge from confirmed gameplay events to the existing camera/timing services.
[RequireComponent(typeof(PlayerMovement), typeof(PlayerHealth), typeof(PlayerCombat))]
public sealed class PlayerImpactFeedback : MonoBehaviour
{
    [SerializeField] private CameraFeedback cameraFeedback;
    [SerializeField] private HitstopManager hitstop;
    [Header("Confirmed boss hit profiles")]
    [SerializeField] private CameraFeedback.Shake lightHit = CombatProfile(0.12f, 24f, 0.16f, 0.018f, 0.35f);
    [SerializeField] private CameraFeedback.Shake heavyBossHit = CombatProfile(0.35f, 19f, 0.28f, 0.045f, 1f);
    [SerializeField] private CameraFeedback.Shake criticalBossHit = CombatProfile(0.65f, 16f, 0.5f, 0.075f, 1.9f);
    [Header("Received damage")]
    [SerializeField] private CameraFeedback.Shake playerDamage = CombatProfile(0.3f, 20f, 0.25f, 0.025f, 0.8f);
    [SerializeField] private CameraFeedback.Shake powerfulDamage = CombatProfile(0.55f, 16f, 0.4f, 0.06f, 1.6f);
    [SerializeField, Min(0f)] private float powerfulDamageThreshold = 20f;
    [Header("Landing profiles and speed thresholds (m/s)")]
    [Tooltip("Below this impact speed, landing is soft and has no camera effect or hitstop.")]
    [SerializeField, Min(0f)] private float softLandingSpeed = 4f;
    [SerializeField] private CameraFeedback.Shake landing = LandingProfile(0.035f, 0.12f, 0.2f);
    [SerializeField] private CameraFeedback.Shake heavyLanding = LandingProfile(0.085f, 0.55f, 0.36f);
    [SerializeField, Min(0f)] private float heavyLandingSpeed = 12f;
    [SerializeField, Min(0f)] private float fullHeavyLandingSpeed = 25f;
    [Tooltip("Optional real-time freeze on a heavy landing. Zero disables it.")]
    [SerializeField, Range(0f, 0.05f)] private float heavyLandingHitstop = 0f;
    private PlayerMovement movement;
    private PlayerHealth health;
    private PlayerCombat combat;

    static CameraFeedback.Shake CombatProfile(float noise, float frequency, float duration, float distance, float angle)
    {
        var profile = new CameraFeedback.Shake(noise, frequency, duration);
        profile.positionImpulse = new Vector3(0f, 0f, -distance);
        profile.rotationImpulse = new Vector3(angle, angle * 0.15f, angle * 0.1f);
        profile.directionInfluence = 0.65f;
        profile.positionalAmplitude = distance * 0.08f;
        return profile;
    }
    static CameraFeedback.Shake LandingProfile(float depth, float angle, float duration)
    {
        var profile = new CameraFeedback.Shake(angle * 0.12f, 12f, duration);
        profile.positionImpulse = Vector3.down * depth;
        profile.rotationImpulse = Vector3.right * angle;
        profile.recoverySpeed = 3f;
        profile.secondaryMotion = 0.15f;
        return profile;
    }
    void Awake()
    {
        movement = GetComponent<PlayerMovement>(); health = GetComponent<PlayerHealth>();
        combat = GetComponent<PlayerCombat>();
    }
    void OnEnable()
    {
        movement.Landed += OnLanded; health.Damaged += OnDamaged;
        health.Died += OnDied; combat.ImpactConfirmed += OnHit;
    }
    void OnDisable()
    {
        movement.Landed -= OnLanded; health.Damaged -= OnDamaged;
        health.Died -= OnDied; combat.ImpactConfirmed -= OnHit;
        if (hitstop != null) hitstop.Cancel();
        if (cameraFeedback != null) cameraFeedback.Clear();
    }
    void OnHit(BossHealth target, HitstopManager.ImpactKind kind, Vector3 direction)
    {
        if (health.IsDead) return;
        Play(kind == HitstopManager.ImpactKind.Critical ? criticalBossHit :
            kind == HitstopManager.ImpactKind.Heavy ? heavyBossHit : lightHit, direction);
        if (hitstop != null) hitstop.ConfirmedHit(kind);
    }
    void OnDamaged(float amount) => Play(amount >= powerfulDamageThreshold ? powerfulDamage : playerDamage);
    void OnLanded(float fallSpeed)
    {
        if (health.IsDead || fallSpeed < softLandingSpeed) return;
        float heavyThreshold = Mathf.Max(softLandingSpeed + 0.01f, heavyLandingSpeed);
        bool heavy = fallSpeed >= heavyThreshold;
        float strength = heavy ? Mathf.Lerp(1f, 1.35f, Mathf.InverseLerp(heavyThreshold,
            Mathf.Max(heavyThreshold + 0.01f, fullHeavyLandingSpeed), fallSpeed)) :
            Mathf.Lerp(0.45f, 1f, Mathf.InverseLerp(softLandingSpeed, heavyThreshold, fallSpeed));
        var profile = heavy ? heavyLanding : landing;
        profile.positionImpulse *= strength; profile.rotationImpulse *= strength;
        profile.amplitude *= strength; profile.positionalAmplitude *= strength;
        Play(profile);
        if (heavy && heavyLandingHitstop > 0f && hitstop != null) hitstop.Request(heavyLandingHitstop);
    }
    void OnDied() { if (hitstop != null) hitstop.Cancel(); }
    void Play(CameraFeedback.Shake shake, Vector3 direction = default)
    { if (cameraFeedback != null) cameraFeedback.Play(shake, direction); }
    public void PlayPowerfulImpact() => Play(powerfulDamage);
    [ContextMenu("Test Feedback/Normal confirmed impact (Play Mode)")]
    public void TestLightImpact() { if (Application.isPlaying) OnHit(null, HitstopManager.ImpactKind.Normal, transform.right); }
    [ContextMenu("Test Feedback/Heavy boss impact (Play Mode)")]
    public void TestHeavyImpact() { if (Application.isPlaying) OnHit(null, HitstopManager.ImpactKind.Heavy, transform.right); }
    [ContextMenu("Test Feedback/Critical boss impact (Play Mode)")]
    public void TestCriticalImpact() { if (Application.isPlaying) OnHit(null, HitstopManager.ImpactKind.Critical, transform.right); }
    [ContextMenu("Test Feedback/Soft landing (Play Mode)")]
    public void TestSoftLanding() { if (Application.isPlaying) OnLanded(softLandingSpeed * 0.5f); }
    [ContextMenu("Test Feedback/Normal landing (Play Mode)")]
    public void TestNormalLanding() { if (Application.isPlaying) OnLanded((softLandingSpeed + heavyLandingSpeed) * 0.5f); }
    [ContextMenu("Test Feedback/Heavy landing (Play Mode)")]
    public void TestHeavyLanding() { if (Application.isPlaying) OnLanded(fullHeavyLandingSpeed); }
}
