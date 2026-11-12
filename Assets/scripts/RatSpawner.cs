using UnityEngine;
using UnityEngine.AI;

// Scatters rats across the forest at random reachable spots on the rats'
// NavMesh. Each rat roams around the spot it started at.
public class RatSpawner : MonoBehaviour
{
    public RatAI ratPrefab;
    [Min(0)] public int count = 8;
    [Tooltip("Rats appear somewhere inside this box, centred on this object.")]
    public Vector3 areaSize = new Vector3(70f, 10f, 110f);
    [Tooltip("No rat starts closer than this to the player.")]
    [Min(0f)] public float minDistanceFromPlayer = 15f;
    [Tooltip("Nor closer than this to another rat, so they spread out.")]
    [Min(0f)] public float minDistanceBetweenRats = 6f;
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
        var placed = new System.Collections.Generic.List<Vector3>();
        for (int i = 0; i < count; i++)
        {
            for (int attempt = 0; attempt < attemptsPerRat; attempt++)
            {
                Vector3 point = transform.position + new Vector3(
                    Random.Range(-0.5f, 0.5f) * areaSize.x, 0f, Random.Range(-0.5f, 0.5f) * areaSize.z);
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
        Debug.Log($"RatSpawner: placed {placed.Count} of {count} rats");
    }

    void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(1f, 0.6f, 0.2f);
        Gizmos.DrawWireCube(transform.position, areaSize);
    }
}
