using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Lacrimis.Forest
{
    // Stepping on the plate sinks it, then replaces the current scene with the target scene.
    [DisallowMultipleComponent, RequireComponent(typeof(BoxCollider))]
    public sealed class ScenePressurePlate : MonoBehaviour
    {
        [Tooltip("Must be listed in File > Build Profiles > Scene List.")]
        [SerializeField] string targetScene = "Assets/Scenes/ForestApproach.unity";
        [SerializeField, Min(0f)] float pressDepth = 0.06f;
        [SerializeField, Min(0f)] float pressSeconds = 0.2f;

        bool triggered;

        void Reset()
        {
            GetComponent<BoxCollider>().isTrigger = true;
        }

        void OnTriggerEnter(Collider other)
        {
            // Only the player's body counts, so the boss and weapons can't set it off.
            if (triggered || !(other is CharacterController)) return;
            PlayerMovement player = other.GetComponent<PlayerMovement>();
            if (player == null) return;

            if (!Application.CanStreamedLevelBeLoaded(targetScene))
            {
                Debug.LogError($"Pressure plate: {targetScene} is missing from the build scene list.", this);
                return;
            }

            triggered = true;
            StartCoroutine(PressAndLoad(player));
        }

        IEnumerator PressAndLoad(PlayerMovement player)
        {
            player.enabled = false;

            Vector3 up = transform.position;
            Vector3 down = up + Vector3.down * pressDepth;
            for (float t = 0f; t < pressSeconds; t += Time.unscaledDeltaTime)
            {
                transform.position = Vector3.Lerp(up, down, t / pressSeconds);
                yield return null;
            }
            transform.position = down;

            AsyncOperation load = SceneManager.LoadSceneAsync(targetScene, LoadSceneMode.Single);
            if (load == null)
            {
                // Give the player back control and reset the plate rather than stranding them.
                transform.position = up;
                player.enabled = true;
                triggered = false;
            }
        }
    }
}
