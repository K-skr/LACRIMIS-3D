using System;
using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Lacrimis.Forest
{
    [DisallowMultipleComponent, RequireComponent(typeof(BoxCollider))]
    public sealed class ForestExitDoor : MonoBehaviour
    {
        public const string LoadingScene="Assets/Scenes/LoadingScreen.unity";
        [SerializeField] PlayerMovement player;
        [SerializeField] CanvasGroup fade;
        [SerializeField, Min(0)] float fadeSeconds=.35f;
        public bool IsTransitioning { get; private set; }
        public int ActivationCount { get; private set; }
        public PlayerMovement Player => player;

        void OnTriggerEnter(Collider other)
        {
            // Only the assigned scene player's body can activate the gate, not weapons/NPCs.
            if(IsTransitioning||player==null||other!=player.GetComponent<CharacterController>()||player.gameObject.scene!=gameObject.scene)return;
            if(!Application.CanStreamedLevelBeLoaded(LoadingScene)){Debug.LogError("Forest gate: LoadingScreen is missing from the active build scene list.",this);return;}
            IsTransitioning=true;ActivationCount++;StartCoroutine(LeaveForest());
        }
        IEnumerator LeaveForest()
        {
            var orbit=player.GetComponentInChildren<Camerapivotscript>();var cursor=player.GetComponent<CursorLockController>();
            bool moving=player.enabled,looking=orbit!=null&&orbit.enabled,capturing=cursor!=null&&cursor.enabled;
            player.enabled=false;if(orbit!=null)orbit.enabled=false;if(cursor!=null)cursor.enabled=false;
            if(fade!=null)
            {
                fade.blocksRaycasts=true;
                for(float t=0;t<fadeSeconds;t+=Time.unscaledDeltaTime){fade.alpha=fadeSeconds<=0?1:Mathf.Clamp01(t/fadeSeconds);yield return null;}
                fade.alpha=1;
            }
            // Present the black frame before the single-mode async scene change.
            yield return new WaitForEndOfFrame();
            AsyncOperation load=null;
            try{load=SceneManager.LoadSceneAsync(LoadingScene,LoadSceneMode.Single);}
            catch(Exception e){Debug.LogException(e,this);}
            if(load==null)
            {
                IsTransitioning=false;player.enabled=moving;if(orbit!=null)orbit.enabled=looking;if(cursor!=null)cursor.enabled=capturing;
                if(fade!=null){fade.alpha=0;fade.blocksRaycasts=false;}yield break;
            }
            while(!load.isDone)yield return null;
        }
    }
}