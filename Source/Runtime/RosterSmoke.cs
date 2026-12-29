using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.AI;

public sealed class RosterSmoke : MonoBehaviour {
    [Serializable] class Report {
        public int checks;
        public bool passed;
        public string error;
        public List<string> skills=new List<string>();public List<string> images=new List<string>();
    }
    readonly Report report=new Report();
    CombatDemo game;
    BattleStructures field;
    MapLoadoutSelection menu;
    bool capture,finished;
    string output;
    IEnumerable<CombatUnit> Troops => field.Units.Where(u=>u.kind==CombatUnit.Kind.Minion);
    void Start() {
        var args=Environment.GetCommandLineArgs();
        capture=args.Contains("-rosterUiCapture");
        if(!capture && !args.Contains("-rosterSmoke")) { enabled=false;return; }
        output=args[Array.IndexOf(args,"-smokeOutput")+1];
        game=GetComponent<CombatDemo>();field=game.structures;menu=game.selection;
        StartCoroutine(Run());
    }
    void Check(bool ok,string msg) {
        report.checks++;
        if(!ok) { Finish(msg);throw new Exception(msg); }
    }
    IEnumerator Run() {
        yield return null;
        var entries=menu.loadouts.Where(l=>l.skills[0].restored).ToArray();
        Check(entries.Length==56,"Roster count");
        if(!capture) Time.captureFramerate=15;
        foreach(var l in entries) {
            if(capture && l.heroId!="205" && l.heroId!="510") continue;
            menu.OpenMenu();
            Check(menu.Select(Array.IndexOf(menu.loadouts,l)),l.heroId+" select");
            if(capture) yield return Shot("menu"+l.heroId);
            Check(menu.EnterMap(),l.heroId+" enter");
            yield return null;
            var a=game.Player.actor;
            var p=a.Progression;
            Check(p!=null && p.Level==1 && Mathf.Abs(p.Stats.health-l.health)<.01f,l.heroId+" base");
            Check(a.Loadout.skills.All(s=>s.icon && s.passiveIcon && !string.IsNullOrEmpty(s.passiveName)),l.heroId+" icons");
            if(capture) yield return Shot("match"+l.heroId);
            if(l.skills[2].required>1) Check(!a.Cast(2,a.Unit.transform.position),l.heroId+" early ultimate");
            p.Earn(1000000,1000);
            Check(p.Level==10,l.heroId+" level");
            for(int i=0;i<3;i++) {
                while(p.CanUpgrade(i)) Check(p.Upgrade(i),l.heroId+" rank");
                var d=game.progression.Data.skills.First(r=>r.id==l.skills[i].id);
                Check(p.Rank(i)==d.ranks.Length,d.id+" max rank "+p.Rank(i));
                Check(l.skills[i].baseDamage==d.ranks[0].entries.First(e=>e.field=="baseDamage").value,d.id+" shared mutation");
            }
            var center=game.GetComponent<ExpansionSmoke>().crossings[0].from;
            NavMeshHit pos,near;
            Check(NavMesh.SamplePosition(center,out pos,4,NavMesh.AllAreas),"center");
            Check(NavMesh.SamplePosition(pos.position+Vector3.right*1.5f,out near,2,NavMesh.AllAreas),"near");
            var victim=game.AddPracticeHero(l.prefab,near.position,"dummy");
            victim.retaliates=false;victim.GetComponent<NavMeshAgent>().enabled=false;
            victim.health=victim.maxHealth=100000;
            if(!capture) Time.timeScale=4;
            for(int i=0;i<3;i++) {
                a.Skills.Begin();a.Stop();a.Agent.Warp(pos.position);
                victim.transform.position=near.position;victim.ResetControl();
                var s=a.Loadout.skills[i];
                float before=victim.health;
                if(s.id=="50202") { var aim=pos.position+(near.position-pos.position).normalized*4;victim.transform.position=aim; }
                Check(a.Cast(i,victim.transform.position,victim),s.id+" cast "+a.Skills.Message);
                yield return new WaitForSeconds(s.warmup+1);
                yield return null;
                Check(a.Skills.Casts==1 && !a.Skills.Busy,s.id+" execute");
                if(s.id=="20504") Check(a.Cast(i,near.position,victim),"205 recast");
                if(s.id=="48604") {
                    Check(a.Skills.CurrentSkill(0).mode=="buff" && a.Skills.CurrentSkill(0).cooldown==15 && a.Skills.CurrentSkill(1).range==10,"486 fire");
                    Check(a.Cast(0,near.position,victim),"486 buff");
                }
                if(s.id=="43004") Check(a.Skills.CurrentSkill(0).cost==100 && a.Skills.CurrentSkill(1).cost==70,"430 core");
                if(s.id=="42303" || s.id=="50803" || s.id=="51003" || s.id=="50903") Check(a.Cast(1,near.position,victim),s.id+" recast");
                if(s.id=="43703" || s.id=="46903") Check(a.Cast(1,near.position,victim),s.id+" toggle");
                if(s.id=="48704") Check(p.Gold<1000+game.progression.Data.initialGold,"gold");
                report.skills.Add(s.id+" "+(before-victim.health).ToString("F1"));
                if(capture && i==0) yield return Shot("cast"+l.heroId);
            }
            a.Skills.Begin();
            victim.health=victim.maxHealth;victim.armor=0;victim.ResetControl();
            Check(victim.ReceiveDamage(a.Unit,100,0,true),l.heroId+" auto");
            a.Skills.OnAutoHit(victim,100);
            if(l.heroId=="508") Check(victim.health==victim.maxHealth-80,"508 true");
            if(l.heroId=="210" || l.heroId=="417" || l.heroId=="422") Check(victim.health<victim.maxHealth-100,l.heroId+" bonus");
            if(l.heroId=="412") Check(victim.MagicReduction==4,"412 resist");
            if(l.heroId=="304") Check(victim.flatArmorLoss==4,"304 armor");
            if(l.heroId=="463") { a.Unit.ReceiveDamage(victim,50000,2);Check(a.Unit.Alive && a.Unit.health==1,"phoenix"); }
            if(l.heroId=="205" || l.heroId=="510") {
                Check(game.companion.Toggle(),"companion");Check(game.companion.Companion.Progression.Level==1,"independent level");
                Check(game.companion.Toggle(),"remove companion");
            }
            menu.OpenMenu();yield return null;
            Check(game.World.Count==0,l.heroId+" cleanup");Debug.Log("Roster checked "+l.heroId);
        }
        Finish(null);
    }
    IEnumerator Shot(string name) {
        yield return null;yield return new WaitForEndOfFrame();
        var rt=menu.InterfaceCapture;
        var old=RenderTexture.active;RenderTexture.active=rt;
        var t=new Texture2D(rt.width,rt.height,TextureFormat.RGB24,false);
        t.ReadPixels(new Rect(0,0,rt.width,rt.height),0,0);t.Apply();RenderTexture.active=old;
        var path=Path.Combine(Path.GetDirectoryName(output),name+".png");File.WriteAllBytes(path,t.EncodeToPNG());Destroy(t);
        report.images.Add(name+".png");
    }
    void Finish(string msg) {
        if(finished) return;
        finished=true;report.error=msg;report.passed=msg==null;
        File.WriteAllText(output,JsonUtility.ToJson(report,true));Application.Quit(report.passed ? 0 : 1);
    }
}
