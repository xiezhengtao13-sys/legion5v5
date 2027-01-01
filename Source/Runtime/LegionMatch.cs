using System;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using Kind=CombatUnit.Kind;

public sealed partial class LegionMatch {
    [Serializable] internal class Cast { public string guard;public int slot;public float distance,wait;public string[] roles; }
    [Serializable] internal class Profile {
        public string id,source;public float danger,hp,mana,scan;public int[] levels,locks;public Cast[] casts;public string[] plan;
    }
    [Serializable] class Profiles { public Profile[] rows; }
    static readonly string[] roles={"上路","中路","下路","辅助","打野","练习"};
    // Curated position pools. The selected player always takes precedence.
    internal int lineup;
    static readonly string[] special={"448","506","509","502","510"};
    static readonly string[][] pools={
        new[]{"211","203","210","301","410","414","416","421","424","433","444","468","480","508"},new[]{"202","305","205","215","412","418","419","423","429","437","459","483","501","504"},
        new[]{"214","208","420","430","304","411","422","426","449","507","500","217"},new[]{"209","415","417","302","438","443","445","450","486","487"},
        new[]{"206","413","212","425","427","434","463","466","469","484","485"}
    };
    internal readonly List<LegionBrain> bots=new List<LegionBrain>();
    internal readonly CombatDemo game;
    internal readonly Vector3[] home=new Vector3[2];
    readonly Dictionary<string,Profile> profiles;
    internal int position;
    internal int[] kills=new int[2];
    internal int playerCS,playerKills;
    bool pinned;
    bool board=>pinned || (!game.Paused && Input.GetKey(KeyCode.Tab));
    internal void CloseBoard(){pinned=false;}
    internal bool Pinned=>pinned;
    internal Profile PlayerPlan=>profiles.TryGetValue(game.Player.actor.Loadout.heroId,out var plan) ? plan : null;
    internal int SuggestedSkill(HeroProgression p) {
        if(p.SkillPoints<1)return -1;
        var order=PlayerPlan?.levels;
        if(order!=null){
            if(p.Level>=1 && p.Level<=2 && order.Length>=p.Level && p.CanUpgrade(order[p.Level-1]))return order[p.Level-1];
            for(int i=2;i<order.Length;i++)if(p.CanUpgrade(order[i]))return order[i];
        }
        for(int i=2;i>=0;i--)if(p.CanUpgrade(i))return i;
        return -1;
    }
    public bool Enabled=>position<5;
    public string Role=>roles[game.RoundActive && position<3 ? occupied : position];
    internal float Age=>Time.time-game.structures.StartedAt;
    internal static float Dist(Vector3 a,Vector3 b) { a.y=b.y=0;return Vector3.Distance(a,b); }
    public LegionMatch(CombatDemo game,bool practice) {
        this.game=game;position=practice ? 5 : 1;
        profiles=JsonUtility.FromJson<Profiles>(LegionProfiles.Data).rows.ToDictionary(x=>x.id);
        // Override only the local copy. The original profile export stays intact.
        void Route(string id,params string[] items){profiles[id].plan=items;}
        Route("430","133002","421002","132001","131002","131001","131003");
        Route("302","421003","231001","233003","231002","233004","411001");
        Route("438","422001","233003","233004","231002","411001","231001");
        Route("445","421003","233003","233004","231002","131003","411001");
        Route("305","333001","421001","331001","332003","332002","332001");
        Route("202","333001","421001","333003","332003","331001","332002");
        Route("466","132003","421002","132001","131002","131006","131007");
        Route("443","132003","421002","131002","132001","131006","131007");
        Route("469","132003","421002","131002","132001","131006","131007");
        Route("510","132003","421002","131002","132001","131006","131007");
        Route("212","132003","421002","131002","132001","131006","131007");
        Route("487","133002","421002","132001","131002","131006","131007");
        Route("214","133002","421002","132001","131002","131006","131007");
        Route("420","133002","421002","132001","131002","131006","131007");
        Route("449","133002","421002","132001","131002","131006","131007");
        Route("422","133002","421002","132001","131002","131006","131007");
        Route("509","133002","421002","132001","131002","131006","131007");
        Route("425","132003","421003","131002","133002","131006","231002");
        Route("484","132003","421003","131002","133002","131006","231002");
        Route("427","132003","421003","131002","133002","131006","231002");
        Route("434","132003","421003","131002","133002","131006","231002");
        Route("501","333001","421001","331001","332003","332002","333004");
        Route("459","333001","421001","331001","332003","332002","333004");
        Route("418","333001","421001","331001","332003","332002","333004");
        Route("209","333001","421001","331001","332003","332002","333004");
        Route("412","333001","421001","331001","332003","332002","333004");
        Route("483","333001","421001","331001","332003","332002","333004");
        Route("506","333001","421001","331001","332003","332002","333004");
        Route("301","331001","421003","333003","232002","332003","332001");
        Route("416","331001","421003","333003","232002","332003","332001");
        Route("424","331001","421003","333003","232002","332003","332001");
        Route("468","331001","421003","333003","232002","332003","332001");
        Route("450","331001","421003","333003","232002","332003","332001");
        Route("480","331001","421003","333003","232002","332003","332001");
        Route("500","331001","421001","331003","332003","332001","332002");
        Route("205","331001","421001","331003","332003","332001","332002");
        Route("421","331001","421001","331003","332003","332001","332002");
        Route("426","331001","421001","331003","332003","332001","332002");
        Route("415","333001","421003","333003","233004","332003","332001");
        Route("419","333001","421003","333003","233004","332003","332001");
        Route("486","333001","421003","333003","233004","332003","332001");
        Route("217","331001","421001","333003","332003","332002","332001");
        Route("211","233003","422001","132003","231001","233001","231002");
        Route("203","233003","422001","132003","231001","233001","231002");
        Route("448","233003","422001","132003","231001","233001","231002");
        Route("502","233003","422001","132003","231001","233001","231002");
        Route("210","233003","422001","132003","231001","233001","231002");
        Route("206","132003","422001","131002","131006","233003","231002");
        Route("410","132003","422001","131002","131006","233003","231002");
        Route("413","132003","422001","131002","131006","233003","231002");
        Route("433","132003","422001","131002","131006","233003","231002");
        Route("444","132003","422001","131002","131006","233003","231002");
        Route("508","132003","422001","131002","131006","233003","231002");
        Route("304","133002","421002","131003","132001","131002","131006");
        Route("208","133002","421002","131003","132001","131002","131006");
        Route("507","133002","421002","131003","132001","131002","131006");
    }
    public void Menu(GUIStyle style) {
        GUI.Label(new Rect(604,69,89,35),"我的位置",new GUIStyle(GUI.skin.label){fontSize=17});
        if(GUI.Button(new Rect(446,65,127,38),"轮换阵容  "+(lineup+1),style))lineup=(lineup+1)%9;
        Options();
        position=GUI.Toolbar(new Rect(692,65,398,38),position,roles,style);
        Fill(new Rect(693+position*66.33f,100,64,3),mint);
    }
    MapLoadoutSelection.Loadout Choose(HashSet<string> used,int team,int role) {
        var list=pools[role];
        var candidates=Enumerable.Range(0,list.Length).Select(i=>list[(2*lineup+team+i)%list.Length]);
        if(lineup==7 && team==1 || lineup==8 && team==0)candidates=new[]{special[role]}.Concat(candidates);
        var id=candidates.First(h=>!used.Contains(h) && profiles.ContainsKey(h) && game.selection.loadouts.Any(s=>s.heroId==h));
        used.Add(id);
        return game.selection.loadouts.First(s=>s.heroId==id);
    }
    internal IEnumerable<MapLoadoutSelection.Loadout> Roster(string player) {
        var used=new HashSet<string>{player};
        if(Enabled)for(int team=0;team<2;team++)for(int role=0;role<5;role++)
            if(team!=0 || role!=position)yield return Choose(used,team,role);
    }
    public void Begin() { foreach(var step in Deploy()){} }
    internal IEnumerable<string> Deploy() {
        game.World.Died+=Death;
        pendingLane=occupied=position;observeAt=0;swapAfter=0;
        foreach(var plan in orders) {plan.next=plan.riverUntil=0;plan.river=null;plan.pit=null;plan.group=plan.defend=false;}
        var used=new HashSet<string>{game.Player.actor.Loadout.heroId};
        for(int team=0;team<2;team++) {
            home[team]=game.structures.Units.First(x=>x.team==team && x.kind==Kind.Fountain).transform.position;
            var axis=(game.structures.lanes.First(x=>x.team==team && x.lane==1).spawn-home[team]).normalized;
            // Leave room for allies leaving the fountain without pushing the player past shop range.
            if(team==0 && NavMesh.SamplePosition(home[0]+Vector3.Cross(axis,Vector3.up)*2,out var pad,2,NavMesh.AllAreas)
                && Dist(pad.position,home[0])<game.structures.rules.fountainRadius-1 && game.Player.actor.Agent.Warp(pad.position))
                game.Player.spawn=pad.position;
            for(int role=0;role<5;role++) {
                if(team==0 && role==position) continue;
                var look=Choose(used,team,role);
                var id=look.heroId;
                var p=home[team]+axis*(2+role%2)+Vector3.Cross(axis,Vector3.up)*(role-2)*1.25f;
                if(!NavMesh.SamplePosition(p,out var hit,6,NavMesh.AllAreas)) throw new Exception("No walkable fountain "+team);
                var actor=game.SpawnHero(look,team,hit.position,look.heroName);
                bots.Add(new LegionBrain(this,actor,profiles[id],role,roles[role]));
                if(bots.Count%2==0)yield return "部署双方英雄";
            }
        }
    }
    public void Clear() {
        ResetFocus();game.World.Died-=Death;tracks.Clear();bots.Clear();pinned=false;playerCS=playerKills=kills[0]=kills[1]=0;
    }
    void Death(CombatUnit victim,CombatUnit source) {
        if(!source || source.team==victim.team || source.team>1 || victim.IsProjection) return;
        if(victim.actor) kills[source.team]++;
        if(source==game.Player) {
            if(victim.actor) playerKills++;
            if(victim.kind==Kind.Minion) playerCS++;
        }
        foreach(var b in bots) if(source==b.actor.Unit) b.Scored(victim);
    }
    // Both teams see the same public tower/creep state. Re-evaluate periodically
    // instead of sending nine agents to independently scan the map every frame.
    internal class Orders { public float next;public int lane;public CombatUnit target,river;public BattleJungle.Camp pit;public float riverUntil;public Vector3 point;public bool group,defend; }
    internal readonly Orders[] orders={new Orders(),new Orders()};
    int pendingLane,occupied;
    float observeAt,swapAfter;
    // Wait for sustained presence near a lane. A short gank should not swap jobs.
    void BalanceLanes() {
        if(!game.Player.Alive || Dist(game.Player.transform.position,home[0])<19 || Time.time<swapAfter) {observeAt=Time.time;return;}
        Vector3 here=game.Player.transform.position;
        int nearest=-1;float best=11;
        foreach(var route in game.structures.lanes) {
            Vector3 from=route.spawn;
            foreach(var to in route.waypoints) {
                var line=to-from;
                var q=from+line*Mathf.Clamp01(Vector3.Dot(here-from,line)/Mathf.Max(.01f,line.sqrMagnitude));
                float d=Dist(here,q);
                if(d<best) {nearest=route.lane;best=d;}
                from=to;
            }
        }
        if(nearest<0 || nearest==occupied || pendingLane!=nearest) {pendingLane=nearest;observeAt=Time.time;return;}
        if(Time.time-observeAt<12)return;
        var cover=bots.Find(x=>x.actor.Unit.team==0 && x.role<3 && x.lane==nearest);
        if(cover==null)return;
        cover.Reassign(occupied);occupied=nearest;swapAfter=Time.time+35;
    }
    internal void Plan(int team,float age) {
        var plan=orders[team];if(Time.time<plan.next)return;
        plan.next=Time.time+1;plan.group=plan.defend=false;plan.target=null;
        var previous=plan.pit;plan.river=null;plan.pit=null;
        if(team==0 && position<3 && Age<300)BalanceLanes();
        if(age<100)return;
        var s=game.structures;
        var baseUnit=s.Units.First(x=>x.kind==Kind.Crystal && x.team==team);
        var threat=s.Units.Where(x=>x.kind==Kind.Minion && x.Alive && x.team!=team && game.Seen(team,x) && Dist(x.transform.position,baseUnit.transform.position)<19)
            .OrderBy(x=>Dist(x.transform.position,baseUnit.transform.position)).FirstOrDefault();
        bool open=s.Units.Any(x=>x.team!=team && x.kind==Kind.Barracks && !x.Alive);
        if(threat && !open) {
            plan.defend=true;plan.point=threat.transform.position;plan.lane=threat.lane;return;
        }
        // Only divert from intact lanes when the river is safe and reinforcements exist.
        if(!open && age>=300 && game.jungle!=null) {
            foreach(var pit in game.jungle.Camps) {
                var id=pit.members[0].data.monster;
                if(id!="47012" && id!="47013" || game.Sight.Expected(team,pit)>Time.time)continue;
                var q=pit.center;bool major=id=="47012";
                var monster=pit.members[0].unit;
                if(!monster || !game.Seen(team,monster))monster=null;
                if(monster && (!monster.Alive || monster.neutralReturning))continue;
                int allies=0,foes=0;
                bool holding=previous==pit && Time.time<plan.riverUntil;
                if(previous!=null && previous!=pit && Time.time<plan.riverUntil)continue;
                foreach(var a in game.Heroes) {
                    if(!a.Unit.Alive)continue;
                    float d=Dist(a.transform.position,q);
                    if(a.Unit.team!=team) { if(game.Seen(team,a.Unit) && d<19)foes++;continue; }
                    if(d<(holding ? 48 : 45) && a.Progression.Level>=(major ? 7 : 4) &&
                        a.Unit.health>a.Unit.maxHealth*(holding ? .33f : .55f) &&
                        (a.Unit.player ? d<12 : bots.Any(b=>b.actor==a && (b.role==1 || b.role>=3 || b.role==2))))allies++;
                }
                var j=bots.Find(b=>b.role==4 && b.actor.Unit.team==team);
                if(j==null || !j.actor.Unit.Alive || j.actor.Unit.health<j.actor.Unit.maxHealth*.38f || Dist(j.actor.transform.position,q)>43 || foes!=0 || allies<(major ? 3 : 2))continue;
                plan.pit=pit;plan.river=monster;if(!holding)plan.riverUntil=Time.time+23;return;
            }
        }
        int best=99;
        foreach(int lane in new[]{1,0,2}) {
            int count=s.Units.Count(x=>x.kind==Kind.Tower && x.team!=team && x.lane==lane && x.Alive);
            if(count<best) {best=count;plan.lane=lane;}
        }
        if(!open && best>0 && (Age<360 || (Age-360)%150>70))return;
        plan.group=true;plan.river=null;
        // The barracks opens a short window. Focus one gate tower at a time,
        // then the exposed crystal, even if another barracks is closer.
        var target=open ? s.Units.Where(x=>x.team!=team && x.Alive && !s.IsProtected(x) &&
                (x.kind==Kind.Crystal || x.kind==Kind.Tower && x.tier==4)).OrderBy(x=>x.health).FirstOrDefault()
            : s.Objective(team,plan.lane,home[team]);
        plan.target=target;
        if(!target) {plan.group=false;return;}
        var lead=s.Units.Where(x=>x.Alive && x.kind==Kind.Minion && x.team==team && x.lane==plan.lane)
            .OrderBy(x=>Dist(x.transform.position,target.transform.position)).FirstOrDefault();
        plan.point=target.transform.position;
        if(!open && lead && target.kind==Kind.Tower && Dist(lead.transform.position,target.transform.position)>12)
            plan.point=Vector3.MoveTowards(target.transform.position,lead.transform.position,13);
    }
    public void Tick() {
        if(!Enabled || bots.Count==0)return;
        Observe();Plan(0,Age);Plan(1,Age);SelectFocus();foreach(var b in bots)b.Tick();
    }
    public void Toggle() { pinned=!pinned; }
    public void Draw() {
        if(!board && !developer)return;
        var text=new GUIStyle(GUI.skin.label){fontSize=16,alignment=TextAnchor.MiddleLeft};
        var old=GUI.color;
        void Panel(float x,float y,float w,float h) {
            GUI.color=new Color(.023f,.064f,.094f,.96f);GUI.DrawTexture(new Rect(x,y,w,h),Texture2D.whiteTexture);GUI.color=old;
        }
        if(developer) {
        Panel(14,421,300,137);
        Panel(990,290,275,96);
        GUI.Label(new Rect(1002,299,256,80),"开发者  ·  视野调试   "+Spot()+"\n草区 "+game.Sight.Brush(game.Player.transform.position)+" / "+game.Sight.Patches+"    导航点 "+game.Sight.hides.Count+"\n伏击 "+bots.Sum(b=>b.ambushes)+"   侦查 "+bots.Sum(b=>b.searches)+"   换线推进 "+bots.Sum(b=>b.trades),new GUIStyle(text){fontSize=14});
        GUI.Label(new Rect(28,429,270,29),"5v5  ·  "+Role+"       击杀   "+kills[0]+"   /   "+kills[1],text);
        GUI.Label(new Rect(28,460,274,29),"补兵  "+playerCS+"     队友存活  "+bots.Count(b=>b.actor.Unit.team==0 && b.actor.Unit.Alive)+" / 4",text);
        var sight=game.Sight;
        GUI.Label(new Rect(28,494,277,29),"AI 接近 "+bots.Sum(x=>sight.Bag(x.actor).approaches)+"   读条 "+bots.Sum(x=>sight.Bag(x.actor).begins)+"   打断 "+bots.Sum(x=>sight.Bag(x.actor).interrupts),new GUIStyle(text){fontSize=14});
        GUI.Label(new Rect(28,522,280,28),"F10 玩家界面   ·   "+tiers[difficulty]+"   可见 "+game.Sight.visibleEnemies+"/5",text);
        }
        if(!board)return;
        Panel(335,144,640,410);
        for(int t=0;t<2;t++) {
            int y=149+t*200;
            GUI.color=t==0 ? new Color(.45f,.87f,1) : new Color(1,.65f,.54f);
            void Header(int x,string title){GUI.Label(new Rect(x,y,90,30),title,text);}
            Header(352,t==0 ? "我方" : "敌方");Header(423,"英雄");Header(548,"等级");
            Header(615,"击杀 / 死亡");Header(711,"补兵");Header(762,"装备");Header(904,"状态");
            GUI.color=old;
            for(int r=0;r<5;r++) {
                var b=bots.Find(x=>x.role==r && x.actor.Unit.team==t);
                var a=b==null ? game.Player.actor : b.actor;
                var p=a.Progression;
                int row=y+30+r*32;
                void Col(int x,string v) { GUI.Label(new Rect(x,row,132,28),v,text); }
                if(b==null) GUI.color=new Color(1,.85f,.45f);
                Col(352,r>=3 ? roles[r] : roles[b==null ? occupied : b.lane]);Col(423,a.Loadout.heroName);Col(548,p.Level.ToString());
                Col(615,(b==null ? playerKills : b.kills)+" / "+a.Deaths);
                Col(711,(b==null ? playerCS : b.cs).ToString());for(int j=0;j<p.Inventory.Count;j++)
                    game.progression.DrawIcon(new Rect(762+j*23,row+2,22,22),game.progression.Data.FindItem(p.Inventory[j]));
                Col(904,!developer && t==1 && !game.Seen(0,a.Unit) ? "视野外" : !a.Unit.Alive ? "复活 "+Mathf.CeilToInt(a.Unit.respawnAt-Time.time) : b==null ? "玩家" : b.state);
                GUI.color=old;
            }
        }
    }
}
