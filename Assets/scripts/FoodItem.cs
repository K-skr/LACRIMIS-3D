using System.Collections.Generic;
using UnityEngine;

// Something the boss wants to eat. The player takes it by walking through it,
// which leaves the boss with less food. Needs a collider set to Is Trigger.
[RequireComponent(typeof(Collider))]
public class FoodItem : MonoBehaviour
{
    private static readonly List<FoodItem> active = new List<FoodItem>();
    public static IReadOnlyList<FoodItem> Active => active;

    [Tooltip("Health the boss regains by eating this.")]
    [Min(0f)] public float healAmount = 40f;
    [Tooltip("Seconds until it rots away if nobody takes it. 0 keeps it forever.")]
    [Min(0f)] public float lifetime = 20f;

    void OnEnable()
    {
        active.Add(this);
    }

    void OnDisable()
    {
        active.Remove(this);
    }

    void Start()
    {
        if (lifetime > 0f)
            Invoke(nameof(Consume), lifetime);
    }

    void OnTriggerEnter(Collider other)
    {
        if (other.GetComponent<PlayerHealth>() != null)
            Consume();
    }

    public void Consume()
    {
        // Disable first: Destroy only takes effect at the end of the frame, and
        // the boss must not pick this as a target in the meantime.
        gameObject.SetActive(false);
        Destroy(gameObject);
    }
}
