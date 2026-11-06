using System;
using System.IO;
using System.Linq;
using System.Reflection;
using Lacrimis.Forest;
using Unity.Cinemachine;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object=UnityEngine.Object;

// Editor-owned observer survives scene changes without a persistent runtime object.
[InitializeOnLoad]
public static class ForestTransitionChecks
{
    const string Pending="Forest.TransitionCheck.Pending";
    static bool running,loadingSeen,screenCaptured,playerDamaged,bossDamaged;
    static int stage,errors,activationCount;
    static double until,deadline;
    static float z;
    static PlayerMovement player;
    static Camerapivotscript orbit;
    static CharacterController body;
    static CinemachineBrain brain;
    static LODGroup tree,grassGroup;
    static ForestExitDoor door;
    static BossAI boss;
    static System.Text.StringBuilder report;
    static ForestTransitionChecks()
    {
        EditorApplication.update+=Tick;
        EditorApplication.playModeStateChanged+=state=>
        {
            if(state==PlayModeStateChange.EnteredPlayMode&&SessionState.GetBool(Pending,false)){SessionState.SetBool(Pending,false);running=true;stage=0;errors=activationCount=0;loadingSeen=screenCaptured=playerDamaged=bossDamaged=false;report=new System.Text.StringBuilder("Forest-to-boss integration in Unity "+Application.unityVersion+"\n");until=EditorApplication.timeSinceStartup+.6;deadline=EditorApplication.timeSinceStartup+90;Application.logMessageReceived+=Log;}
            if(state==PlayModeStateChange.ExitingPlayMode&&running){report.AppendLine("FAIL: test interrupted");Save();running=false;Application.logMessageReceived-=Log;}
        };
    }
    [MenuItem("LACRIMIS/Forest/Run Forest To Boss Integration Check")]
    public static void Run()
    {
        if(EditorApplication.isPlayingOrWillChangePlaymode||EditorApplication.isCompiling||SceneManager.GetActiveScene().path!=ForestApproachArtPass.ScenePath||SceneManager.GetActiveScene().isDirty)throw new Exception("Open the saved forest in Edit Mode");
        if(EditorPrefs.GetBool("SaveDuringPlay_Enabled",false))throw new Exception("Disable Cinemachine Save During Play before testing");
        EditorWindow.GetWindow(Type.GetType("UnityEditor.GameView,UnityEditor")).Focus();SessionState.SetBool(Pending,true);EditorApplication.isPlaying=true;
    }
    static void Log(string m,string trace,LogType type){if(type==LogType.Error||type==LogType.Exception)errors++;}
    static void Require(bool condition,string text){if(!condition)throw new Exception(text);report.AppendLine("PASS: "+text);}
    static void SetView(LODGroup group,float distance)
    {
        Vector3 center=group.transform.TransformPoint(group.localReferencePoint);Camera.main.farClipPlane=100;Camera.main.fieldOfView=65;Camera.main.transform.SetPositionAndRotation(center+Vector3.back*distance,Quaternion.identity);
        until=EditorApplication.timeSinceStartup+.8;
    }
    static void Tick()
    {
        if(!running||!EditorApplication.isPlaying)return;
        try
        {
            double now=EditorApplication.timeSinceStartup;if(now>deadline)throw new Exception("Integration check timed out at stage "+stage);
            var scene=SceneManager.GetActiveScene();
            if(stage==0)
            {
                if(now<until)return;
                player=Object.FindFirstObjectByType<PlayerMovement>();orbit=player.GetComponentInChildren<Camerapivotscript>();body=player.GetComponent<CharacterController>();player.enabled=false;orbit.enabled=false;player.GetComponent<CursorLockController>().enabled=false;brain=Camera.main.GetComponent<CinemachineBrain>();brain.enabled=false;
                door=Object.FindFirstObjectByType<ForestExitDoor>();
                var proxy=new GameObject("Non-player collider test",typeof(BoxCollider));door.SendMessage("OnTriggerEnter",proxy.GetComponent<Collider>());Require(!door.IsTransitioning&&door.ActivationCount==0,"Non-player collider is ignored");Object.DestroyImmediate(proxy);
                tree=Object.FindObjectsByType<LODGroup>(FindObjectsSortMode.None).First(g=>g.name.StartsWith("Tree A"));grassGroup=Object.FindObjectsByType<LODGroup>(FindObjectsSortMode.None).First(g=>g.name.StartsWith("Grass sector"));SetView(tree,8*tree.transform.lossyScale.x);stage=1;return;
            }
            if(stage<=5)
            {
                if(now<until)return;
                var lods=tree.GetLODs();
                if(stage==1){Require(lods[0].renderers.Any(r=>r.isVisible),"Near tree LOD0 renders");SetView(tree,29*tree.transform.lossyScale.x);stage=2;return;}
                if(stage==2){Require(lods[1].renderers.Any(r=>r.isVisible)&&!lods[0].renderers.Any(r=>r.isVisible),"Distant tree switches to LOD1");SetView(tree,52*tree.transform.lossyScale.x);stage=3;return;}
                if(stage==3){Require(!lods.SelectMany(l=>l.renderers).Any(r=>r.isVisible)&&tree.GetComponent<Collider>().enabled,"Far tree renderers cull while its collider remains enabled");SetView(grassGroup,8);stage=4;return;}
                if(stage==4){Require(grassGroup.GetLODs()[0].renderers.Any(r=>r.isVisible),"Near grass batch renders");SetView(grassGroup,52);stage=5;return;}
                Require(!grassGroup.GetLODs()[0].renderers.Any(r=>r.isVisible),"Far grass batch is culled independently of camera far clip");
                Camera.main.farClipPlane=48;brain.enabled=true;z=-43;MoveForest(z);Object.FindFirstObjectByType<CinemachineCamera>().PreviousStateIsValid=false;stage=6;return;
            }
            if(stage==6)
            {
                if(door.IsTransitioning)
                {
                    activationCount=door.ActivationCount;door.SendMessage("OnTriggerEnter",body);Require(activationCount==1&&door.ActivationCount==1,"Correct player body activates gate exactly once; duplicate entry ignored");stage=7;return;
                }
                z+=Mathf.Clamp(Time.unscaledDeltaTime,0,.033f)*8;MoveForest(z);if(z>48.5f)throw new Exception("Player reached exit without activating trigger");return;
            }
            if(stage==7)
            {
                if(scene.name=="LoadingScreen")
                {
                    var loading=Object.FindFirstObjectByType<ForestLoadingScreen>();if(!loadingSeen){Require(loading!=null,"Dedicated loading scene appears");loadingSeen=true;}
                    if(loading.ContentAlpha>.9f&&!screenCaptured){ScreenCapture.CaptureScreenshot("Documentation/ForestTransition/Loading-Screen.png");screenCaptured=true;}
                    RequireOnce(loading.LoadRequestCount<=1,"loader request guard");return;
                }
                if(scene.name!="BossArena")return;
                Require(loadingSeen,"Loading screen was observed before arena activation");until=now+.8;stage=8;return;
            }
            if(stage==8)
            {
                if(now<until)return;
                player=Object.FindFirstObjectByType<PlayerMovement>();body=player.GetComponent<CharacterController>();boss=Object.FindFirstObjectByType<BossAI>();
                Require(Object.FindObjectsByType<PlayerMovement>(FindObjectsSortMode.None).Length==1&&Object.FindObjectsByType<PlayerHUD>(FindObjectsSortMode.None).Length==1&&Object.FindObjectsByType<HitstopManager>(FindObjectsSortMode.None).Length==1,"Arena has one player, HUD and timing manager");
                Require(Object.FindObjectsByType<CinemachineBrain>(FindObjectsSortMode.None).Length==1&&Object.FindObjectsByType<CinemachineCamera>(FindObjectsSortMode.None).Length==1,"Arena has one camera Brain and one Cinemachine camera");
                Require(SceneManager.sceneCount==1&&Object.FindFirstObjectByType<ForestExitDoor>()==null&&Object.FindFirstObjectByType<ForestLoadingScreen>()==null,"Forest and loading scene objects unload completely");
                Require(Mathf.Abs(player.transform.position.z+29)<.2f&&!boss.IsAwake&&Object.FindFirstObjectByType<BossArenaEncounter>().State==BossArenaEncounter.EncounterState.Waiting,"Existing arena entry spawn is safe and boss remains dormant");
                player.enabled=false;player.GetComponent<CursorLockController>().enabled=false;player.GetComponent<PlayerHealth>().Damaged+=_=>playerDamaged=true;boss.GetComponent<BossHealth>().Damaged+=_=>bossDamaged=true;
                MoveBoss(new Vector3(0,.22f,-17));until=now+2;stage=9;return;
            }
            if(stage==9)
            {
                if(now<until)return;Require(boss.IsAwake&&Object.FindFirstObjectByType<BossArenaEncounter>().State==BossArenaEncounter.EncounterState.Fighting&&GameObject.Find("Entrance Seal | closed during combat")!=null,"Arena territory activates the original boss encounter and seals entrance");MoveBoss(boss.transform.position+boss.transform.forward*1.7f);until=now+8;stage=10;return;
            }
            if(stage==10)
            {
                if(!playerDamaged&&now<until)return;Require(playerDamaged,"Existing boss attack damages the player");player.GetComponent<PlayerHealth>().Heal(100);MoveBoss(boss.transform.position+boss.transform.forward*1.7f);player.transform.rotation=Quaternion.LookRotation(Vector3.ProjectOnPlane(boss.transform.position-player.transform.position,Vector3.up));
                typeof(PlayerCombat).GetMethod("StartAttack",BindingFlags.NonPublic|BindingFlags.Instance).Invoke(player.GetComponent<PlayerCombat>(),new object[]{HitstopManager.ImpactKind.Normal});until=now+2;stage=11;return;
            }
            if(stage==11)
            {
                if(!bossDamaged&&now<until)return;Require(bossDamaged,"Existing player sword swing/hit detection damages boss");boss.GetComponent<BossHealth>().TakeDamage(10000);until=now+1;stage=12;return;
            }
            if(now<until)return;Require(boss.IsDefeated&&Object.FindFirstObjectByType<BossArenaEncounter>().State==BossArenaEncounter.EncounterState.Completed&&GameObject.Find("Entrance Seal | closed during combat")==null,"Boss defeat retains existing victory and entrance reopening");Require(errors==0,"No runtime errors or exceptions during end-to-end check");report.AppendLine("PASS: forest -> loading screen -> BossArena end-to-end integration. Screenshot captured="+screenCaptured);Finish();
        }
        catch(Exception e){report.AppendLine("FAIL: "+e);Finish();}
    }
    static void RequireOnce(bool condition,string text){if(!condition)throw new Exception(text);}
    static void MoveForest(float value)
    {
        Vector3 target=ForestApproachArtPass.Route(value)+Vector3.up*(body.height*.5f-body.center.y+.035f);body.Move(target-player.transform.position);
        var direction=ForestApproachArtPass.Route(value+.2f)-ForestApproachArtPass.Route(value);orbit.transform.SetPositionAndRotation(player.transform.position+Vector3.up*orbit.targetHeightOffset,Quaternion.Euler(12,Quaternion.LookRotation(direction).eulerAngles.y,0));
    }
    static void MoveBoss(Vector3 target){body.enabled=false;target.y=.22f;player.transform.position=target;body.enabled=true;Physics.SyncTransforms();}
    static void Save(){Directory.CreateDirectory("Documentation/ForestTransition");File.WriteAllText("Documentation/ForestTransition/End-To-End-Validation.txt",report.ToString());}
    static void Finish(){running=false;Application.logMessageReceived-=Log;Save();Debug.Log(report);EditorApplication.isPlaying=false;}
}