using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.AI;

public sealed class FrameworkSmoke : MonoBehaviour
{
    [Serializable] public class Report { public bool passed,captured;public string error;public int pairs,checks,deaths,revivals;public List<string> scenarios=new List<string>(),images=new List<string>(); }
    public CombatDemo combat;
    Report report;string output;bool done;Vector3 origin,direction;
    MapLoadoutSelection selection { get { return combat.selection; } }
    HeroActor A { get { return combat.Player.actor; } }
    HeroActor B;
    void Start() {
        var args=Environment.GetCommandLineArgs();bool capture=Array.IndexOf(args,"-frameworkUiCapture")>=0;
        if(!capture && Array.IndexOf(args,"-frameworkSmoke")<0) { enabled=false;return; }
        output=args[Array.IndexOf(args,"-smokeOutput")+1];report=new Report();combat.companion.Drive=false;
        if(capture) StartCoroutine(CaptureRun());else StartCoroutine(Run());
    }
    bool Check(bool ok,string message) { report.checks++;if(!ok) { report.error=message;Finish(false); }return ok; }
    void Select(string hero) {
        selection.OpenMenu();selection.Select(Array.FindIndex(selection.loadouts,l=>l.heroId==hero));combat.structures.rules.waveFirst=1000;selection.EnterMap();
        foreach(var unit in combat.structures.Units) unit.nextAttackAt=Time.time+1000;
        var river=combat.GetComponent<ExpansionSmoke>().crossings[0];origin=river.from;direction=(river.to-river.from).normalized;
        combat.demo.agent.Warp(origin);A.Stop();
    }
    Vector3 Point(Vector3 desired) { NavMeshHit hit;if(!NavMesh.SamplePosition(desired,out hit,.8f,NavMesh.AllAreas)) throw new Exception("Fixture outside navigation");return hit.position; }
    HeroActor Pair(int team=0) {
        var source=selection.loadouts.First(l=>l.heroId==A.Loadout.heroId && l.skinId!=A.Loadout.skinId && l.weaponId!=A.Loadout.weaponId);
        return B=combat.SpawnHero(source,team,Point(origin+Vector3.Cross(direction,Vector3.up)*1.8f),"独立 · "+source.heroName);
    }
    CombatUnit Target() {
        var u=combat.AddPracticeHero(A.Loadout.prefab,Point(origin+direction*3),"独立检查目标");u.retaliates=false;u.health=u.maxHealth=10000;u.armor=u.magicResist=0;u.canRespawn=false;return u;
    }
    IEnumerator Run() {
        yield return null;
        foreach(string hero in new[]{"202","203","206","208","211","305","420"}) {
            Select(hero);Pair();var target=Target();yield return null;
            if(!Check(A!=B && A.Skills!=B.Skills && A.Agent!=B.Agent && A.Unit.instanceId!=B.Unit.instanceId && A.Loadout.skinId!=B.Loadout.skinId && A.Loadout.weaponId!=B.Loadout.weaponId &&
                !ReferenceEquals(A.Loadout.skills[0],B.Loadout.skills[0]),"Actor/loadout/identity isolation failed: "+hero)) yield break;
            var source=selection.loadouts.First(l=>l.heroId==B.Loadout.heroId && l.skinId==B.Loadout.skinId && l.weaponId==B.Loadout.weaponId);
            float ap=A.Loadout.ap,sourceAp=source.ap;B.Loadout.ap+=17;
            if(!Check(A.Loadout.ap==ap && source.ap==sourceAp,"Runtime mutated shared AP: "+hero)) yield break;
            float cost=B.Loadout.skills[0].cost;B.Loadout.skills[0].cost+=9;
            if(!Check(A.Loadout.skills[0].cost==selection.Selected.skills[0].cost && source.skills[0].cost==cost,"Runtime mutated shared skill: "+hero)) yield break;
            B.Loadout.skills[0].cost=cost;
            float manaA=A.Skills.Mana,manaB=B.Skills.Mana;
            if(!Check(A.Cast(0,target.transform.position,target) && B.Skills.Remaining(0)==0 && Mathf.Abs(B.Skills.Mana-manaB)<.01f,"First cast changed second actor: "+hero)) yield break;
            float remaining=A.Skills.Remaining(0);
            if(!Check(B.Cast(0,target.transform.position,target) && Mathf.Abs(A.Skills.Remaining(0)-remaining)<.01f &&
                Mathf.Abs(A.Skills.Mana-(manaA-A.Loadout.skills[0].cost))<.01f && Mathf.Abs(B.Skills.Mana-(manaB-B.Loadout.skills[0].cost))<.01f,"Independent cast/cost/CD failed: "+hero)) yield break;
            yield return new WaitForSeconds(1.5f);
            if(!Check(A.Skills.DamageEvents>0 && B.Skills.DamageEvents>0,"Second actor skill did not hit: "+hero)) yield break;
            report.pairs++;selection.OpenMenu();yield return null;
            if(!Check(combat.Heroes.Count==0 && combat.World.Count==0 && combat.effects.ActiveCount==0,"Pair leaked after menu: "+hero)) yield break;
        }
        report.scenarios.Add("Seven same-hero pairs, distinct skin/weapon/config/commands and independent Q damage/mana/CD");
        Select("202");Pair();yield return null;
        if(!Check(A.MoveTo(Point(origin+direction*12)) && B.MoveTo(Point(origin+direction*10+Vector3.Cross(direction,Vector3.up)*1.8f)),"Independent move rejected")) yield break;
        yield return new WaitForSeconds(.65f);A.Stop();float distance=B.transform.position.z;
        yield return new WaitForSeconds(.1f);
        if(!Check(A.Agent.velocity.magnitude<.01f && B.Agent.velocity.magnitude>1 && Mathf.Abs(B.transform.position.z-distance)>.05f,"Stopping A stopped B")) yield break;
        report.scenarios.Add("Independent navigation and stop");
        Select("420");Pair(1);yield return null;
        A.MoveTo(Point(origin+direction*10));B.Cast(2,A.transform.position,A.Unit);
        yield return new WaitForSeconds(.7f);float mana=A.Skills.Mana;
        if(!Check(A.Unit.MovementLocked && !A.Unit.AttackLocked && A.Agent.velocity.magnitude<.01f && !A.MoveTo(origin) && !A.Recall() &&
            !A.Cast(1,B.transform.position) && Mathf.Abs(A.Skills.Mana-mana)<.01f && A.Cast(0,B.transform.position,B.Unit),"Root did not block movement/recall/roll while allowing stationary skill")) yield break;
        yield return new WaitForSeconds(.9f);
        if(!Check(!A.Unit.MovementLocked && A.MoveTo(Point(origin+direction*6)),"Root did not release navigation")) yield break;
        report.scenarios.Add("Native net control blocks movement/recall/dash and allows stationary casts after stun");
        Select("202");Pair();var drain=Target();yield return null;
        if(!Check(A.Cast(1,drain.transform.position,drain) && B.Cast(1,drain.transform.position,drain),"Dual drain setup")) yield break;
        A.Stop();yield return new WaitForSeconds(1.2f);
        if(!Check(!A.Skills.Channeling && A.Skills.DamageEvents==0 && B.Skills.Channeling && B.Skills.DamageEvents==1,"A interrupt cancelled B channel")) yield break;
        B.Stop();yield return new WaitForSeconds(.1f);report.scenarios.Add("Channel interruption belongs to its caster");
        Select("206");Pair();var decoyTarget=Target();yield return null;
        A.Cast(1,origin);B.Cast(1,B.transform.position);
        if(!Check(A.Skills.Decoys.Count==1 && B.Skills.Decoys.Count==1 && A.Unit.Invisible && B.Unit.Invisible,"Dual decoy setup")) yield break;
        B.Unit.ReceiveDamage(decoyTarget,100000,2);yield return null;
        if(!Check(A.Skills.Decoys.Count==1 && A.Unit.Invisible && B.Skills.Decoys.Count==0 && B.Skills.MovingShots==0,"B death removed A decoy/visibility")) yield break;
        yield return new WaitForSeconds(1.7f);
        if(!Check(A.Skills.Decoys.Count==0 && !A.Unit.Invisible && A.Skills.DamageEvents>0,"Surviving decoy failed to explode")) yield break;
        report.scenarios.Add("Decoys, visibility and death cleanup stay with their caster");
        Select("202");Pair();var enemy=Target();yield return null;
        int deaths=0,revived=0;CombatUnit killer=null;
        Action<CombatUnit,CombatUnit> onDeath=(u,src)=>{ deaths++;killer=src; };
        Action<CombatUnit> onRevive=u=>revived++;
        combat.World.Died+=onDeath;combat.World.Revived+=onRevive;
        A.Unit.shotSpeed=B.Unit.shotSpeed=1;A.Attack(enemy);B.Attack(enemy);yield return new WaitForSeconds(.65f);
        if(!Check(combat.ProjectilesFrom(A.Unit)>0 && combat.ProjectilesFrom(B.Unit)>0,"Dual auto projectile ownership missing")) yield break;
        B.Loadout.respawn=.5f;B.Unit.ReceiveDamage(enemy,100000,2);
        if(!Check(!B.Unit.Alive && B.Skills.Mana==0 && combat.ProjectilesFrom(B.Unit)==0 && combat.ProjectilesFrom(A.Unit)>0 && deaths==1 && killer==enemy,"Death/shot attribution affected other actor")) yield break;
        yield return new WaitForSeconds(.65f);
        if(!Check(B.Unit.Alive && B.Revivals==1 && B.Skills.Mana==B.Loadout.mana && revived==1 && Vector3.Distance(B.transform.position,B.Unit.spawn)<.1f,"Independent respawn/mana/location failed")) yield break;
        combat.World.Died-=onDeath;combat.World.Revived-=onRevive;report.deaths=deaths;report.revivals=revived;
        report.scenarios.Add("Auto projectiles, death source event and actual independent respawn");
        Select("202");Pair();enemy=Target();yield return null;
        A.Cast(0,enemy.transform.position,enemy);B.Cast(0,enemy.transform.position,enemy);yield return new WaitForSeconds(.3f);
        var fountain=combat.structures.Units.First(u=>u.kind==CombatUnit.Kind.Fountain && u.team==0);
        A.Unit.spawn=B.Unit.spawn=Point(fountain.transform.position);A.Unit.health-=200;B.Unit.health-=200;
        float ma=A.Skills.Mana,mb=B.Skills.Mana,ha=A.Unit.health,hb=B.Unit.health;
        if(!Check(A.Recall() && B.Recall(),"Shared recall command failed")) yield break;
        if(!Check(A.Travelling && B.Travelling,"Recall must channel")) yield break;
        yield return new WaitForSeconds(HeroActor.RecallSeconds+.4f);
        if(!Check(A.Skills.Mana>ma+10 && B.Skills.Mana>mb+10 && A.Unit.health>ha && B.Unit.health>hb,"Fountain only supplied player")) yield break;
        float friendMana=A.Skills.Mana;
        if(!Check(!A.Attack(B.Unit) && !A.Cast(0,B.transform.position,B.Unit) && Mathf.Abs(A.Skills.Mana-friendMana)<.01f,"Friendly command consumed resources")) yield break;
        report.scenarios.Add("Both heroes recall and receive fountain health/mana; friend targets rejected");
        Select("305");Pair(1);yield return null;A.Unit.health=A.Unit.maxHealth=B.Unit.health=B.Unit.maxHealth=10000;
        if(!Check(A.Cast(2,B.transform.position) && B.Cast(2,A.transform.position) && A.Unit.hitsReceived>0 && B.Unit.hitsReceived>0 && A.Skills.Remaining(2)>0 && B.Skills.Remaining(2)>0,"Opposing global skills omitted registered heroes")) yield break;
        report.scenarios.Add("Both teams global skills query every registered hero");
        Select("208");Pair();enemy=Target();yield return null;
        A.Cast(1,enemy.transform.position);B.Cast(1,enemy.transform.position);yield return new WaitForSeconds(.4f);
        float beforeA=A.Skills.Remaining(1),beforeB=B.Skills.Remaining(1);B.Unit.motionUntil=0;B.Unit.nextAttackAt=0;B.Attack(enemy);
        yield return new WaitForSeconds(.8f);
        if(!Check(A.Skills.Remaining(1)>beforeA-1 && B.Skills.Remaining(1)<beforeB-1.1f,"Auto cooldown passive applied to another caster")) yield break;
        report.scenarios.Add("Orlando auto cooldown passive belongs to its attacking actor");
        var stale=B.Unit;combat.RemoveHero(B);yield return null;
        if(!Check(combat.Heroes.Count==1 && !combat.World.Contains(stale) && !combat.CanDamage(stale,enemy) && A.Ready,"Removing B broke A or accepted stale unit")) yield break;
        report.scenarios.Add("Registry rejects removed instances");
        Select("202");combat.companion.Drive=true;combat.companion.Toggle();B=combat.companion.Companion;
        var initial=B.transform.position;A.Agent.Warp(Point(origin+direction*8));A.Stop();
        yield return new WaitForSeconds(1.2f);
        if(!Check(Vector3.Distance(B.transform.position,initial)>2,"Companion driver did not follow")) yield break;
        enemy=Target();A.Attack(enemy);yield return new WaitForSeconds(2);
        if(!Check(B.Skills.Casts>0 && B.Skills.DamageEvents>0,"Companion driver did not assist with real skills")) yield break;
        combat.companion.Drive=false;report.scenarios.Add("Visible F9 driver follows and assists using shared hero commands");
        for(int n=0;n<3;n++) {
            if(combat.companion.Companion!=null) combat.companion.Toggle();
            combat.companion.Toggle();yield return null;
            if(!Check(combat.Heroes.Count==2 && combat.companion.Companion!=null,"F9 companion spawn failed")) yield break;
            var old=combat.companion.Companion;combat.ResetRound();yield return null;
            if(!Check(combat.Heroes.Count==1 && combat.companion.Companion==null && (old==null || !old.Ready) && combat.ProjectileCount==0 && combat.effects.ActiveCount==0 && combat.World.Count==33,"Restart leaked companion or registry")) yield break;
        }
        selection.OpenMenu();yield return null;
        if(!Check(combat.Heroes.Count==0 && combat.World.Count==0 && combat.effects.ActiveCount==0,"Final menu cleanup")) yield break;
        report.scenarios.Add("Three resets and menu clear every actor/shot/effect/registry entry");
        Finish(true);
    }
    IEnumerator CaptureRun() {
        yield return null;Select("202");combat.companion.Toggle();B=combat.companion.Companion;var enemy=Target();yield return null;
        B.Agent.Warp(Point(origin+Vector3.Cross(direction,Vector3.up)*1.8f));B.Stop();
        A.Unit.transform.rotation=B.Unit.transform.rotation=Quaternion.LookRotation(direction);
        selection.rig.Snap();yield return new WaitForSeconds(.2f);yield return Capture("framework_pair.png");
        A.Cast(1,enemy.transform.position,enemy);B.Cast(1,enemy.transform.position,enemy);yield return new WaitForSeconds(1.2f);
        yield return Capture("framework_channels.png");
        Select("206");combat.companion.Toggle();B=combat.companion.Companion;enemy=Target();yield return null;
        B.Agent.Warp(Point(origin+Vector3.Cross(direction,Vector3.up)*1.8f));B.Stop();
        A.Cast(1,origin);B.Cast(1,B.transform.position);selection.rig.Snap();yield return new WaitForSeconds(.25f);
        yield return Capture("framework_decoys.png");Finish(report.images.Count==3);
    }
    IEnumerator Capture(string name) {
        yield return new WaitForEndOfFrame();var rt=selection.InterfaceCapture;RenderTexture.active=rt;
        var im=new Texture2D(rt.width,rt.height,TextureFormat.RGB24,false);im.ReadPixels(new Rect(0,0,rt.width,rt.height),0,0);im.Apply();RenderTexture.active=null;
        string path=Path.Combine(Path.GetDirectoryName(output),name);File.WriteAllBytes(path,im.EncodeToPNG());Destroy(im);report.images.Add(path);report.captured=true;
    }
    void Finish(bool passed) { if(done) return;done=true;report.passed=passed;File.WriteAllText(output,JsonUtility.ToJson(report,true));Application.Quit(passed ? 0 : 1); }
}
