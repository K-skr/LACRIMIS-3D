using UnityEngine;

// The forest itself wears the player down while they're in it, so they need
// the fruit that falls from its trees. The drain isn't a hit: it doesn't shake
// the camera or knock food out of the player's hands.
public class ForestHazard : MonoBehaviour
{
    [Tooltip("Found automatically when left empty.")]
    public PlayerHealth player;
    [Tooltip("The forest's area. Leave empty to drain everywhere in the scene.")]
    public Collider area;
    [Tooltip("Health lost per second inside the forest.")]
    [Min(0f)] public float drainPerSecond = 1.5f;
    [Tooltip("Seconds after the scene starts before the drain begins.")]
    [Min(0f)] public float graceSeconds = 5f;
    [Tooltip("The drain stops at this much health, so the forest alone can't kill. 0 lets it kill.")]
    [Min(0f)] public float minimumHealth = 0f;

    private float startTime;

    void Start()
    {
        startTime = Time.time;
        if (player == null)
            player = FindAnyObjectByType<PlayerHealth>();
    }

    void Update()
    {
        if (player == null || player.IsDead || Time.time - startTime < graceSeconds)
            return;
        if (area != null && !area.bounds.Contains(player.transform.position))
            return;
        float amount = Mathf.Min(drainPerSecond * Time.deltaTime, player.CurrentHealth - minimumHealth);
        if (amount > 0f)
            player.Drain(amount);
    }
}
