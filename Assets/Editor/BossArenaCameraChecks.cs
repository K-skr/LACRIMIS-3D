using System;
using System.Collections;
using System.IO;
using Unity.Cinemachine;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

// Explicit, opt-in Play Mode camera regression check. Never saves runtime changes.
[InitializeOnLoad]
public static class BossArenaCameraChecks
{
    const string Pending = "BossArena.CameraChecks.Pending";
    static BossArenaCameraChecks()
    {
        EditorApplication.playModeStateChanged += state =>
        {
            if (state != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(Pending, false)) return;
            SessionState.SetBool(Pending, false);
            new GameObject("Camera regression check (Play Mode only)").AddComponent<BossArenaCameraCheckDriver>();
        };
    }

    [MenuItem("LACRIMIS/Boss Arena/Run Camera Collision Check")]
    public static void Run()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling)
            throw new InvalidOperationException("Finish compilation and exit Play Mode first.");
        if (EditorPrefs.GetBool("SaveDuringPlay_Enabled", false))
            throw new InvalidOperationException("Disable Cinemachine Save During Play before testing so runtime changes cannot persist.");
        var scene = SceneManager.GetActiveScene();
        if (scene.path != "Assets/Scenes/BossArena.unity" || scene.isDirty)
            throw new InvalidOperationException("Open the saved BossArena scene before checking the camera.");
        SessionState.SetBool(Pending, true);
        EditorApplication.isPlaying = true;
    }
}

public sealed class BossArenaCameraCheckDriver : MonoBehaviour
{
    const string Report = "Library/BossArenaCameraChecks.txt";
    CinemachineCamera cam;
    CinemachineThirdPersonFollow follow;
    Camerapivotscript orbit;
    PlayerMovement player;
    CameraFeedback feedback;
    CharacterController controller;
    int errors;
    int samples;
    int overlaps;
    int nearOverlaps;
    int feedbackMarginOverlaps;
    int failures;
    float minY;
    string firstFailure;
    readonly System.Text.StringBuilder report = new System.Text.StringBuilder();

    IEnumerator Start()
    {
        Application.logMessageReceived += OnLog;
        yield return new WaitForSeconds(0.5f);
        bool ran = false;
        try { RunChecks(); ran = true; }
        catch (Exception e) { report.AppendLine("FAIL: " + e); failures++; }
        if (ran)
        {
            var fight = CheckFight();
            while (true)
            {
                bool more;
                try { more = fight.MoveNext(); }
                catch (Exception e) { report.AppendLine("FAIL: " + e); failures++; break; }
                if (!more) break;
                yield return fight.Current;
            }
        }
        report.AppendLine("Runtime error/exception messages: " + errors);
        report.AppendLine(failures == 0 && errors == 0 ? "PASS: camera regression checks" : "FAIL: camera regression checks");
        report.AppendLine("Automated checks drive camera poses, CharacterController paths, speed values and attack methods; keyboard/mouse feel needs manual verification.");
        File.WriteAllText(Report, report.ToString());
        Debug.Log("Camera regression report: " + Report + "\n" + report);
        Application.logMessageReceived -= OnLog;
        EditorApplication.isPlaying = false;
    }
    void OnDestroy() => Application.logMessageReceived -= OnLog;
    void OnLog(string text, string trace, LogType type)
    { if (type == LogType.Error || type == LogType.Exception) errors++; }

    void RunChecks()
    {
        if (SceneManager.GetActiveScene().path != "Assets/Scenes/BossArena.unity") throw new Exception("Wrong scene");
        player = Object.FindFirstObjectByType<PlayerMovement>();
        orbit = player.GetComponentInChildren<Camerapivotscript>();
        controller = player.GetComponent<CharacterController>();
        cam = Object.FindFirstObjectByType<CinemachineCamera>();
        follow = cam.GetComponent<CinemachineThirdPersonFollow>();
        feedback = cam.GetComponent<CameraFeedback>();
        player.enabled = false;
        orbit.enabled = false;
        player.GetComponent<CursorLockController>().enabled = false;
        var boss = Object.FindFirstObjectByType<BossAI>();
        boss.enabled = false;
        boss.GetComponentInChildren<Animator>().enabled = false;
        float oldOffset = orbit.targetHeightOffset;
        float oldArm = follow.VerticalArmLength;
        float oldRadius = follow.AvoidObstacles.CameraRadius;
        float oldNear = cam.Lens.NearClipPlane;
        report.AppendLine("Unity " + Application.unityVersion + "; project " + Application.dataPath);
        report.AppendLine($"Loaded scene settings: pivot={oldOffset:F3}, arm={oldArm:F3}, radius={oldRadius:F3}, near={oldNear:F3}");
        Sweep("Saved scene", oldOffset);
        CheckDamping();
        CheckRecoveryAndZoom();
    }

