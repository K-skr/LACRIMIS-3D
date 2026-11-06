using System;
using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Lacrimis.Forest
{
    // Scene-owned loading UI. Nothing persists from the forest into the arena.
    public sealed class ForestLoadingScreen : MonoBehaviour
    {
        public const string ArenaScene="Assets/Scenes/BossArena.unity";
        [SerializeField] CanvasGroup content;
        [SerializeField] Image progressFill;
        [SerializeField] Text status;
        [SerializeField, Min(0)] float revealSeconds=.25f;
        public int LoadRequestCount { get; private set; }
        public float DisplayedProgress { get; private set; }
        public float ContentAlpha => content!=null?content.alpha:1;

        IEnumerator Start()
        {
            Cursor.lockState=CursorLockMode.None;Cursor.visible=true;
            if(content!=null)content.alpha=0;SetProgress(0);
            // Ensure the loading scene has actually painted before starting the next load.
            yield return null;yield return new WaitForEndOfFrame();
            if(!Application.CanStreamedLevelBeLoaded(ArenaScene)){Fail("The court is unavailable. Check the build scene list.");yield break;}
            AsyncOperation operation=null;
            try{operation=SceneManager.LoadSceneAsync(ArenaScene,LoadSceneMode.Single);}
            catch(Exception e){Debug.LogException(e,this);}
            if(operation==null){Fail("The court could not be loaded.");yield break;}
            LoadRequestCount++;operation.allowSceneActivation=false;
            float revealed=0;
            while(operation.progress<.9f||revealed<revealSeconds)
            {
                revealed+=Time.unscaledDeltaTime;if(content!=null)content.alpha=revealSeconds<=0?1:Mathf.Clamp01(revealed/revealSeconds);
                // Unity reports 0..0.9 while loading with activation held. No synthetic percentage.
                SetProgress(Mathf.Clamp01(operation.progress/.9f));
                yield return null;
            }
            SetProgress(1);if(content!=null)content.alpha=1;
            if(status!=null)status.text="ENTERING THE HUNGERING COURT";
            yield return null;yield return new WaitForEndOfFrame();
            operation.allowSceneActivation=true;
            while(!operation.isDone)yield return null;
        }
        void SetProgress(float value)
        {
            DisplayedProgress=value;if(progressFill==null)return;progressFill.fillAmount=value;
            progressFill.rectTransform.anchorMax=new Vector2(value,1);
        }
        void Fail(string message){if(content!=null)content.alpha=1;if(status!=null)status.text=message;Debug.LogError("LACRIMIS loading: "+message,this);}
    }
}