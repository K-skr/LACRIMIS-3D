using System;
using UnityEngine;

// Boss hit points. Food raises them, attacks and starvation lower them.
public class BossHealth : MonoBehaviour
{
    [Min(1f)] public float maxHealth = 200f;
    [SerializeField] private float currentHealth;

    // (current, max)
    public event Action<float, float> HealthChanged;
    // Damage from attacks only, not starvation, so the boss knows when it's being hit.
    public event Action<float> Damaged;

    public float CurrentHealth => currentHealth;
    public float MaxHealth => maxHealth;
    public float Fraction => currentHealth / maxHealth;
    public bool IsDead => currentHealth <= 0f;

    void Awake()
    {
        currentHealth = maxHealth;
    }

    public void Heal(float amount)
    {
        SetHealth(currentHealth + amount);
    }

    public void TakeDamage(float amount)
    {
        if (amount <= 0f)
            return;
        SetHealth(currentHealth - amount);
        Damaged?.Invoke(amount);
    }

    public void Starve(float amount)
    {
        SetHealth(currentHealth - amount);
    }

    void SetHealth(float value)
    {
        currentHealth = Mathf.Clamp(value, 0f, maxHealth);
        HealthChanged?.Invoke(currentHealth, maxHealth);
    }
}
