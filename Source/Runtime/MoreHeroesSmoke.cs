using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.AI;

public sealed class MoreHeroesSmoke : MonoBehaviour
{
    [Serializable] public class SkillResult { public string hero,skill;public float damage,mana;public int events;public bool passed; }
    [Serializable] public class Report { public bool passed,captured;public int checks,pairs,previews,skins;public string error;public List<SkillResult> skills=new List<SkillResult>();public List<string> images=new List<string>(); }
    public CombatDemo combat;Report report;string output;bool done;Vector3 origin,direction;
    MapLoadoutSelection Selection { get { return combat.selection; } }
    HeroActor A { get { return combat.Player.actor; } }
    SkillAimPreview Preview { get { return combat.GetComponent<SkillAimPreview>(); } }
    void Start() {
        var args=Environment.GetCommandLineArgs();bool capture=args.Contains("-heroesUiCapture");
        if(!capture && !args.Contains("-heroesSmoke")) { enabled=false;return; }
        output=args[Array.IndexOf(args,"-smokeOutput")+1];report=new Report();combat.companion.Drive=false;StartCoroutine(capture ? CaptureRun() : Run());
    }
    bool Check(bool value,string error) { report.checks++;if(!value) { report.error=error;Finish(false); }return value; }
    void Select(string hid,bool last=false) {
        Preview.Clear();Selection.OpenMenu();Selection.Select(last ? Array.FindLastIndex(Selection.loadouts,l=>l.heroId==hid) : Array.FindIndex(Selection.loadouts,l=>l.heroId==hid));
        combat.structures.rules.waveFirst=combat.structures.rules.waveInterval=1000;Selection.EnterMap();
        foreach(var u in combat.structures.Units) u.nextAttackAt=Time.time+1000;
        var cross=combat.GetComponent<ExpansionSmoke>().crossings[0];origin=cross.from;direction=(cross.to-cross.from).normalized;
        A.Agent.Warp(origin);A.Stop();A.Unit.transform.rotation=Quaternion.LookRotation(direction);Selection.rig.SetOverview(false);Selection.rig.SetZoom(12);Selection.rig.SetPitch(55);Selection.rig.Snap();
    }
    Vector3 Point(Vector3 p) { NavMeshHit hit;if(!NavMesh.SamplePosition(p,out hit,.8f,NavMesh.AllAreas)) throw new Exception("New hero fixture outside navigation");return hit.position; }
    CombatUnit Target(float distance=3) {
        var u=combat.AddPracticeHero(A.Loadout.prefab,Point(origin+direction*distance),"技能练习目标");u.GetComponent<NavMeshAgent>().enabled=false;
        u.retaliates=false;u.health=u.maxHealth=20000;u.armor=u.magicResist=0;u.canRespawn=false;return u;
    }
    HeroActor Pair() {
        var other=Selection.loadouts.Last(l=>l.heroId==A.Loadout.heroId && l.skinId!=A.Loadout.skinId && l.weaponId!=A.Loadout.weaponId);
        return combat.SpawnHero(other,0,Point(origin+Vector3.Cross(Vector3.up,direction)*1.8f),"独立 · "+other.heroName);
    }
    IEnumerator Run() {
        yield return null;
        if(!Check(Selection.loadouts.Length==162 && Selection.loadouts.Select(l=>l.heroId).Distinct().Count()==10 && Selection.loadouts.All(l=>l.skills.Length==3),"Catalog mismatch")) yield break;
        foreach(string hid in new[]{"209","214","413"}) for(int slot=0;slot<3;slot++) {
            Select(hid);var b=Pair();var target=Target(hid=="214" && slot==0 ? 1 : 3);yield return null;
            var s=A.Loadout.skills[slot];float raw=s.baseDamage+s.ad*A.Unit.damage+s.ap*A.Loadout.ap,mp=A.Skills.Mana,bmp=b.Skills.Mana,hp=target.health;
            A.Skills.Arm(slot);Preview.SetPoint(target.transform.position,target);yield return null;yield return null;
            if(!Check(Preview.PreviewValid && Preview.VisibleCount>0 && A.Skills.Casts==0 && target.health==hp,"New skill preview/cast disagrees: "+s.id)) yield break;
            report.previews++;A.Skills.CancelAim();
            if(!Check(!ReferenceEquals(A.Loadout.skills[slot],b.Loadout.skills[slot]) && A.Cast(slot,target.transform.position,target) &&
                Mathf.Abs(A.Skills.Mana-(mp-s.cost))<.02f && Mathf.Abs(b.Skills.Mana-bmp)<.02f && b.Skills.Remaining(slot)==0 && A.Skills.Remaining(slot)>0,"Cast/cost/actor isolation failed: "+s.id)) yield break;
            yield return new WaitForSeconds(s.mode=="tether" ? 2.2f : s.mode=="wind" ? 1.05f : .45f);
            bool ok=target.health<hp && b.Unit.health==b.Unit.maxHealth && A.Skills.DamageEvents>0;
            if(s.mode=="bind") ok&=target.rootUntil>Time.time && Mathf.Abs(hp-target.health-raw)<.1f;
            if(s.mode=="field") ok&=target.MagicReduction==4 && target.attackSlowUntil>Time.time && Mathf.Abs(hp-target.health-raw)<.1f;
            if(s.mode=="tether") ok&=target.stunUntil>Time.time && Mathf.Abs(hp-target.health-(raw+2*(s.secondDamage+s.secondAp*A.Loadout.ap)+s.finalDamage+s.finalAp*A.Loadout.ap))<.1f;
            if(s.mode=="frostguard") ok&=A.Unit.damage==A.Loadout.damage+15 && b.Unit.damage==b.Loadout.damage && Vector3.Distance(target.transform.position,origin)>2.5f;
            if(s.mode=="pierce") ok&=target.arrowStacks==1 && A.Skills.Charges(slot)==2 && b.Skills.Charges(slot)==3 && target.MoveMultiplier<1;
            if(s.mode=="wind") ok&=A.Skills.WindActive && A.Skills.WindShots>=3 && A.Agent.speed>b.Agent.speed && target.MoveMultiplier<1;
            if(s.mode=="sword") ok&=Mathf.Abs(hp-target.health-raw)<.1f && target.MoveMultiplier<1;
            if(s.mode=="charge") ok&=target.stunUntil>Time.time && !A.Skills.Dashing && Vector3.Distance(A.Unit.transform.position,target.transform.position)<.1f && Mathf.Abs(hp-target.health-raw)<.1f;
            if(s.mode=="storm") ok&=A.Unit.armor==A.Loadout.armor+50 && A.Unit.magicResist==A.Loadout.magicResist+50 && b.Unit.armor==b.Loadout.armor && b.Unit.magicResist==b.Loadout.magicResist;
            if(!Check(ok,"Damage/control/buff mismatch: "+s.id+" damage="+(hp-target.health)+" raw="+raw+" origin="+origin+" destination="+Preview.Destination+" caster="+A.Unit.transform.position+" target="+target.transform.position+" gap="+s.gap+" range="+s.range+" width="+s.width+" locked="+A.Unit.AttackLocked+" dash="+A.Skills.Dashing+" events="+A.Skills.DamageEvents)) yield break;
            report.skills.Add(new SkillResult { hero=hid,skill=s.id,damage=hp-target.health,mana=mp-A.Skills.Mana,events=A.Skills.DamageEvents,passed=true });
            if(slot==0) report.pairs++;
            if(s.mode=="pierce") {
                if(!Check(A.Cast(slot,target.transform.position,target),"Second arrow unavailable")) yield break;yield return new WaitForSeconds(.25f);
                if(!Check(A.Cast(slot,target.transform.position,target),"Third arrow unavailable")) yield break;yield return new WaitForSeconds(.45f);
                float before=A.Skills.Mana;
                if(!Check(target.arrowStacks==3 && A.Skills.Charges(slot)==0 && !A.Cast(slot,target.transform.position,target) && Mathf.Abs(before-A.Skills.Mana)<.01f &&
                    Mathf.Abs(hp-target.health-raw*3.3f)<.15f && b.Skills.Charges(slot)==3,"Three arrows/stacks/empty rejection failed")) yield break;
                yield return new WaitForSeconds(A.Skills.NextCharge(slot)+.08f);
                if(!Check(A.Skills.Charges(slot)==1 && A.Skills.Remaining(slot)==0 && b.Skills.Charges(slot)==3 && target.arrowStackUntil<Time.time,"Sequential arrow restore / stack expiry failed")) yield break;
            }
            if(s.mode=="wind") {
                int shots=A.Skills.WindShots;
                if(!Check(A.MoveTo(Point(origin+direction)),"Wind rejected movement")) yield break;
                yield return new WaitForSeconds(.35f);
                if(!Check(A.Skills.WindActive && A.Skills.WindShots>shots && Vector3.Distance(A.Unit.transform.position,origin)>.5f,"Wind stopped arrows or movement")) yield break;
                target.ReceiveDamage(A.Unit,100000,2);yield return new WaitForSeconds(.4f);
                if(!Check(!A.Skills.WindActive && A.Skills.MovingShots==0 && Mathf.Abs(A.Agent.speed-b.Agent.speed)<.01f,"Wind did not retire after hero kill")) yield break;
            }
            if(s.mode=="frostguard" || s.mode=="storm") {
                yield return new WaitForSeconds(s.duration+.1f);
                if(!Check(A.Unit.damage==A.Loadout.damage && A.Unit.armor==A.Loadout.armor && A.Unit.magicResist==A.Loadout.magicResist,"Timed stats did not restore")) yield break;
            }
            Selection.OpenMenu();yield return null;
            if(!Check(combat.effects.ActiveCount==0 && combat.World.Count==0,"New actor/menu left combat state or effects")) yield break;
        }
        // A tether that breaks cannot reattach or get the two-second final burst.
        Select("209");var escape=Target();A.Cast(2,escape.transform.position,escape);yield return new WaitForSeconds(.1f);float afterFirst=escape.health;
        escape.transform.position=origin+direction*20;yield return new WaitForSeconds(.2f);escape.transform.position=Point(origin+direction*3);yield return new WaitForSeconds(2.1f);
        if(!Check(escape.health==afterFirst && escape.stunUntil<Time.time,"Broken tether reattached")) yield break;
        // Swept charge hits every crossed body once, leaving off-path units alone.
        Select("413");var crossed=Target(2);var atEnd=Target(5);var outside=Target(4);outside.transform.position=Point(outside.transform.position+Vector3.Cross(Vector3.up,direction)*3);
        A.Cast(1,atEnd.transform.position,atEnd);yield return new WaitForSeconds(.45f);
        if(!Check(crossed.hitsReceived==1 && atEnd.hitsReceived==1 && outside.hitsReceived==0,"Charge sweep skipped/doubled/outside target")) yield break;
        foreach(string hid in new[]{"209","214","413"}) {
            Select(hid);var u=Target();A.Cast(2,u.transform.position,u);yield return new WaitForSeconds(.05f);
            if(!Check(A.Unit.ReceiveDamage(combat.structures.Find("1008"),100000,2) && !A.Unit.Alive,"New hero death fixture failed")) yield break;
            float h=u.health;yield return new WaitForSeconds(2.3f);
            if(!Check(u.health==h && !A.Skills.WindActive && !A.Skills.Busy && A.Skills.MovingShots==0 && combat.effects.ActiveCount==0 && A.Unit.damage==A.Loadout.damage && A.Unit.magicResist==A.Loadout.magicResist,"Death left delayed skill/stats/FX: "+hid)) yield break;
            A.Unit.Revive();yield return null;
            if(!Check(A.Unit.Alive && A.Skills.Mana==A.Loadout.mana && (hid!="214" || A.Skills.Charges(1)==3),"Revival left charges/mana uninitialized")) yield break;
        }
        Selection.OpenMenu();yield return null;Finish(report.skills.Count==9 && report.previews==9 && report.pairs==3);
    }
    IEnumerator CaptureRun() {
        yield return null;
        foreach(var group in Selection.loadouts.Where(l=>new[]{"209","214","413"}.Contains(l.heroId)).GroupBy(l=>l.skinId)) {
            Selection.OpenMenu();var row=group.Last();Selection.Select(Array.FindIndex(Selection.loadouts,l=>l==row));yield return new WaitForSeconds(.35f);
            yield return Capture("menu_"+row.skinId+".png");report.skins++;
        }
        foreach(string hid in new[]{"209","214","413"}) for(int slot=0;slot<3;slot++) {
            Select(hid,true);var u=Target(hid=="214" && slot==0 ? 1 : 3);yield return null;
            var mode=A.Loadout.skills[slot].mode;
            if(!Check(A.Cast(slot,u.transform.position,u),"New UI skill rejected")) yield break;
            yield return new WaitForSeconds(mode=="bind" || mode=="pierce" ? .08f : mode=="charge" ? .12f : mode=="sword" ? .4f : .3f);
            Selection.rig.Snap();yield return Capture("skill_"+hid+"_"+"qwe"[slot]+".png");
        }
        report.captured=report.images.Count==19 && report.skins==10;Finish(report.captured);
    }
    IEnumerator Capture(string name) {
        yield return new WaitForEndOfFrame();var rt=Selection.InterfaceCapture;RenderTexture.active=rt;
        var t=new Texture2D(rt.width,rt.height,TextureFormat.RGB24,false);t.ReadPixels(new Rect(0,0,rt.width,rt.height),0,0);t.Apply();RenderTexture.active=null;
        var path=Path.Combine(Path.GetDirectoryName(output),name);File.WriteAllBytes(path,t.EncodeToPNG());Destroy(t);report.images.Add(path);
    }
    void Finish(bool passed) { if(done) return;done=true;report.passed=passed;File.WriteAllText(output,JsonUtility.ToJson(report,true));Application.Quit(passed ? 0 : 1); }
}
