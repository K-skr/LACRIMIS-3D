using UnityEngine;
using UnityEngine.AI;

// Drops food at random reachable spots in the arena every so often. Only this
// script decides where food comes from, so falling fruit can replace it later.
public class FoodSpawner : MonoBehaviour
{
    [Header("References")]
    public FoodItem foodPrefab;
    [Tooltip("Food appears somewhere inside this volume.")]
    public Collider arena;

    [Header("Timing")]
    [Min(0f)] public float minInterval = 5f;
    [Min(0f)] public float maxInterval = 12f;
    [Tooltip("No new food appears while this many are already out.")]
    [Min(1)] public int maxActive = 3;

    [Header("Placement")]
    [Tooltip("Height above the ground.")]
    public float hoverHeight = 0.5f;
    [Tooltip("How far from a random point to look for walkable ground.")]
    [Min(0.1f)] public float groundSearchRadius = 2f;
    [Min(1)] public int placementAttempts = 10;

    private float nextSpawnTime;

    void Start()
    {
        // One to start with, so the boss has something to want when it wakes.
        Spawn();
        ScheduleNext();
    }

    void Update()
    {
        if (Time.time < nextSpawnTime)
            return;
        ScheduleNext();
        if (FoodItem.Active.Count < maxActive)
            Spawn();
    }

    void ScheduleNext()
    {
        nextSpawnTime = Time.time + Random.Range(minInterval, Mathf.Max(minInterval, maxInterval));
    }

    void Spawn()
    {
        if (foodPrefab == null || arena == null)
            return;

        Bounds bounds = arena.bounds;
        for (int i = 0; i < placementAttempts; i++)
        {
            Vector3 point = new Vector3(Random.Range(bounds.min.x, bounds.max.x), bounds.min.y,
                Random.Range(bounds.min.z, bounds.max.z));
            // Only NavMesh spots, so the boss can always walk to it.
            if (NavMesh.SamplePosition(point, out NavMeshHit hit, groundSearchRadius, NavMesh.AllAreas))
            {
                Instantiate(foodPrefab, hit.position + Vector3.up * hoverHeight, Quaternion.identity);
                return;
            }
        }
    }
}
