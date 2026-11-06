using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

// Adapt the added clip paths and remove the Jump clip's duplicated visual height.
// Source FBXs, clip references, models and locomotion stay intact.
public sealed class MoUnity4GenericAnimationAdapter : AssetPostprocessor
{
    const string SourcePath = "Assets/Mo/New Animations/Mo_Unity4.fbx";
    const string CharacterPath = "Assets/Mo/Master Animations.v2.fbx";
    const string ControllerPath = "Assets/Mo/Mo_animator.controller";
    const string FreefallClip = "ARMATURE|freefall";
    const string LandingClip = "ARMATURE|land/recovery";

    public override uint GetVersion() => 2;

    static string CharacterBindingPath(string path)
    {
        // The new ARMATURE has the original character scaler's transform.
        // Descendants also need the original identity ARMATURE level.
        if (path == "ARMATURE") return "character scaler";
        if (path.StartsWith("ARMATURE/", StringComparison.Ordinal))
            return "character scaler/" + path;
        return path;
    }

    void OnPostprocessAnimation(GameObject root, AnimationClip clip)
    {
        if (assetPath == CharacterPath && clip.name == "ARMATURE|jump")
        {
            // This child translation bakes a second jump arc into the mesh.
            // Parent orientation maps its local Z onto character/world up.
            // Keep the starting offset; CharacterController supplies all jump height.
            var heightBinding = EditorCurveBinding.FloatCurve(
                "character scaler/ARMATURE/body controller", typeof(Transform), "m_LocalPosition.z");
            var heightCurve = AnimationUtility.GetEditorCurve(clip, heightBinding);
            if (heightCurve == null)
                throw new InvalidOperationException("Jump's expected body-height binding is missing; inspect the Generic hierarchy.");
            var inPlaceHeight = AnimationCurve.Constant(0f, clip.length, heightCurve.Evaluate(0f));
            AnimationUtility.SetEditorCurve(clip, heightBinding, inPlaceHeight);
            return;
        }
        if (assetPath != SourcePath || (clip.name != FreefallClip && clip.name != LandingClip))
            return;
        if (((ModelImporter)assetImporter).animationType != ModelImporterAnimationType.Generic)
            throw new InvalidOperationException("Mo_Unity4's adapted clips require the saved Generic rig.");
        var removed = new List<EditorCurveBinding>();
        var added = new List<EditorCurveBinding>();
        var curves = new List<AnimationCurve>();
        var destinations = new HashSet<EditorCurveBinding>();
        foreach (var binding in AnimationUtility.GetCurveBindings(clip))
        {
            var destination = binding;
            destination.path = CharacterBindingPath(binding.path);
            if (!destinations.Add(destination))
                throw new InvalidOperationException("Duplicate adapted binding: " + destination.path);
            if (destination.path == binding.path) continue;
            removed.Add(binding);
            added.Add(destination);
            curves.Add(AnimationUtility.GetEditorCurve(clip, binding));
        }
        // Read all curves before changing bindings. Preserve keys and duration.
        AnimationUtility.SetEditorCurves(clip, removed.ToArray(), new AnimationCurve[removed.Count]);
        AnimationUtility.SetEditorCurves(clip, added.ToArray(), curves.ToArray());
    }

    [MenuItem("Tools/Mo Animations/Reimport Jump, Freefall and Landing")]
    public static void ReimportClips()
    {
        AssetDatabase.ImportAsset(CharacterPath, ImportAssetOptions.ForceUpdate);
        AssetDatabase.ImportAsset(SourcePath, ImportAssetOptions.ForceUpdate);
        ValidateClips();
    }

    [MenuItem("Tools/Mo Animations/Validate Freefall and Landing")]
    public static void ValidateClips()
    {
        var character = AssetDatabase.LoadAssetAtPath<GameObject>(CharacterPath);
        var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
        if (character == null || controller == null)
            throw new InvalidOperationException("Original character or controller could not be loaded.");
        var states = controller.layers[0].stateMachine.states.Select(child => child.state).ToArray();
        var jumpClip = states.Single(state => state.name == "Jump").motion as AnimationClip;
        if (jumpClip == null || AssetDatabase.GetAssetPath(jumpClip) != CharacterPath)
            throw new InvalidOperationException("Jump must retain its original Master Animations.v2 clip.");
        var jumpHeightBinding = EditorCurveBinding.FloatCurve(
            "character scaler/ARMATURE/body controller", typeof(Transform), "m_LocalPosition.z");
        var jumpHeightCurve = AnimationUtility.GetEditorCurve(jumpClip, jumpHeightBinding);
        if (jumpHeightCurve == null || jumpHeightCurve.keys.Any(key =>
            Mathf.Abs(key.value - jumpHeightCurve.Evaluate(0f)) > 0.00001f))
            throw new InvalidOperationException("Reimport Jump to remove its duplicated visual jump height.");
        Debug.Log("Jump retains its original clip; duplicated body-height curve is in-place.", jumpClip);
        foreach (var clipName in new[] { FreefallClip, LandingClip })
        {
            var clip = AssetDatabase.LoadAllAssetsAtPath(SourcePath).OfType<AnimationClip>()
                .Single(candidate => candidate.name == clipName);
            var stateName = clipName == FreefallClip ? "Freefall" : "Jump land";
            var state = states.Single(candidate => candidate.name == stateName);
            if (state.motion != clip || state.speedParameterActive || state.timeParameterActive)
                throw new InvalidOperationException(stateName + " needs its Mo_Unity4 clip without speed/time overrides.");
            float expectedSpeed = clipName == LandingClip ? 4f : 1f;
            if (!Mathf.Approximately(state.speed, expectedSpeed) || clip.isHumanMotion)
                throw new InvalidOperationException(stateName + " has an incorrect speed or is not Generic.");
            if (clip.isLooping != (clipName == FreefallClip))
                throw new InvalidOperationException(stateName + " has an incorrect Loop Time setting.");
            var bindings = AnimationUtility.GetCurveBindings(clip);
            if (!bindings.Any(binding => binding.path.StartsWith("character scaler/ARMATURE/", StringComparison.Ordinal)))
                throw new InvalidOperationException(clipName + " needs reimporting to apply the character's bone paths.");
            foreach (var binding in bindings.Where(binding => binding.type == typeof(Transform)))
                if (binding.path.Length > 0 && character.transform.Find(binding.path) == null)
                    throw new InvalidOperationException(clipName + " has an unbound bone path: " + binding.path);
            Debug.Log(stateName + ": correct Mo_Unity4 source; Generic paths resolve; speed " + state.speed +
                "x; source " + clip.length.ToString("F3") + "s; playback " +
                (clip.length / state.speed).ToString("F3") + "s.", clip);
        }
    }
}
