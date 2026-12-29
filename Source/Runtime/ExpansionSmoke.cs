using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.AI;

public sealed class ExpansionSmoke : MonoBehaviour
{
    [Serializable] public class Crossing { public string name;public Vector3 from,to,water; }
    [Serializable] public class Report { public bool passed,captured,towerProjectile,towerDamage,effectsClean;public string error;
        public int combinations,heroAttacks,skinEffects,riverPasses,checks,offNavFrames,overlapFrames,badVisualFrames,expectedImages;
        public List<string> images=new List<string>(); }
    public CombatDemo combat;public Crossing[] crossings;
    public int expectedCombinations=112,expectedHeroes=7,expectedSkins=22;
    Report report;string output;bool running,finished;
    MapLoadoutSelection selection { get { return combat.selection; } }
    void Start() {
        var args=Environment.GetCommandLineArgs();bool capture=Array.IndexOf(args,"-expansionUiCapture")>=0;
        if(!capture && Array.IndexOf(args,"-expansionSmoke")<0) { enabled=false;return; }
        output=args[Array.IndexOf(args,"-smokeOutput")+1];report=new Report();
        if(capture) StartCoroutine(CaptureInterface());else StartCoroutine(Run());
    }
    void Update() {
        if(!running || !combat.RoundActive || !combat.Player.Alive) return;
        NavMeshHit hit;if(!NavMesh.SamplePosition(combat.demo.pawn.position,out hit,.6f,NavMesh.AllAreas)) report.offNavFrames++;
        if(Physics.CheckCapsule(combat.demo.pawn.position+Vector3.up*.8f,combat.demo.pawn.position+Vector3.up*1.8f,.3f,~0,QueryTriggerInteraction.Ignore)) report.overlapFrames++;
        if(selection.PlayerVisual.transform.localPosition.magnitude>.5f) report.badVisualFrames++;
    }
    bool Check(bool value,string message) { report.checks++;if(!value) { report.error=message;Finish(false); }return value; }
    IEnumerator Until(Func<bool> test,float timeout,string message) {
        float end=Time.realtimeSinceStartup+timeout;while(!test() && !finished) { if(Time.realtimeSinceStartup>end) { Check(false,message);yield break; }yield return null; }
    }
    bool Near(CombatUnit target) {
        foreach(var direction in new[]{Vector3.left,Vector3.right,Vector3.forward,Vector3.back}) {
            NavMeshHit hit;var point=target.transform.position+direction*(combat.Player.range+target.targetCollider.radius-.6f);
            if(!NavMesh.SamplePosition(point,out hit,1,NavMesh.AllAreas) || !combat.demo.agent.Warp(hit.position)) continue;
            combat.CancelAttack();Physics.SyncTransforms();if(combat.InRange(combat.Player,target)) return true;
        }
        return false;
    }
    IEnumerator Run() {
        yield return null;running=true;
        for(int i=0;i<selection.loadouts.Length;i++) {
            selection.OpenMenu();selection.Select(i);
            if(!Check(selection.EnterMap(),"Expanded entry rejected: "+i)) yield break;yield return new WaitForSeconds(.1f);
            var row=selection.Selected;
            if(!Check(combat.Player.label==row.heroName && combat.Player.health==row.health && combat.Player.damage==row.damage && combat.Player.range==row.range &&
                combat.Player.shotSpeed==row.projectileSpeed && combat.structures.Units.Count==32 && FindObjectsOfType<CombatUnit>().Length==33,"Expanded stats/state mismatch: "+i)) yield break;
            if(!Check(combat.Player.animationPlayer.GetClip("attack1_1")!=null && combat.Player.animationPlayer.GetClip("death")!=null &&
                combat.demo.pawn.Cast<Transform>().Count(t=>t.gameObject.activeSelf)==1,"Expanded visual/animation mismatch: "+i)) yield break;
            string json=selection.SelectionJson();if(!Check(selection.RestoreJson(json) && selection.SelectedIndex==i,"Selection persistence mismatch: "+i)) yield break;
            report.combinations++;
        }
        foreach(var skin in selection.loadouts.GroupBy(r=>r.skinId)) {
            int index=Array.FindIndex(selection.loadouts,r=>r==skin.First());selection.OpenMenu();selection.Select(index);selection.EnterMap();yield return new WaitForSeconds(.2f);
            int spawned=combat.effects.Spawned;
            if(!Check(combat.ShowEffect() && combat.effects.Spawned>spawned && combat.effects.ActiveCount>0,"Skin effect did not play: "+skin.Key)) yield break;
            report.skinEffects++;selection.OpenMenu();yield return null;
            if(!Check(combat.effects.ActiveCount==0,"Effect remained after menu: "+skin.Key)) yield break;
        }
        foreach(var hero in selection.loadouts.GroupBy(r=>r.heroId)) {
            int index=Array.FindIndex(selection.loadouts,r=>r==hero.First());selection.Select(index);selection.EnterMap();yield return new WaitForSeconds(.3f);
            var tower=combat.structures.Find("1008");if(!Check(Near(tower),"Hero cannot reach tower: "+hero.Key)) yield break;
            float hp=tower.health;int shots=combat.effects.TowerProjectiles,impacts=combat.effects.Impacts;combat.Attack(tower);
            yield return Until(()=>tower.health<hp && combat.Player.health<combat.Player.maxHealth,7,"Hero/tower exchange failed: "+hero.Key);if(finished) yield break;
            if(!Check(combat.effects.TowerProjectiles>shots && combat.effects.Impacts>impacts,"Native projectile/impact absent: "+hero.Key)) yield break;
            report.heroAttacks++;report.towerProjectile=report.towerDamage=true;
            combat.ResetRound();yield return new WaitForSeconds(.3f);float speed=combat.demo.agent.speed,acceleration=combat.demo.agent.acceleration;
            // Keep skill stat ticks from replacing this navigation-only fixture speed.
            var navSkills=combat.Player.actor.Skills;bool skillTicks=navSkills!=null && navSkills.enabled;
            if(navSkills!=null) navSkills.enabled=false;
            combat.demo.agent.speed=40;combat.demo.agent.acceleration=180;
            foreach(var unit in combat.structures.Units) unit.nextAttackAt=Time.time+60;
            foreach(var crossing in crossings) foreach(bool reverse in new[]{false,true}) {
                Vector3 from=reverse ? crossing.to : crossing.from,to=reverse ? crossing.from : crossing.to;combat.demo.agent.Warp(from);combat.CancelAttack();
                bool waterVisited=false;float travelled=0;Vector3 previous=from;
                if(!Check(combat.Move(to),"River command rejected: "+hero.Key+"/"+crossing.name)) yield break;
                float end=Time.realtimeSinceStartup+8;
                while(Vector3.Distance(combat.demo.pawn.position,to)>.6f && Time.realtimeSinceStartup<end) {
                    waterVisited|=Vector3.Distance(combat.demo.pawn.position,crossing.water)<1.6f;
                    travelled+=Vector3.Distance(previous,combat.demo.pawn.position);previous=combat.demo.pawn.position;yield return null;
                }
                if(!Check(waterVisited && travelled<Vector3.Distance(from,to)*1.25f && Vector3.Distance(combat.demo.pawn.position,to)<.6f,"River was bypassed or blocked: "+hero.Key+"/"+crossing.name)) yield break;
                report.riverPasses++;
            }
            combat.demo.agent.speed=speed;combat.demo.agent.acceleration=acceleration;
            if(navSkills!=null) navSkills.enabled=skillTicks;
            selection.OpenMenu();yield return null;
        }
        report.effectsClean=combat.effects.ActiveCount==0 && combat.ProjectileCount==0 && FindObjectsOfType<CombatUnit>().Count(u=>!u.player)==0;
        Finish(report.combinations==expectedCombinations && report.heroAttacks==expectedHeroes && report.skinEffects==expectedSkins && report.riverPasses==expectedHeroes*4 && report.effectsClean &&
            report.offNavFrames==0 && report.overlapFrames==0 && report.badVisualFrames==0);
    }
    IEnumerator CaptureInterface() {
        yield return null;report.expectedImages=13;
        foreach(var hero in selection.loadouts.GroupBy(r=>r.heroId)) {
            selection.OpenMenu();selection.Select(Array.FindIndex(selection.loadouts,r=>r==hero.Last()));yield return new WaitForSeconds(.3f);
            yield return Capture("menu_"+hero.Key+".png");
        }
        selection.Select(0);selection.EnterMap();yield return new WaitForSeconds(.4f);
        var tower=combat.structures.Find("1008");if(!Check(Near(tower),"Tower capture position unavailable")) yield break;
        selection.rig.Snap();int shots=combat.effects.TowerProjectiles;
        yield return Until(()=>combat.effects.TowerProjectiles>shots && combat.ProjectileCount>0,6,"Tower capture projectile absent");if(finished) yield break;
        yield return new WaitForSeconds(.65f);yield return Capture("tower_projectile.png");
        float hp=combat.Player.health;yield return Until(()=>combat.Player.health<hp,4,"Tower capture impact absent");if(finished) yield break;
        yield return new WaitForSeconds(.12f);yield return Capture("tower_impact.png");
        combat.ResetRound();yield return new WaitForSeconds(.3f);
        foreach(var crossing in crossings) {
            combat.demo.agent.Warp(crossing.from);combat.CancelAttack();combat.Move(crossing.to);
            yield return Until(()=>Vector3.Distance(combat.demo.pawn.position,crossing.water)<1.4f,8,"River screenshot did not cross water");if(finished) yield break;
            selection.rig.Snap();yield return Capture(crossing.name.Contains("Upper") ? "river_upper.png" : "river_lower.png");combat.CancelAttack();
        }
        selection.OpenMenu();selection.Select(Array.FindLastIndex(selection.loadouts,r=>r.heroId=="206"));selection.EnterMap();yield return new WaitForSeconds(.3f);
        tower=combat.structures.Find("1008");Near(tower);combat.Attack(tower);selection.rig.Snap();yield return new WaitForSeconds(.3f);yield return Capture("monkey_attack.png");
        combat.demo.agent.Warp(combat.demo.landmarks[1]);combat.CancelAttack();combat.ShowEffect();selection.rig.Snap();yield return new WaitForSeconds(.25f);yield return Capture("monkey_effect.png");
        report.captured=report.images.Count==report.expectedImages;Finish(report.captured);
    }
    IEnumerator Capture(string name) {
        yield return new WaitForEndOfFrame();var rt=selection.InterfaceCapture;RenderTexture.active=rt;
        var texture=new Texture2D(rt.width,rt.height,TextureFormat.RGB24,false);texture.ReadPixels(new Rect(0,0,rt.width,rt.height),0,0);texture.Apply();RenderTexture.active=null;
        string path=Path.Combine(Path.GetDirectoryName(output),name);File.WriteAllBytes(path,texture.EncodeToPNG());Destroy(texture);report.images.Add(path);
    }
    void Finish(bool passed) { if(finished) return;finished=true;running=false;report.passed=passed;File.WriteAllText(output,JsonUtility.ToJson(report,true));Application.Quit(passed ? 0 : 2); }
}
