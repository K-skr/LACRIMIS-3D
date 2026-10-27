using UnityEngine;

// Minimal health so enemies have something to hit. Logs instead of driving UI for now.
public class PlayerHealth : MonoBehaviour
{
    [Min(1f)] public float maxHealth = 100f;
    [SerializeField] private float currentHealth;

    public float CurrentHealth => currentHealth;
    public bool IsDead => currentHealth <= 0f;

    void Awake()
    {
        currentHealth = maxHealth;
    }

    public void TakeDamage(float amount)
    {
        if (IsDead || amount <= 0f)
            return;

        currentHealth = Mathf.Max(0f, currentHealth - amount);
        Debug.Log($"Player took {amount} damage ({currentHealth}/{maxHealth})");
        if (IsDead)
            Debug.Log("Player defeated");
    }
}
