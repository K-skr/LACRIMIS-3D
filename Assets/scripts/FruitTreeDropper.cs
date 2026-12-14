using System.Collections.Generic;
using UnityEngine;

// Fruit grows in the forest's trees and now and then falls from one near the
// player. It gives them a way to heal against the forest's drain, and the rats
// a moment to strike while they eat.
public class FruitTreeDropper : MonoBehaviour
{
    [Header("References")]
    public FoodItem fruitPrefab;
    [Tooltip("Parent of the trees. Each direct child is one tree.")]
    public Transform treesRoot;
    [Tooltip("Found automatically when left empty.")]
    public Transform player;
    [Tooltip("Only trees whose name contains one of these bear fruit. Leave empty for every tree.")]
    public string[] fruitTreeNames = { "Broadleaf", "Elder" };

    [Header("Timing")]
    [Min(0f)] public float minInterval = 6f;
    [Min(0f)] public float maxInterval = 12f;
    [Tooltip("No new fruit falls while this many from the trees are still on the ground.")]
    [Min(1)] public int maxOnGround = 4;
    [Tooltip("Seconds before fallen fruit rots away. 0 keeps it.")]
    [Min(0f)] public float fruitLifetime = 45f;

    [Header("Placement")]
    [Tooltip("Fruit only falls from trees between these distances from the player.")]
    [Min(0f)] public float minDistanceFromPlayer = 5f;
    [Min(0f)] public float maxDistanceFromPlayer = 22f;
    [Tooltip("Where in the canopy it hangs, as a fraction of the tree's height.")]
    [Range(0f, 1f)] public float canopyHeight = 0.6f;
    [Tooltip("How far from the trunk it hangs, as a fraction of the canopy's radius.")]
    [Range(0f, 1f)] public float canopySpread = 0.5f;

    private struct Tree
    {
        public Vector3 trunk;
        public float height;
        public float radius;
    }

    private readonly List<Tree> trees = new List<Tree>();
    private readonly List<FoodItem> dropped = new List<FoodItem>();
    private float nextDropTime;

    void Start()
    {
        if (player == null)
        {
            PlayerHealth found = FindAnyObjectByType<PlayerHealth>();
            if (found != null)
                player = found.transform;
        }
        CollectTrees();
        ScheduleNext();
        Debug.Log($"FruitTreeDropper: {trees.Count} fruit trees");
    }

    void Update()
    {
        if (Time.time < nextDropTime)
            return;
        ScheduleNext();
        if (trees.Count == 0)
            CollectTrees();
        dropped.RemoveAll(fruit => fruit == null);
        if (dropped.Count < maxOnGround)
            Drop();
    }

    void ScheduleNext()
    {
        nextDropTime = Time.time + Random.Range(minInterval, Mathf.Max(minInterval, maxInterval));
    }

    void CollectTrees()
    {
        trees.Clear();
        if (treesRoot == null)
            return;
        // Trees may be switched off at this point (the forest turns its trees on
        // and off as the player moves), so measure the meshes themselves rather
        // than the renderers, which have no bounds while inactive.
        foreach (Transform child in treesRoot)
        {
            if (!BearsFruit(child.name))
                continue;
            MeshFilter[] meshes = child.GetComponentsInChildren<MeshFilter>(true);
            bool any = false;
            Bounds bounds = new Bounds(child.position, Vector3.zero);
            foreach (MeshFilter mesh in meshes)
            {
                if (mesh.sharedMesh == null)
                    continue;
                Bounds local = mesh.sharedMesh.bounds;
                Matrix4x4 toWorld = mesh.transform.localToWorldMatrix;
                for (int corner = 0; corner < 8; corner++)
                {
                    Vector3 point = local.center + Vector3.Scale(local.extents,
                        new Vector3((corner & 1) == 0 ? -1f : 1f, (corner & 2) == 0 ? -1f : 1f, (corner & 4) == 0 ? -1f : 1f));
                    Vector3 world = toWorld.MultiplyPoint3x4(point);
                    if (!any)
                    {
                        bounds = new Bounds(world, Vector3.zero);
                        any = true;
                    }
                    else
                        bounds.Encapsulate(world);
                }
            }
            if (!any)
                continue;
            trees.Add(new Tree
            {
                trunk = new Vector3(child.position.x, bounds.min.y, child.position.z),
                height = bounds.size.y,
                radius = Mathf.Min(bounds.extents.x, bounds.extents.z)
            });
        }
    }

    bool BearsFruit(string treeName)
    {
        if (fruitTreeNames == null || fruitTreeNames.Length == 0)
            return true;
        foreach (string part in fruitTreeNames)
        {
            if (!string.IsNullOrEmpty(part) && treeName.Contains(part))
                return true;
        }
        return false;
    }

    void Drop()
    {
        if (fruitPrefab == null || player == null || trees.Count == 0)
            return;

        List<Tree> nearby = new List<Tree>();
        foreach (Tree tree in trees)
        {
            Vector3 flat = tree.trunk - player.position;
            flat.y = 0f;
            float distance = flat.magnitude;
            if (distance >= minDistanceFromPlayer && distance <= maxDistanceFromPlayer)
                nearby.Add(tree);
        }
        if (nearby.Count == 0)
            return;

        Tree chosen = nearby[Random.Range(0, nearby.Count)];
        Vector2 offset = Random.insideUnitCircle.normalized * chosen.radius * canopySpread * Random.Range(0.5f, 1f);
        Vector3 spawn = chosen.trunk + new Vector3(offset.x, chosen.height * canopyHeight, offset.y);

        FoodItem fruit = Instantiate(fruitPrefab, spawn, Random.rotation);
        fruit.lifetime = fruitLifetime;
        // Out of the way of sight lines and the player's hit checks.
        fruit.gameObject.layer = 2;
        foreach (Collider c in fruit.GetComponentsInChildren<Collider>())
            c.isTrigger = true;
        fruit.gameObject.AddComponent<FallingFruit>();
        dropped.Add(fruit);
    }
}
