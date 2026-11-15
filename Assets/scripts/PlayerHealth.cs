using System;
using UnityEngine;

// Player hit points. UI and other systems listen to the events rather than polling.
public class PlayerHealth : MonoBehaviour
{
    [Min(1f)] public float maxHealth = 100f;
    [SerializeField] private float currentHealth;

    // (current, max)
    public event Action<float, float> HealthChanged;
    // Amount of damage taken
    public event Action<float> Damaged;
    public event Action Died;
    // A hit that arrived during invulnerability, such as a dodge. The amount it would have done.
    public event Action<float> DamageAvoided;

    private float invulnerableUntil;
    public bool IsInvulnerable => Time.time < invulnerableUntil;

    public float CurrentHealth => currentHealth;
    public float MaxHealth => maxHealth;
    public bool IsDead => currentHealth <= 0f;

    void Awake()
    {
        currentHealth = maxHealth;
    }

    public void TakeDamage(float amount)
    {
        if (IsDead || amount <= 0f)
            return;
        if (IsInvulnerable)
        {
            DamageAvoided?.Invoke(amount);
            return;
        }

        currentHealth = Mathf.Max(0f, currentHealth - amount);
        Damaged?.Invoke(amount);
        HealthChanged?.Invoke(currentHealth, maxHealth);

        if (IsDead)
            Died?.Invoke();
    }

    // Hits are ignored for this many seconds, for example at the start of a dodge.
    // The forest's drain still applies: it isn't a hit.
    public void GrantInvulnerability(float seconds)
    {
        invulnerableUntil = Mathf.Max(invulnerableUntil, Time.time + seconds);
    }

    // Health worn away by the surroundings, such as the forest. Unlike
    // TakeDamage it isn't a hit, so it doesn't shake the camera or make the
    // player drop food they're eating.
    public void Drain(float amount)
    {
        if (IsDead || amount <= 0f)
            return;

        currentHealth = Mathf.Max(0f, currentHealth - amount);
        HealthChanged?.Invoke(currentHealth, maxHealth);

        if (IsDead)
            Died?.Invoke();
    }

    public void Heal(float amount)
    {
        if (IsDead || amount <= 0f)
            return;

        currentHealth = Mathf.Min(maxHealth, currentHealth + amount);
        HealthChanged?.Invoke(currentHealth, maxHealth);
    }
}
