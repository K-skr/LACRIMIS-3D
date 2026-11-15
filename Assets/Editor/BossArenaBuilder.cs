using System;
using System.IO;
using System.Linq;
using Unity.AI.Navigation;
using Unity.Cinemachine;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Object = UnityEngine.Object;

public static class BossArenaBuilder
{
    public const string ScenePath = "Assets/Scenes/BossArena.unity";
    const string Art = "Assets/BossArena";
    static Transform geometry;
    static Material stone, slate, dark, bronze, ember, blue, cloth;

    [MenuItem("LACRIMIS/Boss Arena/Create Arena")]
    public static void Build()
    {
        if (EditorApplication.isPlaying) throw new InvalidOperationException("Exit Play Mode first.");
        if (AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath) != null)
            throw new InvalidOperationException("BossArena already exists; generation never overwrites an arena.");
        for (int i = 0; i < SceneManager.sceneCount; i++)
            if (SceneManager.GetSceneAt(i).isDirty) throw new InvalidOperationException("Save your open scene before generating an arena.");

        // Copy first: preserve the complete player rig, scene references and HUD using Unity serialization.
        if (!AssetDatabase.CopyAsset("Assets/Scenes/SampleScene.unity", ScenePath))
            throw new InvalidOperationException("Could not copy the source scene.");
        var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        // SampleScene carries an orphaned, empty legacy component (GUID 9d50c998...)
        // on Main Camera. Remove only its missing-script slot in this scene copy;
        // the working URP camera data, Cinemachine Brain and source prefab stay intact.
        GameObjectUtility.RemoveMonoBehavioursWithMissingScript(Camera.main.gameObject);
        foreach (var root in scene.GetRootGameObjects())
            if (root.name == "platform" || root.name.StartsWith("Cube") || root.name == "Boss Arena" || root.name == "NavMesh")
                Object.DestroyImmediate(root);

        Folder(Art);
        stone = Mat("Weathered Limestone", new Color(.20f,.23f,.27f));
        slate = Mat("Slate Paving", new Color(.16f,.19f,.23f));
        dark = Mat("Obsidian Masonry", new Color(.045f,.058f,.08f));
        bronze = Mat("Tarnished Bronze", new Color(.38f,.24f,.10f), .65f);
        ember = Mat("Ember Runes", new Color(.7f,.19f,.045f), .2f, new Color(2.4f,.48f,.08f));
        blue = Mat("Moonlit Runes", new Color(.1f,.43f,.6f), .2f, new Color(.12f,.8f,1.4f));
        cloth = Mat("Burgundy Standards", new Color(.19f,.018f,.028f));
        var grain=StoneGrain();
        foreach(var material in new[]{stone,slate,dark})
        {material.SetTexture("_BaseMap",grain);EditorUtility.SetDirty(material);}
        geometry = new GameObject("Architecture | The Hungering Court").transform;

        Block("Foundation | continuous collision", new Vector3(0,-.55f,1), new Vector3(46,1,50), dark);
        Block("Entry floor", new Vector3(0,-.55f,-28), new Vector3(8,1,12), dark);
        // Flat decorative paving sits above one uninterrupted collision surface.
        for (int x = 0; x < 11; x++)
            for (int z = 0; z < 12; z++)
                Block($"Paving {x:00}-{z:00}", new Vector3(-20+x*4,-.065f,-21+z*4),
                    new Vector3(3.96f,.1f,3.96f), (x+z)%3 == 0 ? stone : slate, false);
        Block("West curtain", new Vector3(-23,7,1), new Vector3(2,14,50), dark);
        Block("East curtain", new Vector3(23,7,1), new Vector3(2,14,50), dark);
        Block("Apse wall", new Vector3(0,7,26), new Vector3(48,14,2), dark);
        Block("Entry wall west", new Vector3(-13,7,-24), new Vector3(20,14,2), dark);
        Block("Entry wall east", new Vector3(13,7,-24), new Vector3(20,14,2), dark);
        Block("Entry passage west", new Vector3(-4.5f,7,-29), new Vector3(1,14,10), dark);
        Block("Entry passage east", new Vector3(4.5f,7,-29), new Vector3(1,14,10), dark);
        Block("Entry passage end", new Vector3(0,7,-34), new Vector3(10,14,1), dark);

