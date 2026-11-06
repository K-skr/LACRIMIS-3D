using UnityEngine;
using Unity.Cinemachine;

[DefaultExecutionOrder(100)]
[RequireComponent(typeof(CinemachineCamera))]
public sealed class DynamicCameraZoom : MonoBehaviour
{
    [SerializeField] private PlayerMovement movement;
    [SerializeField, Range(1f, 179f)] private float normalFov = 60f;
    [SerializeField, Range(1f, 179f)] private float runningFov = 70f;
    [SerializeField, Min(0.01f)] private float smoothTime = 0.3f;
    [Tooltip("Actual planar speed as a fraction of the existing moveSpeed. This project has no separate sprint input.")]
    [SerializeField, Range(0f, 0.95f)] private float runStartsAt = 0.55f;
    private CinemachineCamera virtualCamera;
    private float originalFov;
    private float velocity;
    void OnEnable()
    {
        virtualCamera = GetComponent<CinemachineCamera>();
        originalFov = virtualCamera.Lens.FieldOfView;
        velocity = 0f;
    }
    void Update()
    {
        if (movement == null || Time.deltaTime <= 0f) return;
        float fraction = movement.PlanarSpeed / Mathf.Max(0.01f, movement.moveSpeed);
        float run = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(runStartsAt, 1f, fraction));
        virtualCamera.Lens.FieldOfView = Mathf.SmoothDamp(virtualCamera.Lens.FieldOfView,
            Mathf.Lerp(normalFov, runningFov, run), ref velocity, smoothTime,
            Mathf.Infinity, Time.deltaTime);
    }
    void OnDisable() { if (virtualCamera != null) virtualCamera.Lens.FieldOfView = originalFov; }
}
