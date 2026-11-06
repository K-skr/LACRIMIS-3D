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
public static class ForestRenderBenchmark
{
    const string Key="Forest.RenderBenchmark";
    static ForestRenderBenchmark(){EditorApplication.playModeStateChanged+=s=>{if(s==PlayModeStateChange.EnteredPlayMode&&SessionState.GetBool(Key,false)){SessionState.SetBool(Key,false);new GameObject("Forest render benchmark (Play Mode only)").AddComponent<ForestRenderBenchmarkDriver>();}};}
    [MenuItem("LACRIMIS/Forest/Benchmark Current Forest Rendering")]
    public static void Run()
    {
        if(EditorApplication.isPlayingOrWillChangePlaymode||EditorApplication.isCompiling||SceneManager.GetActiveScene().path!=ForestApproachArtPass.ScenePath||SceneManager.GetActiveScene().isDirty)throw new Exception("Open the saved forest in Edit Mode");
        if(EditorPrefs.GetBool("SaveDuringPlay_Enabled",false))throw new Exception("Disable Cinemachine Save During Play before benchmarking");
        EditorWindow.GetWindow(Type.GetType("UnityEditor.GameView,UnityEditor")).Focus();SessionState.SetBool(Key,true);EditorApplication.isPlaying=true;
    }
}
public sealed class ForestRenderBenchmarkDriver:MonoBehaviour
{
    IEnumerator Start()
    {
        yield return new WaitForSeconds(.5f);
        var player=Object.FindFirstObjectByType<PlayerMovement>();player.enabled=false;player.GetComponent<CursorLockController>().enabled=false;
        var orbit=player.GetComponentInChildren<Camerapivotscript>();orbit.enabled=false;var controller=player.GetComponent<CharacterController>();
        bool optimized=Object.FindObjectsByType<LODGroup>(FindObjectsSortMode.None).Length>0;
        string label=optimized?"optimized":"baseline";var report=new System.Text.StringBuilder("Forest render benchmark: "+label+"\n");
        report.AppendLine("Identical three camera poses, 30 warmup frames and 90 measured frames each; optimized LOD cross-fades settle for an additional 0.65 seconds. Unity Editor Game-view counters, not standalone GPU timings.");
        foreach(float z in new[]{-35f,0f,35f})
        {
            controller.enabled=false;player.transform.position=ForestApproachArtPass.Route(z)+Vector3.up*(controller.height*.5f-controller.center.y+.035f);controller.enabled=true;
            var direction=ForestApproachArtPass.Route(z+1)-ForestApproachArtPass.Route(z);float yaw=Quaternion.LookRotation(direction).eulerAngles.y;
            orbit.transform.SetPositionAndRotation(player.transform.position+Vector3.up*orbit.targetHeightOffset,Quaternion.Euler(12,yaw,0));
            Object.FindFirstObjectByType<CinemachineCamera>().PreviousStateIsValid=false;
            for(int i=0;i<30;i++)yield return new WaitForEndOfFrame();
            if(optimized)yield return new WaitForSeconds(.65f);
            double tris=0,batches=0,draws=0,ms=0;
            for(int i=0;i<90;i++){yield return new WaitForEndOfFrame();tris+=UnityStats.triangles;batches+=UnityStats.batches;draws+=UnityStats.drawCalls;ms+=Time.unscaledDeltaTime*1000;}
            report.AppendLine($"Z={z}: mean triangles={tris/90:F0}; batches={batches/90:F1}; drawCalls={draws/90:F1}; frame interval={ms/90:F2} ms");
        }
        Directory.CreateDirectory("Documentation/ForestTransition");File.WriteAllText("Documentation/ForestTransition/Rendering-"+label+".txt",report.ToString());Debug.Log(report);EditorApplication.isPlaying=false;
    }
}