        foreach (int side in new[] {-1,1})
        {
            for (int i = 0; i < 4; i++)
            {
                float z = -17 + i*12;
                Column(new Vector3(side*20.5f,0,z), i==1 ? 6.6f : 10f);
                Block("Bronze wall stringcourse", new Vector3(side*21.85f,5,z+4.5f), new Vector3(.16f,.18f,8), bronze, false);
                Block("Burgundy hanging standard", new Vector3(side*21.8f,7,z+4.5f), new Vector3(.1f,4.5f,2.2f), cloth, false);
                Brazier(new Vector3(side*18.6f,0,z), i%2==0);
            }
            // Segmented arches connect the perimeter piers without entering combat lanes.
            for(int bay=0;bay<3;bay++)for(int segment=0;segment<7;segment++)
            {
                float a=(segment+.5f)*Mathf.PI/7;
                var arch=Block("Ruined perimeter arcade",new Vector3(side*20.5f,7+Mathf.Sin(a)*3,-11+bay*12+Mathf.Cos(a)*5.3f),new Vector3(1,.65f,2.5f),stone,false);
                arch.transform.rotation=Quaternion.Euler(-Mathf.Cos(a)*35,0,0);
            }
            Column(new Vector3(side*4.1f,0,-23.4f),10);
            Column(new Vector3(side*5.6f,0,23),12);
            // Low rubble remains outside the main movement lanes.
            for (int i=0;i<5;i++)
            {
                var rubble = Block("Fallen masonry", new Vector3(side*(20.7f+(i%2)*.6f),.4f,-11+i*6), new Vector3(1.4f,.8f,2), stone);
                rubble.transform.rotation = Quaternion.Euler(0,side*(13+i*21),0);
            }
        }
        Block("Entrance lintel", new Vector3(0,10.5f,-23.5f), new Vector3(10,1,2), stone);
        Block("Altar lintel", new Vector3(0,12.5f,23), new Vector3(13,1,2), stone);
        Block("Altar recess", new Vector3(0,5.5f,24.85f), new Vector3(8,11,.25f), slate, false);
        Block("Altar central monolith", new Vector3(0,7,24.4f), new Vector3(1.2f,12,1), bronze, false);
        Block("Altar ember vein", new Vector3(0,7,23.84f), new Vector3(.13f,9,.08f), ember, false);
        for (int i=-2;i<=2;i++)
        {
            var tooth = Block("Crown of hunger", new Vector3(i*1.3f,10.4f-Mathf.Abs(i)*.7f,24), new Vector3(.4f,3,.6f), bronze, false);
            tooth.transform.rotation=Quaternion.Euler(0,0,-i*12);
        }

        Mesh ring = MakeRing();
        Ring("Outer processional inlay",new Vector3(0,.002f,1),20,bronze,ring);
        Ring("Inner combat inlay",new Vector3(0,.004f,1),14.5f,bronze,ring);
        Ring("Boss summoning sigil",new Vector3(0,.008f,10),4.5f,ember,ring);
        Ring("Boss inner sigil",new Vector3(0,.01f,10),3.8f,bronze,ring);
        for (int i=0;i<12;i++)
        {
            float a=i*Mathf.PI/6;
            var mark=Block("Sigil spoke",new Vector3(Mathf.Sin(a)*4.15f,.006f,10+Mathf.Cos(a)*4.15f),new Vector3(.08f,.015f,.42f),ember,false);
            mark.transform.rotation=Quaternion.Euler(0,i*30,0);
        }
        for(int i=0;i<7;i++)
            Block("Threshold wayfinding",new Vector3(0,.001f,-30+i*1.35f),new Vector3(.12f,.015f,.65f),blue,false);

        var boss = Object.FindFirstObjectByType<BossAI>();
        var movement = Object.FindFirstObjectByType<PlayerMovement>();
        var health = movement.GetComponent<PlayerHealth>();
        GroundCharacter(boss.GetComponent<CharacterController>(),new Vector3(0,0,10),180);
        GroundCharacter(movement.GetComponent<CharacterController>(),new Vector3(0,0,-29),0);
        Marker("Player Entry Spawn",movement.transform.position);
        Marker("Boss Spawn | GLUTTONY",boss.transform.position);

