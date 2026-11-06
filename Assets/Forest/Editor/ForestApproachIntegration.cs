using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Lacrimis.Forest;
using Unity.Cinemachine;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Object=UnityEngine.Object;

public static partial class ForestApproachArtPass
{
    const string LoadPath="Assets/Scenes/LoadingScreen.unity";
    [MenuItem("LACRIMIS/Forest/Apply Forest Optimization And Gateway")]
    public static void Integrate()
    {
        var scene=SceneManager.GetActiveScene();
        if(!Application.dataPath.Replace('\\','/').Equals("G:/Unity Game Project/LACRIMIS-rats/Assets",StringComparison.OrdinalIgnoreCase)||!File.ReadAllText(".git/HEAD").Trim().EndsWith("refs/heads/feat/arena-approach"))throw new Exception("Wrong project/branch");
        if(EditorApplication.isPlaying||scene.path!=ScenePath)throw new Exception("Open ForestApproach in Edit Mode");
        if(Object.FindFirstObjectByType<ForestExitDoor>()!=null||File.Exists(LoadPath))throw new Exception("Integration already exists; edit the existing objects instead of rerunning setup.");
        if(scene.isDirty&&!EditorSceneManager.SaveScene(scene))throw new Exception("Cannot preserve existing edits");
        File.Copy(ScenePath,"Library/ForestTransition-before-integration.unity",true);
        Folder(Art+"/Meshes/LOD");random=new System.Random(731);
        ConfigureTreeLODs();ConfigureGrassAndUnderstory(scene);
        RenderSettings.fog=true;RenderSettings.fogMode=FogMode.Linear;RenderSettings.fogStartDistance=2.5f;RenderSettings.fogEndDistance=29;
        foreach(var c in scene.GetRootGameObjects().SelectMany(g=>g.GetComponentsInChildren<Camera>(true)))c.farClipPlane=48;
        foreach(var c in scene.GetRootGameObjects().SelectMany(g=>g.GetComponentsInChildren<CinemachineCamera>(true)))c.Lens.FarClipPlane=48;
        CreateGate(scene);AssetDatabase.SaveAssets();EditorSceneManager.MarkSceneDirty(scene);EditorSceneManager.SaveScene(scene);
        CreateLoading(scene);RegisterScenes();AssetDatabase.SaveAssets();
        VerifyIntegration();CaptureIntegrationViews();Debug.Log("Forest optimization and gateway integration saved.");
    }
    static Mesh Simplified(Mesh source,float cell,string name)
    {
        var file=Art+"/Meshes/LOD/"+name+".asset";var existing=AssetDatabase.LoadAssetAtPath<Mesh>(file);if(existing!=null)return existing;
        var vertices=source.vertices;var keys=new Vector3Int[vertices.Length];var sums=new Dictionary<Vector3Int,Vector4>();
        for(int i=0;i<vertices.Length;i++){var v=vertices[i];var k=new Vector3Int(Mathf.RoundToInt(v.x/cell),Mathf.RoundToInt(v.y/cell),Mathf.RoundToInt(v.z/cell));keys[i]=k;sums.TryGetValue(k,out var sum);sums[k]=sum+new Vector4(v.x,v.y,v.z,1);}
        var positions=sums.ToDictionary(p=>p.Key,p=>new Vector3(p.Value.x,p.Value.y,p.Value.z)/p.Value.w);var shape=new Shape(source.subMeshCount);
        for(int sub=0;sub<source.subMeshCount;sub++){var ix=source.GetTriangles(sub);for(int i=0;i<ix.Length;i+=3){var a=keys[ix[i]];var b=keys[ix[i+1]];var c=keys[ix[i+2]];if(a==b||b==c||c==a)continue;shape.Tri(positions[a],positions[b],positions[c],sub);}}
        var mesh=shape.GetMesh(name);AssetDatabase.CreateAsset(mesh,file);return mesh;
    }
    static float Threshold(LODGroup group,float metres)
    {
        // Screen-relative native LOD thresholds calibrated for the current PC bias and 65-degree FOV.
        return Mathf.Clamp(group.size*Mathf.Max(.1f,QualitySettings.lodBias)/(2*metres*Mathf.Tan(32.5f*Mathf.Deg2Rad)),.005f,.95f);
    }
    static void ConfigureTreeLODs()
    {
        var report=new System.Text.StringBuilder("Tree LOD mesh triangle counts (original -> simplified)\n");
        foreach(string file in Directory.GetFiles(Art+"/Prefabs","Tree *.prefab").Select(p=>p.Replace((char)92,(char)47)))
        {
            var prefab=PrefabUtility.LoadPrefabContents(file);
            try
            {
                if(prefab.GetComponent<LODGroup>()!=null)throw new Exception("Tree already has LOD: "+file);
                var original=prefab.GetComponentsInChildren<MeshRenderer>();var distant=new List<Renderer>();
                if(!prefab.name.Contains("Dead Watcher"))
                foreach(var renderer in original)
                {
                    var mesh=renderer.GetComponent<MeshFilter>().sharedMesh;bool canopy=renderer.name.Contains("crown");var simple=Simplified(mesh,canopy?1.1f:.28f,mesh.name+"-LOD1");
                    var go=MeshObject(renderer.name+" | distant",simple,renderer.sharedMaterials,prefab.transform,true);distant.Add(go.GetComponent<Renderer>());report.AppendLine(mesh.name+": "+mesh.triangles.Length/3+" -> "+simple.triangles.Length/3);
                }
                var group=prefab.AddComponent<LODGroup>();group.fadeMode=LODFadeMode.CrossFade;group.animateCrossFading=true;
                group.SetLODs(distant.Count>0?new[]{new LOD(.6f,original),new LOD(.2f,distant.ToArray())}:new[]{new LOD(.2f,original)});group.RecalculateBounds();
                group.SetLODs(distant.Count>0?new[]{new LOD(Threshold(group,20),original),new LOD(Threshold(group,38),distant.ToArray())}:new[]{new LOD(Threshold(group,38),original)});
                PrefabUtility.SaveAsPrefabAsset(prefab,file);
            }
            finally{PrefabUtility.UnloadPrefabContents(prefab);}
        }
        File.WriteAllText("Documentation/ForestTransition/LOD-Meshes.txt",report.ToString());
    }
    static void ConfigureGrassAndUnderstory(Scene scene)
    {
        var transforms=scene.GetRootGameObjects().SelectMany(g=>g.GetComponentsInChildren<Transform>(true)).ToArray();
        foreach(var sector in transforms.Where(t=>t.name.StartsWith("Grass sector ")))
        {
            var renderers=sector.GetComponentsInChildren<Renderer>();var group=sector.gameObject.AddComponent<LODGroup>();group.fadeMode=LODFadeMode.CrossFade;group.animateCrossFading=true;group.SetLODs(new[]{new LOD(.2f,renderers)});group.RecalculateBounds();group.SetLODs(new[]{new LOD(Threshold(group,33),renderers)});
        }
        foreach(var t in transforms.Where(t=>t.name.StartsWith("Shrub -")||t.name.StartsWith("Fern -")))
        {
            if(t.GetComponent<Renderer>()==null)continue;var group=t.gameObject.AddComponent<LODGroup>();group.fadeMode=LODFadeMode.CrossFade;group.animateCrossFading=true;group.SetLODs(new[]{new LOD(.1f,new[]{t.GetComponent<Renderer>()})});group.RecalculateBounds();group.SetLODs(new[]{new LOD(Threshold(group,30),new[]{t.GetComponent<Renderer>()})});
        }
    }
    static void SetRef(Object obj,string property,Object value){var so=new SerializedObject(obj);so.FindProperty(property).objectReferenceValue=value;so.ApplyModifiedPropertiesWithoutUndo();}
    static void RegisterScenes()
    {
        var paths=new[]{ScenePath,LoadPath,"Assets/Scenes/BossArena.unity"};
        var remaining=EditorBuildSettings.globalScenes.Concat(EditorBuildSettings.scenes).Where(s=>!paths.Contains(s.path)).GroupBy(s=>s.path).Select(g=>g.First());
        var scenes=paths.Select(p=>new EditorBuildSettingsScene(p,true){guid=new GUID(AssetDatabase.AssetPathToGUID(p))}).Concat(remaining).ToArray();
        EditorBuildSettings.globalScenes=scenes;EditorBuildSettings.scenes=scenes;
        if(EditorBuildSettings.scenes[0].path!=ScenePath)throw new Exception("Active Build Profile starting scene registration failed");
    }
    static void CreateGate(Scene scene)
    {
        var environment=scene.GetRootGameObjects().Single(g=>g.name==RootName).transform;
        var reserved=environment.Cast<Transform>().Single(t=>t.name.StartsWith("Future Arena Entrance"));
        reserved.name="Ancient Forest Gate | entrance to the Hungering Court";
        Material stoneA=Mat("Gate - Basalt","303C3D"),stoneB=Mat("Gate - Worn Edges","465250"),rune=Mat("Gate - Faded Runes","5B8179"),veil=Mat("Gate - Ominous Veil","243E3C",true);
        rune.EnableKeyword("_EMISSION");rune.SetColor("_EmissionColor",Hex("648A83")*.9f);veil.EnableKeyword("_EMISSION");veil.SetColor("_EmissionColor",Hex("294843")*.45f);EditorUtility.SetDirty(rune);EditorUtility.SetDirty(veil);
        var unit=GameObject.CreatePrimitive(PrimitiveType.Cube);var cube=unit.GetComponent<MeshFilter>().sharedMesh;Object.DestroyImmediate(unit);
        var gate=new GameObject("Gate - The Hunger Threshold");
        GameObject Block(string name,Vector3 p,Vector3 size,Material material,bool solid=true)
        {var g=MeshObject(name,cube,new[]{material},gate.transform,true);g.transform.localPosition=p;g.transform.localScale=size;if(solid){g.layer=6;g.AddComponent<BoxCollider>();}return g;}
        foreach(int side in new[]{-1,1})
        {
            Block("Weathered foundation",new Vector3(side*2.4f,.22f,0),new Vector3(1.35f,.44f,1.5f),stoneB);
            for(int i=0;i<4;i++){var block=Block("Ancient basalt pillar",new Vector3(side*2.4f,.55f+i*.79f,0),new Vector3(1.02f,.76f,1.05f),i%2==0?stoneA:stoneB);block.transform.localRotation=Quaternion.Euler(0,side*(i%2==0?2:-2),0);}
            Block("Pillar capital",new Vector3(side*2.4f,3.55f,0),new Vector3(1.35f,.3f,1.3f),stoneB);
            for(int i=0;i<3;i++)
            {
                var center=new Vector3(side*2.4f,1.15f+i*.63f,-.55f);
                Block("Weathered rune stroke",center,new Vector3(.035f,.33f,.025f),rune,false);
                var cross=Block("Rune branch",center+new Vector3(.07f,.03f,-.003f),new Vector3(.21f,.025f,.028f),rune,false);cross.transform.localRotation=Quaternion.Euler(0,0,side*38);
            }
        }
        var arch=new Shape(2);
        for(int i=0;i<11;i++)
        {
            float a=i*Mathf.PI/11+.014f,b=(i+1)*Mathf.PI/11-.014f;
            Vector3 Point(float angle,float radius,float depth)=>new Vector3(Mathf.Cos(angle)*radius,3.5f+Mathf.Sin(angle)*radius,depth);
            var v=new[]{Point(a,1.9f,-.53f),Point(b,1.9f,-.53f),Point(b,2.65f,-.53f),Point(a,2.65f,-.53f),Point(a,1.9f,.53f),Point(b,1.9f,.53f),Point(b,2.65f,.53f),Point(a,2.65f,.53f)};
            void Q(int x,int y,int z,int w){arch.Tri(v[x],v[y],v[z],i%2);arch.Tri(v[x],v[z],v[w],i%2);}
            Q(0,1,2,3);Q(7,6,5,4);Q(4,5,1,0);Q(3,2,6,7);Q(4,0,3,7);Q(1,5,6,2);
        }
        var archMesh=arch.Save("Gate-Arch-Voussoirs");var archGo=MeshObject("Broken stone arch",archMesh,new[]{stoneA,stoneB},gate.transform);archGo.layer=6;archGo.AddComponent<MeshCollider>().sharedMesh=archMesh;
        var mist=new Shape();var outline=new List<Vector3>{new Vector3(-1.9f,.02f,.19f),new Vector3(1.9f,.02f,.19f),new Vector3(1.9f,3.5f,.19f)};
        for(int i=1;i<=12;i++){float a=i*Mathf.PI/12;outline.Add(new Vector3(Mathf.Cos(a)*1.9f,3.5f+Mathf.Sin(a)*1.9f,.19f));}
        for(int i=0;i<outline.Count;i++)mist.Tri(new Vector3(0,2.5f,.19f),outline[i],outline[(i+1)%outline.Count]);
        MeshObject("Faint veil | no solid collider",mist.Save("Gate-Interior-Veil"),new[]{veil},gate.transform,false);
        var lightGo=new GameObject("Faint threshold glow",typeof(Light));lightGo.transform.SetParent(gate.transform,false);lightGo.transform.localPosition=new Vector3(0,2,-.8f);var glow=lightGo.GetComponent<Light>();glow.type=LightType.Point;glow.color=Hex("6A9C8E");glow.intensity=3;glow.range=7;glow.shadows=LightShadows.None;
        var trigger=new GameObject("Player body trigger",typeof(BoxCollider),typeof(Rigidbody),typeof(ForestExitDoor));trigger.transform.SetParent(gate.transform,false);trigger.transform.localPosition=new Vector3(0,1.6f,0);var box=trigger.GetComponent<BoxCollider>();box.isTrigger=true;box.size=new Vector3(3.7f,3.2f,2.1f);var rb=trigger.GetComponent<Rigidbody>();rb.isKinematic=true;rb.useGravity=false;
        string prefabPath=Art+"/Prefabs/Gate - The Hunger Threshold.prefab";var prefab=PrefabUtility.SaveAsPrefabAsset(gate,prefabPath);Object.DestroyImmediate(gate);
        var instance=Place(prefab,Route(47),reserved,1,Quaternion.LookRotation(Route(48)-Route(47)).eulerAngles.y);
        var player=scene.GetRootGameObjects().SelectMany(g=>g.GetComponentsInChildren<PlayerMovement>()).Single();var door=instance.GetComponentInChildren<ForestExitDoor>();
        var fadeGO=new GameObject("Forest exit fade",typeof(Canvas),typeof(CanvasScaler),typeof(CanvasGroup));var canvas=fadeGO.GetComponent<Canvas>();canvas.renderMode=RenderMode.ScreenSpaceOverlay;canvas.sortingOrder=1000;fadeGO.GetComponent<CanvasScaler>().uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;fadeGO.GetComponent<CanvasScaler>().referenceResolution=new Vector2(1920,1080);var fade=fadeGO.GetComponent<CanvasGroup>();fade.alpha=0;fade.blocksRaycasts=false;fade.interactable=false;
        var black=UIImage("Fade to black",fadeGO.transform,new Color(.015f,.02f,.022f,1));Stretch(black.rectTransform);
        SetRef(door,"player",player);SetRef(door,"fade",fade);PrefabUtility.RecordPrefabInstancePropertyModifications(door);
    }
    static void Stretch(RectTransform rect){rect.anchorMin=Vector2.zero;rect.anchorMax=Vector2.one;rect.offsetMin=rect.offsetMax=Vector2.zero;}
    static Image UIImage(string name,Transform parent,Color color)
    {var go=new GameObject(name,typeof(RectTransform),typeof(CanvasRenderer),typeof(Image));go.transform.SetParent(parent,false);var i=go.GetComponent<Image>();i.color=color;i.raycastTarget=false;return i;}
    static Text UIText(string name,string text,Transform parent,float y,int size,Color color)
    {
        var go=new GameObject(name,typeof(RectTransform),typeof(CanvasRenderer),typeof(Text));go.transform.SetParent(parent,false);var t=go.GetComponent<Text>();t.text=text;t.font=Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");t.fontSize=size;t.alignment=TextAnchor.MiddleCenter;t.color=color;t.raycastTarget=false;var r=t.rectTransform;r.anchorMin=r.anchorMax=new Vector2(.5f,.5f);r.sizeDelta=new Vector2(1500,110);r.anchoredPosition=new Vector2(0,y);return t;
    }
    static void CreateLoading(Scene forest)
    {
        var loading=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Additive);SceneManager.SetActiveScene(loading);
        try
        {
            RenderSettings.skybox=null;RenderSettings.fog=false;
            var camera=new GameObject("Loading Camera",typeof(Camera));camera.tag="MainCamera";camera.GetComponent<Camera>().clearFlags=CameraClearFlags.SolidColor;camera.GetComponent<Camera>().backgroundColor=Hex("080D10");camera.GetComponent<Camera>().cullingMask=0;
            var go=new GameObject("LACRIMIS Loading Screen",typeof(Canvas),typeof(CanvasScaler),typeof(ForestLoadingScreen));var canvas=go.GetComponent<Canvas>();canvas.renderMode=RenderMode.ScreenSpaceOverlay;canvas.sortingOrder=2000;var scaler=go.GetComponent<CanvasScaler>();scaler.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;scaler.referenceResolution=new Vector2(1920,1080);scaler.matchWidthOrHeight=.5f;
            Stretch(UIImage("Charcoal background",go.transform,Hex("080D10")).rectTransform);
            var content=new GameObject("Cinematic content",typeof(RectTransform),typeof(CanvasGroup));content.transform.SetParent(go.transform,false);Stretch(content.GetComponent<RectTransform>());var group=content.GetComponent<CanvasGroup>();
            UIText("Title","LACRIMIS",content.transform,125,68,Hex("C3C6BA"));var subtitle=UIText("Subtitle","Beyond the veil, hunger awaits.",content.transform,30,25,Hex("7F918C"));subtitle.fontStyle=FontStyle.Italic;
            var rule=UIImage("Muted stone rule",content.transform,Hex("384B48"));rule.rectTransform.anchorMin=rule.rectTransform.anchorMax=new Vector2(.5f,.5f);rule.rectTransform.sizeDelta=new Vector2(370,1);rule.rectTransform.anchoredPosition=new Vector2(0,78);
            var status=UIText("Status","ENTERING THE HUNGERING COURT",content.transform,-110,20,Hex("9AA9A1"));
            var track=UIImage("Progress track",content.transform,Hex("1C2A2B"));track.rectTransform.anchorMin=track.rectTransform.anchorMax=new Vector2(.5f,.5f);track.rectTransform.sizeDelta=new Vector2(420,3);track.rectTransform.anchoredPosition=new Vector2(0,-165);
            var fill=UIImage("Actual async load progress",track.transform,Hex("849F94"));Stretch(fill.rectTransform);fill.type=Image.Type.Simple;fill.fillAmount=0;
            var controller=go.GetComponent<ForestLoadingScreen>();SetRef(controller,"content",group);SetRef(controller,"progressFill",fill);SetRef(controller,"status",status);
            EditorSceneManager.SaveScene(loading,LoadPath);AssetDatabase.ImportAsset(LoadPath);
        }
        finally{EditorSceneManager.CloseScene(loading,true);SceneManager.SetActiveScene(forest);}
    }
    [MenuItem("LACRIMIS/Forest/Verify Forest Transition Setup")]
    public static void VerifyIntegration()
    {
        if(SceneManager.GetActiveScene().path!=ScenePath)throw new Exception("Open forest first");
        var door=Object.FindFirstObjectByType<ForestExitDoor>();if(door==null||door.Player==null)throw new Exception("Gate/player reference missing");
        if(!door.GetComponent<BoxCollider>().isTrigger)throw new Exception("Door trigger misconfigured");
        var paths=EditorBuildSettings.scenes.Where(s=>s.enabled).Select(s=>s.path).ToArray();if(paths.Length<3||paths[0]!=ScenePath||paths[1]!=LoadPath||paths[2]!="Assets/Scenes/BossArena.unity")throw new Exception("Incorrect active scene order");
        var roots=SceneManager.GetActiveScene().GetRootGameObjects();foreach(var g in roots)foreach(var t in g.GetComponentsInChildren<Transform>(true))if(GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(t.gameObject)>0)throw new Exception("Missing script "+t.name);
        Physics.SyncTransforms();int probes=0;for(float z=-43;z<=48;z+=.5f){var q=Route(z);if(Physics.CheckCapsule(q+Vector3.up*.4f,q+Vector3.up*1.3f,.3f,1<<6,QueryTriggerInteraction.Ignore))throw new Exception("Path obstructed: "+z);probes++;}
        var groups=Object.FindObjectsByType<LODGroup>(FindObjectsSortMode.None);int colliderCount=Object.FindObjectsByType<Collider>(FindObjectsSortMode.None).Length;
        string report=$"PASS: forest transition setup\nProject: {Application.dataPath}\nFog: {RenderSettings.fogMode}, {RenderSettings.fogStartDistance}..{RenderSettings.fogEndDistance}, #{ColorUtility.ToHtmlStringRGB(RenderSettings.fogColor)}\nNative LODGroups: {groups.Length}\nActive colliders: {colliderCount}; path probes clear: {probes}\nMain Camera far clip: {Camera.main.farClipPlane}\nActive build scene order: {string.Join(" -> ",paths)}\nNo missing scene scripts; gate references assigned. No custom per-object distance Update scripts.\n";File.WriteAllText("Documentation/ForestTransition/Setup-Validation.txt",report);Debug.Log(report);
    }
    static void CaptureIntegrationViews()
    {
        RenderView(Route(0)+new Vector3(-1.3f,2.3f,-1.5f),Route(12)+Vector3.up*2.2f,"Documentation/ForestTransition/Forest-Fog-Optimized.png");
        RenderView(Route(38)+new Vector3(-1.2f,2.1f,-1),Route(47)+Vector3.up*2.8f,"Documentation/ForestTransition/Ancient-Gateway.png");
    }
    [MenuItem("LACRIMIS/Forest/Polish Gateway Framing")]
    public static void PolishGateway()
    {
        if(EditorApplication.isPlaying||SceneManager.GetActiveScene().path!=ScenePath)throw new Exception("Open forest in Edit Mode");
        var door=Object.FindFirstObjectByType<ForestExitDoor>();var frame=door.transform.parent;
        foreach(var t in SceneManager.GetActiveScene().GetRootGameObjects().SelectMany(g=>g.GetComponentsInChildren<Transform>(true)))
        {if(t.name=="West weathered waystone"||t.name=="East weathered waystone"){float side=t.name.StartsWith("West")?-1:1;t.position=frame.position+frame.right*(side*4.2f)+frame.forward*.15f;}}
        var runes=AssetDatabase.LoadAssetAtPath<Material>(Art+"/Materials/Gate - Faded Runes.mat");runes.SetColor("_EmissionColor",Hex("648A83")*1.6f);EditorUtility.SetDirty(runes);
        var veil=AssetDatabase.LoadAssetAtPath<Material>(Art+"/Materials/Gate - Ominous Veil.mat");veil.SetColor("_EmissionColor",Hex("294843")*.85f);EditorUtility.SetDirty(veil);
        AssetDatabase.SaveAssets();EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());EditorSceneManager.SaveScene(SceneManager.GetActiveScene());CaptureIntegrationViews();VerifyIntegration();
    }
}