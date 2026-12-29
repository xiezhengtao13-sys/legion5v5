using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.AI;

public sealed class StructuresSmoke : MonoBehaviour
{
    public BattleStructures structures;
    [Serializable] public class Report {
        public bool passed,friendlyRejected,protectedRejected,towerAttack,fountainHeal,outsideNoHeal,fountainDefence,towerPriority;
        public bool waveSpawn,laneMovement,naturalLaneCombat,capPassed,towerDestroyed,footprintReleased,unlockChain,barracksStop,barracksRevive;
        public bool victoryOnce,freezeAfterEnd,defeatOnce,restartClean,menuClean;
        public int combinations,checks,offNavFrames,overlapFrames,badVisualFrames,spawned;
        public int walkingLegs; public float walkedDistance; public bool overviewFits;
        public string error; public List<string> images=new List<string>();
    }
    [Serializable] public class CaptureReport { public bool captured; public List<string> images=new List<string>(); public int structures,towers,crystals,barracks,fountains; }
    Report report; bool finished,running; string output;
    CombatDemo combat { get { return structures.combat; } }
    void Start()
    {
        var args=Environment.GetCommandLineArgs(); bool capture=Array.IndexOf(args,"-structuresUiCapture")>=0;
        if(!capture && Array.IndexOf(args,"-structuresSmoke")<0) { enabled=false; return; }
        int key=Array.IndexOf(args,"-smokeOutput"); output=args[key+1]; report=new Report();
        if(capture) StartCoroutine(CaptureInterface()); else StartCoroutine(Run());
    }
    void Update()
    {
        if(!running || !combat.RoundActive) return;
        foreach(var unit in structures.Units.Where(u=>u.kind==CombatUnit.Kind.Minion && u.Alive).Concat(new[]{combat.Player})) {
            NavMeshHit hit; if(!NavMesh.SamplePosition(unit.transform.position,out hit,.6f,NavMesh.AllAreas)) report.offNavFrames++;
            if(Physics.CheckCapsule(unit.transform.position+Vector3.up*.8f,unit.transform.position+Vector3.up*1.8f,.3f,~0,QueryTriggerInteraction.Ignore)) report.overlapFrames++;
            if(unit.visual!=null && unit.visual.transform.localPosition.magnitude>.5f) report.badVisualFrames++;
        }
    }
    bool Check(bool value,string message) { report.checks++; if(!value) { report.error=message; Finish(); } return value; }
    IEnumerator Until(Func<bool> test,float seconds,string message) {
        float end=Time.realtimeSinceStartup+seconds;
        while(!test() && !finished) { if(Time.realtimeSinceStartup>=end) { Check(false,message); yield break; } yield return null; }
    }
    bool Near(CombatUnit target,float radius=6) {
        foreach(var offset in new[]{Vector3.left,Vector3.right,Vector3.forward,Vector3.back}) {
            NavMeshHit hit; if(!NavMesh.SamplePosition(target.transform.position+offset*radius,out hit,2,NavMesh.AllAreas)) continue;
            if(!combat.demo.agent.Warp(hit.position)) continue; combat.CancelAttack(); Physics.SyncTransforms();
            if(combat.InRange(combat.Player,target)) return true;
        }
        return false;
    }
    IEnumerator Run()
    {
        yield return null; running=true;
        for(int i=0;i<8;i++) {
            combat.selection.OpenMenu(); combat.selection.Select(i);
            if(!Check(combat.selection.EnterMap(),"Loadout entry failed")) yield break;
            yield return new WaitForSeconds(.35f);
            if(!Check(structures.Units.Count==32 && FindObjectsOfType<CombatUnit>().Length==33 && combat.Player.Alive && combat.demo.agent.isStopped,
                "Duplicate buildings, invalid spawn or navigation not stopped")) yield break;
            if(!Check(combat.demo.pawn.Cast<Transform>().Count(t=>t.gameObject.activeInHierarchy)==1,"Duplicate player visual")) yield break;
            if(!Check(structures.Units.Where(u=>u.kind!=CombatUnit.Kind.Fountain).All(u=>u.visual.GetComponentsInChildren<Renderer>().Any(r=>r.enabled)),"Missing native building art")) yield break;
            report.combinations++;
        }
        var outer=structures.Find("1008"); var inner=structures.Find("1005"); var crystal=structures.Find("1011");
        report.friendlyRejected=!structures.Find("8").ReceiveDamage(combat.Player,51) && !combat.Attack(structures.Find("8"));
        report.protectedRejected=!inner.ReceiveDamage(combat.Player,51) && !crystal.ReceiveDamage(combat.Player,51) && !combat.Attack(inner);
        if(!Check(report.friendlyRejected && report.protectedRejected,"Team or protection failed")) yield break;
        if(!Check(Near(outer),"No safe tower firing position")) yield break;
        combat.selection.rig.Snap(); Physics.SyncTransforms();
        if(!Check(combat.Pick(combat.demo.view.WorldToScreenPoint(outer.transform.position+Vector3.up*2))==outer,"Tower picking failed")) yield break;
        float before=outer.health; combat.Attack(outer);
        yield return Until(()=>outer.health<before && combat.Player.health<combat.Player.maxHealth,6,"Hero and tower did not exchange damage"); if(finished) yield break;
        report.towerAttack=outer.shots>0; combat.CancelAttack(); combat.ClearProjectiles();
        combat.demo.agent.Warp(combat.demo.spawn); combat.demo.Stop(); float hp=combat.Player.health;
        yield return new WaitForSeconds(.4f);
        report.fountainHeal=combat.Player.health>hp+20 && combat.Player.health<=combat.Player.maxHealth;
        combat.demo.agent.Warp(combat.demo.landmarks[1]); combat.demo.Stop(); hp=combat.Player.health;
        yield return new WaitForSeconds(.3f); report.outsideNoHeal=Mathf.Abs(combat.Player.health-hp)<.01f;
        if(!Check(report.towerAttack && report.fountainHeal && report.outsideNoHeal,"Tower damage or fountain healing region failed")) yield break;
        yield return Until(()=>structures.Waves>0,10,"No initial wave"); if(finished) yield break;
        var minions=structures.Units.Where(u=>u.kind==CombatUnit.Kind.Minion).ToArray();
        report.waveSpawn=minions.Length==18 && Enumerable.Range(0,6).All(n=>minions.Count(u=>u.team==n/3 && u.lane==n%3)==3);
        var starts=minions.Select(u=>u.transform.position).ToArray(); yield return new WaitForSeconds(1.2f);
        report.laneMovement=Enumerable.Range(0,6).All(n=>minions.Where(u=>u.team==n/3 && u.lane==n%3).Any(u=>Vector3.Distance(u.transform.position,starts[Array.IndexOf(minions,u)])>1));
        if(!Check(report.waveSpawn && report.laneMovement,"Six lane waves or movement failed")) yield break;
        // Observe real marching and melee on every lane before accelerated state fixtures.
        var fought=new bool[6]; var wounded=new bool[6];
        float naturalEnd=Time.realtimeSinceStartup+55;
        while(!Enumerable.Range(0,6).All(n=>fought[n] && wounded[n]) && Time.realtimeSinceStartup<naturalEnd) {
            foreach(var unit in structures.Units.Where(u=>u.kind==CombatUnit.Kind.Minion)) {
                int n=unit.team*3+unit.lane; fought[n]|=unit.shots>0; wounded[n]|=unit.hitsReceived>0;
            }
            yield return null;
        }
        report.naturalLaneCombat=Enumerable.Range(0,6).All(n=>fought[n] && wounded[n]);
        if(!Check(report.naturalLaneCombat,"Natural melee combat did not happen on all six lanes")) yield break;
        var helper=structures.Units.First(u=>u.Alive && u.kind==CombatUnit.Kind.Minion && u.team==0 && u.lane==1); var agent=helper.GetComponent<NavMeshAgent>();
        NavMeshHit spot; NavMesh.SamplePosition(outer.transform.position+Vector3.left*5,out spot,2,NavMesh.AllAreas);
        agent.Warp(spot.position); agent.speed=0; Near(outer,4); Physics.SyncTransforms();
        outer.pendingTarget=null; outer.nextAttackAt=Time.time;
        report.towerPriority=structures.AcquireDefenceTarget(outer)==helper;
        if(!Check(report.towerPriority,"Tower did not prefer a minion over hero")) yield break;
        outer.health=51; combat.Attack(outer);
        yield return Until(()=>!outer.Alive,4,"Tower not destroyed by hero projectile"); if(finished) yield break;
        report.towerDestroyed=!outer.visual.activeSelf && !outer.targetCollider.enabled && !outer.GetComponent<NavMeshObstacle>().enabled;
        combat.CancelAttack(); combat.ClearProjectiles();
        yield return Until(()=>NavMesh.SamplePosition(outer.transform.position,out spot,.3f,NavMesh.AllAreas),3,"Destroyed tower still carved navigation"); if(finished) yield break;
        report.footprintReleased=true; agent.speed=structures.rules.minionSpeed;
        structures.SpawnWave(); structures.SpawnWave(); structures.SpawnWave();
        report.capPassed=Enumerable.Range(0,6).All(n=>structures.Units.Count(u=>u.Alive && u.kind==CombatUnit.Kind.Minion && u.team==n/3 && u.lane==n%3)<=structures.rules.minionCapPerLane);
        var high=structures.Find("1002"); var barracks=structures.Find("1035");
        bool lockedHigh=!high.ReceiveDamage(combat.Player,10000), unlockedInner=!structures.IsProtected(inner);
        bool killedInner=inner.ReceiveDamage(combat.Player,10000),killedHigh=high.ReceiveDamage(combat.Player,10000),killedBarracks=barracks.ReceiveDamage(combat.Player,10000);
        report.unlockChain=lockedHigh && unlockedInner && killedInner && killedHigh && killedBarracks && !structures.IsProtected(structures.Find("1012")) && structures.IsProtected(crystal);
        if(!Check(report.towerDestroyed && report.footprintReleased && report.capPassed && report.unlockChain,"Destruction, navigation, unit cap or unlock chain failed")) yield break;
        var red=structures.Units.First(u=>u.Alive && u.kind==CombatUnit.Kind.Minion && u.team==1 && u.lane==1); red.ReceiveDamage(combat.Player,10000);
        yield return new WaitForSeconds(1.4f);
        int count=structures.Units.Count(u=>u.Alive && u.kind==CombatUnit.Kind.Minion && u.team==1 && u.lane==1);
        structures.SpawnWave(); report.barracksStop=structures.Units.Count(u=>u.Alive && u.kind==CombatUnit.Kind.Minion && u.team==1 && u.lane==1)==count;
        barracks.respawnAt=Time.time+.2f;
        yield return Until(()=>barracks.Alive,2,"Barracks did not rebuild"); if(finished) yield break;
        structures.SpawnWave(); report.barracksRevive=barracks.health==barracks.maxHealth && barracks.visual.activeSelf && barracks.GetComponent<NavMeshObstacle>().enabled &&
            structures.Units.Count(u=>u.Alive && u.kind==CombatUnit.Kind.Minion && u.team==1 && u.lane==1)>count;
        if(!Check(report.barracksStop && report.barracksRevive,"Barracks spawning or rebuild failed")) yield break;
        var fountain=structures.Find("1014");
        combat.demo.agent.Warp(combat.demo.spawn); combat.demo.Stop(); combat.Player.health=combat.Player.maxHealth;
        if(!Check(Near(fountain,4),"Enemy fountain landing failed")) yield break;
        hp=combat.Player.health; yield return Until(()=>combat.Player.health<hp,3,"Enemy fountain did not defend"); if(finished) yield break;
        report.fountainDefence=fountain.shots>0 && !fountain.ReceiveDamage(combat.Player,10000);
        yield return Until(()=>!combat.Player.Alive,4,"Fountain failed to kill intruder"); if(finished) yield break;
        yield return Until(()=>combat.Player.Alive,6,"Player failed to respawn at fountain"); if(finished) yield break;
        if(!Check(report.fountainDefence && Vector3.Distance(combat.demo.pawn.position,combat.demo.spawn)<.1f,"Fountain defence or player revival failed")) yield break;
        barracks.ReceiveDamage(combat.Player,10000); structures.Find("1012").ReceiveDamage(combat.Player,10000); structures.Find("1013").ReceiveDamage(combat.Player,10000);
        if(!Check(!structures.IsProtected(crystal) && Near(crystal),"Crystal did not unlock or cannot be reached")) yield break;
        crystal.health=51; combat.Attack(crystal);
        yield return Until(()=>structures.MatchEnded,5,"Crystal destruction did not end match"); if(finished) yield break;
        yield return null; report.victoryOnce=structures.Winner==0 && structures.ResultCount==1;
        hp=combat.Player.health; int spawned=structures.Spawned; structures.SpawnWave();
        report.freezeAfterEnd=!combat.Move(combat.demo.landmarks[1]) && !combat.Attack(structures.Find("1007")) &&
            !combat.Player.ReceiveDamage(fountain,100) && structures.Spawned==spawned && combat.ProjectileCount==0 && combat.Player.health==hp;
        combat.ResetRound(); yield return new WaitForSeconds(.35f);
        report.restartClean=!structures.MatchEnded && structures.ResultCount==0 && structures.Units.Count==32 && structures.Units.All(u=>u.Alive) && combat.Player.health==combat.Player.maxHealth && combat.ProjectileCount==0;
        if(Array.IndexOf(Environment.GetCommandLineArgs(),"-hdWalk")>=0) {
            var rig=combat.selection.rig;float zoom=rig.followZoom;rig.SetOverview(true);
            report.overviewFits=combat.demo.view.orthographicSize>70 && combat.demo.view.orthographicSize<160 &&
                rig.overviewPoints.All(p=> { var v=combat.demo.view.WorldToViewportPoint(p);return v.x>.01f && v.x<.99f && v.y>.01f && v.y<.99f && v.z>0; });
            rig.SetOverview(false);
            if(!Check(report.overviewFits && Mathf.Abs(rig.followZoom-zoom)<.001f,"HD overview fitting or follow zoom restoration failed")) yield break;
            float speed=combat.demo.agent.speed,acceleration=combat.demo.agent.acceleration;
            // This leg isolates navigation. Skill stat updates own agent speed now,
            // so suspend them while using the temporary accelerated fixture.
            var navSkills=combat.Player.actor.Skills;bool skillTicks=navSkills!=null && navSkills.enabled;
            if(navSkills!=null) navSkills.enabled=false;
            combat.demo.agent.speed=40;combat.demo.agent.acceleration=180;
            // Navigation fixture only: defer tower fire while traversing all lanes and bases.
            foreach(var unit in structures.Units) unit.nextAttackAt=Time.time+90;
            Vector3 previous=combat.demo.pawn.position;
            foreach(int landmark in combat.demo.smokeRoute) {
                if(!Check(combat.Move(combat.demo.landmarks[landmark]),"HD landmark command rejected")) yield break;
                float end=Time.realtimeSinceStartup+15;
                while(Vector3.Distance(combat.demo.pawn.position,combat.demo.landmarks[landmark])>.65f && Time.realtimeSinceStartup<end) {
                    report.walkedDistance+=Vector3.Distance(previous,combat.demo.pawn.position);previous=combat.demo.pawn.position;yield return null;
                }
                if(!Check(combat.Player.Alive && Vector3.Distance(combat.demo.pawn.position,combat.demo.landmarks[landmark])<=.65f,"HD landmark traversal failed")) yield break;
                report.walkingLegs++;
            }
            combat.demo.agent.speed=speed;combat.demo.agent.acceleration=acceleration;
            if(navSkills!=null) navSkills.enabled=skillTicks;
            combat.ResetRound();yield return new WaitForSeconds(.35f);
        }
        // Defeat uses enemy fountain as a fixture source; normal gameplay damage still comes from ranged/melee attacks.
        var enemy=structures.Find("1014"); foreach(string id in new[]{"8","5","2","35","12","13","11"}) structures.Find(id).ReceiveDamage(enemy,10000);
        report.defeatOnce=structures.MatchEnded && structures.Winner==1 && structures.ResultCount==1;
        combat.selection.OpenMenu(); yield return null;
        report.menuClean=!combat.RoundActive && FindObjectsOfType<CombatUnit>().Count(u=>!u.player)==0 && combat.ProjectileCount==0;
        if(!Check(report.victoryOnce && report.freezeAfterEnd && report.restartClean && report.defeatOnce && report.menuClean,"End, restart or menu cleanup failed")) yield break;
        report.spawned=spawned;
        report.passed=report.combinations==8 && report.offNavFrames==0 && report.overlapFrames==0 && report.badVisualFrames==0 && structures.PathFailures==0;
        Finish();
    }
    IEnumerator CaptureInterface()
    {
        yield return null; combat.selection.Select(4); combat.selection.EnterMap(); yield return new WaitForSeconds(.6f);
        var capture=new CaptureReport { structures=32,towers=22,crystals=2,barracks=6,fountains=2 };
        combat.selection.rig.Snap(); yield return Capture("structures_fountain.png",capture);
        combat.demo.agent.Warp(combat.demo.landmarks[1]); combat.demo.Stop(); combat.selection.rig.Snap();
        yield return new WaitForSeconds(25); yield return Capture("structures_mid.png",capture);
        combat.selection.rig.SetOverview(true); yield return Capture("structures_overview.png",capture); combat.selection.rig.SetOverview(false);
        foreach(string id in new[]{"1008","1005","1002","1035","1012","1013","1011"}) structures.Find(id).ReceiveDamage(combat.Player,10000);
        combat.ClearProjectiles(); yield return Capture("structures_victory.png",capture);
        capture.captured=capture.images.Count==4 && structures.MatchEnded && structures.Winner==0;
        File.WriteAllText(output,JsonUtility.ToJson(capture,true)); Application.Quit(capture.captured ? 0 : 2);
    }
    IEnumerator Capture(string name,CaptureReport capture)
    {
        yield return new WaitForEndOfFrame(); var rt=combat.selection.InterfaceCapture; RenderTexture.active=rt;
        var image=new Texture2D(rt.width,rt.height,TextureFormat.RGB24,false); image.ReadPixels(new Rect(0,0,rt.width,rt.height),0,0); image.Apply(); RenderTexture.active=null;
        string path=Path.Combine(Path.GetDirectoryName(output),name); File.WriteAllBytes(path,image.EncodeToPNG()); Destroy(image); capture.images.Add(path);
    }
    void Finish() { if(finished) return; finished=true; running=false; File.WriteAllText(output,JsonUtility.ToJson(report,true)); Application.Quit(report.passed ? 0 : 2); }
}
