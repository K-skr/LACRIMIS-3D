using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// Health bar, damage flash and death screen for the player.
public class PlayerHUD : MonoBehaviour
{
    [Header("References")]
    public PlayerHealth playerHealth;
    [Tooltip("Bar that snaps to current health. Its width is driven by anchorMax.x.")]
    public RectTransform healthFill;
    [Tooltip("Bar behind the fill that drains slowly to show how much was just lost.")]
    public RectTransform damageTrail;
    public Text healthLabel;
    [Tooltip("Full-screen image flashed on hit.")]
    public Image damageFlash;
    public GameObject deathScreen;

    [Header("Health Bar")]
    public Color healthyColor = new Color(0.35f, 0.85f, 0.4f);
    public Color lowHealthColor = new Color(0.9f, 0.2f, 0.2f);
    [Range(0f, 1f)] public float lowHealthThreshold = 0.3f;
    [Tooltip("Seconds the damage trail waits before draining.")]
    [Min(0f)] public float trailDelay = 0.4f;
    [Tooltip("Fraction of the bar the trail drains per second.")]
    [Min(0f)] public float trailSpeed = 0.6f;

    [Header("Damage Flash")]
    [Range(0f, 1f)] public float flashAlpha = 0.35f;
    [Min(0.01f)] public float flashFadeTime = 0.4f;

    private Image fillImage;
    private float trailFraction;
    private float trailHoldUntil;

    void Awake()
    {
        if (healthFill != null)
            fillImage = healthFill.GetComponent<Image>();
        if (deathScreen != null)
            deathScreen.SetActive(false);
        SetFlash(0f);
    }

    void OnEnable()
    {
        if (playerHealth == null)
            return;
        playerHealth.HealthChanged += OnHealthChanged;
        playerHealth.Damaged += OnDamaged;
        playerHealth.Died += OnDied;
    }

    void OnDisable()
    {
        if (playerHealth == null)
            return;
        playerHealth.HealthChanged -= OnHealthChanged;
        playerHealth.Damaged -= OnDamaged;
        playerHealth.Died -= OnDied;
    }

    void Start()
    {
        if (playerHealth == null)
            return;
        trailFraction = Fraction;
        OnHealthChanged(playerHealth.CurrentHealth, playerHealth.MaxHealth);
    }

    void Update()
    {
        if (playerHealth == null)
            return;

        float deltaTime = Time.unscaledDeltaTime;

        if (Time.unscaledTime >= trailHoldUntil)
            trailFraction = Mathf.MoveTowards(trailFraction, Fraction, trailSpeed * deltaTime);
        SetWidth(damageTrail, trailFraction);

        if (damageFlash != null && damageFlash.color.a > 0f)
            SetFlash(Mathf.MoveTowards(damageFlash.color.a, 0f, flashAlpha / flashFadeTime * deltaTime));

        if (playerHealth.IsDead && Keyboard.current != null && Keyboard.current.rKey.wasPressedThisFrame)
            SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
    }

    float Fraction => playerHealth.MaxHealth > 0f ? playerHealth.CurrentHealth / playerHealth.MaxHealth : 0f;

    void OnHealthChanged(float current, float max)
    {
        float fraction = Fraction;
        SetWidth(healthFill, fraction);
        // Healing pulls the trail up at once; only losses linger.
        if (fraction > trailFraction)
            trailFraction = fraction;
        if (fillImage != null)
            fillImage.color = fraction <= lowHealthThreshold ? lowHealthColor : healthyColor;
        if (healthLabel != null)
            healthLabel.text = $"{Mathf.CeilToInt(current)} / {Mathf.CeilToInt(max)}";
    }

    void OnDamaged(float amount)
    {
        trailHoldUntil = Time.unscaledTime + trailDelay;
        SetFlash(flashAlpha);
    }

    void OnDied()
    {
        if (deathScreen != null)
            deathScreen.SetActive(true);
    }

    static void SetWidth(RectTransform bar, float fraction)
    {
        if (bar == null)
            return;
        Vector2 max = bar.anchorMax;
        max.x = Mathf.Clamp01(fraction);
        bar.anchorMax = max;
    }

    void SetFlash(float alpha)
    {
        if (damageFlash == null)
            return;
        Color color = damageFlash.color;
        color.a = alpha;
        damageFlash.color = color;
    }
}
