using UnityEngine;
using UnityEngine.InputSystem;

// Lets the player eat food by pressing E (or the gamepad's north button) next
// to it. Eating takes a moment: the player stands still and can't attack, and
// a hit makes them drop the food. That makes it a risk, and an opening enemies
// can watch for. Finishing heals the player and takes the food away from the boss.
public class PlayerFoodPickup : MonoBehaviour
{
    [Tooltip("How close food must be to eat it, measured from the player's centre.")]
    [Min(0f)] public float pickupRange = 1.6f;
    [Tooltip("Seconds it takes to eat. 0 eats instantly.")]
    [Min(0f)] public float eatDuration = 1.5f;
    [Tooltip("Shown while food is in reach, such as a \"Press E to eat\" label. Optional.")]
    public GameObject prompt;

    public bool IsEating => eating != null;
    // 0 to 1 through the current meal.
    public float EatProgress => IsEating && eatDuration > 0f ? Mathf.Clamp01(eatTimer / eatDuration) : 0f;

    public event System.Action EatingStarted;
    public event System.Action EatingFinished;
    public event System.Action EatingInterrupted;

    private PlayerHealth health;
    private PlayerMovement movement;
    private Collider body;
    private FoodItem eating;
    private float eatingHeal;
    private float eatTimer;

    void Awake()
    {
        health = GetComponent<PlayerHealth>();
        movement = GetComponent<PlayerMovement>();
        body = GetComponent<Collider>();
        if (prompt != null)
            prompt.SetActive(false);
    }

    void OnEnable()
    {
        if (health != null)
            health.Damaged += OnDamaged;
    }

    void OnDisable()
    {
        if (health != null)
            health.Damaged -= OnDamaged;
        Interrupt();
    }

    void Update()
    {
        if (IsEating)
        {
            if (health != null && health.IsDead)
            {
                Interrupt();
                return;
            }
            eatTimer += Time.deltaTime;
            if (eatTimer >= eatDuration)
                Finish();
            return;
        }

        FoodItem food = health != null && health.IsDead ? null : NearestFoodInReach();
        if (prompt != null && prompt.activeSelf != (food != null))
            prompt.SetActive(food != null);

        if (food != null && PickupPressed())
            StartEating(food);
    }

    void StartEating(FoodItem food)
    {
        eating = food;
        eatingHeal = food.playerHealAmount;
        eatTimer = 0f;
        food.PickUp();
        if (movement != null)
            movement.MovementLocked = true;
        if (prompt != null)
            prompt.SetActive(false);
        EatingStarted?.Invoke();
        if (eatDuration <= 0f)
            Finish();
    }

    void Finish()
    {
        if (health != null)
            health.Heal(eatingHeal);
        if (eating != null)
            eating.Consume();
        eating = null;
        Unlock();
        EatingFinished?.Invoke();
    }

    // A hit knocks the food out of the player's hands, onto the ground in front.
    void OnDamaged(float amount)
    {
        Interrupt();
    }

    void Interrupt()
    {
        if (!IsEating)
            return;
        eating.Drop(transform.position + transform.forward * 0.6f + Vector3.up * 0.3f);
        eating = null;
        Unlock();
        EatingInterrupted?.Invoke();
    }

    void Unlock()
    {
        if (movement != null)
            movement.MovementLocked = false;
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
