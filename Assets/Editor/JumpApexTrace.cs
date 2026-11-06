using System.Linq;
using UnityEditor;
using UnityEngine;

// Optional Editor-only trace; observes animation and positions without changing them.
public static class JumpApexTrace
{
    static Animator animator;
    static CharacterController controller;
    static Transform body;
    static bool launched;
    static bool sawFreefall;
    static int previousFrame;
    static float launchTime;
    static float apexTime;
    static float freefallTime;
    static float previousVelocity;
    static double deadline;

    [MenuItem("Tools/Mo Animations/Trace Next Jump Apex (Play Mode)")]
    public static void Begin()
    {
        if (!EditorApplication.isPlaying)
        {
            Debug.LogWarning("Enter Play Mode, start this trace, then jump once.");
            return;
        }
        animator = Object.FindObjectsByType<Animator>(FindObjectsSortMode.None).FirstOrDefault(candidate =>
            AssetDatabase.GetAssetPath(candidate.runtimeAnimatorController) == "Assets/Mo/Mo_animator.controller");
        if (animator == null)
        {
            Debug.LogError("No active scene Animator uses Mo_animator.controller.");
            return;
        }
        body = animator.transform.Find("character scaler/ARMATURE/body controller");
        controller = animator.GetComponent<CharacterController>();
        launched = sawFreefall = false;
        apexTime = freefallTime = float.NaN;
        previousVelocity = 0f;
        previousFrame = -1;
        deadline = EditorApplication.timeSinceStartup + 30;
        EditorApplication.update -= Sample;
        EditorApplication.update += Sample;
        Debug.Log("Jump trace armed. Jump within 30 seconds; apex, Freefall entry and contact will be logged.");
    }

    static void Sample()
    {
        if (!EditorApplication.isPlaying || animator == null || EditorApplication.timeSinceStartup > deadline)
        {
            EditorApplication.update -= Sample;
            return;
        }
        if (previousFrame == Time.frameCount) return;
        previousFrame = Time.frameCount;
        float velocity = animator.GetFloat("VerticalVelocity");
        bool grounded = animator.GetBool("Grounded");
        if (!launched && !grounded && velocity > 0f)
        {
            launched = true;
            launchTime = Time.time;
            Log("Launch", velocity);
        }
        if (launched)
        {
            if (float.IsNaN(apexTime) && previousVelocity > 0.1f && velocity <= 0.1f)
            {
                apexTime = Time.time;
                Log("Near apex", velocity);
            }
            bool freefall = animator.GetCurrentAnimatorStateInfo(0).IsName("Base Layer.Freefall") ||
                (animator.IsInTransition(0) && animator.GetNextAnimatorStateInfo(0).IsName("Base Layer.Freefall"));
            if (freefall && !sawFreefall)
            {
                sawFreefall = true;
                freefallTime = Time.time;
                Log("Freefall entered or blending in", velocity);
            }
            if (grounded)
            {
                Log("Ground contact", velocity);
                Debug.Log(sawFreefall ? "Apex-to-Freefall delay: " +
                    ((freefallTime - apexTime) * 1000f).ToString("F1") + " ms (sampled per rendered frame)." :
                    "No Freefall state/transition was observed before contact. Check the live Animator/controller.");
                EditorApplication.update -= Sample;
            }
        }
        previousVelocity = velocity;
    }

    static void Log(string marker, float velocity)
    {
        float bodyOffset = body != null ? body.position.y - animator.transform.position.y : float.NaN;
        float controllerVelocity = controller != null ? controller.velocity.y : float.NaN;
        Debug.Log(marker + ": t=" + (Time.time - launchTime).ToString("F3") + "s, VerticalVelocity=" +
            velocity.ToString("F3") + ", controllerVelocityY=" + controllerVelocity.ToString("F3") +
            ", playerY=" + animator.transform.position.y.ToString("F3") +
            ", bodyOffsetY=" + bodyOffset.ToString("F3") + ", Grounded=" + animator.GetBool("Grounded"), animator);
    }
}
