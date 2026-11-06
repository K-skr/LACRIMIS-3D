using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using Unity.Cinemachine;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object=UnityEngine.Object;

[InitializeOnLoad]
public static class ForestApproachPlayChecks
{
    const string Key="ForestApproach.PlayChecks";
    static ForestApproachPlayChecks(){EditorApplication.playModeStateChanged+=state=>{if(state==PlayModeStateChange.EnteredPlayMode&&SessionState.GetBool(Key,false)){SessionState.SetBool(Key,false);new GameObject("Forest traversal check (Play Mode only)").AddComponent<ForestApproachTraversal>();}};}
    [MenuItem("LACRIMIS/Forest/Run Forest Traversal Check")]
    public static void Run()
    {
        if(UnityEngine.Object.FindFirstObjectByType<Lacrimis.Forest.ForestExitDoor>()!=null){ForestTransitionChecks.Run();return;}
        if(EditorApplication.isPlayingOrWillChangePlaymode||EditorApplication.isCompiling||SceneManager.GetActiveScene().path!=ForestApproachArtPass.ScenePath||SceneManager.GetActiveScene().isDirty)throw new Exception("Open the saved ForestApproach scene in Edit Mode");
        if(EditorPrefs.GetBool("SaveDuringPlay_Enabled",false))throw new Exception("Disable Cinemachine Save During Play before testing");
        var type=Type.GetType("UnityEditor.GameView,UnityEditor");EditorWindow.GetWindow(type).Focus();SessionState.SetBool(Key,true);EditorApplication.isPlaying=true;
    }
}
public sealed class ForestApproachTraversal:MonoBehaviour
{
    int errors,intersections,failures,frames;float maxDrift;
    readonly List<float> times=new List<float>();
    void OnLog(string m,string s,LogType type){if(type==LogType.Error||type==LogType.Exception)errors++;}
    void OnDestroy(){Application.logMessageReceived-=OnLog;}
    IEnumerator Start()
    {
        Application.logMessageReceived+=OnLog;yield return new WaitForSeconds(.5f);
        var player=Object.FindFirstObjectByType<PlayerMovement>();var controller=player.GetComponent<CharacterController>();var orbit=player.GetComponentInChildren<Camerapivotscript>();var vc=Object.FindFirstObjectByType<CinemachineCamera>();
        player.enabled=false;orbit.enabled=false;player.GetComponent<CursorLockController>().enabled=false;
        float bottom=controller.height*.5f-controller.center.y;float z=-43;
        while(z<48)
        {
            float dt=Mathf.Min(Time.unscaledDeltaTime,.033f);z=Mathf.Min(48,z+5*dt);
            float jump=(z>-19&&z<-15)?Mathf.Sin((z+19)/4*Mathf.PI)*1.5f:0;
            Vector3 target=ForestApproachArtPass.Route(z)+Vector3.up*(bottom+.035f+jump);
            controller.Move(target-player.transform.position);
            maxDrift=Mathf.Max(maxDrift,Vector2.Distance(new Vector2(target.x,target.z),new Vector2(player.transform.position.x,player.transform.position.z)));
            Vector3 forward=ForestApproachArtPass.Route(z+.2f)-ForestApproachArtPass.Route(z);
            float yaw=Quaternion.LookRotation(forward).eulerAngles.y;
            orbit.transform.SetPositionAndRotation(player.transform.position+Vector3.up*orbit.targetHeightOffset,Quaternion.Euler(12,yaw,0));
            yield return new WaitForEndOfFrame();Sample();
        }
        // Orbit both pitch extremes around the actual player at the reserved entrance.
        float until=Time.realtimeSinceStartup+4,started=Time.realtimeSinceStartup;
        while(Time.realtimeSinceStartup<until)
        {
            float t=Time.realtimeSinceStartup-started;orbit.transform.rotation=Quaternion.Euler(Mathf.Lerp(-30,65,(Mathf.Sin(t*3)+1)*.5f),t*180,0);
            yield return new WaitForEndOfFrame();Sample();
        }
        bool ground=Physics.Raycast(player.transform.position+Vector3.up,Vector3.down,3,1<<6,QueryTriggerInteraction.Ignore);
        if(maxDrift>.7f||!ground||intersections>0||errors>0)failures++;
        times.Sort();float mean=0;foreach(float t in times)mean+=t;mean/=Mathf.Max(1,times.Count);float p95=times[Mathf.Clamp((int)(times.Count*.95f),0,times.Count-1)];
        string report=$"{(failures==0?"PASS":"FAIL")}: forest traversal in Unity {Application.unityVersion}\nProject: {Application.dataPath}\nTravelled authored route from Z=-43 to Z=48 using real CharacterController.Move\nSampled rendered frames: {frames}\nMaximum horizontal route drift: {maxDrift:F3} m\nGround present at reserved exit: {ground}\nCamera/near-plane solid intersections: {intersections}\nRuntime errors/exceptions: {errors}\nMean Editor frame interval: {mean:F2} ms; 95th percentile: {p95:F2} ms\nIncludes a scripted 1.5 m vertical arc and 720-degree end-point orbit through -30 to 65 degree pitch.\nThis is an automated route/camera test, not human keyboard/mouse testing or a GPU/standalone performance benchmark.\n";
        File.WriteAllText("Documentation/ForestApproach/PlayMode-Validation.txt",report);Debug.Log(report);Application.logMessageReceived-=OnLog;EditorApplication.isPlaying=false;
    }
    void Sample()
    {
        var camera=Camera.main;float near=camera.nearClipPlane,h=near*Mathf.Tan(camera.fieldOfView*Mathf.Deg2Rad*.5f);
        if(Physics.CheckSphere(camera.transform.position,.015f,1<<6,QueryTriggerInteraction.Ignore)||Physics.CheckBox(camera.transform.position+camera.transform.forward*near,new Vector3(h*camera.aspect,h,.002f),camera.transform.rotation,1<<6,QueryTriggerInteraction.Ignore))intersections++;
        frames++;times.Add(Time.unscaledDeltaTime*1000);
    }
}