        // Extract exactly the existing configured boss, including sword, renderers and Animator.
        boss.player=null;
        boss.arena=null;
        PrefabUtility.SaveAsPrefabAssetAndConnect(boss.gameObject,Art+"/Gluttony.prefab",InteractionMode.AutomatedAction);
        var territory = Volume("Encounter Territory | cross z -18",new Vector3(0,5,3),new Vector3(43,12,42));
        boss.player=movement.transform;
        boss.arena=territory;
        boss.visionRange=44; // Match the new court; attack ranges and all timing remain unchanged.
        PrefabUtility.RecordPrefabInstancePropertyModifications(boss);
        var food=Object.FindFirstObjectByType<FoodSpawner>();
        food.arena=Volume("Food Placement | interior only",new Vector3(0,2,1),new Vector3(31,4,34));
        food.gameObject.SetActive(false);

        var gate=new GameObject("Entrance Seal | closed during combat");
        gate.layer=6;
        gate.transform.position=new Vector3(0,0,-23.7f);
        var barrier=gate.AddComponent<BoxCollider>(); barrier.center=new Vector3(0,7,0); barrier.size=new Vector3(6,14,1);
        for(int i=-5;i<=5;i++)
        {
            var bar=Block("Portcullis bar",new Vector3(i*.53f,5,-23.7f),new Vector3(.13f,10,.16f),bronze,false);
            bar.transform.SetParent(gate.transform,true);
        }
        for(int i=1;i<=3;i++)
        {
            var rail=Block("Portcullis crossbar",new Vector3(0,i*2.7f,-23.7f),new Vector3(6,.14f,.2f),ember,false);
            rail.transform.SetParent(gate.transform,true);
        }

        var follow=Object.FindFirstObjectByType<CinemachineThirdPersonFollow>();
        var avoid=follow.AvoidObstacles;
        avoid.Enabled=true; avoid.CollisionFilter=1<<6; avoid.CameraRadius=.3f;
        follow.AvoidObstacles=avoid;
        var camera=Object.FindFirstObjectByType<Camera>();
        camera.nearClipPlane=.1f;
        camera.GetUniversalAdditionalCameraData().renderPostProcessing=true;
        var orbit=movement.GetComponentInChildren<Camerapivotscript>();
        orbit.transform.rotation=Quaternion.Euler(12,0,0);
        orbit.transform.position=movement.transform.position+Vector3.up*orbit.targetHeightOffset;

        SetupLight();
        var altar = Point("Altar ember glow",new Vector3(0,6,21),new Color(1,.25f,.08f),50,18);
        var encounter = new GameObject("Boss Encounter").AddComponent<BossArenaEncounter>();
        var hud=Object.FindFirstObjectByType<PlayerHUD>();
        var textObject=new GameObject("Arena Announcement",typeof(RectTransform),typeof(CanvasRenderer),typeof(Text));
        textObject.transform.SetParent(hud.transform,false);
        var text=textObject.GetComponent<Text>();
        text.font=Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"); text.fontSize=24;
        text.color=new Color(.82f,.76f,.61f); text.alignment=TextAnchor.MiddleCenter; text.raycastTarget=false;
        text.text="THE HUNGERING COURT\nCross the inner threshold";
        var rect=text.rectTransform; rect.anchorMin=new Vector2(.2f,.68f); rect.anchorMax=new Vector2(.8f,.84f); rect.offsetMin=rect.offsetMax=Vector2.zero;
        var serialized=new SerializedObject(encounter);
        serialized.FindProperty("boss").objectReferenceValue=boss;
        serialized.FindProperty("playerHealth").objectReferenceValue=health;
        serialized.FindProperty("entranceSeal").objectReferenceValue=gate;
        serialized.FindProperty("foodSpawner").objectReferenceValue=food;
        serialized.FindProperty("announcement").objectReferenceValue=text;
        serialized.FindProperty("altarLight").objectReferenceValue=altar;
        serialized.ApplyModifiedPropertiesWithoutUndo();

