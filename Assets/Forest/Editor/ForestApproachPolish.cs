using System;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using Object=UnityEngine.Object;

public static partial class ForestApproachArtPass
{
    [MenuItem("LACRIMIS/Forest/Refine Existing Forest Readability")]
    public static void Refine()
    {
        if(SceneManager.GetActiveScene().path!=ScenePath||EditorApplication.isPlaying)throw new Exception("Open ForestApproach in Edit Mode");
        // Refine only authored assets in place: no placement regeneration or scene replacement.
        foreach(var pair in new[]{new[]{"Deep Broadleaf","304738"},new[]{"Woodland Leaf Facet","405743"},new[]{"Bluegreen Birch Leaves","48675D"},new[]{"Worn Woodland Path","505344"},new[]{"Path Earth Facet","4A4F41"},new[]{"Short Woodland Grass","324A39"},new[]{"Wild Grass","425844"}})
        {var m=AssetDatabase.LoadAssetAtPath<Material>(Art+"/Materials/"+pair[0]+".mat");m.SetColor("_BaseColor",Hex(pair[1]));EditorUtility.SetDirty(m);}
        var moon=Object.FindFirstObjectByType<Light>();moon.intensity=1.25f;moon.shadowStrength=.58f;
        var profile=AssetDatabase.LoadAssetAtPath<VolumeProfile>(Art+"/Materials/VeiledWoodAtmosphere.asset");profile.TryGet<ColorAdjustments>(out var grade);grade.postExposure.Override(.6f);grade.contrast.Override(5);EditorUtility.SetDirty(grade);EditorUtility.SetDirty(profile);
        // A broken five-column tessellation replaces the full-width transverse bands.
        random=new System.Random(3177);var trail=new Shape(2);
        for(int row=0;row<98;row++)
        {
            float z=-49+row;var p=Route(z);var q=Route(z+1);var side=Vector3.Cross(Vector3.up,(q-p).normalized);
            for(int col=0;col<5;col++)
            {
                float u=col/5f,v=(col+1)/5f;float w=Width(z),w2=Width(z+1);
                var a=p+side*Mathf.Lerp(-w,w,u)+Vector3.up*.025f;var b=p+side*Mathf.Lerp(-w,w,v)+Vector3.up*.025f;
                var c=q+side*Mathf.Lerp(-w2,w2,v)+Vector3.up*.026f;var d=q+side*Mathf.Lerp(-w2,w2,u)+Vector3.up*.026f;
                trail.Tri(a,c,b,random.NextDouble()<.3?1:0);trail.Tri(a,d,c,random.NextDouble()<.3?1:0);
            }
        }
        var original=AssetDatabase.LoadAssetAtPath<Mesh>(Art+"/Meshes/WindingPath.asset");var replacement=trail.GetMesh(original.name);EditorUtility.CopySerialized(replacement,original);Object.DestroyImmediate(replacement);EditorUtility.SetDirty(original);
        AssetDatabase.SaveAssets();EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());EditorSceneManager.SaveScene(SceneManager.GetActiveScene());Verify();Capture();Inventory();Debug.Log("Forest readability refinement saved.");
    }
    [MenuItem("LACRIMIS/Forest/Reload Saved Forest And Verify")]
    public static void ReloadSaved()
    {
        if(EditorApplication.isPlaying||SceneManager.GetActiveScene().path!=ScenePath||SceneManager.GetActiveScene().isDirty)throw new Exception("Open the saved forest in Edit Mode; unsaved changes are never discarded.");
        EditorSceneManager.OpenScene(ScenePath,OpenSceneMode.Single);Verify();Debug.Log("ForestApproach reloaded from disk and verified.");
    }
}