using UnityEngine;
using UnityEngine.InputSystem;

// Runs before orbit and combat so a capture click can never become an attack.
[DefaultExecutionOrder(-200)]
public sealed class CursorLockController : MonoBehaviour
{
    [SerializeField] private bool lockOnStart = true;
    private int capturedFrame = -1;
    private PlayerHealth health;
    public bool GameplayInputAllowed => isActiveAndEnabled && Application.isFocused &&
        Cursor.lockState == CursorLockMode.Locked && Time.frameCount != capturedFrame &&
        (health == null || !health.IsDead);

    void Awake() => health = GetComponent<PlayerHealth>();
    void Start() { if (lockOnStart && Application.isFocused) Lock(); }
    void OnEnable() { if (health != null) health.Died += Unlock; }
    void OnDisable()
    {
        if (health != null) health.Died -= Unlock;
        Unlock();
    }
    void Update()
    {
        if (!Application.isFocused || (health != null && health.IsDead)) { Unlock(); return; }
        if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
        { Unlock(); return; }
        if (Cursor.lockState != CursorLockMode.Locked && Mouse.current != null &&
            Mouse.current.leftButton.wasPressedThisFrame) Lock();
    }
    public void Lock()
    {
        if (!Application.isFocused || (health != null && health.IsDead)) return;
        capturedFrame = Time.frameCount;
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
    }
    public void Unlock() { Cursor.lockState = CursorLockMode.None; Cursor.visible = true; }
    void OnApplicationFocus(bool focused) { if (!focused) Unlock(); }
    void OnApplicationPause(bool paused) { if (paused) Unlock(); }
}
