using Lacrimis.Forest;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class ScenePressurePlateMenu
{
    const string MaterialPath = "Assets/Forest/Materials/Pressure Plate.mat";
    const string ForestScenePath = "Assets/Scenes/ForestApproach.unity";
    const string PlateName = "Forest Pressure Plate";
    const float DistanceAhead = 4f;
    const float PlateWidth = 2f;
    const float PlateHeight = 0.1f;
    // The trigger reaches this far above the plate, so walking over it always registers.
    const float TriggerReach = 1.4f;

    [MenuItem("LACRIMIS/Forest/Add Pressure Plate To Open Scene")]
    public static void AddPlate()
    {
        Scene scene = SceneManager.GetActiveScene();
        if (scene.path == ForestScenePath)
        {
            Debug.LogWarning("Pressure plate: this is already the forest scene. Open the scene the plate should leave from.");
            return;
        }

        ScenePressurePlate existing = Object.FindFirstObjectByType<ScenePressurePlate>();
        if (existing != null)
        {
            Selection.activeGameObject = existing.gameObject;
            Debug.LogWarning("Pressure plate: this scene already has one, so it was selected instead.", existing);
            return;
        }

        PlayerMovement player = Object.FindFirstObjectByType<PlayerMovement>();
        if (player == null)
        {
            Debug.LogError("Pressure plate: no PlayerMovement in this scene, so there is nowhere to put the plate.");
            return;
        }

        GameObject plate = GameObject.CreatePrimitive(PrimitiveType.Cube);
        plate.name = PlateName;
        plate.transform.position = FindPlatePosition(player);
        plate.transform.localScale = new Vector3(PlateWidth, PlateHeight, PlateWidth);
        plate.GetComponent<MeshRenderer>().sharedMaterial = PlateMaterial();

        BoxCollider trigger = plate.GetComponent<BoxCollider>();
        trigger.isTrigger = true;
        float triggerSize = (PlateHeight + TriggerReach) / PlateHeight;
        trigger.size = new Vector3(1f, triggerSize, 1f);
        trigger.center = new Vector3(0f, (triggerSize - 1f) * 0.5f, 0f);

        plate.AddComponent<ScenePressurePlate>();

        Undo.RegisterCreatedObjectUndo(plate, "Add Pressure Plate");
        EditorSceneManager.MarkSceneDirty(scene);
        Selection.activeGameObject = plate;
        Debug.Log($"Pressure plate added {DistanceAhead}m in front of the player. Save the scene to keep it.", plate);
    }

    [MenuItem("LACRIMIS/Forest/Add Pressure Plate To Open Scene", true)]
    static bool CanAddPlate() => !EditorApplication.isPlayingOrWillChangePlaymode;

    static Vector3 FindPlatePosition(PlayerMovement player)
    {
        Vector3 feet = player.transform.position;
        CharacterController body = player.GetComponent<CharacterController>();
        if (body != null)
            feet.y = body.bounds.min.y;

        Vector3 forward = Vector3.ProjectOnPlane(player.transform.forward, Vector3.up);
        forward = forward.sqrMagnitude > 0.001f ? forward.normalized : Vector3.forward;
        Vector3 spot = feet + forward * DistanceAhead;

        // Start just above head height so a ceiling can't catch the ray.
        Physics.SyncTransforms();
        if (Physics.Raycast(spot + Vector3.up * 1.5f, Vector3.down, out RaycastHit ground, 10f,
                Physics.AllLayers, QueryTriggerInteraction.Ignore))
            spot = ground.point;

        return spot + Vector3.up * (PlateHeight * 0.5f);
    }

    static Material PlateMaterial()
    {
        Material material = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
        if (material != null) return material;

        Color ember = new Color(0.9f, 0.35f, 0.1f);
        material = new Material(Shader.Find("Universal Render Pipeline/Lit")) { color = ember };
        material.EnableKeyword("_EMISSION");
        material.SetColor("_EmissionColor", ember * 0.6f);
        material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
        AssetDatabase.CreateAsset(material, MaterialPath);
        return material;
    }
}