    void Pose(Vector3 feet, float yaw, float pitch, float offset, bool reset)
    {
        controller.enabled = false;
        // Match the existing controller's local bottom, not its visual mesh pivot.
        float bottom = controller.center.y - controller.height * 0.5f;
        player.transform.position = feet - Vector3.up * bottom;
        controller.enabled = true;
        orbit.transform.SetPositionAndRotation(player.transform.position + Vector3.up * offset,
            Quaternion.Euler(pitch, yaw, 0));
        Physics.SyncTransforms();
        if (reset) cam.PreviousStateIsValid = false;
        cam.InternalUpdateCameraState(Vector3.up, reset ? -1 : 1f / 60f);
    }

    void Sweep(string label, float offset)
    {
        samples = overlaps = nearOverlaps = feedbackMarginOverlaps = 0; minY = float.PositiveInfinity; firstFailure = null;
        var sites = new[] { new Vector3(0,0,-29), new Vector3(0,0,0), new Vector3(21.3f,0,0),
            new Vector3(-21.3f,0,0), new Vector3(0,0,24), new Vector3(2.9f,0,-22.5f),
            new Vector3(3.3f,0,-29), new Vector3(0,0,10) };
        foreach (var site in sites)
        foreach (float height in new[] { 0f, 0.75f, 1.5f })
        foreach (float pitch in new[] { -30f, -20f, 0f, 12f, 35f, 65f })
        for (int yaw = 0; yaw < 360; yaw += 15)
        {
            Pose(site + Vector3.up * height, yaw, pitch, offset, true);
            Sample(label, site, yaw, pitch);
        }
        report.AppendLine($"{label}: {samples} poses, camera overlaps={overlaps}, near-plane overlaps={nearOverlaps}, feedback-clearance overlaps={feedbackMarginOverlaps}, minimum camera Y={minY:F3}");
        if (firstFailure != null) report.AppendLine(firstFailure);
        if (overlaps + nearOverlaps + feedbackMarginOverlaps > 0) failures++;
        report.AppendLine($"Root Y with test feet at Y=0: {(- (controller.center.y - controller.height * 0.5f) + offset):F3} m; radius={follow.AvoidObstacles.CameraRadius:F3}");
    }

    void Sample(string label, Vector3 site, float yaw, float pitch)
    {
        samples++;
        var state = cam.State;
        Vector3 position = state.GetFinalPosition();
        minY = Mathf.Min(minY, position.y);
        bool overlap = Physics.CheckSphere(position, 0.015f, 1 << 6, QueryTriggerInteraction.Ignore);
        if (overlap) overlaps++;
        float near = state.Lens.NearClipPlane;
        // Check both 16:9 and ultrawide 21:9, at the widest existing FOV (70 degrees).
        foreach (float aspect in new[] { 16f/9f, 21f/9f })
        {
            float h = near * Mathf.Tan(70f * Mathf.Deg2Rad * 0.5f);
            var rotation = state.GetFinalOrientation();
            Vector3 center = position + rotation * Vector3.forward * near;
            // Test the actual near plane against solid geometry; triggers are excluded.
            var hits = Physics.OverlapBox(center, new Vector3(h * aspect, h, 0.002f), rotation, 1 << 6, QueryTriggerInteraction.Ignore);
            bool blocked = hits.Length > 0;
            if (blocked) nearOverlaps++;
            float nearCorner = Mathf.Sqrt(near * near + h * h * (1 + aspect * aspect));
            if (Physics.CheckSphere(state.RawPosition, nearCorner + 0.12f, 1 << 6, QueryTriggerInteraction.Ignore)) feedbackMarginOverlaps++;
            if ((overlap || blocked) && firstFailure == null)
                firstFailure = $"First intersection: {label}, site={site}, yaw={yaw}, pitch={pitch}, output={position}, aspect={aspect:F3}, collider={(hits.Length > 0 ? hits[0].name : "camera center")}";
        }
    }

