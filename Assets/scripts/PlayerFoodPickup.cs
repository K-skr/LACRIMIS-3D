using UnityEngine;
using UnityEngine.InputSystem;

// Lets the player eat food by pressing E (or the gamepad's north button) next
// to it. Eating heals the player and takes the food away from the boss.
public class PlayerFoodPickup : MonoBehaviour
{
    [Tooltip("How close food must be to eat it, measured from the player's centre.")]
    [Min(0f)] public float pickupRange = 1.6f;
    [Tooltip("Shown while food is in reach, such as a \"Press E to eat\" label. Optional.")]
    public GameObject prompt;

    private PlayerHealth health;
    private Collider body;

    void Awake()
    {
        health = GetComponent<PlayerHealth>();
        body = GetComponent<Collider>();
        if (prompt != null)
            prompt.SetActive(false);
    }

    void Update()
    {
        FoodItem food = health != null && health.IsDead ? null : NearestFoodInReach();
        if (prompt != null && prompt.activeSelf != (food != null))
            prompt.SetActive(food != null);

        if (food != null && PickupPressed())
        {
            if (health != null)
                health.Heal(food.playerHealAmount);
            food.Consume();
        }
    }

    FoodItem NearestFoodInReach()
    {
        Vector3 centre = body != null ? body.bounds.center : transform.position;
        FoodItem nearest = null;
        float nearestSqr = pickupRange * pickupRange;
        var foods = FoodItem.Active;
        for (int i = 0; i < foods.Count; i++)
        {
            float sqr = (foods[i].transform.position - centre).sqrMagnitude;
            if (sqr <= nearestSqr)
            {
                nearestSqr = sqr;
                nearest = foods[i];
            }
        }
        return nearest;
    }

    static bool PickupPressed()
    {
        if (Keyboard.current != null && Keyboard.current.eKey.wasPressedThisFrame)
            return true;
        return Gamepad.current != null && Gamepad.current.buttonNorth.wasPressedThisFrame;
    }
}
