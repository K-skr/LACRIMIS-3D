using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Unity.Cinemachine;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

// One-time art pass on the existing scene. All geometry is saved as reusable assets.
public static partial class ForestApproachArtPass
{
    public const string ScenePath="Assets/Scenes/ForestApproach.unity";
    const string Art="Assets/Forest", RootName="Forest Environment | The Veiled Wood";
    static System.Random random;
    static Transform root,trees,details,grass,path,exit;
    static Material bark,barkLight,birch,barkMarks,leaf,leafLight,leafBlue,leafOlive,earth,pathEarth,pathStone,moss,stone,grassShort,grassTall,grassDry,fern;
    static GameObject[] treePrefabs,grassPrefabs;
    static GameObject rockPrefab,shrubPrefab,fernPrefab,logPrefab;
    static readonly List<Vector3> planted=new List<Vector3>();
    static int grassClumps;
    static float R(float a,float b)=>Mathf.Lerp(a,b,(float)random.NextDouble());
    static Vector3 XZ(float x,float z)=>new Vector3(x,0,z);
    public static Vector3 Route(float z)=>XZ(6.8f*Mathf.Sin((z+35)*.074f)+2.1f*Mathf.Sin((z+12)*.15f),z);
    static float Width(float z)=>1.8f+.25f*Mathf.Sin(z*.22f);
    static float RouteDistance(Vector3 p)
    {
        float best=1000;
        for(float z=-45;z<=47;z+=1)best=Mathf.Min(best,Vector2.Distance(new Vector2(p.x,p.z),new Vector2(Route(z).x,z)));
        best=Mathf.Min(best,Vector3.Distance(p,Route(-42))-4.9f);
        best=Mathf.Min(best,Vector3.Distance(p,Route(5))-3.6f);
        return Mathf.Min(best,Vector3.Distance(p,Route(44))-3.7f);
    }
    [MenuItem("LACRIMIS/Forest/Build Existing Forest Art Pass")]
    public static void Build()
    {
        if(!Application.dataPath.Replace('\\','/').Equals("G:/Unity Game Project/LACRIMIS-rats/Assets",StringComparison.OrdinalIgnoreCase))throw new Exception("Wrong project");
        if(!File.ReadAllText(".git/HEAD").Trim().EndsWith("refs/heads/feat/arena-approach"))throw new Exception("Wrong branch");
        var scene=SceneManager.GetActiveScene();
        if(EditorApplication.isPlaying||scene.path!=ScenePath)throw new Exception("Open ForestApproach in Edit Mode");
        if(scene.GetRootGameObjects().Any(g=>g.name==RootName))throw new Exception("Art pass exists; edit it, do not regenerate");
        if(scene.isDirty&&!EditorSceneManager.SaveScene(scene))throw new Exception("Cannot preserve existing edits");
        File.Copy(ScenePath,"Library/ForestApproach-before-art-pass.unity",true);
        random=new System.Random(21817);planted.Clear();grassClumps=0;
        foreach(string dir in new[]{Art+"/Prefabs",Art+"/Materials",Art+"/Meshes",Art+"/Meshes/GrassChunks"})Folder(dir);
        root=Group(RootName,null);trees=Group("Trees | layered broadleaf woodland",root);path=Group("Walking Path | south clearing to northern threshold",root);grass=Group("Grass | spatial mesh batches",root);details=Group("Rocks and Details",root);exit=Group("Future Arena Entrance | reserved, no scene transition",root);
        var archive=Group("Original Blockout | preserved inactive",root);
        foreach(var g in scene.GetRootGameObjects())if(new[]{"Tree Trunk","Foliage Bottom","Foliage Middle","Foliage Top","Cube"}.Contains(g.name)){g.transform.SetParent(archive,true);g.SetActive(false);}
        scene.GetRootGameObjects().Single(g=>g.name=="Forest Ground").layer=6;
        Materials();treePrefabs=new[]{Tree(0),Tree(1),Tree(2),Tree(3)};grassPrefabs=new[]{GrassPrefab(0),GrassPrefab(1),GrassPrefab(2)};
        Props();WalkingPath();PlaceTrees();PlaceDetails();GrassBatches();FinalApproach();Lighting(scene);CopyExplorationRig(scene);
        Physics.SyncTransforms();AssetDatabase.SaveAssets();EditorSceneManager.MarkSceneDirty(scene);EditorSceneManager.SaveScene(scene);
        Verify();Capture();Inventory();Selection.activeGameObject=root.gameObject;Debug.Log("Forest art pass created, saved and verified.");
    }
    static void Folder(string f){if(!AssetDatabase.IsValidFolder(f))AssetDatabase.CreateFolder(Path.GetDirectoryName(f).Replace('\\','/'),Path.GetFileName(f));}
    static Transform Group(string n,Transform p){var g=new GameObject(n);if(p!=null)g.transform.SetParent(p,false);return g.transform;}
    static Color Hex(string s){ColorUtility.TryParseHtmlString("#"+s,out var c);return c;}
    static Material Mat(string n,string hex,bool two=false)
    {
        string f=Art+"/Materials/"+n+".mat";if(File.Exists(f))throw new Exception("Refusing to overwrite "+f);
        var m=new Material(Shader.Find("Universal Render Pipeline/Lit")){name=n,enableInstancing=true};m.SetColor("_BaseColor",Hex(hex));m.SetFloat("_Smoothness",.04f);m.SetFloat("_Metallic",0);if(two)m.SetFloat("_Cull",0);AssetDatabase.CreateAsset(m,f);return m;
    }
    static void Materials()
    {
        bark=Mat("Umber Bark","342B29");barkLight=Mat("Bark Facet","4A423B");birch=Mat("Silver Birch Bark","777D79");barkMarks=Mat("Birch Charcoal Scars","302F30");
        leaf=Mat("Deep Broadleaf","24382F");leafLight=Mat("Woodland Leaf Facet","344A3D");leafBlue=Mat("Bluegreen Birch Leaves","38534F");leafOlive=Mat("Muted Olive Leaves","485340");
        earth=Mat("Forest Loam","303A30");pathEarth=Mat("Worn Woodland Path","59584B");pathStone=Mat("Path Earth Facet","484C41");moss=Mat("Mossy Ground","354636");stone=Mat("Weathered Slate","505C5B");
        grassShort=Mat("Short Woodland Grass","293D32",true);grassTall=Mat("Wild Grass","3C5040",true);grassDry=Mat("Dry Verge Grass","61634F",true);fern=Mat("Fern Fronds","3E5B4B",true);
    }
    sealed class Shape
    {
        public readonly List<Vector3> v=new List<Vector3>();readonly List<Vector2> uv=new List<Vector2>();readonly List<int>[] triangles;
        public Shape(int count=1){triangles=Enumerable.Range(0,count).Select(_=>new List<int>()).ToArray();}
        public void Tri(Vector3 a,Vector3 b,Vector3 c,int mat=0)
        {
            if(Vector3.Cross(b-a,c-a).sqrMagnitude<.00000001f)return;int n=v.Count;v.Add(a);v.Add(b);v.Add(c);uv.Add(new Vector2(a.x,a.z));uv.Add(new Vector2(b.x,b.z));uv.Add(new Vector2(c.x,c.z));triangles[mat].Add(n);triangles[mat].Add(n+1);triangles[mat].Add(n+2);
        }
        public void Tube(Vector3 a,Vector3 b,float ra,float rb,int sides,int material=0,bool scars=false)
        {
            Vector3 d=(b-a).normalized,u=Vector3.Cross(d,Vector3.up);if(u.sqrMagnitude<.01f)u=Vector3.Cross(d,Vector3.forward);u.Normalize();Vector3 w=Vector3.Cross(d,u);
            for(int k=0;k<sides;k++)
            {
                float t=k*Mathf.PI*2/sides,t2=(k+1)*Mathf.PI*2/sides;var p=u*Mathf.Cos(t)+w*Mathf.Sin(t);var q=u*Mathf.Cos(t2)+w*Mathf.Sin(t2);int m=scars&&random.NextDouble()<.22?1:material;
                Tri(a+p*ra,a+q*ra,b+q*rb,m);Tri(a+p*ra,b+q*rb,b+p*rb,m);Tri(a,a+q*ra,a+p*ra,material);Tri(b,b+p*rb,b+q*rb,material);
            }
        }
        public void Cluster(Vector3 center,Vector3 scale,int material=0,bool foliage=false)
        {
            const int rings=5,sides=9;var points=new Vector3[rings+1,sides];float phase=R(0,6);
            for(int i=0;i<=rings;i++)for(int j=0;j<sides;j++)
            {
                float theta=i*Mathf.PI/rings,phi=j*Mathf.PI*2/sides,variation=i==0||i==rings?1:R(.79f,1.19f);var p=new Vector3(Mathf.Sin(theta)*Mathf.Cos(phi),Mathf.Cos(theta),Mathf.Sin(theta)*Mathf.Sin(phi));p.x+=.12f*Mathf.Sin(theta)*Mathf.Sin(theta*3+phase);p.z+=.1f*Mathf.Sin(theta)*Mathf.Cos(phi*2+phase);points[i,j]=center+Vector3.Scale(p*variation,scale);
            }
            for(int i=0;i<rings;i++)for(int j=0;j<sides;j++){int k=(j+1)%sides,m=foliage?(random.NextDouble()<.21?1:random.NextDouble()<.2?2:0):material;Tri(points[i,j],points[i,k],points[i+1,k],m);Tri(points[i,j],points[i+1,k],points[i+1,j],m);}
        }
        public void Add(Mesh mesh,Matrix4x4 matrix)
        {
            var verts=mesh.vertices;for(int s=0;s<mesh.subMeshCount;s++){var ix=mesh.GetTriangles(s);for(int i=0;i<ix.Length;i+=3)Tri(matrix.MultiplyPoint3x4(verts[ix[i]]),matrix.MultiplyPoint3x4(verts[ix[i+1]]),matrix.MultiplyPoint3x4(verts[ix[i+2]]),Mathf.Min(s,triangles.Length-1));}
        }
        public Mesh GetMesh(string name)
        {
            var m=new Mesh{name=name,indexFormat=v.Count>65000?IndexFormat.UInt32:IndexFormat.UInt16};m.SetVertices(v);m.SetUVs(0,uv);m.subMeshCount=triangles.Length;for(int i=0;i<triangles.Length;i++)m.SetTriangles(triangles[i],i);m.RecalculateNormals();m.RecalculateBounds();return m;
        }
        public Mesh Save(string name,string sub="")
        {
            var m=GetMesh(name);var f=Art+"/Meshes/"+sub+name+".asset";if(File.Exists(f))throw new Exception("Refusing overwrite "+f);AssetDatabase.CreateAsset(m,f);return m;
        }
    }
    static GameObject MeshObject(string n,Mesh mesh,Material[] mats,Transform parent,bool shadows=true)
    {
        var g=new GameObject(n,typeof(MeshFilter),typeof(MeshRenderer));if(parent!=null)g.transform.SetParent(parent,false);g.GetComponent<MeshFilter>().sharedMesh=mesh;var r=g.GetComponent<MeshRenderer>();r.sharedMaterials=mats;r.shadowCastingMode=shadows?ShadowCastingMode.On:ShadowCastingMode.Off;GameObjectUtility.SetStaticEditorFlags(g,StaticEditorFlags.BatchingStatic|StaticEditorFlags.OccludeeStatic);return g;
    }
    static GameObject Prefab(GameObject temp,string n){string f=Art+"/Prefabs/"+n+".prefab";if(File.Exists(f))throw new Exception("Refusing overwrite "+f);var p=PrefabUtility.SaveAsPrefabAsset(temp,f);Object.DestroyImmediate(temp);return p;}
    static GameObject Tree(int type)
    {
        string[] names={"Tree A - Tall Broadleaf","Tree B - Silver Birch","Tree C - Twisted Elder","Tree D - Dead Watcher"};var wood=new Shape(2);var leaves=new Shape(3);float h=type==1?9:type==2?7.5f:8.5f,r=type==2?.63f:type==1?.22f:.33f;var trunk=new List<Vector3>();
        for(int i=0;i<=7;i++){float f=i/7f,lean=type==2?1.35f:type==3?1.1f:.45f;var p=new Vector3(Mathf.Sin(f*2.2f)*lean,h*f,Mathf.Sin(f*3)*lean*.38f);trunk.Add(p);if(i>0)wood.Tube(trunk[i-1],p,r*Mathf.Lerp(1,.15f,(i-1)/7f),r*Mathf.Lerp(1,.15f,f),7,0,type==1&&i%2==1);}
        for(int i=0;i<6;i++){float a=i*Mathf.PI/3;wood.Tube(new Vector3(0,.42f,0),new Vector3(Mathf.Cos(a)*r*3,.025f,Mathf.Sin(a)*r*3),r*.58f,.035f,5);}
        int branches=type==3?7:type==2?9:type==1?7:8;
        for(int i=0;i<branches;i++)
        {
            var a=trunk[3+i%4];float angle=i*2.39996f+type*.8f,reach=type==2?R(2.7f,4.5f):type==1?R(1.3f,2.5f):R(2.2f,3.6f);var b=a+new Vector3(Mathf.Cos(angle)*reach*.55f,R(.6f,1.6f),Mathf.Sin(angle)*reach*.55f);var c=b+new Vector3(Mathf.Cos(angle+.3f)*reach*.45f,R(.8f,2),Mathf.Sin(angle+.3f)*reach*.45f);wood.Tube(a,b,r*.48f,.08f,6);wood.Tube(b,c,.08f,.024f,5);wood.Tube(c,c+new Vector3(Mathf.Sin(angle)*.55f,.65f,Mathf.Cos(angle)*.6f),.035f,.006f,4);
            if(type!=3){var size=type==1?new Vector3(1.2f,1.05f,1.35f):type==2?new Vector3(2.2f,1.25f,1.8f):new Vector3(1.8f,1.35f,1.65f);leaves.Cluster(c+Vector3.up*.3f,Vector3.Scale(size,new Vector3(R(.85f,1.2f),R(.8f,1.2f),R(.8f,1.2f))),0,true);}
        }
        if(type!=3)leaves.Cluster(trunk[7]+new Vector3(.1f,.25f,0),type==1?new Vector3(1.5f,1.25f,1.6f):new Vector3(2.2f,1.5f,2),0,true);
        var go=new GameObject(names[type]);go.layer=6;MeshObject("Connected trunk, branches and roots",wood.Save("Tree"+type+"-Branchwork"),new[]{type==1?birch:bark,type==1?barkMarks:barkLight},go.transform);
        if(type!=3)MeshObject("Irregular faceted broadleaf crown",leaves.Save("Tree"+type+"-Canopy"),type==1?new[]{leafBlue,leafLight,leaf}:new[]{leaf,leafLight,leafOlive},go.transform);
        var col=go.AddComponent<CapsuleCollider>();col.center=new Vector3(type==2?.35f:.1f,2.5f,0);col.height=5;col.radius=r*1.15f;return Prefab(go,names[type]);
    }
    static GameObject GrassPrefab(int type)
    {
        var shape=new Shape();int blades=type==0?9:type==1?11:6;
        for(int i=0;i<blades;i++)
        {
            float a=R(0,Mathf.PI*2);var p=new Vector3(R(-.22f,.22f),.01f,R(-.22f,.22f));float h=type==0?R(.18f,.35f):type==1?R(.42f,.75f):R(.25f,.48f),w=type==2?.025f:R(.035f,.065f);var side=new Vector3(Mathf.Cos(a),0,Mathf.Sin(a))*w;var bend=new Vector3(Mathf.Sin(a),0,-Mathf.Cos(a))*h*.26f;var mid=p+Vector3.up*h*.58f+bend*.3f;var tip=p+Vector3.up*h+bend;
            shape.Tri(p-side,mid-side*.55f,p+side);shape.Tri(p+side,mid-side*.55f,mid+side*.55f);shape.Tri(mid-side*.55f,tip,mid+side*.55f);
        }
        string name=new[]{"Grass A - Short Woodland","Grass B - Tall Wild","Grass C - Sparse Dry"}[type];return Prefab(MeshObject(name,shape.Save("Grass"+type+"-Blades"),new[]{new[]{grassShort,grassTall,grassDry}[type]},null,false),name);
    }
    static void Props()
    {
        var rock=new Shape();rock.Cluster(new Vector3(0,.35f,0),new Vector3(1,.65f,.8f));var g=MeshObject("Rock - Faceted Moss Slate",rock.Save("MossSlate"),new[]{stone},null,false);g.layer=6;g.AddComponent<MeshCollider>().sharedMesh=g.GetComponent<MeshFilter>().sharedMesh;rockPrefab=Prefab(g,g.name);
        var shrub=new Shape(3);for(int i=0;i<5;i++){float a=i*2.4f;shrub.Cluster(new Vector3(Mathf.Cos(a)*.48f,.55f+R(-.15f,.25f),Mathf.Sin(a)*.48f),new Vector3(.65f,.55f,.65f),0,true);}
        shrubPrefab=Prefab(MeshObject("Shrub - Hazel Understory",shrub.Save("HazelUnderstory"),new[]{leafLight,leaf,leafOlive},null,false),"Shrub - Hazel Understory");
        var fronds=new Shape();for(int f=0;f<8;f++){float a=f*Mathf.PI/4;var forward=new Vector3(Mathf.Cos(a),0,Mathf.Sin(a));var side=new Vector3(-forward.z,0,forward.x);for(int i=1;i<=7;i++){float t=i/8f;var p=forward*t*.85f+Vector3.up*(Mathf.Sin(t*Mathf.PI*.85f)*.5f+.08f);float w=Mathf.Sin(t*Mathf.PI)*.19f;fronds.Tri(p-forward*.1f,p+side*w-forward*.08f,p+forward*.1f);fronds.Tri(p-forward*.1f,p+forward*.1f,p-side*w-forward*.08f);}}
        fernPrefab=Prefab(MeshObject("Fern - Woodland Fan",fronds.Save("WoodlandFern"),new[]{fern},null,false),"Fern - Woodland Fan");
        var log=new Shape(2);log.Tube(new Vector3(-1.5f,.26f,0),new Vector3(1.5f,.3f,.2f),.28f,.22f,8);log.Tube(new Vector3(.4f,.3f,.1f),new Vector3(.65f,.9f,.4f),.1f,.03f,5);g=MeshObject("Log - Fallen Branch",log.Save("FallenBranch"),new[]{bark,barkLight},null,false);g.layer=6;var box=g.AddComponent<BoxCollider>();box.center=new Vector3(0,.3f,.1f);box.size=new Vector3(3,.55f,.65f);logPrefab=Prefab(g,g.name);
    }
    static void WalkingPath()
    {
        var trail=new Shape(2);var verge=new Shape();
        for(float z=-49;z<49;z++)
        {
            var p=Route(z);var q=Route(z+1);var side=Vector3.Cross(Vector3.up,(q-p).normalized);float w=Width(z),w2=Width(z+1);var a=p-side*w+Vector3.up*.025f;var b=p+side*w+Vector3.up*.025f;var c=q+side*w2+Vector3.up*.026f;var d=q-side*w2+Vector3.up*.026f;int m=random.NextDouble()<.24?1:0;trail.Tri(a,c,b,m);trail.Tri(a,d,c,m);
            foreach(int s in new[]{-1,1}){var i1=p+side*w*s+Vector3.up*.018f;var i2=q+side*w2*s+Vector3.up*.018f;var o1=p+side*(w+R(.35f,.8f))*s+Vector3.up*.012f;var o2=q+side*(w2+R(.35f,.8f))*s+Vector3.up*.012f;if(s>0){verge.Tri(i1,i2,o2);verge.Tri(i1,o2,o1);}else{verge.Tri(i1,o2,i2);verge.Tri(i1,o1,o2);}}
        }
        MeshObject("Winding worn earth | clear walking corridor",trail.Save("WindingPath"),new[]{pathEarth,pathStone},path,false);MeshObject("Irregular soft moss verges",verge.Save("PathVerges"),new[]{moss},path,false);
        foreach(float z in new[]{-42f,5f,44f}){var disk=new Shape(2);var center=Route(z)+Vector3.up*.037f;float radius=z==-42?6.8f:z==5?5.3f:5.5f;var points=new List<Vector3>();for(int i=0;i<32;i++){float a=i*Mathf.PI/16;points.Add(center+new Vector3(Mathf.Cos(a),0,Mathf.Sin(a))*radius*R(.87f,1.1f));}for(int i=0;i<32;i++)disk.Tri(center,points[(i+1)%32],points[i],random.NextDouble()<.12?1:0);MeshObject(z<0?"Arrival clearing":z<10?"Stillwater clearing":"Threshold clearing",disk.Save("Clearing"+z),new[]{pathEarth,pathStone},path,false);}
    }
    static GameObject Place(GameObject prefab,Vector3 p,Transform parent,float scale=1,float yaw=-1)
    {var go=(GameObject)PrefabUtility.InstantiatePrefab(prefab);go.transform.SetParent(parent,false);go.transform.position=p;go.transform.rotation=Quaternion.Euler(0,yaw<0?R(0,360):yaw,0);go.transform.localScale=Vector3.one*scale;return go;}
    static void Plant(Vector3 p,int type,float scale){if(planted.Any(q=>Vector3.Distance(p,q)<3.3f))return;Place(treePrefabs[type],p,trees,scale);planted.Add(p);}
    static void PlaceTrees()
    {
        foreach(float z in new[]{-36f,-23f,-9f,20f,33f,44f})foreach(int side in new[]{-1,1}){var p=Route(z)+new Vector3(side*R(4.8f,6.6f),0,R(-1.3f,1.3f));if(RouteDistance(p)>3)Plant(p,z>32?3:side<0?2:0,R(.9f,1.22f));}
        for(float x=-35;x<=35;x+=5.3f)for(float z=-54;z<=54;z+=5.1f){var p=XZ(x+R(-1.6f,1.6f),z+R(-1.6f,1.6f));if(RouteDistance(p)<3.8f||p.z>49&&Mathf.Abs(p.x-Route(47).x)<5)continue;int type=p.z>30&&random.NextDouble()<.36?3:random.NextDouble()<.28?1:random.NextDouble()<.25?2:0;Plant(p,type,R(.8f,1.24f)*(Mathf.Abs(p.x)>27?1.12f:1));}
    }
    static void PlaceDetails()
    {
        for(int i=0;i<125;i++){float z=R(-48,49);var p=Route(z)+new Vector3((random.NextDouble()<.5?-1:1)*R(3.2f,11),0,R(-1,1));if(RouteDistance(p)<2.6f)continue;Place(i%5==0?rockPrefab:i%3==0?shrubPrefab:fernPrefab,p,details,i%5==0?R(.35f,1.15f):R(.7f,1.4f));}
        foreach(float z in new[]{-31f,-12f,14f,31f})Place(logPrefab,Route(z)+new Vector3(z<0?-5:5,0,0),details,R(.8f,1.1f),R(20,60));
        for(int i=0;i<3;i++){var shape=new Shape();shape.Cluster(Vector3.zero,new Vector3(1,.4f,1));var mesh=shape.Save("LoamBank"+i);for(int j=0;j<5;j++){float z=R(-45,45);var p=Route(z)+new Vector3((j%2==0?-1:1)*R(9,18),-.2f,0);var bank=MeshObject("Low moss bank",mesh,new[]{earth},details,false);bank.layer=6;bank.transform.position=p;bank.transform.localScale=new Vector3(R(2,4),R(.7f,1.5f),R(3,5));bank.AddComponent<MeshCollider>().sharedMesh=mesh;}}
        var litter=new Shape(2);for(int i=0;i<500;i++){float z=R(-49,49);var p=Route(z)+new Vector3(R(-3.2f,3.2f),.045f,0);float a=R(0,6.28f);var d=new Vector3(Mathf.Cos(a),0,Mathf.Sin(a))*.13f;var w=new Vector3(-d.z,0,d.x)*.45f;litter.Tri(p-d,p+w+Vector3.up*.015f,p+d,i%2);litter.Tri(p-d,p+d,p-w,i%2);}MeshObject("Scattered olive and umber leaf litter",litter.Save("ForestLeafLitter"),new[]{leafOlive,barkLight},details,false);
    }
    static void GrassBatches()
    {
        var batches=new Dictionary<Vector2Int,Shape[]>();var meshes=grassPrefabs.Select(p=>p.GetComponent<MeshFilter>().sharedMesh).ToArray();
        for(int i=0;i<12500;i++)
        {
            var p=XZ(R(-37,37),R(-56,56));float d=RouteDistance(p);if(d<Width(p.z)+.22f)continue;float patch=(Mathf.PerlinNoise(p.x*.16f+19,p.z*.16f+7)+Mathf.PerlinNoise(p.x*.05f,p.z*.05f))*.5f;if(patch<.34f||random.NextDouble()>.73f)continue;int type=d<3.1f?2:random.NextDouble()<.22?1:0;var key=new Vector2Int(Mathf.FloorToInt(p.x/12),Mathf.FloorToInt(p.z/12));if(!batches.ContainsKey(key))batches[key]=new[]{new Shape(),new Shape(),new Shape()};float scale=R(.72f,1.3f);batches[key][type].Add(meshes[type],Matrix4x4.TRS(p,Quaternion.Euler(0,R(0,360),0),new Vector3(scale,scale*R(.8f,1.15f),scale)));grassClumps++;
        }
        foreach(var pair in batches){var group=Group($"Grass sector {pair.Key.x},{pair.Key.y}",grass);for(int t=0;t<3;t++)if(pair.Value[t].v.Count>0){var mesh=pair.Value[t].Save($"GrassSector_{pair.Key.x}_{pair.Key.y}_{t}","GrassChunks/");MeshObject(new[]{"Short woodland carpet","Tall wild patches","Dry path verge"}[t],mesh,new[]{new[]{grassShort,grassTall,grassDry}[t]},group,false);}}
    }
    static void FinalApproach()
    {
        var center=Route(47);Group("Gate reservation | clear 5 metre opening",exit).position=center;
        foreach(int side in new[]{-1,1}){var g=Place(rockPrefab,center+new Vector3(side*3.5f,0,0),exit,1,side<0?14:344);g.name=side<0?"West weathered waystone":"East weathered waystone";g.transform.localScale=new Vector3(.8f,4.3f,.7f);Plant(center+new Vector3(side*6,0,2),3,1.3f);}
        Group("Forest Start | player arrival",root).position=Route(-43);Group("Stillwater clearing | visual pause",root).position=Route(5);
    }
    static void Lighting(Scene scene)
    {
        var atmosphere=Group("Forest Atmosphere",root);var moon=scene.GetRootGameObjects().SelectMany(g=>g.GetComponentsInChildren<Light>()).First(l=>l.type==LightType.Directional);moon.name="Cold moon | single shadow caster";moon.transform.SetParent(atmosphere,true);moon.transform.rotation=Quaternion.Euler(48,-38,0);moon.color=Hex("9EAFCA");moon.intensity=1.1f;moon.shadows=LightShadows.Soft;moon.shadowStrength=.8f;
        RenderSettings.ambientMode=AmbientMode.Trilight;RenderSettings.ambientSkyColor=Hex("657C82")*.72f;RenderSettings.ambientEquatorColor=Hex("405954")*.75f;RenderSettings.ambientGroundColor=Hex("222D30");RenderSettings.reflectionIntensity=.18f;
        // Fog mode, color and start/end distances are deliberately untouched.
        var profile=ScriptableObject.CreateInstance<VolumeProfile>();profile.name="Veiled Wood Atmosphere";var grade=profile.Add<ColorAdjustments>(true);grade.postExposure.Override(.35f);grade.contrast.Override(7);grade.saturation.Override(-6);var tone=profile.Add<Tonemapping>(true);tone.mode.Override(TonemappingMode.Neutral);AssetDatabase.CreateAsset(profile,Art+"/Materials/VeiledWoodAtmosphere.asset");foreach(var component in profile.components)AssetDatabase.AddObjectToAsset(component,profile);EditorUtility.SetDirty(profile);var vg=new GameObject("Forest color grade",typeof(Volume));vg.transform.SetParent(atmosphere,false);var volume=vg.GetComponent<Volume>();volume.isGlobal=true;volume.priority=3;volume.sharedProfile=profile;
        var camera=scene.GetRootGameObjects().SelectMany(g=>g.GetComponentsInChildren<Camera>()).First(c=>c.CompareTag("MainCamera"));camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=RenderSettings.fogColor;camera.nearClipPlane=.1f;camera.farClipPlane=65;camera.GetUniversalAdditionalCameraData().renderPostProcessing=true;
    }
    static void Pair(GameObject source,GameObject clone,Dictionary<Object,Object> map)
    {
        map[source]=clone;var sc=source.GetComponents<Component>();var cc=clone.GetComponents<Component>();for(int i=0;i<sc.Length;i++)if(sc[i]!=null&&i<cc.Length)map[sc[i]]=cc[i];for(int i=0;i<source.transform.childCount;i++)Pair(source.transform.GetChild(i).gameObject,clone.transform.GetChild(i).gameObject,map);
    }
    static void CopyExplorationRig(Scene forest)
    {
        if(forest.GetRootGameObjects().SelectMany(g=>g.GetComponentsInChildren<PlayerMovement>(true)).Any())return;
        var existing=forest.GetRootGameObjects().SelectMany(g=>g.GetComponentsInChildren<Camera>()).Single(c=>c.CompareTag("MainCamera"));
        var source=EditorSceneManager.OpenScene("Assets/Scenes/BossArena.unity",OpenSceneMode.Additive);
        try
        {
            var roots=source.GetRootGameObjects();var player=roots.SelectMany(g=>g.GetComponentsInChildren<PlayerMovement>(true)).Single();var vc=roots.SelectMany(g=>g.GetComponentsInChildren<CinemachineCamera>(true)).Single();var hud=roots.SelectMany(g=>g.GetComponentsInChildren<PlayerHUD>(true)).Single();var timing=roots.SelectMany(g=>g.GetComponentsInChildren<HitstopManager>(true)).Single();var sourceCamera=roots.SelectMany(g=>g.GetComponentsInChildren<Camera>(true)).Single(c=>c.CompareTag("MainCamera"));SceneManager.SetActiveScene(forest);
            var map=new Dictionary<Object,Object>();var clones=new List<GameObject>();
            foreach(var original in new[]{player.transform.root.gameObject,vc.transform.root.gameObject,hud.transform.root.gameObject,timing.transform.root.gameObject}.Distinct()){var clone=Object.Instantiate(original);clone.name=original.name;SceneManager.MoveGameObjectToScene(clone,forest);Pair(original,clone,map);clones.Add(clone);}
            map[sourceCamera.gameObject]=existing.gameObject;map[sourceCamera.transform]=existing.transform;map[sourceCamera]=existing;
            var sb=sourceCamera.GetComponent<CinemachineBrain>();var brain=existing.GetComponent<CinemachineBrain>();if(brain==null)brain=existing.gameObject.AddComponent<CinemachineBrain>();EditorUtility.CopySerialized(sb,brain);map[sb]=brain;
            foreach(var component in clones.SelectMany(g=>g.GetComponentsInChildren<Component>(true)))
            {
                if(component==null)continue;var so=new SerializedObject(component);var it=so.GetIterator();while(it.Next(true)){if(it.propertyType!=SerializedPropertyType.ObjectReference)continue;var o=it.objectReferenceValue;if(o==null)continue;if(map.TryGetValue(o,out var mapped))it.objectReferenceValue=mapped;else if(o is Component c&&c.gameObject.scene==source)it.objectReferenceValue=null;else if(o is GameObject g&&g.scene==source)it.objectReferenceValue=null;}so.ApplyModifiedPropertiesWithoutUndo();
            }
            foreach(var b in clones.SelectMany(g=>g.GetComponentsInChildren<BossHealthBar>(true))){if(b.panel!=null)b.panel.SetActive(false);Object.DestroyImmediate(b);}
            foreach(var a in clones.SelectMany(g=>g.GetComponentsInChildren<Transform>(true)).Where(t=>t.name=="Arena Announcement").ToArray())Object.DestroyImmediate(a.gameObject);
            var p=(PlayerMovement)map[player];var camera=(CinemachineCamera)map[vc];var orbit=p.GetComponentInChildren<Camerapivotscript>();var controller=p.GetComponent<CharacterController>();p.transform.position=Route(-43)+Vector3.up*(controller.height*.5f-controller.center.y+.035f);p.transform.rotation=Quaternion.LookRotation(Route(-42)-Route(-43));orbit.targetHeightOffset=.66f;orbit.transform.SetPositionAndRotation(p.transform.position+Vector3.up*.66f,Quaternion.Euler(12,p.transform.eulerAngles.y,0));
            var follow=camera.GetComponent<CinemachineThirdPersonFollow>();follow.VerticalArmLength=.5f;var collision=follow.AvoidObstacles;collision.Enabled=true;collision.CollisionFilter=1<<6;collision.CameraRadius=.4f;collision.DampingIntoCollision=0;collision.DampingFromCollision=.5f;follow.AvoidObstacles=collision;camera.Lens.NearClipPlane=.1f;camera.Lens.FarClipPlane=65;camera.Lens.FieldOfView=60;camera.PreviousStateIsValid=false;camera.InternalUpdateCameraState(Vector3.up,-1);existing.transform.SetPositionAndRotation(camera.State.GetFinalPosition(),camera.State.GetFinalOrientation());existing.fieldOfView=60;
        }
        finally{EditorSceneManager.CloseScene(source,true);SceneManager.SetActiveScene(forest);}
    }
    [MenuItem("LACRIMIS/Forest/Verify Existing Forest")]
    public static void Verify()
    {
        var scene=SceneManager.GetActiveScene();if(scene.path!=ScenePath)throw new Exception("Open ForestApproach first");var all=scene.GetRootGameObjects().SelectMany(g=>g.GetComponentsInChildren<Transform>(true)).ToArray();var active=all.Where(t=>t.gameObject.activeInHierarchy).ToArray();int missing=0;
        foreach(var t in active){missing+=GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(t.gameObject);foreach(var r in t.GetComponents<MeshRenderer>())if(r.sharedMaterials.Any(m=>m==null||m.shader==null))throw new Exception("Missing material: "+t.name);var mf=t.GetComponent<MeshFilter>();if(mf!=null&&mf.sharedMesh==null)throw new Exception("Missing mesh: "+t.name);}
        if(missing>0)throw new Exception("Missing scripts: "+missing);
        if(!RenderSettings.fog||RenderSettings.fogMode!=FogMode.Linear||RenderSettings.fogStartDistance<2||RenderSettings.fogStartDistance>4||RenderSettings.fogEndDistance<25||RenderSettings.fogEndDistance>35)throw new Exception("Original fog changed");
        Physics.SyncTransforms();int probes=0;
        for(float z=-44;z<=48;z+=.5f){var p=Route(z);if(!Physics.Raycast(p+Vector3.up*3,Vector3.down,4,1<<6,QueryTriggerInteraction.Ignore))throw new Exception("No ground at Z="+z);foreach(float side in new[]{-.8f,0,.8f}){var q=p+new Vector3(side,0,0);if(Physics.CheckCapsule(q+Vector3.up*.4f,q+Vector3.up*1.3f,.3f,1<<6,QueryTriggerInteraction.Ignore))throw new Exception("Path blocked at "+q);probes++;}}
        var player=active.Select(t=>t.GetComponent<PlayerMovement>()).Where(c=>c!=null).Single();if(player.cameraOrbit==null||player.cameraTransform==null||player.groundCheck==null)throw new Exception("Incomplete exploration rig");if(active.Any(t=>t.GetComponent<BossAI>()!=null||t.GetComponent<BossArenaEncounter>()!=null))throw new Exception("Unexpected boss in forest");
        grassClumps=0;foreach(var t in active){int type=t.name=="Short woodland carpet"?0:t.name=="Tall wild patches"?1:t.name=="Dry path verge"?2:-1;if(type>=0){var source=AssetDatabase.LoadAssetAtPath<Mesh>(Art+"/Meshes/Grass"+type+"-Blades.asset");grassClumps+=t.GetComponent<MeshFilter>().sharedMesh.vertexCount/source.vertexCount;}}
        var renderers=active.SelectMany(t=>t.GetComponents<MeshRenderer>()).ToArray();int unique=active.Select(t=>t.GetComponent<MeshFilter>()).Where(f=>f!=null).Select(f=>f.sharedMesh).Distinct().Count();long tris=active.Select(t=>t.GetComponent<MeshFilter>()).Where(f=>f!=null).Sum(f=>(long)f.sharedMesh.triangles.Length/3);
        Directory.CreateDirectory("Documentation/ForestApproach");string text=$"Unity {Application.unityVersion}; project {Application.dataPath}\nPASS: existing forest scene saved and open\nPASS: missing active scripts=0; mesh/material references assigned\nPASS: Linear fog, start={RenderSettings.fogStartDistance}, end={RenderSettings.fogEndDistance}, color=#{ColorUtility.ToHtmlStringRGB(RenderSettings.fogColor)}\nPASS: {probes} corridor capsule probes clear with continuous ground\nPASS: existing player/Cinemachine/FOV/feedback rig reused; no boss encounter\nActive transforms: {active.Length}\nMesh renderers: {renderers.Length}\nUnique meshes: {unique}\nInstanced triangles before culling: {tris}\nTree instances: {active.Count(t=>t.name.StartsWith("Tree "))}\nGenerated grass clumps: {grassClumps}\nGrass renderers: {active.Count(t=>t.name=="Short woodland carpet"||t.name=="Tall wild patches"||t.name=="Dry path verge")}\nOne shadow-casting light; grass and understory shadows disabled.\nNot yet tested: human gameplay, GPU frame times, standalone build. Loading transition intentionally absent.\n";File.WriteAllText("Documentation/ForestApproach/Validation.txt",text);Debug.Log(text);
    }
    [MenuItem("LACRIMIS/Forest/Capture Forest Views")]
    public static void Capture()
    {
        if(SceneManager.GetActiveScene().path!=ScenePath)throw new Exception("Open ForestApproach first");Directory.CreateDirectory("Documentation/ForestApproach");var views=new[]{new[]{-42f,-31f},new[]{0f,12f},new[]{35f,47f}};var names=new[]{"01-Arrival","02-Woodland","03-Threshold"};
        for(int i=0;i<views.Length;i++)RenderView(Route(views[i][0])+new Vector3(i==1?-1.3f:0,i==0?2.1f:2.3f,-1.5f),Route(views[i][1])+Vector3.up*2.2f,"Documentation/ForestApproach/"+names[i]+".png");
    }
    static void RenderView(Vector3 position,Vector3 target,string file)
    {
        var go=new GameObject("Temporary forest capture");var c=go.AddComponent<Camera>();c.enabled=false;c.transform.position=position;c.transform.LookAt(target);c.fieldOfView=62;c.nearClipPlane=.1f;c.farClipPlane=65;c.clearFlags=CameraClearFlags.SolidColor;c.backgroundColor=RenderSettings.fogColor;c.GetUniversalAdditionalCameraData().renderPostProcessing=true;var rt=new RenderTexture(1600,1000,24);c.targetTexture=rt;var previous=RenderTexture.active;
        try{c.Render();RenderTexture.active=rt;var tex=new Texture2D(1600,1000,TextureFormat.RGB24,false);tex.ReadPixels(new Rect(0,0,1600,1000),0,0);tex.Apply();File.WriteAllBytes(file,tex.EncodeToPNG());Object.DestroyImmediate(tex);}finally{RenderTexture.active=previous;c.targetTexture=null;Object.DestroyImmediate(rt);Object.DestroyImmediate(go);}
    }
    static void Inventory(){var files=Directory.GetFiles(Art,"*",SearchOption.AllDirectories).OrderBy(s=>s).Select(s=>s.Replace('\\','/'));File.WriteAllText("Documentation/ForestApproach/Files.txt",string.Join("\n",files)+"\nModified existing scene: "+ScenePath+"\nOriginal Forest/DarkForestGround.mat and meta preserved.\nDocumentation: Validation.txt, Files.txt, 01-Arrival.png, 02-Woodland.png, 03-Threshold.png\n");}
}