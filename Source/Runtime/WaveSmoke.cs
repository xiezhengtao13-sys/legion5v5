using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.AI;

public sealed class WaveSmoke : MonoBehaviour {
    [Serializable] class Report {
        public int checks,spawns,waves,pathFailures,attackers;
        public bool passed;
        public string error;
        public List<string> images=new List<string>();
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
        capture=args.Contains("-waveUiCapture");
        if(!capture && !args.Contains("-waveSmoke")) { enabled=false;return; }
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
        menu.Select(0);Check(menu.EnterMap(),"Cannot enter");
        yield return null;
        Check(field.Scheduled && field.Waves==0 && field.Spawned==0,"Initial state");
        Check(field.Schedule.At(144)==1090 && field.Schedule.At(147)==1093 && field.Schedule.At(148)==1120,"Repeating end");
        for(int i=0;i<144;i++) {
            Check(field.Schedule.At(i)==10+i/4*30+i%4,"Wrong time "+i);
            for(int side=0;side<2;side++) for(int lane=0;lane<3;lane++) {
                var p=field.Schedule.Get(i,side,lane);
                Check(p.modelIndex/3==side && p.stats.damage>0 && p.stats.moveSpeed>0,"Invalid slot "+i);
            }
        }
        if(capture) {
            Check(game.Map!=null,"No mini map");
            foreach(var lane in field.lanes) {
                var p=game.Map.Unproject(game.Map.Project(lane.spawn))-lane.spawn;p.y=0;
                Check(p.magnitude<.01f,"Map coordinate mismatch");
            }
            yield return Shot("start");
        }
        game.Pause(true);
        float frozen=Time.time;
        yield return new WaitForSecondsRealtime(.35f);
        Check(Time.time==frozen && game.Paused && Time.timeScale==0,"Clock not paused");
        if(capture) yield return Shot("pause");
        game.Pause(false);
        Check(Time.timeScale==1,"Resume");
        Time.timeScale=5;
        while(Time.time-field.StartedAt<10.5f) yield return null;
        Check(field.Spawned==6 && field.Waves==1 && Mathf.Abs(field.NextWaveAt-field.StartedAt-40)<.1f,"First slot");
        while(Time.time-field.StartedAt<13.6f) yield return null;
        Check(field.Spawned==24 && Troops.Count(u=>u.shotSpeed>0 && u.range==5 && u.damage==28)==6,"First complete wave");
        var archer=Troops.First(u=>u.shotSpeed>0 && u.team==0 && u.lane==1);
        if(capture) {
            menu.rig.Inspect(archer.transform.position);menu.rig.SetZoom(10);
            yield return Shot("archers");
        }
        while(Time.time-field.StartedAt<37) yield return null;
        report.attackers=Troops.Count(u=>u.shots>0);
        Check(report.attackers>0 && game.HitsDelivered>0,"No lane combat");
        if(capture) { menu.rig.Inspect(Vector3.zero);yield return Shot("clash"); }
        while(Time.time-field.StartedAt<104) yield return null;
        Time.timeScale=1;
        report.spawns=field.Spawned;report.waves=field.Waves;report.pathFailures=field.PathFailures;
        Check(field.Waves==4 && field.Spawned==96 && field.PathFailures==0,"Fourth wave or navigation");
        Check(game.Kills==0,"NPC kills awarded to idle player");
        var siege=Troops.Where(u=>u.nativeId=="39101" || u.nativeId=="40101").ToArray();
        Check(siege.Length==6 && siege.All(u=>u.damage==42 && u.maxHealth==640 && u.range==4 && u.shotSpeed==10),"Artillery");
        if(capture) {
            yield return new WaitForSeconds(3);
            menu.rig.Inspect(siege.First(u=>u.team==0 && u.lane==1).transform.position);
            yield return Shot("cannon");
            menu.rig.SetOverview(true);yield return Shot("overview");
        }
        game.ResetRound();yield return null;
        Check(!menu.rig.Inspecting && Troops.Count()==0 && field.Waves==0 && game.ProjectileCount==0,"Restart leaked state");
        field.AdvanceBirths(13);
        var shooter=Troops.First(u=>u.team==0 && u.lane==1 && u.shotSpeed>0);
        var center=game.GetComponent<ExpansionSmoke>().crossings[0].from;
        Check(NavMesh.SamplePosition(center,out NavMeshHit point,3,NavMesh.AllAreas),"Missing test position");
        Check(shooter.GetComponent<NavMeshAgent>().Warp(point.position),"Archer warp");
        var target=game.AddPracticeHero(menu.Selected.prefab,point.position+Vector3.right*3,"弹道验证");
        target.retaliates=false;target.GetComponent<NavMeshAgent>().enabled=false;
        target.armor=0;float hp=target.health;
        shooter.nextAttackAt=0;game.TryWindup(shooter,target);
        Check(shooter.WindingUp && shooter.strikeAt>Time.time,"No windup");
        shooter.strikeAt=Time.time;game.ResolveWindup(shooter);
        Check(game.ProjectilesFrom(shooter)==1 && target.health==hp,"Hit before impact");
        yield return new WaitForSeconds(.65f);
        Check(game.ProjectilesFrom(shooter)==0 && Mathf.Abs(target.health-hp+28)<.01f,"Projectile damage "+(hp-target.health));
        Check(target.ReceiveDamage(game.Player,10000,2) && game.Kills==1,"Player final hit");
        game.Pause(true);menu.OpenMenu();yield return null;
        Check(!game.Paused && Time.timeScale==1 && game.World.Count==0,"Menu cleanup");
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
