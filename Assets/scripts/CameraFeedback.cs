using UnityEngine;
using Unity.Cinemachine;
using UnityEngine.SceneManagement;

// Output corrections only: tracking, orbit targets and the zoom's base lens
// never inherit impact offsets. All envelopes use real time, including hitstop.
[DisallowMultipleComponent]
public sealed class CameraFeedback : CinemachineExtension
{
    [System.Serializable]
    public struct Shake
    {
        [Header("Secondary rotation (degrees)")]
        [Min(0f)] public float amplitude;
        [Min(0f)] public float frequency;
        [Min(0.001f)] public float duration;
        [Min(0.01f)] public float falloff;
        [Header("Directional impulse (camera-local metres / degrees)")]
        public Vector3 positionImpulse;
        public Vector3 rotationImpulse;
        [Min(0f)] public float positionalAmplitude;
        [Range(0f, 1f)] public float directionInfluence;
        [Header("Impulse recovery")]
        [Min(0.001f)] public float attackTime;
        [Min(0f)] public float recoverySpeed;
        [Range(0f, 1f)] public float secondaryMotion;

        // Existing callers retain rotation-only noise unless they opt into kicks.
        public Shake(float a, float f, float d, float e = 2f)
        {
            amplitude = a; frequency = f; duration = d; falloff = e;
            positionImpulse = rotationImpulse = Vector3.zero;
            positionalAmplitude = directionInfluence = 0f;
            attackTime = 0.012f; recoverySpeed = 5f; secondaryMotion = 0.2f;
        }
    }
    [SerializeField, Min(0f)] private float maximumAngle = 2.5f;
    [SerializeField, Min(0f)] private float maximumPosition = 0.12f;
    private struct Impulse
    {
        public Shake shake;
        public double started;
        public float seed;
        public Vector3 worldDirection;
    }
    private readonly Impulse[] impulses = new Impulse[8];
    private int sequence;

    protected override void OnEnable()
    {
        base.OnEnable();
        Clear();
        SceneManager.activeSceneChanged += SceneChanged;
    }
    void OnDisable() { SceneManager.activeSceneChanged -= SceneChanged; Clear(); }
    void SceneChanged(Scene previous, Scene next) => Clear();
    public void Play(Shake shake) => Play(shake, Vector3.zero);
    public void Play(Shake shake, Vector3 worldDirection)
    {
        if (!Application.isPlaying || !isActiveAndEnabled || shake.duration <= 0f) return;
        double now = Time.realtimeSinceStartupAsDouble;
        // Reuse only expired slots. A burst beyond capacity is ignored rather
        // than snapping an active impulse off or growing an unbounded queue.
        for (int i = 0; i < impulses.Length; i++)
        {
            if (impulses[i].shake.duration > 0f && now - impulses[i].started < impulses[i].shake.duration) continue;
            impulses[i] = new Impulse { shake = shake, started = now,
                seed = (++sequence % 1000) * 7.13f, worldDirection = worldDirection.normalized };
            return;
        }
    }
    public void Clear() => System.Array.Clear(impulses, 0, impulses.Length);
    protected override void PostPipelineStageCallback(CinemachineVirtualCameraBase vcam,
        CinemachineCore.Stage stage, ref CameraState state, float deltaTime)
    {
        if (stage != CinemachineCore.Stage.Noise || !Application.isPlaying || !isActiveAndEnabled) return;
        Vector3 angles = Vector3.zero;
        Vector3 position = Vector3.zero;
        double now = Time.realtimeSinceStartupAsDouble;
        for (int i = 0; i < impulses.Length; i++)
        {
            Impulse p = impulses[i];
            float age = (float)(now - p.started);
            if (p.shake.duration <= 0f || age < 0f || age >= p.shake.duration) continue;
            Shake s = p.shake;
            float t = age / s.duration;
            float rise = Mathf.SmoothStep(0f, 1f, age / Mathf.Max(0.001f, s.attackTime));
            float envelope = rise * Mathf.Pow(1f - t, Mathf.Max(0.01f, s.falloff));
            float phase = age * Mathf.Max(0f, s.frequency);
            float kick = envelope * Mathf.Exp(-Mathf.Max(0f, s.recoverySpeed) * age) *
                (1f + Mathf.Sin(phase * Mathf.PI * 2f) * s.secondaryMotion);
            Vector3 direction = Quaternion.Inverse(state.RawOrientation) * p.worldDirection;
            Vector3 positionKick = s.positionImpulse + direction *
                (s.positionImpulse.magnitude * s.directionInfluence);
            Vector3 rotationKick = s.rotationImpulse +
                new Vector3(-direction.y, direction.x, -direction.x * 0.25f) *
                (s.rotationImpulse.magnitude * s.directionInfluence);
            Vector3 noise = new Vector3(Noise(p.seed, phase), Noise(p.seed + 31f, phase),
                Noise(p.seed + 67f, phase) * 0.35f);
            angles += rotationKick * kick + noise * (s.amplitude * envelope);
            position += positionKick * kick + noise * (s.positionalAmplitude * envelope);
        }
        // Smooth saturation controls overlap without a hard clamp boundary.
        state.OrientationCorrection *= Quaternion.Euler(Limit(angles, maximumAngle));
        state.PositionCorrection += state.RawOrientation * Limit(position, maximumPosition);
    }
    static Vector3 Limit(Vector3 value, float maximum) => maximum <= 0f ? Vector3.zero :
        value / Mathf.Sqrt(1f + value.sqrMagnitude / (maximum * maximum));
    static float Noise(float seed, float time) => Mathf.PerlinNoise(seed, time) * 2f - 1f;
}
