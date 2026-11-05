using System;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using Object = UnityEngine.Object;

// Automated integration smoke check; moves the test player and drives the existing attack API.
// It never saves Play Mode changes and does not simulate keyboard/mouse or replace manual playtesting.
[InitializeOnLoad]
public static class BossArenaPlayModeChecks
{
    const string Running="BossArena.Checks.Running";
    const string Result="Library/BossArenaPlayModeChecks.txt";
    static int stage;
    static float until;
    static BossAI boss;
    static PlayerMovement player;
    static BossArenaEncounter encounter;
    static PlayerHealth playerHealth;
    static Vector3 bossStart;
    static bool bossDamaged;
    static bool playerDamaged;
    static bool passed;
    static int exceptions;

    static BossArenaPlayModeChecks()
    {
        EditorApplication.update+=Tick;
        EditorApplication.playModeStateChanged+=state=>
        {
            if(state!=PlayModeStateChange.EnteredEditMode||!SessionState.GetBool("BossArena.Checks.Done",false))return;
            SessionState.SetBool("BossArena.Checks.Done",false);
            BossArenaBuilder.Verify();
            if(Application.isBatchMode)EditorApplication.Exit(SessionState.GetBool("BossArena.Checks.Passed",false)?0:1);
        };
        Application.logMessageReceived+=(message,trace,type)=>
        { if(SessionState.GetBool(Running,false)&&(type==LogType.Exception||type==LogType.Error)) exceptions++; };
    }

    public static void BuildAndRun() { BossArenaBuilder.Build(); Run(); }

    [MenuItem("LACRIMIS/Boss Arena/Run Play Mode Smoke Check")]
    public static void Run()
    {
        if(EditorApplication.isPlaying)throw new InvalidOperationException("Exit Play Mode before running checks.");
        if(UnityEngine.SceneManagement.SceneManager.GetActiveScene().isDirty)throw new InvalidOperationException("Save the scene before running checks.");
        EditorSceneManager.OpenScene(BossArenaBuilder.ScenePath);
        BossArenaBuilder.RefreshBuildEntry();
        stage=0;passed=bossDamaged=playerDamaged=false;exceptions=0;
        File.WriteAllText(Result,"Running automated Play Mode integration checks...\n");
        SessionState.SetBool(Running,true);
        EditorApplication.isPlaying=true;
    }

    static void Require(bool condition,string message)
    {
        if(!condition)throw new Exception(message);
        File.AppendAllText(Result,"PASS: "+message+"\n");
    }

    static void Tick()
    {
        if(!SessionState.GetBool(Running,false))return;
        try
        {
            if(!EditorApplication.isPlaying)
            {
                if(stage!=6)return;
                SessionState.SetBool(Running,false);
                BossArenaBuilder.Verify();
                if(Application.isBatchMode)EditorApplication.Exit(passed?0:1);
                return;
            }
            if(Time.time<.8f)return;
            switch(stage)
            {
                case 0:
                    boss=Object.FindFirstObjectByType<BossAI>();
                    player=Object.FindFirstObjectByType<PlayerMovement>();
                    encounter=Object.FindFirstObjectByType<BossArenaEncounter>();
                    playerHealth=player.GetComponent<PlayerHealth>();
                    Require(encounter.State==BossArenaEncounter.EncounterState.Waiting&&!boss.IsAwake,"Safe entry leaves boss dormant");
                    Require(!GameObject.Find("Entrance Seal | closed during combat"),"Entrance starts open");
                    Require(Physics.Raycast(player.transform.position+Vector3.up*2,Vector3.down,6,1<<6),"Player has solid floor below spawn");
                    Require(Physics.Raycast(boss.transform.position+Vector3.up*3,Vector3.down,8,1<<6),"Boss has solid floor below spawn");
                    boss.GetComponent<BossHealth>().Damaged+=_=>bossDamaged=true;
                    playerHealth.Damaged+=_=>playerDamaged=true;
                    MovePlayer(new Vector3(0,player.transform.position.y,-17));
                    bossStart=boss.transform.position;
                    until=Time.time+3;stage=1;break;
                case 1:
                    if(Time.time<until)return;
                    Require(boss.IsAwake&&encounter.State==BossArenaEncounter.EncounterState.Fighting,"Existing boss sight and territory checks begin encounter");
                    Require(GameObject.Find("Entrance Seal | closed during combat")!=null,"Entrance seal closes in combat");
                    Require(FoodItem.Active.Count>0,"Existing food spawner creates reachable food after activation");
                    Require(Vector3.Distance(bossStart,boss.transform.position)>.5f,"Existing boss moves toward encounter targets");
                    MovePlayer(boss.transform.position+boss.transform.forward*1.7f);
                    until=Time.time+8;stage=2;break;
                case 2:
                    if(!playerDamaged&&Time.time<until)return;
                    Require(playerDamaged,"Existing boss attack damages the player");
                    playerHealth.Heal(100);
                    MovePlayer(boss.transform.position+boss.transform.forward*1.7f);
                    player.transform.rotation=Quaternion.LookRotation(boss.transform.position-player.transform.position);
                    var combat=player.GetComponent<PlayerCombat>();
                    typeof(PlayerCombat).GetMethod("StartAttack",BindingFlags.NonPublic|BindingFlags.Instance)
                        .Invoke(combat,new object[]{HitstopManager.ImpactKind.Normal});
                    until=Time.time+2;stage=3;break;
                case 3:
                    if(!bossDamaged&&Time.time<until)return;
                    Require(bossDamaged,"Existing player sword swing and hit detection damage the boss");
                    boss.GetComponent<BossHealth>().TakeDamage(10000);
                    until=Time.time+1;stage=4;break;
                case 4:
                    if(Time.time<until)return;
                    Require(boss.IsDefeated&&encounter.State==BossArenaEncounter.EncounterState.Completed,"Boss death completes encounter");
                    Require(!GameObject.Find("Entrance Seal | closed during combat"),"Victory reopens entrance");
                    Require(Object.FindFirstObjectByType<FoodSpawner>()==null,"Victory stops food spawning");
                    Require(exceptions==0,"No runtime errors or exceptions during integration check");
                    File.AppendAllText(Result,"Automated integration check passed. Manual camera orbit, dodge timing and full fight balance remain untested.\n");
                    passed=true;Finish();break;
            }
        }
        catch(Exception e)
        {
            File.AppendAllText(Result,"FAIL: "+e+"\n");
            passed=false;Finish();
        }
    }

    static void Finish()
    {
        stage=6;
        SessionState.SetBool(Running,false);
        SessionState.SetBool("BossArena.Checks.Done",true);
        SessionState.SetBool("BossArena.Checks.Passed",passed);
        EditorApplication.isPlaying=false;
    }

    static void MovePlayer(Vector3 p)
    {
        var c=player.GetComponent<CharacterController>();
        float feetOffset=player.transform.position.y-c.bounds.min.y;
        c.enabled=false;p.y=feetOffset+.02f;player.transform.position=p;c.enabled=true;
        Physics.SyncTransforms();
    }
}
