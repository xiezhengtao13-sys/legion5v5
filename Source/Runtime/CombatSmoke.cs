using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.AI;

public sealed class CombatSmoke : MonoBehaviour
{
    public CombatDemo combat;
    [Serializable] public class Row {
        public string skinId,weaponId; public bool passed,friendlyRejected,picking,chased,damageExact,retaliation,cancelled,roundCleaned,deathChecked,deathPassed;
        public int attackAnimatedNodes,bodyVertices,activeVisuals; public float travelled; public string image;
        public float attackDistance;
        public bool deathMovementRejected,deathAttackRejected,deathStopped,deathColliderDisabled,deathAnimation;
        public bool reviveAtSpawn,reviveFullHealth,reviveColliderEnabled,deathCounts;
        public bool enemyRevived,resetRound;
    }
    [Serializable] public class Report {
        public bool passed; public string error; public int checks,offNavigationFrames,overlapFrames,badVisualFrames,deathChecks;
        public List<Row> results=new List<Row>();
    }
    [Serializable] public class InterfaceResult { public bool captured; public int width,height; public string image; public float playerHealth,enemyHealth; public int enemies,projectiles; }
    Report report; bool finished,running; string output;
    void Start()
    {
        var args=Environment.GetCommandLineArgs(); bool capture=Array.IndexOf(args,"-combatUiCapture")>=0;
        if(!capture && Array.IndexOf(args,"-combatSmoke")<0) { enabled=false; return; }
        int key=Array.IndexOf(args,"-smokeOutput"); output=key>=0 ? args[key+1] : Path.Combine(Application.persistentDataPath,"combat_smoke.json");
        report=new Report(); if(capture) StartCoroutine(CaptureInterface()); else StartCoroutine(Run());
    }
    void Update()
    {
        if(!running || !combat.RoundActive) return;
        NavMeshHit hit; var position=combat.demo.pawn.position;
        if(!NavMesh.SamplePosition(position,out hit,.5f,NavMesh.AllAreas)) report.offNavigationFrames++;
        if(Physics.CheckCapsule(position+Vector3.up*.8f,position+Vector3.up*1.8f,.35f,~0,QueryTriggerInteraction.Ignore)) report.overlapFrames++;
        if(combat.selection.PlayerVisual.transform.localPosition.magnitude>.5f) report.badVisualFrames++;
    }
    bool Check(bool value,string message)
    {
        report.checks++; if(!value) { report.error=message; Finish(); } return value;
    }
    IEnumerator Until(Func<bool> condition,float seconds,string message)
    {
        float end=Time.realtimeSinceStartup+seconds;
        while(!condition() && !finished) { if(Time.realtimeSinceStartup>=end) { Check(false,message); yield break; } yield return null; }
    }
    IEnumerator Run()
    {
        yield return null; var selection=combat.selection; running=true;
        for(int index=0;index<selection.loadouts.Length;index++) {
            selection.OpenMenu(); selection.Select(index);
            if(!Check(selection.EnterMap(),"Failed to enter combat")) yield break;
            yield return new WaitForSeconds(.15f);
            var row=new Row { skinId=selection.Selected.skinId,weaponId=selection.Selected.weaponId }; report.results.Add(row);
            row.activeVisuals=combat.demo.pawn.Cast<Transform>().Count(t=>t.gameObject.activeInHierarchy);
            row.bodyVertices=selection.PlayerVisual.GetComponentInChildren<SkinnedMeshRenderer>().sharedMesh.vertexCount;
            if(!Check(row.activeVisuals==1 && combat.Enemies.Count==3 && UnityEngine.Object.FindObjectsOfType<CombatUnit>().Length==5,"Duplicate or missing actors")) yield break;
            row.friendlyRejected=!combat.Attack(combat.Ally) && !combat.Ally.ReceiveDamage(combat.Player,51) && !combat.Player.ReceiveDamage(combat.Ally,51);
            if(!Check(row.friendlyRejected && combat.Ally.health==combat.rules.enemyHealth,"Friendly damage was accepted")) yield break;
            Physics.SyncTransforms(); var target=combat.Enemies[0];
            row.picking=combat.Pick(combat.demo.view.WorldToScreenPoint(target.transform.position+Vector3.up))==target;
            if(!Check(row.picking,"World picking selected the wrong actor")) yield break;
            var start=combat.Player.transform.position;
            if(!Check(!combat.InRange(combat.Player,target) && combat.Attack(target),"Attack command or initial distance failed")) yield break;
            yield return new WaitForSeconds(.1f);
            if(!Check(target.health==target.maxHealth && combat.Player.shots==0,"Out-of-range attack dealt instant damage")) yield break;
            yield return Until(()=>!target.Alive,12,"Ranged attack did not kill practice target"); if(finished) yield break;
            row.travelled=Vector3.Distance(start,combat.Player.transform.position); row.chased=row.travelled>1;
            row.attackDistance=Vector3.Distance(target.transform.position,combat.Player.transform.position);
            row.damageExact=target.hitsReceived==3 && combat.Kills==1;
            row.retaliation=combat.Player.hitsReceived>0 && combat.Player.health<combat.Player.maxHealth;
            if(!Check(row.chased && row.attackDistance>3 && row.attackDistance<=combat.rules.attackRange+.1f && row.damageExact && row.retaliation && target.animationPlayer.IsPlaying("death"),"Chase, firing distance, damage, retaliation or death animation failed")) yield break;

            target=combat.Enemies[1]; float hp=target.health; int shots=combat.Player.shots;
            combat.Attack(target); yield return Until(()=>combat.Player.WindingUp,8,"Second attack did not wind up"); if(finished) yield break;
            var bones=selection.PlayerVisual.GetComponentsInChildren<Transform>(); var rotations=bones.Select(t=>t.localRotation).ToArray();
            yield return new WaitForSeconds(.12f);
            row.attackAnimatedNodes=bones.Where((t,i)=>Quaternion.Angle(rotations[i],t.localRotation)>.2f).Count();
            if(index==0 || index==4) {
                row.image=Path.Combine(Path.GetDirectoryName(output),"combat_skin"+row.skinId+".png"); Capture(combat.demo.view,row.image);
            }
            combat.CancelAttack(); yield return new WaitForSeconds(1.1f);
            row.cancelled=target.health==hp && combat.Player.shots==shots && combat.AttackTarget==null;
            if(!Check(row.cancelled && row.attackAnimatedNodes>3,"Stop failed to cancel windup, or attack bones did not animate")) yield break;
            var defeated=combat.Enemies[0];
            yield return Until(()=>defeated.Alive,4,"Practice enemy did not revive"); if(finished) yield break;
            row.enemyRevived=defeated.health==defeated.maxHealth && defeated.targetCollider.enabled && !defeated.aggro &&
                Vector3.Distance(defeated.transform.position,defeated.spawn)<.05f && combat.Kills==1;
            if(!Check(row.enemyRevived,"Enemy revival left health, targeting or position incorrect")) yield break;

            shots=combat.Player.shots; combat.Attack(target);
            yield return Until(()=>combat.Player.shots>shots && combat.ProjectileCount>0,5,"No in-flight projectile for cleanup test"); if(finished) yield break;
            selection.OpenMenu(); yield return null;
            bool cleaned=!combat.RoundActive && combat.ProjectileCount==0 && UnityEngine.Object.FindObjectsOfType<CombatUnit>().Count(u=>!u.player)==0;
            selection.EnterMap(); yield return new WaitForSeconds(.9f);
            row.roundCleaned=cleaned && combat.Player.health==combat.Player.maxHealth && combat.Enemies.All(e=>e.health==e.maxHealth) && combat.Kills==0;
            if(!Check(row.roundCleaned,"Old round left damage, projectiles, actors or counters")) yield break;
            combat.Player.ReceiveDamage(combat.Enemies[0],35); combat.Attack(combat.Enemies[0]); combat.ResetRound(); yield return null;
            row.resetRound=combat.Player.health==combat.Player.maxHealth && combat.Enemies.All(e=>e.health==e.maxHealth) &&
                combat.Kills==0 && combat.PlayerDeaths==0 && combat.ProjectileCount==0 && combat.AttackTarget==null &&
                combat.demo.agent.isStopped && Vector3.Distance(combat.demo.pawn.position,combat.demo.spawn)<.1f &&
                UnityEngine.Object.FindObjectsOfType<CombatUnit>().Length==5;
            if(!Check(row.resetRound,"Practice reset failed: health="+combat.Player.health+", kills="+combat.Kills+", deaths="+combat.PlayerDeaths+
                ", projectiles="+combat.ProjectileCount+", target="+(combat.AttackTarget!=null)+", stopped="+combat.demo.agent.isStopped+
                ", spawnDistance="+Vector3.Distance(combat.demo.pawn.position,combat.demo.spawn)+", actors="+UnityEngine.Object.FindObjectsOfType<CombatUnit>().Length)) yield break;
            if(index==0 || index==4) {
                row.deathChecked=true; report.deathChecks++; target=combat.Enemies[2];
                if(!Check(PlaceNear(target),"No reachable nearby position for retaliation")) yield break;
                combat.CancelAttack(); target.damage=combat.Player.maxHealth; target.aggro=true; target.nextAttackAt=Time.time;
                yield return Until(()=>!combat.Player.Alive,5,"Enemy projectile did not kill the player"); if(finished) yield break;
                row.deathMovementRejected=!combat.Move(combat.demo.landmarks[0]); row.deathAttackRejected=!combat.Attack(target);
                row.deathStopped=combat.demo.agent.isStopped; row.deathColliderDisabled=!combat.Player.targetCollider.enabled;
                row.deathAnimation=combat.Player.animationPlayer.IsPlaying("death");
                yield return Until(()=>combat.Player.Alive,combat.rules.playerRespawn+1,"Player did not revive"); if(finished) yield break;
                row.reviveFullHealth=combat.Player.health==combat.Player.maxHealth; row.reviveAtSpawn=Vector3.Distance(combat.demo.pawn.position,combat.demo.spawn)<.1f;
                row.reviveColliderEnabled=combat.Player.targetCollider.enabled; row.deathCounts=combat.PlayerDeaths==1 && combat.Revivals==1;
                row.deathPassed=row.deathMovementRejected && row.deathAttackRejected && row.deathStopped && row.deathColliderDisabled && row.deathAnimation &&
                    row.reviveFullHealth && row.reviveAtSpawn && row.reviveColliderEnabled && row.deathCounts;
                if(!Check(row.deathPassed,"Death controls, animation, revival position or health failed")) yield break;
            }
            row.passed=row.activeVisuals==1 && row.friendlyRejected && row.picking && row.chased && row.damageExact && row.retaliation && row.cancelled && row.enemyRevived && row.roundCleaned && row.resetRound && (!row.deathChecked || row.deathPassed);
        }
        selection.OpenMenu(); yield return null;
        report.passed=report.results.Count==8 && report.results.All(r=>r.passed) && report.deathChecks==2 && report.offNavigationFrames==0 && report.overlapFrames==0 && report.badVisualFrames==0;
        Finish();
    }
    bool PlaceNear(CombatUnit target)
    {
        foreach(var offset in new[]{Vector3.left*3,Vector3.right*3,Vector3.forward*3,Vector3.back*3}) {
            NavMeshHit hit;
            if(!NavMesh.SamplePosition(target.transform.position+offset,out hit,1,NavMesh.AllAreas)) continue;
            if(!combat.demo.agent.Warp(hit.position)) continue; Physics.SyncTransforms();
            if(combat.InRange(target,combat.Player)) return true;
        }
        return false;
    }
    IEnumerator CaptureInterface()
    {
        yield return null; combat.selection.Select(4); combat.selection.EnterMap();
        PlaceNear(combat.Enemies[0]); combat.selection.rig.Snap(); combat.Attack(combat.Enemies[0]);
        float deadline=Time.realtimeSinceStartup+6;
        while((combat.Enemies[0].shots==0 || combat.ProjectileCount==0) && Time.realtimeSinceStartup<deadline) yield return null;
        yield return new WaitForSeconds(.12f); yield return new WaitForEndOfFrame();
        var rt=combat.selection.InterfaceCapture; RenderTexture.active=rt;
        var texture=new Texture2D(rt.width,rt.height,TextureFormat.RGB24,false); texture.ReadPixels(new Rect(0,0,rt.width,rt.height),0,0); texture.Apply(); RenderTexture.active=null;
        var result=new InterfaceResult { captured=combat.ProjectileCount>0 && combat.Enemies[0].health<combat.Enemies[0].maxHealth,
            width=texture.width,height=texture.height,image=Path.ChangeExtension(output,".png"),playerHealth=combat.Player.health,
            enemyHealth=combat.Enemies[0].health,enemies=combat.Enemies.Count,projectiles=combat.ProjectileCount };
        File.WriteAllBytes(result.image,texture.EncodeToPNG()); Destroy(texture); File.WriteAllText(output,JsonUtility.ToJson(result,true)); Application.Quit();
    }
    static void Capture(Camera camera,string path)
    {
        var before=camera.targetTexture; var active=RenderTexture.active; var rt=new RenderTexture(1280,720,24);
        camera.targetTexture=rt; camera.Render(); RenderTexture.active=rt;
        var image=new Texture2D(1280,720,TextureFormat.RGB24,false); image.ReadPixels(new Rect(0,0,1280,720),0,0); image.Apply();
        File.WriteAllBytes(path,image.EncodeToPNG()); camera.targetTexture=before; RenderTexture.active=active; rt.Release(); Destroy(rt); Destroy(image);
    }
    void Finish()
    {
        if(finished) return; finished=true; running=false;
        File.WriteAllText(output,JsonUtility.ToJson(report,true)); Application.Quit(report.passed ? 0 : 2);
    }
}
