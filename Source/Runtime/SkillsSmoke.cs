using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.AI;

public sealed class SkillsSmoke : MonoBehaviour
{
    [Serializable] public class Row { public string id,name;public float damage,manaSpent,cooldown;public int events;public bool passed; }
    [Serializable] public class Report { public bool passed,captured,movement,towerSustained,cleanup;public string error;
        public int loadouts,checks,towerShots,lateProjectileFrames;public float retargetBefore,retargetAfter,retargetMinimum;
        public List<Row> skills=new List<Row>();public List<string> images=new List<string>(); }
    public CombatDemo combat;
    Report report;string output;bool finished;
    MapLoadoutSelection selection { get { return combat.selection; } }
    HeroSkills skills { get { return combat.skills; } }
    Vector3 origin,direction;
    void Start() {
        var args=Environment.GetCommandLineArgs();bool capture=Array.IndexOf(args,"-skillsUiCapture")>=0;
        if(!capture && Array.IndexOf(args,"-skillsSmoke")<0) { enabled=false;return; }
        output=args[Array.IndexOf(args,"-smokeOutput")+1];report=new Report();
        if(capture) StartCoroutine(CaptureRun());else StartCoroutine(Run());
    }
    bool Check(bool value,string error) { report.checks++;if(!value) { report.error=error;Finish(false); }return value; }
    void Select(string hid) {
        selection.OpenMenu();selection.Select(Array.FindIndex(selection.loadouts,r=>r.heroId==hid));selection.EnterMap();
        combat.structures.rules.waveFirst=1000;combat.structures.rules.waveInterval=1000;
        foreach(var u in combat.structures.Units) u.nextAttackAt=Time.time+1000;
        var crossing=combat.GetComponent<ExpansionSmoke>().crossings[0];origin=crossing.from;direction=(crossing.to-crossing.from).normalized;
        combat.demo.agent.Warp(origin);combat.CancelAttack();combat.Player.transform.rotation=Quaternion.LookRotation(direction);
    }
    List<CombatUnit> Fixtures(int count=3) {
        var units=new List<CombatUnit>();
        for(int i=0;i<count;i++) {
            NavMeshHit hit;var point=origin+direction*(3+i*1.2f);
            if(!NavMesh.SamplePosition(point,out hit,.7f,NavMesh.AllAreas)) throw new Exception("Fixture outside river navigation");
            var u=combat.AddPracticeHero(selection.Selected.prefab,hit.position,"技能测试 "+(i+1));
            u.retaliates=false;u.GetComponent<NavMeshAgent>().enabled=false;u.health=u.maxHealth=5000;u.armor=u.magicResist=0;
            units.Add(u);
        }
        return units;
    }
    IEnumerator Run() {
        yield return null;
        combat.structures.rules.waveFirst=1000;
        for(int i=0;i<selection.loadouts.Length;i++) {
            selection.OpenMenu();selection.Select(i);selection.EnterMap();yield return null;
            if(!Check(selection.Selected.skills.Length==3 && selection.Selected.skills.All(s=>combat.Player.animationPlayer.GetClip(s.animation)!=null) && Mathf.Abs(skills.Mana-selection.Selected.mana)<.5f,"Skill loadout/clip/mana mismatch: "+i)) yield break;
            report.loadouts++;
        }
        foreach(string hid in new[]{"202","203","206","208","211","305","420"}) for(int slot=0;slot<3;slot++) {
            Select(hid);yield return null;var targets=Fixtures();var s=selection.Selected.skills[slot];
            float originalAp=combat.Player.actor.Loadout.ap;combat.Player.actor.Loadout.ap=100;
            var aim=targets[0].transform.position;float before=targets[0].health,mana=skills.Mana;int events=skills.DamageEvents;
            combat.Player.health=combat.Player.maxHealth-200;
            if(!Check(skills.Cast(slot,aim,targets[0]),"Cast rejected: "+s.id)) yield break;
            float spent=mana-skills.Mana;
            if(!Check(Mathf.Abs(spent-s.cost)<.01f && skills.Remaining(slot)>s.cooldown-.1f && !skills.Cast(slot,aim,targets[0]),"CD/cost/double cast mismatch: "+s.id)) yield break;
            if(s.mode=="spin") { combat.Move(origin+direction*.5f);if(!Check(skills.Spinning && combat.demo.agent.hasPath,"Spin did not permit movement")) yield break; }
            yield return new WaitForSeconds(s.mode=="drain" ? 6.4f : s.mode=="doom" ? 6.2f : s.mode=="spin" ? 4.4f : s.mode=="decoy" ? 1.8f : 1.6f);
            float damage=before-targets[0].health;float ad=combat.Player.damage;float expected=s.baseDamage+s.ad*ad+s.ap*100;
            if(s.mode=="drain") expected*=6;
            if(s.mode=="doom") expected*=5;
            if(s.mode=="spin") expected*=8;
            if(s.mode=="triple") expected*=3;
            if(s.mode=="double") expected=expected+s.secondDamage+s.secondAd*ad+s.secondAp*100;
            // Marks from the first strike make the second strike 15% stronger.
            if(s.mode=="double") expected=(s.baseDamage+s.ad*ad)+(s.secondDamage+s.secondAd*ad)*1.15f;
            if(hid=="305") expected+=5000*.05f;
            if(s.mode=="roll") expected=0;
            var row=new Row { id=s.id,name=s.name,damage=damage,manaSpent=spent,cooldown=s.cooldown,events=skills.DamageEvents-events,passed=Mathf.Abs(damage-expected)<.2f };
            report.skills.Add(row);
            if(!Check(row.passed,"Native L1 damage mismatch: "+s.id+" actual="+damage+" expected="+expected)) yield break;
            if(s.mode=="drain" && !Check(combat.Player.health>combat.Player.maxHealth-200,"Drain did not heal")) yield break;
            if(s.mode=="spin" && !Check(skills.SpinTicks==8 && !skills.Spinning,"Spin ticks/lifetime mismatch")) yield break;
            if(s.mode=="roll" && !Check(Vector3.Distance(combat.Player.transform.position,aim)<.8f && combat.demo.agent.speed>6,"Roll movement/buff missing")) yield break;
            if(s.mode=="bolt" && !Check(targets[1].health<5000 && targets[2].health==5000,"Bolt must stop after two targets")) yield break;
            if(s.mode=="decoy" && !Check(skills.Decoys.Count==0 && !combat.Player.Invisible && selection.PlayerVisual.GetComponentsInChildren<Renderer>().Any(r=>r.enabled),"Decoy visibility not restored")) yield break;
            combat.Player.actor.Loadout.ap=originalAp;selection.OpenMenu();yield return null;
            if(!Check(combat.effects.ActiveCount==0 && skills.MovingShots==0 && skills.Decoys.Count==0 && !skills.Busy && !skills.Channeling,"Skill objects leaked after menu: "+s.id)) yield break;
        }
        // Cancellation and invalid targets must not cause delayed damage or consume mana.
        Select("202");yield return null;var drainTarget=Fixtures(1)[0];float mp=skills.Mana;
        drainTarget.team=0;
        if(!Check(!skills.Cast(0,drainTarget.transform.position,drainTarget) && Mathf.Abs(mp-skills.Mana)<.01f,"Friendly target spent mana")) yield break;
        drainTarget.team=1;
        if(!Check(skills.Cast(1,drainTarget.transform.position,drainTarget),"Drain cancellation setup failed")) yield break;
        yield return new WaitForSeconds(1.1f);combat.Move(origin-direction*2);float hp=drainTarget.health;yield return new WaitForSeconds(1.2f);
        if(!Check(!skills.Channeling && drainTarget.health==hp,"Move did not cancel drain")) yield break;
        Select("208");yield return null;var cannonTarget=Fixtures(1)[0];
        skills.Cast(2,cannonTarget.transform.position);combat.Move(origin-direction*2);yield return new WaitForSeconds(1.4f);
        if(!Check(cannonTarget.health==5000 && !skills.Busy,"Move did not cancel cannon chant")) yield break;
        // Native control blocks attacks and expires; net transitions to a root.
        Select("420");yield return null;var netTarget=Fixtures(1)[0];skills.Cast(2,netTarget.transform.position);
        if(!Check(netTarget.AttackLocked && netTarget.MovementLocked,"Net stun not applied")) yield break;
        yield return new WaitForSeconds(.7f);if(!Check(!netTarget.AttackLocked && netTarget.MovementLocked,"Net root transition missing")) yield break;
        yield return new WaitForSeconds(1);if(!Check(!netTarget.MovementLocked,"Net control did not expire")) yield break;
        // An ordinary angled retarget must keep its current velocity, and an invalid click its path.
        Select("202");yield return null;combat.Move(origin+direction*20);yield return new WaitForSeconds(.7f);
        report.retargetBefore=combat.demo.agent.velocity.magnitude;
        var newDirection=Quaternion.Euler(0,20,0)*direction;combat.Move(combat.Player.transform.position+newDirection*12);
        report.retargetAfter=combat.demo.agent.velocity.magnitude;report.retargetMinimum=report.retargetAfter;
        for(int n=0;n<5;n++) { yield return null;report.retargetMinimum=Mathf.Min(report.retargetMinimum,combat.demo.agent.velocity.magnitude); }
        bool rejected=!combat.Move(new Vector3(300,0,300));bool retained=combat.demo.agent.hasPath;
        combat.CancelAttack();yield return null;
        report.movement=report.retargetBefore>4 && report.retargetAfter>=report.retargetBefore*.9f && report.retargetMinimum>3 && rejected && retained && combat.demo.agent.velocity.magnitude<.01f;
        if(!Check(report.movement,"Retarget momentum regression")) yield break;
        // Repeated slow homing shots: native head and trail must still exist late in flight.
        Select("202");yield return null;var tower=combat.structures.Find("1008");
        tower.nextAttackAt=0;tower.damage=.1f;tower.shotSpeed=1.5f;
        var point=combat.structures.Approach(tower,tower.transform.position+Vector3.left*7);combat.demo.agent.Warp(point);combat.CancelAttack();
        int shots=combat.effects.TowerProjectiles;float end=Time.time+65;
        var firstSeen=new Dictionary<GameObject,float>();
        while(Time.time<end) {
            foreach(var root in FindObjectsOfType<Transform>().Where(t=>t.name=="Effect_tower1").Select(t=>t.gameObject)) {
                if(!firstSeen.ContainsKey(root)) firstSeen[root]=Time.time;
                if(Time.time-firstSeen[root]>2.3f) {
                    bool visible=root.GetComponentsInChildren<MeshRenderer>().Count(r=>r.enabled && r.GetComponent<MeshFilter>().sharedMesh!=null)==2;
                    bool trail=root.GetComponentsInChildren<TrailRenderer>().Any(t=>t.enabled && t.positionCount>1);
                    if(!Check(visible && trail,"Native tower projectile vanished late in flight")) yield break;report.lateProjectileFrames++;
                }
            }
            yield return new WaitForSeconds(.1f);
        }
        report.towerShots=combat.effects.TowerProjectiles-shots;
        report.towerSustained=report.towerShots>25 && report.lateProjectileFrames>20 && combat.Player.hitsReceived>20;
        if(!Check(report.towerSustained,"Repeated tower attack test failed")) yield break;
        combat.ResetRound();yield return null;skills.TogglePractice();yield return null;
        if(!Check(combat.Enemies.Count==3,"Practice heroes did not spawn")) yield break;
        skills.TogglePractice();selection.OpenMenu();yield return null;
        report.cleanup=combat.Enemies.Count==0 && skills.Decoys.Count==0 && skills.MovingShots==0 && combat.ProjectileCount==0 && combat.effects.ActiveCount==0;
        Finish(report.cleanup && report.skills.Count==21 && report.skills.All(r=>r.passed));
    }
    IEnumerator CaptureRun() {
        yield return null;combat.structures.rules.waveFirst=1000;
        foreach(string hid in new[]{"202","203","206","208","211","305","420"}) {
            Select(hid);yield return null;var targets=Fixtures(1);foreach(var u in targets) u.maxHealth=u.health=1000;
            combat.selection.rig.Snap();
            int slot=hid=="202" ? 2 : hid=="206" || hid=="208" || hid=="305" || hid=="420" ? 2 : 0;
            skills.Cast(slot,targets[0].transform.position,targets[0]);yield return new WaitForSeconds(hid=="202" ? 2 : hid=="206" ? 1 : hid=="208" ? 1.04f : .35f);
            combat.selection.rig.Snap();yield return Capture("skill_"+hid+".png");
        }
        Select("202");yield return null;var tower=combat.structures.Find("1008");tower.nextAttackAt=0;
        combat.demo.agent.Warp(combat.structures.Approach(tower,tower.transform.position+Vector3.left*7));combat.CancelAttack();selection.rig.Snap();
        yield return new WaitForSeconds(1.25f);yield return Capture("native_tower.png");
        selection.OpenMenu();yield return new WaitForSeconds(.3f);yield return Capture("skills_menu.png");
        report.captured=report.images.Count==9;Finish(report.captured);
    }
    IEnumerator Capture(string name) {
        yield return new WaitForEndOfFrame();var rt=selection.InterfaceCapture;RenderTexture.active=rt;
        var texture=new Texture2D(rt.width,rt.height,TextureFormat.RGB24,false);texture.ReadPixels(new Rect(0,0,rt.width,rt.height),0,0);texture.Apply();RenderTexture.active=null;
        string path=Path.Combine(Path.GetDirectoryName(output),name);File.WriteAllBytes(path,texture.EncodeToPNG());Destroy(texture);report.images.Add(path);
    }
    void Finish(bool passed) { if(finished) return;finished=true;report.passed=passed;File.WriteAllText(output,JsonUtility.ToJson(report,true));Application.Quit(passed ? 0 : 1); }
}
