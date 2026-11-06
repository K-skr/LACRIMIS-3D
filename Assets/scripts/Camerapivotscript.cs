using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Serialization;

// Read look before movement and rotate the target before the Brain's LateUpdate.
// Cinemachine still owns the camera itself.
[DefaultExecutionOrder(-100)]
public class Camerapivotscript : MonoBehaviour
{
    [Header("References")]
    public Transform player;

    [Tooltip("World-space height above the player origin. The orbit pivot has no horizontal offset.")]
    public float targetHeightOffset = -0.34f;

    [Header("Automatic Follow")]
    [Tooltip("Swing the camera behind the player's facing. Turn off for strafe movement, where only look input should turn the camera.")]
    public bool autoFollow = true;
    [Tooltip("Maximum automatic follow rotation speed in degrees per second.")]
    [Min(0f)] public float automaticFollowRotationSpeed = 360f;
    [Tooltip("Rotation response time in seconds. Larger values produce more visible lag.")]
    [FormerlySerializedAs("recenterSmoothTime")]
    [Min(0.01f)] public float rotationDamping = 0.5f;

    [Header("Automatic Recenter")]
    [Min(0f)] public float recenterDelay = 0.5f;
    [Tooltip("Maximum return speed in degrees per second after manual look ends.")]
    [Min(0f)] public float recenterSpeed = 540f;

    [Header("Manual Look")]
    [Min(0f)] public float mouseSensitivity = 0.15f;
    [Min(0f)] public float gamepadLookSpeed = 150f;
    [Range(0f, 1f)] public float gamepadDeadZone = 0.15f;
    public float minimumPitch = -30f;
    public float maximumPitch = 65f;
    public bool invertY;
    [Tooltip("Manual look smoothing in seconds. Zero gives raw mouse response.")]
    [Min(0f)] public float manualLookSmoothTime = 0.025f;
    private float targetYaw;
    private float targetPitch;
    private float manualYawVelocity;
    private float pitchVelocity;
    private CursorLockController cursorLock;

    public bool ManualLookActive { get; private set; }
    public float Yaw { get; private set; }

    private float pitch;
    private float yawVelocity;
    private bool recenteringAfterManualLook;
    private float lastManualLookTime = float.NegativeInfinity;

    void OnEnable()
    {
        Yaw = transform.eulerAngles.y;
        pitch = Mathf.Clamp(Mathf.DeltaAngle(0f, transform.eulerAngles.x),
            minimumPitch, maximumPitch);
        targetYaw = Yaw;
        targetPitch = pitch;
        manualYawVelocity = pitchVelocity = 0f;
        cursorLock = player != null ? player.GetComponent<CursorLockController>() : null;
        yawVelocity = 0f;
        recenteringAfterManualLook = false;
        lastManualLookTime = float.NegativeInfinity;
        ManualLookActive = false;
    }

    void Update()
    {
        ManualLookActive = false;
        if (player == null || !Application.isFocused || Time.timeScale == 0f ||
            (cursorLock != null && !cursorLock.GameplayInputAllowed))
            return;

        Vector2 mouse = Mouse.current != null ? Mouse.current.delta.ReadValue() : Vector2.zero;
        Vector2 stick = Gamepad.current != null ? Gamepad.current.rightStick.ReadValue() : Vector2.zero;
        if (stick.sqrMagnitude < gamepadDeadZone * gamepadDeadZone)
            stick = Vector2.zero;
        if (mouse.sqrMagnitude < 0.01f)
            mouse = Vector2.zero;

        ManualLookActive = mouse != Vector2.zero || stick != Vector2.zero;
        if (!ManualLookActive)
            return;

        // Mouse delta is already per-frame; stick deflection is a rate.
        Vector2 look = mouse * mouseSensitivity + stick * gamepadLookSpeed * Time.deltaTime;
        targetYaw = Mathf.Repeat(targetYaw + look.x, 360f);
        targetPitch = Mathf.Clamp(targetPitch + look.y * (invertY ? 1f : -1f), minimumPitch, maximumPitch);
        lastManualLookTime = Time.time;
        yawVelocity = 0f;
        recenteringAfterManualLook = true;
    }

    void LateUpdate()
    {
        if (player == null)
            return;

        // Anchor directly above the player, independent of inherited rotation.
        // Positional lag or a horizontal offset would stretch the orbit during turns.
        transform.position = player.position + Vector3.up * targetHeightOffset;

        if (!Application.isFocused || Time.timeScale == 0f) return;
        bool inputAllowed = cursorLock == null || cursorLock.GameplayInputAllowed;
        if (inputAllowed)
        {
            Yaw = Mathf.SmoothDampAngle(Yaw, targetYaw, ref manualYawVelocity,
                manualLookSmoothTime, Mathf.Infinity, Time.deltaTime);
            pitch = Mathf.SmoothDampAngle(pitch, targetPitch, ref pitchVelocity,
                manualLookSmoothTime, Mathf.Infinity, Time.deltaTime);
        }
        else
        {
            targetYaw = Yaw; targetPitch = pitch;
            manualYawVelocity = pitchVelocity = 0f;
        }

        if (inputAllowed && autoFollow && !ManualLookActive && Time.time - lastManualLookTime >= recenterDelay)
        {
            // Always target the full facing angle; speed limits affect catch-up,
            // never the amount of rotation or the final behind-player alignment.
            float speed = recenteringAfterManualLook ? recenterSpeed : automaticFollowRotationSpeed;
            Yaw = Mathf.SmoothDampAngle(Yaw, player.eulerAngles.y,
                ref yawVelocity, Mathf.Max(0.01f, rotationDamping),
                Mathf.Max(0f, speed), Time.deltaTime);

            targetYaw = Yaw;
            manualYawVelocity = 0f;
            if (Mathf.Abs(Mathf.DeltaAngle(Yaw, player.eulerAngles.y)) < 0.1f)
                recenteringAfterManualLook = false;
        }

        // World rotation cancels inherited player turns during manual look.
        // Rotate only the existing tracking target, never a Camera transform.
        transform.rotation = Quaternion.Euler(pitch, Yaw, 0f);
    }
}
