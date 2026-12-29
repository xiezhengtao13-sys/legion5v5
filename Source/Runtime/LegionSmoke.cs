using System;
using System.IO;
using System.Linq;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public sealed class LegionSmoke : MonoBehaviour {
    internal CombatDemo game;
    [Serializable] class Row {
        public string hero,role,state,id;
        public string[] branches;
        public int setups,ambushes,trades,searches,wards,sweeps,removed,begins,interrupts,approaches,checks,discoveries;
        public int forecasts,yields,kites,rescues,epicKills,escapes,redirects;
        public int team,level,gold,kills,deaths,revivals,cs,monsters,buildings,buys,upgrades,decisions,groups,focus,rotations,retreats,items,shots,finishes;
        public int[] spells;
        public string[] inventory;
        public float travel,x,z,hp;
        public Row(LegionBrain b) {
            var a=b.actor;var p=a.Progression;
            var bag=a.Combat.Sight.Bag(a);wards=bag.placed;sweeps=bag.scans;removed=bag.cleared;begins=bag.begins;interrupts=bag.interrupts;approaches=bag.approaches;checks=bag.checks;discoveries=bag.discoveries;
            id=a.Loadout.heroId;branches=b.branches.Select(x=>x.Key+"="+x.Value).ToArray();
            setups=b.setups;ambushes=b.ambushes;trades=b.trades;searches=b.searches;
            forecasts=b.forecasts;yields=b.yields;kites=b.kites;rescues=b.rescues;epicKills=b.epicKills;escapes=b.escapes;redirects=a.Skills.BotRedirects;
            hero=a.Loadout.heroName;role=b.title;state=b.state;team=a.Unit.team;level=p.Level;gold=p.Gold;
            kills=b.kills;deaths=a.Deaths;revivals=a.Revivals;cs=b.cs;monsters=b.monsters;buildings=b.buildings;buys=b.buys;
            upgrades=b.upgrades;decisions=b.decisions;groups=b.groups;focus=b.focus;rotations=b.rotations;retreats=b.retreats;
            items=b.items;shots=a.Unit.shots;finishes=b.finishes;spells=b.spells.ToArray();inventory=p.Inventory.ToArray();
            travel=b.travel;x=a.transform.position.x;z=a.transform.position.z;hp=a.Unit.health;
        }
    }
    [Serializable] class Report {
        public bool passed;public string error;
        public int checks,winner,waves,blueTowers,redTowers;
        public float seconds;
        public List<float> rates=new List<float>();
        public List<string> images=new List<string>();
        public Row[] actors;public string[] played;
        public List<string> objectives=new List<string>();
    }
    Report report=new Report();
    string output;
    bool done;
    void Finish(string error) {
        if(done)return;done=true;Application.logMessageReceived-=Log;
        report.error=error;report.passed=error==null;
        File.WriteAllText(output,JsonUtility.ToJson(report,true));
        Application.Quit(report.passed ? 0 : 1);
    }
    void Check(bool ok,string reason) { report.checks++;if(!ok) { Finish(reason);throw new Exception(reason); } }
    void Log(string msg,string trace,LogType kind) {
        if(kind==LogType.Exception || kind==LogType.Error || kind==LogType.Assert)Finish(msg+" "+trace);
    }
    IEnumerator Shot(string name) {
        game.selection.rig.Snap();yield return null;yield return new WaitForEndOfFrame();
        var rt=game.selection.InterfaceCapture;var prev=RenderTexture.active;
        RenderTexture.active=rt;
        var t=new Texture2D(rt.width,rt.height,TextureFormat.RGB24,false);
        t.ReadPixels(new Rect(0,0,rt.width,rt.height),0,0);t.Apply();RenderTexture.active=prev;
        File.WriteAllBytes(Path.Combine(Path.GetDirectoryName(output),name+".png"),t.EncodeToPNG());Destroy(t);
        report.images.Add(name+".png");
    }
    void Save() {
        var s=game.structures;
        if(game.Legion.Age>0 && game.Legion.bots.Count==9)report.objectives.Add(((int)game.Legion.Age)+" "+string.Join(" ",s.Units.Where(x=>x.tier==4 || x.kind==CombatUnit.Kind.Crystal || x.kind==CombatUnit.Kind.Barracks).Select(x=>x.nativeId+"="+(int)x.health)));
        report.seconds=game.Legion.Age;report.waves=s.Waves;report.winner=s.Winner;
        report.blueTowers=s.Units.Count(x=>x.kind==CombatUnit.Kind.Tower && x.team==0 && x.Alive);
        report.redTowers=s.Units.Count(x=>x.kind==CombatUnit.Kind.Tower && x.team==1 && x.Alive);
        report.actors=game.Legion.bots.Select(b=>new Row(b)).ToArray();
        File.WriteAllText(output,JsonUtility.ToJson(report,true));
    }
    IEnumerator Start() {
        var args=Environment.GetCommandLineArgs();
        output=args[Array.IndexOf(args,"-smokeOutput")+1];Application.logMessageReceived+=Log;
        bool capture=args.Contains("-legionUiCapture"),full=args.Contains("-legionMatch");
        yield return null;
        var m=game.selection;var ai=game.Legion;
        Time.captureFramerate=capture ? 30 : 20;
        if(capture)yield return Shot("selection");
        if(args.Contains("-legionSight")) {
            Check(m.Select(Array.FindIndex(m.loadouts,h=>h.heroId=="202")) && m.EnterMap(),"start");
            var v=game.Sight;
            Check(v.sites.Count>=30,"auto eye sites");
            var origin=new Vector3(3.5f,0,.5f);
            Check(!TeamVision.Blocked(TeamVision.Cell(origin),TeamVision.Cell(origin+Vector3.forward*5)) &&
                TeamVision.Blocked(TeamVision.Cell(origin),TeamVision.Cell(origin+new Vector3(6,0,8))),"5v5 height bitmap");
            var warder=game.Player.actor;
            var hostile=ai.bots.First(b=>b.actor.Unit.team==1).actor;
            int initial=warder.Progression.Gold;
            Check(v.Buy(warder) && v.Buy(warder) && v.Buy(warder) && !v.Buy(warder) && warder.Progression.Gold==initial-150,"ward economy");
            Check(warder.Agent.Warp(origin) && hostile.Agent.Warp(origin+Vector3.right*3),"ward nav");
            Check(!v.Place(warder,origin+Vector3.forward*8.2f) && v.Bag(warder).count==3,"ward invalid");
            Check(v.Place(warder,origin+Vector3.right*2) && v.Bag(warder).count==2,"ward place");
            var eye=v.eyes.Single();v.Update(true);
            Check(v.Known(1,eye) && Mathf.Abs(eye.expires-Time.time-90)<.01f,"ward visible window");
            eye.hideAt=Time.time;hostile.Unit.invisibleUntil=Time.time+5;
            Check(!v.Known(1,eye) && !game.Seen(0,hostile.Unit),"ordinary eye not true sight");
            Check(v.Sweep(warder) && !v.Sweep(warder) && game.Seen(0,hostile.Unit) && warder.Attack(hostile.Unit),"scan target");
            hostile.Unit.stasisEnd=Time.time+2;
            Check(!game.Seen(0,hostile.Unit) && !game.CanDamage(warder.Unit,hostile.Unit),"stasis immune to scan");
            hostile.Unit.stasisEnd=0;
            var nearWall=new Vector3(6.5f,0,8.5f);var farWall=nearWall+Vector3.right*4;
            Check(!TeamVision.ClearWall(nearWall,farWall) && TeamVision.Blocked(TeamVision.Cell(nearWall),TeamVision.Cell(farWall)),"wall samples");
            Check(warder.Agent.Warp(nearWall) && !v.Detected(0,farWall) && !v.Site(warder,farWall,out var invalidSite),"wall stops scan and placement");
            Check(warder.Agent.Warp(origin),"return from wall");
            warder.Stop();v.Bag(warder).active=0;
            Check(!game.Seen(0,hostile.Unit) && hostile.Unit.Invisible,"scan expiry");
            Check(v.Sweep(hostile) && v.Known(1,eye),"scan ward");
            hostile.Stop();v.Update(true);var pouch=v.Bag(hostile);
            Check(pouch.removing==eye,"begin removal");
            hostile.Unit.hitsReceived++;pouch.finish=Time.time;v.Update(true);
            Check(v.eyes.Contains(eye) && pouch.removing==null && pouch.interrupts==1,"interrupt removal");
            v.Update(true);Check(pouch.removing==eye && pouch.finish>Time.time,"restart removal");
            int prior=hostile.Progression.Gold;pouch.finish=Time.time;v.Update(true);
            Check(!v.eyes.Contains(eye) && hostile.Progression.Gold==prior+25,"remove ward bounty");
            Check(v.Site(warder,origin+Vector3.forward*7.8f,out var nearEdge),"8m reach");
            Check(v.AreaCount==37 && v.sites.Count>60 && EyeData.Reach==8 && EyeData.Radius==7 && TeamVision.ScanRange==5,"distinct ranges");
            Check(warder.Agent.Warp(origin+Vector3.forward*6),"aim position");
            var request=new Vector3(4,0,10);
            Check(v.ResolveSite(warder,request,out var snapped,out var region) && region==2 && v.Brush(snapped)>0,"snap to e1");
            Check(v.ResolveSite(warder,request,out var exact,out var free,true) && free==0 && LegionMatch.Dist(exact,snapped)>.5f,"manual placement");
            Check(warder.Agent.Warp(origin),"return from aim");
            Check(v.Place(warder,origin) && warder.Recall(),"leave ward");
            v.Update(true);Check(v.Lit(0,origin) && !v.Lit(0,origin+Vector3.right*8),"ward radius");
            v.eyes.First().expires=Time.time;v.Update(true);Check(!v.Lit(0,origin),"ward expiration");
            game.ResetRound();v=game.Sight;
            Check(v.eyes.Count==0 && v.Bag(game.Player.actor).count==0,"ward reset");
            Check(v!=null && v.Volumes==42 && v.hides.Count>20,"grass geometry");
            var red=ai.bots.First(x=>x.actor.Unit.team==1).actor;
            var friend=ai.bots.First(x=>x.actor.Unit.team==0).actor;
            var blue=game.Player.actor;
            Check(!game.Seen(0,red.Unit) && !game.Seen(1,blue.Unit),"fountain fog");
            var grass=v.hides.OrderBy(x=>Vector3.Distance(x,new Vector3(3.5f,0,11.6f))).First();
            Check(red.Agent.Warp(grass) && blue.Agent.Warp(grass-Vector3.forward*4),"brush nav");
            v.Update(true);
            Check(v.Brush(red.transform.position)!=0 && v.Brush(blue.transform.position)==0,"brush types");
            Check(!game.Seen(0,red.Unit) && game.Seen(1,blue.Unit),"asymmetric brush");
            Check(!blue.Attack(red.Unit) && !blue.Cast(0,red.transform.position,red.Unit),"hidden click");
            Check(friend.Agent.Warp(grass+Vector3.right),"scout nav");v.Update(true);
            Check(game.Seen(0,red.Unit) && blue.Attack(red.Unit),"shared brush vision");
            Check(friend.Recall(),"leave brush");v.Update(true);
            blue.Tick();Check(!blue.AttackTarget && !game.Seen(0,red.Unit),"lost target");
            v.Expose(red.Unit);v.Update(true);
            Check(game.Seen(0,red.Unit) && !v.Lit(0,red.transform.position),"exposure stays individual");
            red.Unit.invisibleUntil=Time.time+1;
            Check(!game.Seen(0,red.Unit),"stealth priority");red.Unit.invisibleUntil=0;red.Unit.stunUntil=Time.time+3;
            game.Pause(true);yield return null;Check(v.Revealed(red.Unit),"pause timer");game.Pause(false);
            yield return new WaitForSeconds(TeamVision.Reveal+.15f);
            Check(!v.Revealed(red.Unit),"exposure expired");
            game.ResetRound();v=game.Sight;
            var ambusher=ai.bots.First(b=>b.actor.Unit.team==0 && b.role==3);
            var intruder=ai.bots.First(b=>b.actor.Unit.team==1).actor;
            Check(ambusher.actor.Agent.Warp(grass) && intruder.Agent.Warp(grass-Vector3.forward*9),"ambush path");
            v.Update(true);
            Check(ambusher.BushPlay(null,0,0) && ambusher.state=="伏击","hold brush");
            Check(game.Seen(0,intruder.Unit) && ambusher.BushPlay(intruder.Unit,0,1) && ambusher.ambushes==0 && !ambusher.actor.AttackTarget,"hold distant enemy");
            Check(intruder.Agent.Warp(grass-Vector3.forward*3),"ambush entry");v.Update(true);
            Check(ambusher.BushPlay(intruder.Unit,0,1) && ambusher.ambushes==1 &&
                (ambusher.actor.AttackTarget==intruder.Unit || ambusher.spells.Sum()>0),"release ambush");
            // Red support must approach an unobserved bush on map knowledge alone.
            game.ResetRound();v=game.Sight;warder=game.Player.actor;
            Check(v.Buy(warder),"buy for patrol");
            Time.timeScale=2;yield return new WaitForSeconds(11.5f);
            var sweeper=ai.bots.First(b=>b.role==3 && b.actor.Unit.team==1);
            var entry=new Vector3(3.5f,0,8.1f);
            Check(warder.Agent.Warp(entry) && v.Place(warder,request) && warder.Recall(),"test bush ward");
            var trap=v.eyes.Single(e=>e.owner==warder);trap.hideAt=Time.time;
            sweeper.actor.Stop();Check(sweeper.actor.Agent.Warp(entry),"patrol position");
            v.Update(true);
            Check(!v.Known(1,trap) && v.Lead(1,trap.point,1)==null,"hidden ward not tracked");
            var scanner=v.Bag(sweeper.actor);
            float deadline=Time.time+2.6f;
            while(scanner.active<=Time.time && Time.time<deadline)yield return null;
            Check(scanner.active>Time.time && scanner.checks>0,"patrol scan "+sweeper.state+" "+sweeper.actor.transform.position+" active "+scanner.active+" checks "+scanner.checks);
            v.Update(true);
            Check(v.Known(1,trap) && v.Lead(1,trap.point,1)!=null && scanner.discoveries>0,"scan discovery");
            Check(scanner.active-Time.time>5.7f && Mathf.Abs(scanner.ready-scanner.active-54)<.01f,"local scan timing");
            yield return new WaitForSeconds(4.5f);
            Check(!v.eyes.Contains(trap) && scanner.cleared==1 && scanner.begins>=1,"AI approach and clear "+sweeper.state+" "+scanner.reason+" "+scanner.approaches);
            yield return new WaitForSeconds(2);
            Check(scanner.active<Time.time && !v.Sweep(sweeper.actor),"cooldown after sweep");
            for(int tier=0;tier<3;tier++) {
                ai.difficulty=tier;game.ResetRound();var gold=game.Player.actor.Progression.Gold;
                Check(ai.Tier(1)==tier && ai.Tier(0)==1 && ai.bots.All(b=>b.actor.Progression.Gold==gold),"difficulty parity");
                Check(game.Sight!=v && !game.Seen(0,ai.bots.Last().actor.Unit),"reset");
                Time.timeScale=2;yield return new WaitForSeconds(40);
                var mean=(float)ai.bots.Where(b=>b.actor.Unit.team==1).Average(b=>b.decisions);
                Check(mean>0 && (tier==0 || mean>report.rates[tier-1]),"reaction cadence");
                report.rates.Add(mean);Save();
            }
            // Only the scout can see the bottom group. A visible defender cancels the trade.
            ai.difficulty=1;game.ResetRound();
            var attackers=ai.bots.Where(b=>b.actor.Unit.team==1).ToArray();
            var flank=game.structures.lanes.First(l=>l.team==0 && l.lane==2).waypoints.Last();
            for(int i=0;i<3;i++)Check(attackers[i].actor.Agent.Warp(flank+Vector3.right*i),"bottom group");
            game.Sight.Update(true);ai.Tick();
            Check(!ai.Trade(0,0,120),"hidden group");
            Check(game.Player.actor.Agent.Warp(flank),"bottom scout");
            game.Sight.Update(true);ai.Tick();
            Check(ai.Trade(0,0,120) && !ai.Trade(0,2,120) && !ai.Trade(0,1,120),"opposite push");
            ai.orders[0].defend=true;Check(!ai.Trade(0,0,120),"protect base");ai.orders[0].defend=false;
            var upper=game.structures.lanes.First(l=>l.team==0 && l.lane==0).waypoints.Last();
            Check(attackers[3].actor.Agent.Warp(upper) && ai.bots.First(b=>b.role==0 && b.actor.Unit.team==0).actor.Agent.Warp(upper),"top scout");
            game.Sight.Update(true);ai.Tick();
            Check(!ai.Trade(0,0,120),"visible defender");
            Finish(null);yield break;
        }
        if(args.Contains("-legionFive")) {
            ai.lineup=7;ai.position=1;
            Check(m.Select(Array.FindIndex(m.loadouts,h=>h.heroId=="202")) && m.EnterMap(),"lineup 8");
            Time.timeScale=3;
            float checkpoint=0;
            while(ai.Age<900 && !game.structures.MatchEnded) {
                if(ai.Age>=checkpoint) {Save();checkpoint+=30;}
                yield return null;
            }
            Save();
            foreach(var id in new[]{"448","502","506","509","510"}) {
                var row=report.actors.Single(x=>x.id==id);
                Check(row.team==1 && row.travel>50 && row.shots>0 && row.buys>0 && row.upgrades>0,id+" growth");
                Check(row.branches.Length>=2 && row.spells.All(x=>x>0),id+" active spells");
            }
            Check(report.actors.First(x=>x.id=="506").redirects>0,"spirit redirect");
            Check(report.actors.First(x=>x.id=="509").branches.Any(x=>x.StartsWith("flip=")),"second flip");
            Check(report.actors.First(x=>x.id=="510").branches.Any(x=>x.StartsWith("marked=")),"blink mark");
            Finish(null);yield break;
        }
        if(args.Contains("-legionPool")) {
            var played=new HashSet<string>();Time.timeScale=4;
            for(int i=0;i<14;i++) {
                ai.lineup=i>=12 ? i-5 : i%7;ai.position=i==13 ? 1 : i>=7 ? 4 : 3;
                Check(m.Select(Array.FindIndex(m.loadouts,h=>h.heroId==(i>=12 ? "202" : "510"))) && m.EnterMap(),"draft");
                yield return new WaitForSeconds(90);
                Save();
                foreach(var b in ai.bots) {
                    Check(b.travel>30 && b.buys>0 && (b.actor.Unit.shots>0 || b.spells.Sum()>0),b.actor.Loadout.heroName+" pool");
                    played.Add(b.actor.Loadout.heroId);
                }
                m.OpenMenu();yield return null;
            }
            report.played=played.OrderBy(x=>x).ToArray();Check(played.Count==66,"coverage");Finish(null);yield break;
        }
        Check(m.Select(Array.FindIndex(m.loadouts,h=>h.heroId=="202")) && m.EnterMap(),"enter");
        Time.timeScale=capture ? 1 : full ? 4 : 2;
        yield return null;
        var bots=ai.bots;
        Check(game.Heroes.Count==10 && bots.Count==9 && bots.Count(b=>b.actor.Unit.team==0)==4,"4+5");
        Check(game.Heroes.Select(a=>a.Loadout.heroId).Distinct().Count()==10 && game.Heroes.Select(a=>a.Progression).Distinct().Count()==10,"independent");
        Check(bots.All(b=>b.actor.Navigable && game.World.Contains(b.actor.Unit)),"navigation");
        if(capture) {
            yield return new WaitForSeconds(1);
            yield return Shot("spawn");
            Check(game.Sight.Buy(game.Player.actor),"fountain buy "+LegionMatch.Dist(game.Player.transform.position,ai.home[0]));
            var center=new Vector3(3.5f,0,.5f);
            Check(game.Player.actor.Agent.Warp(center),"center");
            m.rig.Inspect(center);game.Sight.Update(true);
            Check(game.Sight.Place(game.Player.actor,center+Vector3.right*3),"ward capture "+game.Sight.notice);
            Check(game.Sight.Sweep(game.Player.actor),"scan capture");yield return Shot("ward");
            ai.developer=true;ai.trace=true;game.Sight.Update(true);yield return Shot("developer");ai.trace=ai.developer=false;
            game.ResetRound();
            var planter=ai.bots.First(b=>b.actor.Unit.team==1).actor;
            Check(game.Sight.Buy(planter) && planter.Agent.Warp(center) && game.Sight.Place(planter,center+Vector3.right*1.85f) && planter.Recall(),"plant enemy ward");
            game.Sight.eyes.First().hideAt=Time.time;
            Check(game.Player.actor.Agent.Warp(center) && game.Sight.Sweep(game.Player.actor),"scan for removal");
            m.rig.Inspect(center);game.Player.actor.Stop();game.Sight.Update(true);
            yield return new WaitForSeconds(.8f);
            Check(game.Sight.Bag(game.Player.actor).removing!=null,"removal capture");yield return Shot("clear");
            game.ResetRound();yield return null;
            ai.Toggle();yield return Shot("teams");ai.Toggle();
            Time.timeScale=3;
            HeroActor duel=null;
            while(ai.Age<50 && !duel) {
                yield return null;
                duel=game.Heroes.FirstOrDefault(a=>a.Unit.team==1 && a.Unit.Alive && game.Seen(0,a.Unit) &&
                    game.Heroes.Any(b=>b.Unit.team==0 && b.Unit.Alive && LegionMatch.Dist(a.transform.position,b.transform.position)<7));
            }
            Check(duel,"visible fight");
            var buddy=game.Heroes.Where(a=>a.Unit.team==0 && a.Unit.Alive).OrderBy(a=>LegionMatch.Dist(a.transform.position,duel.transform.position)).First();
            m.rig.Inspect((buddy.transform.position+duel.transform.position)*.5f);
            Time.timeScale=1;yield return Shot("lane");
            m.rig.SetOverview(true);yield return Shot("fog");m.rig.SetOverview(false);
            m.OpenMenu();ai.lineup=7;yield return null;Check(m.EnterMap(),"new five");
            yield return new WaitForSeconds(.75f);ai.Toggle();yield return Shot("five");
            Finish(null);yield break;
        }
        yield return new WaitForSeconds(2);
        game.Pause(true);int count=bots.Sum(b=>b.decisions);
        yield return null;yield return null;
        Check(count==bots.Sum(b=>b.decisions),"pause");game.Pause(false);
        float save=0;
        while(ai.Age<(full ? 2400 : 225) && !game.structures.MatchEnded) {
            if(ai.Age>=save) {Save();save+=30;}
            yield return null;
        }
        Save();var rows=report.actors;
        foreach(var r in rows) {
            Check(r.decisions>50 && r.travel>40 && r.buys>0,r.hero+" move/shop");
            Check(r.shots>0 && r.spells.Sum()>0,r.hero+" combat");
        }
        for(int t=0;t<2;t++) {
            var side=rows.Where(r=>r.team==t);
            Check(side.Sum(r=>r.cs)>0,"lane "+t);
            Check(side.Any(r=>r.role=="打野" && r.monsters>0),"jungle "+t);
            Check(side.Sum(r=>r.upgrades)>0 && side.Max(r=>r.level)>1,"level "+t);
            Check(side.Sum(r=>r.groups)>0 && side.Sum(r=>r.focus)>0,"teamfight "+t);
        }
        Check(rows.Sum(r=>r.rotations)>0 && rows.Sum(r=>r.revivals)>0,"assist/revive");
        if(full)Check(game.structures.MatchEnded && game.structures.ResultCount==1,"victory");
        var old=bots.Select(b=>b.actor.Unit).ToArray();
        game.ResetRound();
        Check(game.Heroes.Count==10 && old.All(x=>!game.World.Contains(x)) && bots.All(b=>b.decisions==0 && b.actor.Progression.Level==1),"restart");
        if(!full) {
            // Isolated fixtures after the natural round has been saved.
            var top=game.structures.lanes.First(x=>x.team==0 && x.lane==0);
            var cover=bots.First(x=>x.role==0 && x.actor.Unit.team==0);
            Check(game.Player.actor.Agent.Warp(top.waypoints.Last()),"top waypoint");
            yield return new WaitForSeconds(6);
            Check(cover.lane==0,"short roam");
            yield return new WaitForSeconds(9);
            Check(cover.lane==1 && ai.Role=="上路","sustained swap");
            game.ResetRound();
            game.jungle.SpawnAllNow();
            var boss=game.jungle.Units.First(x=>x.nativeId=="47013");
            var jungler=bots.First(x=>x.role==4 && x.actor.Unit.team==0);
            var support=bots.First(x=>x.role==3 && x.actor.Unit.team==0);
            foreach(var b in new[]{jungler,support}) {
                b.actor.Progression.Earn(100000,0);
                Check(b.actor.Agent.Warp(boss.transform.position+Vector3.left*(b==jungler ? 3 : 5)),"river entry");
            }
            game.Sight.Update(true);ai.Plan(0,310);
            Check(ai.orders[0].river==boss,"select uncontested boss");
            ai.orders[0].next=Time.time+10;
            yield return new WaitForSeconds(4);
            Check(boss.health<boss.maxHealth && (jungler.state=="控龙" || support.state=="控龙"),"engage boss");
            var enemy=bots.First(x=>x.actor.Unit.team==1);
            Check(enemy.actor.Agent.Warp(boss.transform.position+Vector3.right*6),"contest");
            game.Sight.Update(true);ai.orders[0].next=0;ai.Plan(0,310);
            Check(!ai.orders[0].river,"disengage contested boss");
        }
        for(int i=0;i<6;i++) {
            m.OpenMenu();ai.position=i;yield return null;
            Check(bots.Count==0 && game.Heroes.Count==0,"clear");
            Check(m.Select(Array.FindIndex(m.loadouts,h=>h.heroId==new[]{"211","305","214","415","206","430"}[i])) && m.EnterMap(),"switch");
            Check(bots.Count==(i==5 ? 0 : 9) && !bots.Any(b=>b.role==i && b.actor.Unit.team==0),"fill "+i);
            yield return null;
        }
        Finish(null);
    }
}
