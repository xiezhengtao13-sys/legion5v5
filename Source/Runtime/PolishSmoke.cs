using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.AI;

public sealed class PolishSmoke : MonoBehaviour
{
    [Serializable] public class Report { public bool passed,captured;public int checks,icons,previews;public string error;public float riverScroll,homingError;public List<string> images=new List<string>(); }
    public CombatDemo combat;public int expectedIcons=21;Report report;string output;bool finished;
    Vector3 origin,direction;
    HeroSkills Skills { get { return combat.skills; } }
    SkillAimPreview Preview { get { return combat.GetComponent<SkillAimPreview>(); } }
    void Start() {
        var args=Environment.GetCommandLineArgs();bool capture=args.Contains("-polishUiCapture");
        if(!capture && !args.Contains("-polishSmoke")) { enabled=false;return; }
        output=args[Array.IndexOf(args,"-smokeOutput")+1];report=new Report();StartCoroutine(capture ? CaptureRun() : Run());
    }
    bool Check(bool value,string reason) { report.checks++;if(!value) { report.error=reason;Finish(false); }return value; }
    void Select(string hid) {
        Preview.Clear();combat.selection.OpenMenu();combat.selection.Select(Array.FindIndex(combat.selection.loadouts,l=>l.heroId==hid));combat.selection.EnterMap();
        combat.structures.rules.waveFirst=combat.structures.rules.waveInterval=1000;
        foreach(var u in combat.structures.Units) u.nextAttackAt=Time.time+1000;
        var cross=combat.GetComponent<ExpansionSmoke>().crossings[0];origin=cross.from;direction=(cross.to-cross.from).normalized;
        combat.demo.agent.Warp(origin);combat.CancelAttack();combat.Player.transform.rotation=Quaternion.LookRotation(direction);combat.selection.rig.Snap();
    }
    CombatUnit Target(Vector3 point) {
        var u=combat.AddPracticeHero(combat.selection.Selected.prefab,point,"技能练习");u.GetComponent<NavMeshAgent>().enabled=false;
        u.retaliates=false;u.maxHealth=u.health=5000;u.armor=u.magicResist=0;return u;
    }
    IEnumerator Run() {
        yield return null;report.icons=combat.selection.loadouts.SelectMany(l=>l.skills).Select(s=>s.icon).Distinct().Count();
        if(!Check(report.icons==expectedIcons && combat.selection.loadouts.All(l=>l.skills.All(s=>s.icon!=null)),"Native icons not bound to all loadouts")) yield break;
        if(!Check(Mathf.Abs(Preview.conePrefab.GetComponent<MeshFilter>().sharedMesh.bounds.max.z-1)<.001f,"Cone forward reach is shorter than its range")) yield break;
        Select("202");yield return null;
        float uiScale=Mathf.Min(Screen.width/1280f,Screen.height/720f);
        Vector2 hud=new Vector2((Screen.width-1280*uiScale)*.5f+400*uiScale,Screen.height-((Screen.height-720*uiScale)*.5f+630*uiScale));
        if(!Check(Skills.PointerOverHud(hud) && !Skills.PointerOverHud(new Vector2(Screen.width*.5f,Screen.height*.5f)),"Skill UI must not cast onto the map beneath it")) yield break;
        foreach(var hid in new[]{"202","203","206","208","211","305","420"}) for(int slot=0;slot<3;slot++) {
            Select(hid);yield return null;var target=Target(origin+direction*3);float mana=Skills.Mana;
            Skills.Arm(slot);Preview.SetPoint(target.transform.position,target);yield return null;yield return null;
            bool global=combat.Player.actor.Loadout.skills[slot].mode=="global";
            if(!Check(Preview.PreviewValid && Preview.VisibleCount==(global ? 0 : combat.Player.actor.Loadout.skills[slot].range>0 ? 2 : 1),"Invalid preview for "+hid+" / "+slot)) yield break;
            if(!Check(Skills.Casts==0 && Skills.Remaining(slot)==0 && target.health==5000 && Skills.Mana>=mana,"Preview changed combat state")) yield break;
            Skills.CancelAim();yield return null;
            if(!Check(Preview.VisibleCount==0,"Cancel left aim art")) yield break;report.previews++;
        }
        Select("202");yield return null;var moving=Target(origin+direction*3);var old=moving.transform.position;
        if(!Check(Skills.Cast(0,old,moving),"Homing setup rejected")) yield break;
        yield return new WaitForSeconds(.05f);moving.transform.position+=Vector3.Cross(Vector3.up,direction)*2;
        yield return new WaitForSeconds(.05f);
        var shot=FindObjectsOfType<Transform>().FirstOrDefault(t=>t.name.StartsWith("Effect_") && t.parent==null && t.name.Contains("202_2_2"));
        if(!Check(shot!=null && Vector3.Dot(shot.position-old,Vector3.Cross(Vector3.up,direction))>.2f,"Projectile still heads to old target location")) yield break;
        yield return new WaitForSeconds(.25f);report.homingError=Vector3.Distance(Skills.LastProjectileArrival,moving.transform.position+Vector3.up*moving.aimHeight);
        if(!Check(moving.health<5000 && report.homingError<.01f && Skills.MovingShots==0,"Homing arrival/damage differs")) yield break;
        Select("202");yield return null;var idle=Target(origin+direction*3);float mp=Skills.Mana;
        if(!Check(!Skills.Cast(0,origin-direction*15) && Skills.Casts==0 && Mathf.Abs(mp-Skills.Mana)<.01f,"Empty click selected an unrelated enemy")) yield break;
        Skills.Arm(0);Preview.SetPoint(origin+direction*20,idle);idle.transform.position=origin+direction*20;yield return null;
        if(!Check(!Preview.PreviewValid && Skills.Casts==0,"Out of range preview accepted")) yield break;
        Select("202");yield return null;var removed=Target(origin+direction*3);Skills.Cast(0,removed.transform.position,removed);
        yield return new WaitForSeconds(.05f);removed.gameObject.SetActive(false);yield return new WaitForSeconds(.35f);
        if(!Check(removed.health==5000 && Skills.DamageEvents==0 && Skills.MovingShots==0,"Lost target got delayed damage or leaked a shot")) yield break;
        Select("208");yield return null;Vector3 side=Vector3.Cross(Vector3.up,direction);
        var edge=Target(origin+direction*3+side*1.4f);var miss=Target(origin+direction*6+side*1.8f);
        if(!Check(Skills.Cast(1,origin+direction*11),"Swept projectile rejected")) yield break;
        yield return new WaitForSeconds(.7f);
        if(!Check(edge.health<5000 && miss.health==5000,"Projectile body edge/miss collision wrong")) yield break;
        var river=FindObjectsOfType<NativeEffectStyle>().Single(s=>s.name=="wave");var renderer=river.GetComponent<Renderer>();
        var first=new MaterialPropertyBlock();renderer.GetPropertyBlock(first);float offset=first.GetVector("_UVParam").x;float at=Time.time;
        yield return new WaitForSeconds(1);var second=new MaterialPropertyBlock();renderer.GetPropertyBlock(second);
        report.riverScroll=(second.GetVector("_UVParam").x-offset)/(Time.time-at);
        if(!Check(Mathf.Abs(report.riverScroll+.03f)<.003f && Mathf.Abs(second.GetVector("_UVParam").z-1.5f)<.001f && Mathf.Abs(second.GetColor("_Color").a-.3088552f)<.001f,"Native river scroll/color not applied")) yield break;
        // Menu, death, reset and alternate camera views must retire the preview.
        Select("202");yield return null;Skills.Arm(2);Preview.SetPoint(origin+direction*3);yield return null;
        combat.selection.rig.SetZoom(24);combat.selection.rig.SetPitch(70);combat.selection.rig.Snap();yield return null;
        if(!Check(Preview.VisibleCount==2,"Zoom/pitch lost aim")) yield break;
        combat.selection.rig.SetOverview(true);yield return null;if(!Check(Preview.VisibleCount==2,"Overview lost aim")) yield break;
        combat.ResetRound();yield return null;if(!Check(Preview.VisibleCount==0,"Reset left aim")) yield break;
        Skills.Arm(2);Preview.SetPoint(combat.Player.transform.position);yield return null;
        if(!Check(combat.Player.ReceiveDamage(combat.structures.Find("1008"),100000,2) && !combat.Player.Alive,"Death fixture must use an enemy tower")) yield break;
        yield return null;
        if(!Check(Preview.VisibleCount==0,"Death left aim")) yield break;
        combat.selection.OpenMenu();yield return null;if(!Check(Preview.VisibleCount==0 && combat.effects.ActiveCount==0,"Menu left combat art")) yield break;
        Finish(true);
    }
    IEnumerator CaptureRun() {
        yield return null;
        string[] ids={"202","208","420","202","202","208"};int[] slots={2,2,2,0,-1,1};
        string[] names={"aim_circle.png","aim_line.png","aim_cone.png","aim_blocked.png","native_river.png","aim_overview.png"};
        for(int i=0;i<ids.Length;i++) {
            Select(ids[i]);yield return null;var target=Target(origin+direction*(i==3 ? 12 : 3));
            if(slots[i]>=0) { Skills.Arm(slots[i]);Preview.SetPoint(target.transform.position,target); }
            if(i==5) combat.selection.rig.SetOverview(true);
            yield return new WaitForSeconds(.3f);yield return Capture(names[i]);
        }
        report.captured=report.images.Count==6;Finish(report.captured);
    }
    IEnumerator Capture(string name) {
        yield return new WaitForEndOfFrame();var rt=combat.selection.InterfaceCapture;RenderTexture.active=rt;
        var tex=new Texture2D(rt.width,rt.height,TextureFormat.RGB24,false);tex.ReadPixels(new Rect(0,0,rt.width,rt.height),0,0);tex.Apply();RenderTexture.active=null;
        var path=Path.Combine(Path.GetDirectoryName(output),name);File.WriteAllBytes(path,tex.EncodeToPNG());Destroy(tex);report.images.Add(path);
    }
    void Finish(bool passed) { if(finished) return;finished=true;report.passed=passed;File.WriteAllText(output,JsonUtility.ToJson(report,true));Application.Quit(passed ? 0 : 1); }
}