        // Bake the sealed court. Player uses CharacterController and can walk through the open entry;
        // the boss and food stay on the interior mesh, including before the seal activates.
        var surface=new GameObject("Navigation | sealed combat court").AddComponent<NavMeshSurface>();
        surface.collectObjects=CollectObjects.All; surface.layerMask=1<<6;
        surface.useGeometry=NavMeshCollectGeometry.PhysicsColliders;
        surface.overrideVoxelSize=true; surface.voxelSize=.15f;
        Physics.SyncTransforms();
        surface.BuildNavMesh();
        if(surface.navMeshData==null) throw new InvalidOperationException("NavMesh bake failed.");
        AssetDatabase.CreateAsset(surface.navMeshData,Art+"/CourtNavMesh.asset");
        gate.SetActive(false);
        PrefabUtility.RecordPrefabInstancePropertyModifications(boss);
        EditorSceneManager.SaveScene(scene);
        RefreshBuildEntry();
        AssetDatabase.SaveAssets();
        Verify();
        Capture();
    }

    static void Folder(string path) { if(!AssetDatabase.IsValidFolder(path)) AssetDatabase.CreateFolder("Assets",Path.GetFileName(path)); }
    public static void RefreshBuildEntry()
    {
        var builds=EditorBuildSettings.globalScenes.Where(s=>s.path!=ScenePath).ToList();
        // Remove a cached scene-list entry before re-adding, including after asset regeneration.
        EditorBuildSettings.globalScenes=builds.ToArray();
        var entry=new EditorBuildSettingsScene(ScenePath,true);
        entry.guid=new GUID(AssetDatabase.AssetPathToGUID(ScenePath));
        builds.Add(entry);
        EditorBuildSettings.globalScenes=builds.ToArray();
        EditorBuildSettings.scenes=builds.ToArray();
    }
    public static void OpenAndVerify()
    {
        EditorSceneManager.OpenScene(ScenePath);
        RefreshBuildEntry();
        AssetDatabase.SaveAssets();
        Verify();
    }
    static Material Mat(string name, Color color,float metallic=0,Color emission=default)
    {
        var m=new Material(Shader.Find("Universal Render Pipeline/Lit")){name=name,enableInstancing=true};
        m.SetColor("_BaseColor",color); m.SetFloat("_Metallic",metallic); m.SetFloat("_Smoothness",.22f);
        if(emission.maxColorComponent>0) {m.EnableKeyword("_EMISSION");m.SetColor("_EmissionColor",emission);}
        AssetDatabase.CreateAsset(m,Art+"/"+name+".mat"); return m;
    }
    static Texture2D StoneGrain()
    {
        const int size=128;var texture=new Texture2D(size,size,TextureFormat.RGB24,true){name="Weathered stone grain",wrapMode=TextureWrapMode.Repeat};
        var pixels=new Color[size*size];var random=new System.Random(731);
        for(int y=0;y<size;y++)for(int x=0;x<size;x++)
        {
            float value=.78f+Mathf.PerlinNoise(x*.13f,y*.13f)*.15f+(float)random.NextDouble()*.07f;
            // A few fine mineral seams, without altering physical floor height.
            if(Mathf.Abs(y-37-Mathf.Sin(x*.045f)*12)<.65f)value*=.65f;
            pixels[y*size+x]=new Color(value,value,value);
        }
        texture.SetPixels(pixels);texture.Apply(true);AssetDatabase.CreateAsset(texture,Art+"/StoneGrain.asset");return texture;
    }
    static GameObject Block(string name,Vector3 position,Vector3 scale,Material material,bool collision=true)
    {
        var g=GameObject.CreatePrimitive(PrimitiveType.Cube); g.name=name; g.transform.SetParent(geometry,false);
        g.transform.position=position;g.transform.localScale=scale;g.layer=6;g.isStatic=true;
        g.GetComponent<Renderer>().sharedMaterial=material;
        if(!collision) Object.DestroyImmediate(g.GetComponent<Collider>());
        return g;
    }
    static void Column(Vector3 p,float height)
    {
        Block("Column plinth",p+Vector3.up*.3f,new Vector3(2.6f,.6f,2.6f),slate);
        Block("Fluted pier",p+Vector3.up*(height/2+.6f),new Vector3(1.45f,height,1.45f),stone);
        Block("Pier capital",p+Vector3.up*(height+.65f),new Vector3(2.4f,.45f,2.4f),bronze);
        foreach(int side in new[]{-1,1})
            Block("Pier rib",p+new Vector3(side*.78f,height/2+.6f,0),new Vector3(.16f,height,.35f),slate,false);
    }
    static void Brazier(Vector3 p,bool warm)
    {
        Block("Brazier pedestal",p+Vector3.up*.6f,new Vector3(.7f,1.2f,.7f),bronze);
        Block("Brazier crown",p+Vector3.up*1.3f,new Vector3(1.1f,.2f,1.1f),dark,false);
        Block("Steady soul flame",p+Vector3.up*1.55f,new Vector3(.4f,.5f,.4f),warm?ember:blue,false);
        Point("Brazier glow",p+Vector3.up*2,warm?new Color(1,.32f,.09f):new Color(.2f,.55f,1),22,10);
    }
    static Light Point(string name,Vector3 position,Color color,float intensity,float range)
    {
        var light=new GameObject(name).AddComponent<Light>();light.type=LightType.Point;
        light.transform.position=position;light.color=color;light.intensity=intensity;light.range=range;
        light.shadows=LightShadows.None;return light;
    }
    static BoxCollider Volume(string name,Vector3 position,Vector3 size)
    {
        var g=new GameObject(name);g.transform.position=position;var c=g.AddComponent<BoxCollider>();c.size=size;c.isTrigger=true;return c;
    }
    static void Marker(string name,Vector3 p) {new GameObject(name).transform.position=p;}
    static void GroundCharacter(CharacterController c,Vector3 feet,float yaw)
    {
        c.transform.rotation=Quaternion.Euler(0,yaw,0);
        c.transform.position=new Vector3(feet.x,0,feet.z);Physics.SyncTransforms();
        c.transform.position+=Vector3.up*(.04f-c.bounds.min.y);
    }
    static Mesh MakeRing()
    {
        const int n=96;var vertices=new Vector3[n*2];var tris=new int[n*6];
        for(int i=0;i<n;i++)
        {
            float a=i*2*Mathf.PI/n;var p=new Vector3(Mathf.Sin(a),0,Mathf.Cos(a));vertices[i*2]=p;vertices[i*2+1]=p*.986f;
            int j=(i+1)%n;int t=i*6;tris[t]=i*2;tris[t+1]=j*2;tris[t+2]=i*2+1;tris[t+3]=i*2+1;tris[t+4]=j*2;tris[t+5]=j*2+1;
        }
        var m=new Mesh{name="Ceremonial ring"};m.vertices=vertices;m.triangles=tris;m.RecalculateNormals();m.RecalculateBounds();
        AssetDatabase.CreateAsset(m,Art+"/CeremonialRing.asset");return m;
    }
    static void Ring(string name,Vector3 position,float radius,Material material,Mesh mesh)
    {
        var g=new GameObject(name,typeof(MeshFilter),typeof(MeshRenderer));g.transform.SetParent(geometry,false);
        g.transform.position=position;g.transform.localScale=Vector3.one*radius;g.isStatic=true;
        g.GetComponent<MeshFilter>().sharedMesh=mesh;g.GetComponent<Renderer>().sharedMaterial=material;
    }
    static void SetupLight()
    {
        RenderSettings.skybox=null;RenderSettings.ambientMode=AmbientMode.Trilight;
        RenderSettings.ambientSkyColor=new Color(.3f,.37f,.5f);RenderSettings.ambientEquatorColor=new Color(.20f,.25f,.32f);
        RenderSettings.ambientGroundColor=new Color(.10f,.085f,.075f);
        RenderSettings.fog=true;RenderSettings.fogMode=FogMode.ExponentialSquared;
        RenderSettings.fogColor=new Color(.035f,.052f,.085f);RenderSettings.fogDensity=.012f;
        var sun=Object.FindObjectsByType<Light>(FindObjectsSortMode.None).First(l=>l.type==LightType.Directional);
        sun.name="Cold moon | single shadow caster";sun.transform.rotation=Quaternion.Euler(48,-28,0);
        sun.color=new Color(.55f,.69f,1);sun.intensity=2.1f;sun.shadows=LightShadows.Soft;
        Point("Combat readability fill",new Vector3(0,9,0),new Color(.49f,.6f,.8f),55,34);
        var volume=Object.FindFirstObjectByType<Volume>();
        AssetDatabase.CopyAsset(AssetDatabase.GetAssetPath(volume.sharedProfile),Art+"/CourtAtmosphere.asset");
        volume.sharedProfile=AssetDatabase.LoadAssetAtPath<VolumeProfile>(Art+"/CourtAtmosphere.asset");
        if(volume.sharedProfile.TryGet<Bloom>(out var bloom)) {bloom.intensity.Override(.3f);EditorUtility.SetDirty(bloom);}
        EditorUtility.SetDirty(volume.sharedProfile);
    }

    [MenuItem("LACRIMIS/Boss Arena/Verify Open Arena")]
    public static void Verify()
    {
        var scene=SceneManager.GetActiveScene();
        if(scene.path!=ScenePath)throw new InvalidOperationException("Open BossArena first.");
        if(!EditorBuildSettings.scenes.Any(s=>s.enabled&&s.path==ScenePath&&s.guid.ToString()==AssetDatabase.AssetPathToGUID(ScenePath)))
            throw new Exception("Build settings must reference scene GUID "+AssetDatabase.AssetPathToGUID(ScenePath)+"; actual: "+string.Join("; ",EditorBuildSettings.scenes.Select(s=>$"{s.path} {s.guid} {s.enabled}")));
        var all=scene.GetRootGameObjects().SelectMany(g=>g.GetComponentsInChildren<Transform>(true)).ToArray();
        foreach(var t in all)
            if(GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(t.gameObject)>0)throw new Exception("Missing script: "+t.name);
        var boss=all.Select(t=>t.GetComponent<BossAI>()).Where(c=>c!=null).Single();
        var player=all.Select(t=>t.GetComponent<PlayerMovement>()).Where(c=>c!=null).Single();
        if(boss.player!=player.transform||boss.arena==null||boss.bladeStart==null||boss.bladeEnd==null)
            throw new Exception("Boss references incomplete.");
        if(player.groundCheck==null||player.cameraTransform==null||player.cameraOrbit==null)throw new Exception("Player references incomplete.");
        if(boss.GetComponentInChildren<Animator>()==null||boss.GetComponentInChildren<Animator>().runtimeAnimatorController==null)throw new Exception("Boss controller missing.");
        if(!PrefabUtility.IsPartOfPrefabInstance(boss))throw new Exception("Boss prefab disconnected.");
        Physics.SyncTransforms();
        var path=new NavMeshPath();
        if(!NavMesh.CalculatePath(new Vector3(0,0,10),new Vector3(0,0,-17),NavMesh.AllAreas,path)||path.status!=NavMeshPathStatus.PathComplete)
            throw new Exception("No complete interior navigation path.");
        int probes=0;
        for(int x=-15;x<=15;x+=5)for(int z=-17;z<=18;z+=5)
        {
            if(!NavMesh.SamplePosition(new Vector3(x,0,z),out _,1,NavMesh.AllAreas))throw new Exception($"NavMesh hole {x},{z}");
            probes++;
        }
        var hud=Object.FindFirstObjectByType<BossHealthBar>();
        if(hud.boss!=boss||hud.health!=boss.GetComponent<BossHealth>())throw new Exception("Boss HUD disconnected.");
        File.WriteAllText("Library/BossArenaReport.txt",$"PASS: Unity compiled and serialized {ScenePath}\nObjects: {all.Length}\nMissing scripts: 0\nOne connected boss prefab and one original player rig\nBoss blade, Animator, player, territory and HUD references assigned\nInterior NavMesh path complete; {probes} floor samples passed\nScene included in build settings\nPlay Mode checks are separate.\n");
        Debug.Log("BossArena: structural verification passed.");
    }

    public static void Capture()
    {
        var go=new GameObject("Temporary arena overview");var c=go.AddComponent<Camera>();
        c.transform.position=new Vector3(32,32,-39);c.transform.LookAt(new Vector3(0,2,3));c.fieldOfView=58;
        c.backgroundColor=RenderSettings.fogColor;c.clearFlags=CameraClearFlags.SolidColor;
        c.GetUniversalAdditionalCameraData().renderPostProcessing=true;
        var rt=new RenderTexture(1600,1000,24);c.targetTexture=rt;c.Render();
        var old=RenderTexture.active;RenderTexture.active=rt;var tex=new Texture2D(1600,1000,TextureFormat.RGB24,false);
        tex.ReadPixels(new Rect(0,0,1600,1000),0,0);tex.Apply();File.WriteAllBytes("Library/BossArenaOverview.png",tex.EncodeToPNG());
        RenderTexture.active=old;c.targetTexture=null;Object.DestroyImmediate(tex);Object.DestroyImmediate(rt);Object.DestroyImmediate(go);
    }
}
