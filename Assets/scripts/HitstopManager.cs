using System;
using UnityEngine;
using UnityEngine.SceneManagement;

// Scene-owned timing service. Call Cancel before another system takes ownership
// of a zero timeScale (for example a pause menu). No physics timing is modified.
[DefaultExecutionOrder(-150)]
public sealed class HitstopManager : MonoBehaviour
{
    public enum ImpactKind { Normal, Heavy, Critical }

    [Header("Confirmed impact durations (real seconds)")]
    [SerializeField, Min(0f)] private float normalDuration = 0.05f;
    [SerializeField, Min(0f)] private float heavyBossDuration = 0.15f;
    [SerializeField, Min(0f)] private float criticalBossDuration = 0.4f;
    [Header("Repeated impact safety")]
    [SerializeField, Min(0.4f)] private float maximumContinuousFreeze = 0.65f;
    [SerializeField, Min(0.01f)] private float minimumResumeTime = 0.04f;
    private double freezeStarted;
    private double acceptAfter;
    private float previousScale;
    private double releaseAt;
    public bool IsActive { get; private set; }
    public double ReleaseAt => releaseAt;

    void OnEnable() { acceptAfter = 0; SceneManager.activeSceneChanged += SceneChanged; }
    void OnDisable() { SceneManager.activeSceneChanged -= SceneChanged; Cancel(); }
    void OnApplicationFocus(bool focused) { if (!focused) Cancel(); }
    void OnApplicationPause(bool paused) { if (paused) Cancel(); }
    void SceneChanged(Scene previous, Scene next) => Cancel();
    // Compatibility: the old heavy flag now means the Heavy profile, not Critical.
    public void ConfirmedHit(bool heavyBoss) => ConfirmedHit(heavyBoss ? ImpactKind.Heavy : ImpactKind.Normal);
    public void ConfirmedHit(ImpactKind kind) => Request(kind == ImpactKind.Critical ? criticalBossDuration :
        kind == ImpactKind.Heavy ? heavyBossDuration : normalDuration);

    public void Request(float seconds)
    {
        if (!isActiveAndEnabled || !Application.isPlaying || float.IsNaN(seconds) ||
            float.IsInfinity(seconds) || seconds <= 0f || Time.realtimeSinceStartupAsDouble < acceptAfter) return;
        // An external slow-motion change supersedes our ownership.
        if (IsActive && Time.timeScale != 0f) IsActive = false;
        if (!IsActive)
        {
            if (Time.timeScale <= 0f) return; // Never unpause somebody else's pause.
            freezeStarted = Time.realtimeSinceStartupAsDouble;
            previousScale = Time.timeScale;
            releaseAt = 0;
            IsActive = true;
            Time.timeScale = 0f;
        }
        // Concurrent requests extend to the latest deadline, never add durations.
        releaseAt = Math.Min(freezeStarted + Mathf.Max(0.4f, maximumContinuousFreeze),
            Math.Max(releaseAt, Time.realtimeSinceStartupAsDouble + seconds));
    }
    void Update()
    {
        if (!IsActive) return;
        if (Time.timeScale != 0f) { IsActive = false; return; }
        if (Time.realtimeSinceStartupAsDouble >= releaseAt)
        {
            Cancel();
            acceptAfter = Time.realtimeSinceStartupAsDouble + Mathf.Max(0.01f, minimumResumeTime);
        }
    }
    public void Cancel()
    {
        if (!IsActive) return;
        IsActive = false;
        if (Time.timeScale == 0f) Time.timeScale = previousScale;
        releaseAt = 0;
    }
}
