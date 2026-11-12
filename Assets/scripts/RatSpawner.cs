using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

// Places rats at random reachable spots on the rats' NavMesh. Most go along
// the route through the forest, so the player has to deal with them to reach
// the exit; the rest are scattered anywhere. Each rat roams around the spot
// it started at.
public class RatSpawner : MonoBehaviour
{
    public RatAI ratPrefab;
    [Min(0)] public int count = 16;
    [Tooltip("Rats appear somewhere inside this box, centred on this object.")]
    public Vector3 areaSize = new Vector3(70f, 10f, 110f);

    [Header("Route")]
    [Tooltip("Points along the way through the forest, in order, such as the start, a clearing and the exit.")]
    public Transform[] route;
    [Tooltip("Share of the rats placed near the route rather than anywhere in the area.")]
    [Range(0f, 1f)] public float nearRouteShare = 0.7f;
    [Tooltip("How far either side of the route those rats can start.")]
    [Min(0f)] public float routeWidth = 10f;

    [Header("Spacing")]
    [Tooltip("No rat starts closer than this to the player.")]
    [Min(0f)] public float minDistanceFromPlayer = 15f;
    [Tooltip("Nor closer than this to another rat, so they spread out.")]
    [Min(0f)] public float minDistanceBetweenRats = 5f;
    [Min(1)] public int attemptsPerRat = 30;

    void Start()
    {
        if (ratPrefab == null)
            return;
        Transform player = null;
        PlayerHealth found = FindAnyObjectByType<PlayerHealth>();
        if (found != null)
            player = found.transform;

        var filter = new NavMeshQueryFilter
        {
            agentTypeID = ratPrefab.GetComponent<NavMeshAgent>().agentTypeID,
            areaMask = NavMesh.AllAreas
        };
        bool hasRoute = route != null && route.Length >= 2;
        int nearRoute = hasRoute ? Mathf.RoundToInt(count * nearRouteShare) : 0;
        var placed = new List<Vector3>();
        for (int i = 0; i < count; i++)
        {
            for (int attempt = 0; attempt < attemptsPerRat; attempt++)
            {
                Vector3 point = i < nearRoute ? PointNearRoute() : PointInArea();
                if (!NavMesh.SamplePosition(point, out NavMeshHit hit, areaSize.y, filter))
                    continue;
                if (player != null && (hit.position - player.position).sqrMagnitude < minDistanceFromPlayer * minDistanceFromPlayer)
                    continue;
                bool crowded = false;
                foreach (Vector3 other in placed)
                    crowded |= (other - hit.position).sqrMagnitude < minDistanceBetweenRats * minDistanceBetweenRats;
                if (crowded)
                    continue;
                RatAI rat = Instantiate(ratPrefab, hit.position, Quaternion.Euler(0f, Random.Range(0f, 360f), 0f), transform);
                rat.name = $"Rat {i + 1}";
                rat.home = hit.position;
                placed.Add(hit.position);
                break;
            }
        }
        Debug.Log($"RatSpawner: placed {placed.Count} of {count} rats ({nearRoute} meant for the route)");
    }

    Vector3 PointInArea()
    {
        return transform.position + new Vector3(
            Random.Range(-0.5f, 0.5f) * areaSize.x, 0f, Random.Range(-0.5f, 0.5f) * areaSize.z);
    }

    // A random spot along the route, chosen evenly by distance, pushed off to one side.
    Vector3 PointNearRoute()
    {
        float total = 0f;
        for (int i = 1; i < route.Length; i++)
            total += Vector3.Distance(route[i - 1].position, route[i].position);
        float along = Random.Range(0f, total);
        for (int i = 1; i < route.Length; i++)
        {
            Vector3 a = route[i - 1].position;
            Vector3 b = route[i].position;
            float length = Vector3.Distance(a, b);
            if (along > length && i < route.Length - 1)
            {
                along -= length;
                continue;
            }
            Vector3 onRoute = Vector3.Lerp(a, b, length > 0f ? Mathf.Clamp01(along / length) : 0f);
            Vector2 offset = Random.insideUnitCircle * routeWidth;
            return onRoute + new Vector3(offset.x, 0f, offset.y);
        }
        return PointInArea();
    }

    void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(1f, 0.6f, 0.2f);
        Gizmos.DrawWireCube(transform.position, areaSize);
        if (route == null)
            return;
        for (int i = 1; i < route.Length; i++)
        {
            if (route[i - 1] != null && route[i] != null)
                Gizmos.DrawLine(route[i - 1].position, route[i].position);
        }
    }
}