    void CheckDamping()
    {
        // Walk backwards into/out of the east wall while continuously orbiting at low pitch.
        samples = overlaps = nearOverlaps = feedbackMarginOverlaps = 0; minY = float.PositiveInfinity; firstFailure = null;
        Pose(new Vector3(18, 0, 0), 270, 12, orbit.targetHeightOffset, true);
        for (int i = 0; i < 720; i++)
        {
            float t = i / 60f;
            float x = 18 + Mathf.Sin(t * Mathf.PI / 3f) * 3.2f;
            float jump = Mathf.Max(0, Mathf.Sin(t * Mathf.PI * 2)) * 1.5f;
            Vector3 desired = new Vector3(x, jump + controller.height * 0.5f - controller.center.y, 0);
            controller.Move(desired - player.transform.position);
            orbit.transform.SetPositionAndRotation(player.transform.position + Vector3.up * orbit.targetHeightOffset,
                Quaternion.Euler(-30 + (Mathf.Sin(t * 2) + 1) * 47.5f, 270 + Mathf.Sin(t) * 90, 0));
            Physics.SyncTransforms();
            cam.InternalUpdateCameraState(Vector3.up, 1f / 60f);
            Sample("Continuous wall/backward/jump path", new Vector3(x,jump,0),0,0);
        }
        report.AppendLine($"Continuous wall/backward/jump path: {samples} frames, camera overlaps={overlaps}, near-plane overlaps={nearOverlaps}, feedback-clearance overlaps={feedbackMarginOverlaps}");
        if (firstFailure != null) report.AppendLine(firstFailure);
        if (overlaps + nearOverlaps + feedbackMarginOverlaps > 0) failures++;
        report.AppendLine($"Collision damping unchanged: into={follow.AvoidObstacles.DampingIntoCollision}, out={follow.AvoidObstacles.DampingFromCollision}");
    }
    void CheckRecoveryAndZoom()
    {
        Pose(new Vector3(0, 0, 0), 0, -30, orbit.targetHeightOffset, true);
        float first = 0, last = 0, previous = float.PositiveInfinity;
        bool monotonic = true;
        for (int i = 0; i < 180; i++)
        {
            Pose(new Vector3(0, 0, 0), 0, 12, orbit.targetHeightOffset, false);
            follow.GetRigPositions(out _, out _, out var hand);
            var ideal = hand - orbit.transform.forward * follow.CameraDistance;
            float correction = Vector3.Distance(cam.State.RawPosition, ideal);
            if (i == 0) first = correction;
            if (correction > previous + 0.0001f) monotonic = false;
            previous = last = correction;
        }
        bool recovery = monotonic && first > 0.01f && last < 0.001f;
        report.AppendLine($"{(recovery ? "PASS" : "FAIL")}: smooth collision recovery, correction {first:F3} -> {last:F4} m");
        if (!recovery) failures++;
        var zoom = cam.GetComponent<DynamicCameraZoom>();
        var speed = typeof(PlayerMovement).GetProperty("PlanarSpeed");
        var update = typeof(DynamicCameraZoom).GetMethod("Update", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
        speed.SetValue(player, player.moveSpeed);
        for (int i = 0; i < 240; i++) update.Invoke(zoom, null);
        float running = cam.Lens.FieldOfView;
        speed.SetValue(player, 0f);
        for (int i = 0; i < 240; i++) update.Invoke(zoom, null);
        float idle = cam.Lens.FieldOfView;
        bool fov = running > 69 && idle < 61 && Mathf.Abs(cam.Lens.NearClipPlane - 0.1f) < 0.001f;
        report.AppendLine($"{(fov ? "PASS" : "FAIL")}: existing FOV code, moving={running:F2}, idle={idle:F2}, near={cam.Lens.NearClipPlane:F2}");
        if (!fov) failures++;
    }

    IEnumerator CheckFight()
    {
        var boss = Object.FindFirstObjectByType<BossAI>();
        var playerHealth = player.GetComponent<PlayerHealth>();
        bool received = false, dealt = false, feedbackSeen = false;
        playerHealth.Damaged += _ => received = true;
        boss.GetComponent<BossHealth>().Damaged += _ => dealt = true;
        boss.GetComponentInChildren<Animator>().enabled = true;
        boss.enabled = true;
        player.enabled = true;
        orbit.transform.rotation = Quaternion.Euler(12, 0, 0);
        orbit.enabled = true;
        var attack = typeof(PlayerCombat).GetMethod("StartAttack", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
        var combat = player.GetComponent<PlayerCombat>();
        controller.enabled = false;
        player.transform.position = new Vector3(0, 0.22f, 8.3f);
        controller.enabled = true;
        int frameChecks = 0, intersections = 0;
        float until = Time.realtimeSinceStartup + 10;
        float nextAttack = Time.realtimeSinceStartup + 0.5f;
        while (Time.realtimeSinceStartup < until)
        {
            playerHealth.Heal(100);
            if (Time.realtimeSinceStartup >= nextAttack)
            {
                nextAttack += 1.3f;
                controller.enabled = false;
                Vector3 position = boss.transform.position + boss.transform.forward * 1.7f;
                position.y = 0.22f;
                player.transform.position = position;
                controller.enabled = true;
                player.transform.rotation = Quaternion.LookRotation(Vector3.ProjectOnPlane(boss.transform.position - position, Vector3.up));
                attack.Invoke(combat, new object[] { HitstopManager.ImpactKind.Normal });
            }
            yield return new WaitForEndOfFrame();
            var output = Camera.main;
            float h = output.nearClipPlane * Mathf.Tan(output.fieldOfView * Mathf.Deg2Rad * 0.5f);
            Vector3 center = output.transform.position + output.transform.forward * output.nearClipPlane;
            if (Physics.CheckSphere(output.transform.position, 0.015f, 1 << 6, QueryTriggerInteraction.Ignore) ||
                Physics.CheckBox(center, new Vector3(h * output.aspect, h, 0.002f), output.transform.rotation, 1 << 6, QueryTriggerInteraction.Ignore)) intersections++;
            if (cam.State.PositionCorrection.sqrMagnitude > 0.000001f) feedbackSeen = true;
            frameChecks++;
        }
        bool passed = received && dealt && feedbackSeen && intersections == 0;
        report.AppendLine($"{(passed ? "PASS" : "FAIL")}: live boss fight, rendered frames={frameChecks}, intersections={intersections}, received damage={received}, dealt damage={dealt}, impact offsets observed={feedbackSeen}");
        if (!passed) failures++;
    }
}