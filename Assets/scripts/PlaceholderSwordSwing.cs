using UnityEngine;

// Stand-in for a real attack animation: swings this transform through set poses
// and tells PlayerCombat when the blade is live. Delete it along with the
// placeholder sword once a real clip exists; PlayerCombat needs no changes.
public class PlaceholderSwordSwing : MonoBehaviour
{
    [Tooltip("Local rotation while not attacking.")]
    public Vector3 restPose = new Vector3(55f, 20f, 0f);
    [Tooltip("Local rotation at the end of the wind-up.")]
    public Vector3 windupPose = new Vector3(5f, 110f, 0f);
    [Tooltip("Local rotation at the end of the swing.")]
    public Vector3 strikePose = new Vector3(15f, -80f, 0f);

    [Min(0f)] public float windup = 0.12f;
    [Tooltip("Time the swing takes. The blade can only hit during this.")]
    [Min(0.02f)] public float active = 0.14f;
    [Min(0f)] public float recovery = 0.22f;

    private PlayerCombat combat;
    private float time;
    private bool hitWindowOpened;

    void Awake()
    {
        transform.localRotation = Quaternion.Euler(restPose);
    }

    public void Play(PlayerCombat owner)
    {
        combat = owner;
        time = 0f;
        hitWindowOpened = false;
    }

    void Update()
    {
        if (combat == null)
            return;

        time += Time.deltaTime;
        if (time < windup)
        {
            SetPose(restPose, windupPose, Smooth(time / windup));
        }
        else if (time < windup + active)
        {
            if (!hitWindowOpened)
            {
                hitWindowOpened = true;
                SetPose(windupPose, windupPose, 0f);
                combat.OpenHitWindow();
            }
            float t = (time - windup) / active;
            SetPose(windupPose, strikePose, 1f - (1f - t) * (1f - t));
        }
        else if (time < windup + active + recovery)
        {
            combat.CloseHitWindow();
            SetPose(strikePose, restPose, Smooth((time - windup - active) / recovery));
        }
        else
        {
            SetPose(restPose, restPose, 0f);
            combat.FinishAttack();
            combat = null;
        }
    }

    void SetPose(Vector3 from, Vector3 to, float t)
    {
        // Lerping Euler angles keeps the swing on its arc.
        transform.localRotation = Quaternion.Euler(Vector3.Lerp(from, to, t));
    }

    static float Smooth(float t) => t * t * (3f - 2f * t);
}
