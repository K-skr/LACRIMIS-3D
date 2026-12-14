using System.Collections.Generic;
using UnityEngine;

// Something the boss wants to eat. The player can eat it too, by pressing the
// pickup key next to it (see PlayerFoodPickup), which heals them and leaves the
// boss with less food.
public class FoodItem : MonoBehaviour
{
    private static readonly List<FoodItem> active = new List<FoodItem>();
    public static IReadOnlyList<FoodItem> Active => active;

    [Tooltip("Health the boss regains by eating this.")]
    [Min(0f)] public float healAmount = 40f;
    [Tooltip("Health the player regains by eating this.")]
    [Min(0f)] public float playerHealAmount = 25f;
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

    // Taken in hand: hidden and out of everyone else's reach until eaten or dropped.
    public void PickUp()
    {
        CancelInvoke(nameof(Consume));
        gameObject.SetActive(false);
    }

    // Back on the ground, for example when the player is hit while eating.
    public void Drop(Vector3 position)
    {
        transform.position = position;
        gameObject.SetActive(true);
        if (lifetime > 0f)
            Invoke(nameof(Consume), lifetime);
    }

    public void Consume()
    {
        // Disable first: Destroy only takes effect at the end of the frame, and
        // the boss must not pick this as a target in the meantime.
        gameObject.SetActive(false);
        Destroy(gameObject);
    }
}
