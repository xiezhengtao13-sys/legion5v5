using System;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using Kind=CombatUnit.Kind;
using static LegionMatch;

// One decision clock, purchase cursor, route and target per actor. All commands go
// through HeroActor and HeroProgression, including revives and fountain trading.
internal sealed partial class LegionBrain {
    readonly LegionMatch match;
    readonly CombatDemo game;
    readonly Profile profile;
    internal readonly HeroActor actor;
    internal readonly int role;
    internal readonly string title;
    internal int lane {get;private set;}
    readonly int team;
    readonly CombatUnit u;
    readonly HeroProgression p;
    readonly HeroSkills skills;
    Vector3[] path;
    internal int kills,cs,monsters,buildings,buys,upgrades,decisions,groups,rotations,retreats,focus,items,finishes;
    internal int[] spells=new int[3];
    internal string state="出发";
    internal float travel;
    int point,step,shopBalance;
    float next,castAt,shopAt,repath,breakUntil,breakReady,lastCombat,rotateUntil,rotateReady;
    bool returning;
    Vector3 prev,goal,assist;
    BattleJungle.Camp camp;
    Vector3 pos=>u.transform.position;
    float hp=>u.health/u.maxHealth;
    float now=>Time.time;
    float Range(CombatUnit a)=>Dist(pos,a.transform.position);
    internal LegionBrain(LegionMatch m,HeroActor a,Profile data,int role,string title) {
        match=m;game=m.game;actor=a;u=a.Unit;skills=a.Skills;p=a.Progression;
        this.role=role;this.title=title;team=u.team;lane=role==3 ? 2 : role==4 ? 1 : role;profile=data;
        var r=game.structures.lanes.First(l=>l.team==team && l.lane==lane);
        path=new[]{r.spawn}.Concat(r.waypoints).ToArray();
        next=now+.025f*m.bots.Count;prev=pos;
    }
    internal void Reassign(int replacement) {
        lane=replacement;
        var route=game.structures.lanes.First(x=>x.team==team && x.lane==lane);
        path=new[]{route.spawn}.Concat(route.waypoints).ToArray();
        point=Enumerable.Range(0,path.Length).OrderBy(i=>Dist(pos,path[i])).First();
        rotateUntil=0;rotateReady=now+12;rotations++;state="补位";
    }
    internal void Scored(CombatUnit t) {
        if(t.actor)kills++;
        if(t.kind==Kind.Minion)cs++;
        if(t.kind==Kind.Monster) {monsters++;if(t.nativeId=="47012" || t.nativeId=="47013")epicKills++;}
        if(t.kind==Kind.Tower || t.kind==Kind.Crystal || t.kind==Kind.Barracks)buildings++;
    }
    bool Purchase(string id,int depth=0) {
        if(depth>1)return false;
        if(p.Buy(id)) {buys++;return true;}
        var item=game.progression.Data.FindItem(id);
        if(item==null)return false;
        // Quote credits direct components only. A deeper part can strand the last slot.
        var owned=p.Inventory.ToList();
        foreach(var part in item.ingredients) {
            if(owned.Remove(part))continue;
            if(Purchase(part,depth+1))return true;
        }
        return false;
    }
    void Shop() {
        if(now<shopAt)return;
        shopAt=now+1;Restock();
        for(int i=0;i<8 && step<profile.plan.Length;i++) {
            string id=profile.plan[step];
            if(p.Inventory.Contains(id)) {step++;continue;}
            if(!Purchase(id))break;
        }
        shopBalance=p.Gold;
    }
    void Grow() {
        if(p.SkillPoints==0)return;
        var order=profile.levels;
        if(order.Length>=2 && p.Level<=2 && p.CanUpgrade(order[p.Level-1])) {
            if(p.Upgrade(order[p.Level-1]))upgrades++;
            return;
        }
        foreach(int slot in order.Skip(2).Concat(new[]{2,0,1}))
            if(p.CanUpgrade(slot) && p.Upgrade(slot)) {upgrades++;return;}
    }
    void Walk(Vector3 to,string action) {
        state=action;
        if(!actor.Navigable || u.MovementLocked)return;
        if(Dist(pos,to)<.8f) { if(actor.AttackTarget || actor.Agent.hasPath) actor.Stop();return; }
        if(!actor.AttackTarget && now<repath && actor.Agent.hasPath && Dist(goal,to)<2)return;
        goal=to;repath=now+1.25f;
        if(!actor.MoveTo(to) && NavMesh.SamplePosition(to,out var hit,6,NavMesh.AllAreas))actor.MoveTo(hit.position);
    }
    void Rest() {
        if(!returning) {SkipCamp(18);retreats++;returning=true;point=0;camp=null;rotateUntil=0;}
        state="回城";
        if(Escape())return;
        if(now-Mathf.Max(lastCombat,hurtAt)>3 && actor.Recall()) {shopAt=0;return;}
        Walk(u.spawn,"撤退");
    }
    void Lane() {
        // Resume from the nearest reached waypoint after a rotation.
        for(int i=point+1;i<path.Length;i++)if(Dist(pos,path[i])<6)point=i;
        while(point<path.Length && Dist(pos,path[point])<3.2f)point++;
        if(point<path.Length) {Walk(path[point],"分路");return;}
        var target=game.structures.Objective(team,lane,pos);
        if(target)Walk(game.structures.Approach(target,pos),"推进");
        else Walk(path[path.Length-1],"守线");
    }
    // A struggling jungler can use safe waves or small camps until they recover.
    bool LanerNearby(CombatUnit creep){
        foreach(var ally in game.Heroes)
            if(ally!=actor && ally.Unit.team==team && ally.Unit.Alive && !ally.Travelling &&
               Dist(ally.transform.position,creep.transform.position)<ally.Unit.range+3)return true;
        return false;
    }
    bool UnderLevel(){
        if(role!=4 || Tier==0 || match.Age<100 || match.orders[team].defend)return false;
        int ahead=0;
        foreach(var mate in game.Heroes)
            if(mate.Unit.team==team && mate.Progression && mate.Progression.Level>=p.Level+2)ahead++;
        return ahead>=2;
    }
    // Remember each rejected camp independently. One unsafe pack must not
    // make the previously rejected pack eligible again on the next tick.
    Dictionary<int,float> skipped;
    int farmXP,farmLevel;
    float progressAt,waveUntil,routeCheck;
    void SkipCamp(float duration){
        if(camp==null)return;
        if(skipped==null)skipped=new Dictionary<int,float>();
        skipped[camp.id]=now+duration;
        camp=null;
    }
    bool Available(int id)=>skipped==null || !skipped.TryGetValue(id,out var end) || now>=end;
    void TrackFarm(){
        if(farmLevel==p.Level && farmXP==p.Experience)return;
        farmLevel=p.Level;farmXP=p.Experience;progressAt=now;
    }
    bool RecoverWave(CombatUnit creep,bool last){
        if(now>=waveUntil){
            if(now-progressAt<35 || camp!=null && camp.target==u)return false;
            SkipCamp(35);waveUntil=now+38;progressAt=now;routeCheck=0;
            rotateUntil=0;point=0;
        }
        // Stay on the friendly side and share experience if the laner is present.
        if(creep && SafeLanding(creep.transform.position)){
            if(LanerNearby(creep))GuardWave(creep);
            else Fight(creep,last ? "补刀" : "补发育");
            return true;
        }
        if(now>=routeCheck){
            routeCheck=now+1.5f;
            float best=float.MaxValue;
            foreach(var x in game.structures.Units){
                if(!x || !x.Alive || x.kind!=Kind.Minion || x.team==team || !game.Seen(team,x))continue;
                var q=x.transform.position;
                float d=Dist(pos,q);
                if(d>=best || Dist(q,u.spawn)>Dist(q,match.home[1-team])+5 || !SafeLanding(q))continue;
                best=d;waveGoal=Vector3.MoveTowards(q,u.spawn,3);
            }
            hasWave=best<float.MaxValue;
        }
        if(hasWave && Dist(pos,waveGoal)>1)Walk(waveGoal,"补发育");
        else Lane();
        return true;
    }
    bool hasWave;
    Vector3 waveGoal;
    bool Jungle() {
        if(role!=4 || match.Age<14 || game.jungle==null)return false;
        bool recover=UnderLevel();
        if(recover && now<waveUntil)return false;
        if(camp!=null && game.Sight.Lit(team,camp.center) && camp.returning)SkipCamp(12);
        if(camp==null || game.Sight.Expected(team,camp)-now>18) {
            camp=game.jungle.Camps.Where(c=>(!game.Sight.Lit(team,c.center) || !c.returning) && Available(c.id) && game.Sight.Expected(team,c)-now<=18
                && Dist(c.center,match.home[team])<Dist(c.center,match.home[1-team])
                && c.members.All(x=>x.data.monster!="47012" && x.data.monster!="47013"))
                .OrderBy(c=>Dist(pos,c.center)+Mathf.Max(0,game.Sight.Expected(team,c)-now)*2+(c.members.Any(x=>x.data.monster=="47001" || x.data.monster=="47003") ? p.Level<3 || recover ? 50 : -12 : 0)).FirstOrDefault();
        }
        if(camp==null)return false;
        var foe=camp.members.Select(x=>x.unit).Where(x=>x && x.Alive && game.Seen(team,x) && game.CanDamage(u,x)).OrderBy(x=>x.health).FirstOrDefault();
        if(foe && recover && Range(foe)<11 && camp.target!=u){
            float incoming=0;
            foreach(var m in camp.members)
                if(m.unit && m.unit.Alive && game.Seen(team,m.unit))
                    incoming+=m.unit.damage/Mathf.Max(.25f,m.unit.interval);
            float seconds=foe.health/Mathf.Max(1,u.damage)*u.interval;
            if(incoming*seconds>u.health*.72f){
                SkipCamp(16);return false;
            }
        }
        if(!foe || Range(foe)>11) Walk(camp.center,"巡野");
        else Fight(foe,"打野");
        return true;
    }
    bool Rotate() {
        if(now<rotateUntil && rescue && now>=rotationCheck) {
            rotationCheck=now+.6f;
            if(!Distress(rescue)) {rotateUntil=0;rotateReady=now+2;rescue=null;}
            else assist=rescue.transform.position;
        }
        if(now>=rotateUntil && now>=rotateReady) {
            rescue=null;rotateReady=now+1;
            float best=0;
            foreach(var ally in game.Heroes) {
                if(ally==actor || ally.Unit.team!=team || !ally.Unit.Alive)continue;
                var q=ally.transform.position;float d=Dist(pos,q);
                if(d<12 || d>(role==3 && p.Level<4 ? 24 : role>=3 ? 48 : 32))continue;
                int pressure=game.Heroes.Count(e=>e.Unit.team!=team && e.Unit.Alive && game.Seen(team,e.Unit) && Dist(e.transform.position,q)<12);
                if(pressure==0 || role<3 && pressure<2 || Tier==0 && pressure<2)continue;
                int help=game.Heroes.Count(a=>a.Unit.Alive && a.Unit.team==team && Dist(a.transform.position,q)<12);
                if(pressure>help+1 || hp<.48f || Tier==2 && help>pressure+1)continue;
                float score=pressure*(Tier==2 ? 46 : 38)-d+25*(1-ally.Unit.health/ally.Unit.maxHealth);
                if(Tier>0 && game.Sight.NearWard(team,q,9))score+=5;
                if(Tier==2 && ally.Unit.range>=5 && ally.Unit.health<ally.Unit.maxHealth*.65f)score+=12;
                if(score<=best)continue;
                best=score;assist=q;rescue=ally;
            }
            // Mid-game rendezvous at the foremost mid wave. Offlaners continue
            // split-pushing outside this window, junglers finish engaged camps.
            if(best==0 && (role!=3 || p.Level>=4) && match.Age>=130 && (match.Age-130)%95<31) {
                var wave=game.structures.Units.Where(x=>x.Alive && x.kind==Kind.Minion && x.team==team && x.lane==1)
                    .OrderBy(x=>Dist(x.transform.position,match.home[1-team])).FirstOrDefault();
                assist=wave ? wave.transform.position : game.structures.lanes.First(x=>x.lane==1).waypoints.Last();
                if(Dist(pos,assist)>12)best=1;
            }
            if(best>0) {if(rescue)rescues++;rotations++;rotateUntil=now+Mathf.Clamp(Dist(pos,assist)/actor.BaseSpeed+2,4,20);rotateReady=rotateUntil+10;}
        }
        if(now>=rotateUntil)return false;
        if(Dist(pos,assist)<4) {rotateUntil=0;return false;}
        Walk(assist,"支援");return true;
    }
    // Test a limited set of centres without allocating lists on each decision.
    readonly Vector3[] cluster=new Vector3[5];
    bool GroupAim(CombatUnit primary,HeroSkills.Definition skill,ref Vector3 aim){
        int count=1;
        cluster[0]=aim;
        float lead=Mathf.Clamp(skill.warmup+.1f,.12f,.36f);
        float margin=skill.radius*.86f;
        foreach(var hero in game.Heroes){
            var enemy=hero.Unit;
            if(enemy==primary || enemy.team==team || !enemy.Alive || !game.Seen(team,enemy) || !game.CanDamage(u,enemy))continue;
            var predicted=enemy.transform.position;
            if(hero.Navigable)predicted+=Vector3.ClampMagnitude(hero.Agent.velocity*lead,1.25f);
            if(Dist(predicted,aim)>margin*2)continue;
            cluster[count++]=predicted;
            if(count==cluster.Length)break;
        }
        if(count<2)return false;
        var best=aim;int covered=1;
        for(int i=0;i<count;i++){
            var center=Vector3.MoveTowards(pos,(aim+cluster[i])*.5f,skill.range);
            if(Dist(center,aim)>margin)continue;
            int hits=1;
            for(int j=1;j<count;j++)if(Dist(center,cluster[j])<=margin)hits++;
            if(hits>covered){best=center;covered=hits;}
        }
        aim=best;return covered>1;
    }
    bool Cast(int slot,CombatUnit t,float distance,float wait,Vector3? aimAt=null) {
        if(slot<0 || slot>2 || skills.Remaining(slot)>0)return false;
        var s=actor.Loadout.skills[slot];
        if(!skills.BotRepeat(slot) && skills.Mana<s.cost || t.kind!=Kind.Hero && slot==2)return false;
        float reach=distance>0 ? distance : s.range>0 ? s.range : Mathf.Max(s.radius,u.range);
        if(skills.LevelLocked(s))return false;
        if(s.mode=="global"){
            // Save the team-wide strike for a finisher or a real engagement.
            reach=15;
            bool finish=false;int engaged=0;
            foreach(var other in game.Heroes){
                var victim=other.Unit;
                if(victim.team==team || !victim.Alive || !game.Seen(team,victim) || victim.Stasis)continue;
                if(victim.health<=s.baseDamage*.72f && game.IncomingBasic(victim,team,.35f,null)<victim.health)finish=true;
                if(other.AttackTarget && other.AttackTarget.actor || Range(victim)<8)engaged++;
            }
            if(!finish && engaged<2 && t.health>t.maxHealth*.35f)return false;
        }
        if(s.mode=="spin" || s.mode=="storm" || s.mode=="blades" || s.mode=="cleave" || s.mode=="double")reach=Mathf.Max(2,s.radius);
        if(Range(t)>reach+.35f)return false;
        var aim=t.transform.position;
        if(Tier>0 && t.actor && t.actor.Navigable && (s.mode=="line" || s.mode=="zone" || s.mode=="bind" || s.mode=="bolt"))
            aim+=Vector3.ClampMagnitude(t.actor.Agent.velocity*(Tier==2 ? .28f : .2f),1.25f);
        bool chain=Tier==2 && t.actor && !skills.BotRepeat(slot) &&
            (s.control>.05f || s.root>.05f || s.fear>.05f) && t.health>u.damage*1.2f;
        float delay=Mathf.Clamp(s.warmup,0,.6f);
        if(chain && match.SaveControl(t,delay))return false;
        if(Tier==2 && t.actor && !skills.BotRepeat(slot) && slot==2 && s.mode!="global" &&
           t.health<=game.IncomingBasic(t,team,Mathf.Clamp(delay+.1f,.2f,.5f),null))return false;
        bool grouped=Tier==2 && !aimAt.HasValue && t.actor && s.mode=="zone" && s.radius>0 &&
            s.range>0 && !skills.BotRepeat(slot) && GroupAim(t,s,ref aim);
        if(!actor.Cast(slot,aimAt ?? aim,t))return false;
        if(grouped)match.zonePlans++;
        if(chain)match.ClaimControl(t,delay);
        castAt=now+(wait>0 ? wait : .65f);spells[slot]++;return true;
    }
    // Yield only if another laner can actually farm this wave. A roaming jungler or a recalling ally cannot.
    bool YieldToLaner(CombatUnit creep){
        if(role!=3 || !creep || creep.kind!=Kind.Minion || match.orders[team].defend)return false;
        foreach(var ally in game.Heroes){
            if(ally==actor || !ally.Unit.Alive || ally.Unit.team!=team || ally.Travelling || ally.Unit.AttackLocked)continue;
            if(ally.Unit.range<5 && ally.AttackTarget!=creep)continue;
            bool jungler=ally.Unit==game.Player && match.position==4;
            foreach(var b in match.bots)if(b.actor==ally){jungler=b.role==4;break;}
            if(jungler)continue;
            if(Dist(ally.transform.position,creep.transform.position)>ally.Unit.range+2.5f)continue;
            if(ally.AttackTarget==creep || match.Age<360 || creep.health<=3*(u.damage+ally.Unit.damage))return true;
        }
        return false;
    }
    void GuardWave(CombatUnit creep){
        if(actor.AttackTarget && actor.AttackTarget.kind==Kind.Minion)actor.Stop();
        yields++;state="让兵";
        float radius=game.progression.Data.experienceRadius;
        if(Range(creep)>radius*.85f)
            Walk(Vector3.MoveTowards(creep.transform.position,u.spawn,radius*.6f),"护线");
        else if(actor.Navigable && actor.Agent.hasPath && Range(creep)<radius*.7f)actor.Stop();
    }
    void Fight(CombatUnit t,string action) {
        state=action;lastCombat=now;
        if(action=="补刀") {if(actor.AttackTarget!=t)actor.Attack(t);return;}
        if(t.kind==Kind.Hero && Range(t)<5) {
            foreach(var id in p.Inventory) {
                if(id=="332001" && hp>.23f || id=="131007" || id=="411001" && Range(t)>ArmoryRules.GuardRange)continue;
                if(ArmoryRules.Cooldown(id)>0 && p.RemainingItem(id)<=0 && p.UseItem(id,t)) {items++;return;}
            }
        }
        if(now>=castAt) {
            if(t.actor && profile.source=="adapted") {
                if(Special(t))return;
            } else if(t.actor) {
                foreach(var rule in profile.casts)
                    if((rule.roles.Length==0 || rule.roles.Contains("EROLE_HERO")) && Cast(rule.slot,t,rule.distance,rule.wait))return;
                for(int i=2;i>=0;i--)if(!profile.casts.Any(x=>x.slot==i) && Cast(i,t,0,1))return;
            } else if(t.kind==Kind.Monster || t.kind==Kind.Minion && t.health>u.damage*1.5f && skills.Mana>actor.MaxMana*.55f) {
                for(int i=0;i<2;i++) {
                    if(profile.source=="adapted" && (i==1 && (profile.id=="510" || profile.id=="509" || profile.id=="448") ||
                        i==0 && profile.id=="502"))continue;
                    if(Cast(i,t,0,1.3f))return;
                }
            }
        }
        if(actor.AttackTarget!=t)actor.Attack(t);
    }
    internal void Tick() {
        if(now<next || !actor.Active || actor.Travelling)return;
        next=now+Think(Tier)+.013f*((u.instanceId+decisions)%5);decisions++;
        float moved=Dist(prev,pos);if(moved<5)travel+=moved;prev=pos;
        if(!u.Alive) {until=searchUntil=0;state="阵亡";returning=false;point=0;rotateUntil=0;camp=null;return;}
        if(hits!=u.hitsReceived) {hurtAt=now;hits=u.hitsReceived;}
        if(role==3 && u.WindingUp && !u.AttackLocked && now>=u.tauntUntil && YieldToLaner(u.pendingTarget))
            actor.Stop();
        if(u.AttackLocked || now<u.tauntUntil || skills.Busy || skills.Channeling || skills.Spinning || skills.Dashing || u.WindingUp)return;
        if(game.ShoppingTime){Shop();state="备战";return;}
        if(role==4)TrackFarm();
        Grow();
        bool home=game.progression.InShop(u);
        if(home) {
            Shop();
            if(hp<.91f || actor.MaxMana>0 && skills.Mana<actor.MaxMana*.65f) {state="补给";actor.Stop();return;}
            returning=false;
        }
        if(!home && (returning || hp<(profile.hp>0 ? profile.hp : .26f) ||
            actor.MaxMana>0 && skills.Mana<actor.MaxMana*(profile.mana>0 ? profile.mana : .1f) && now-lastCombat>2 ||
            step<profile.plan.Length && p.Gold>=900 && p.Gold>=shopBalance+350 && now-lastCombat>6 && !match.orders[team].defend)) { Rest();return; }
        if(now<breakUntil) {Walk(goal,"拉开");return;}
        CombatUnit hero=null,creep=null,building=null,tower=null;
        int friends=0,enemies=0,locks=0;
        float best=999,min=999,structure=999,scan=profile.scan>0 ? profile.scan : 15;
        bool last=false;
        foreach(var a in game.Heroes) {
            var x=a.Unit;
            if(a==actor || !x.Alive || !game.Seen(team,x) || Range(x)>scan)continue;
            if(x.team==team) {friends++;continue;}
            if(!game.CanDamage(u,x))continue;
            enemies++;
            int allies=0;
            foreach(var y in game.Heroes)
                if(y!=actor && y.Unit.team==team && y.Unit.Alive && y.AttackTarget==x && Range(y.Unit)<scan &&
                   Dist(y.transform.position,x.transform.position)<=y.Unit.range+3)allies++;
            bool threatens=a.AttackTarget && a.AttackTarget.actor && a.AttackTarget.team==team &&
                (a.AttackTarget.health<a.AttackTarget.maxHealth*.5f || a.AttackTarget.range>=5) &&
                Dist(a.transform.position,a.AttackTarget.transform.position)<x.range+2;
            float gap=Mathf.Max(0,Range(x)-u.range-x.HitRadius);
            bool open=gap==0 && game.InRange(u,x);
            bool caught=x.stunUntil>now || x.rootUntil>now;
            float score=Range(x)+x.health/x.maxHealth*8-Mathf.Min(allies,2)*(Tier==2 ? 4 : Tier==0 ? 1 : 3)
                -(actor.AttackTarget==x ? 2 : 0)-(threatens && role==3 ? 6 : threatens && Tier==2 ? 4 : 0)
                -(Tier>0 && x.Invisible && game.Sight.Detected(team,x.transform.position) ? 4 : 0)
                -(Tier==2 && allies>0 && x.health<x.maxHealth*.4f ? 3 : 0)-(caught ? 2 : 0);
            if(Tier>0){
                // Prefer targets we can actually reach. A far backliner must not pull a ranged hero through the frontline.
                score+=gap*(u.range>=5 ? 1.35f : .5f);
                if(open)score-=3;
                if(match.Focus(team,x) && (open || gap<2.8f && hp>.5f) && !(role==3 && threatens==false && hp<.45f))
                    score-=open ? 6 : 3;
                if(threatens && (role==3 || role==0) && gap<3)score-=4;
                if(open && x.health<=game.ResolveDamage(u,x,u.damage,0,null,true))score-=8;
                if(open && x.range>=5 && !caught)score-=1;
            }
            if(score<best) {hero=x;best=score;}
        }
        foreach(var x in game.structures.Units) {
            if(!x || !x.Alive || x.team==team || !game.Seen(team,x))continue;
            float d=Range(x);
            if(x.kind==Kind.Tower && d<x.range+2.4f && (!tower || Range(tower)>d))tower=x;
            if(d>scan || !game.CanDamage(u,x))continue;
            if(x.kind==Kind.Minion) {
                if(x.pendingTarget==u)locks++;
                if(d>11 || x.lane!=lane && role<3 && d>5 && !match.orders[team].group && !match.orders[team].defend)continue;
                float hit=game.ResolveDamage(u,x,u.damage,0,null,true);
                float projected=Tier==0 || x.health>hit*4 || d>u.range+2 ? x.health : Predicted(x,d);
                if(projected<=0) {if(actor.AttackTarget==x)actor.Stop();continue;}
                bool finish=projected<=hit && d<=u.range+1.5f;
                if(finish && x.health>hit)forecasts++;
                float score=(finish ? -30 : 0)+projected/Mathf.Max(hit,1)+d*.55f;
                if(score<min) {creep=x;min=score;last=finish;}
            } else if(d<structure) {building=x;structure=d;}
        }
        var plan=match.orders[team];
        bool recover=UnderLevel();
        bool gate=plan.target && (plan.target.tier==4 || plan.target.kind==Kind.Crystal);
        bool exchange=!gate && role<3 && !hero && !home && hp>.5f && match.Trade(team,lane,match.Age);
        if(exchange) {
            rotateUntil=until=0;
            if(now>=tradeReady) {trades++;tradeReady=now+15;}
        }
        bool split=exchange || role==0 && !gate && plan.lane!=lane && match.Age>=540 &&
            game.structures.Units.Any(x=>x.Alive && x.kind==Kind.Tower && x.team!=team && x.lane==lane);
        bool rally=plan.group && !split || plan.defend && (role>=3 || lane==plan.lane || Dist(pos,match.home[team])<55);
        if(recover && hero && !gate && !home && friends==0 && Range(hero)<10 && hero.actor.Progression &&
           hero.actor.Progression.Level>=p.Level+2 && hero.health>hero.maxHealth*.35f){
            Walk(Vector3.MoveTowards(pos,u.spawn,7),"避战发育");breakUntil=now+.5f;return;
        }
        if(Tier>0 && !home && !gate && hero && enemies>=2 && !plan.defend){
            // Compare nearby fighting strength, not just the number of icons in vision.
            float ours=hp,theirs=0;
            Vector3 fallback=u.spawn;
            float closest=18;
            foreach(var a in game.Heroes){
                var x=a.Unit;
                if(a==actor || !x.Alive || !game.Seen(team,x))continue;
                float d=Range(x);
                if(d>13)continue;
                float weight=(.25f+.75f*x.health/x.maxHealth)*(x.stunUntil>now ? .45f : 1);
                if(x.team==team){
                    if(!a.Travelling)ours+=weight;
                    if(!a.Travelling && d<closest && Dist(x.transform.position,u.spawn)+2<Dist(pos,u.spawn)){
                        closest=d;fallback=x.transform.position;
                    }
                }else theirs+=weight;
            }
            if(theirs>ours*1.42f && Range(hero)<10 && (hp<.72f || friends==0) &&
               !(Range(hero)<=u.range && hero.health<=u.damage*.75f)){
                var away=pos-hero.transform.position;away.y=0;
                var retreat=pos+(away.normalized+(fallback-pos).normalized*1.4f).normalized*4;
                if(!SafeLanding(retreat))retreat=Vector3.MoveTowards(pos,fallback,5);
                Walk(retreat,"撤向队友");breakUntil=now+.45f;return;
            }
        }
        if(rally && plan.target && plan.target.Alive && game.CanDamage(u,plan.target) && Range(plan.target)<21 &&
            (gate || plan.target.kind==Kind.Barracks && (!hero || friends>=1 || p.Level>=8))) {
            Fight(plan.target,plan.target.kind==Kind.Crystal ? "拆水晶" : gate ? "破高地" : "拆兵营");return;
        }
        if(recover && !gate && !tower && !hero && (!rally || Dist(pos,plan.point)>32)){
            if(RecoverWave(creep,last))return;
            if(creep && Range(creep)<9 && !LanerNearby(creep)){
                rotateUntil=0;Fight(creep,last ? "补刀" : "补发育");return;
            }
            if(Jungle()){rotateUntil=0;return;}
        }
        if(rally && Dist(pos,plan.point)>18 && (!hero || Range(hero)>6) && !(creep && Range(creep)<6 && creep.lane==plan.lane)) {
            if(state!="集结" && state!="回防")rotations++;
            camp=null;rotateUntil=0;Walk(plan.point,plan.defend ? "回防" : "集结");return;
        }
        bool covered=tower && game.structures.Units.Any(x=>x.Alive && x.team==team && x.kind==Kind.Minion && Dist(x.transform.position,tower.transform.position)<tower.range);
        bool commit=tower && (tower.tier==4 && gate || friends>=2 && hp>.65f && p.Level>=6 ||
            p.Level>=8 && hp>.7f && enemies==0 || friends>=3);
        if(tower && !covered && tower.health>u.damage*1.5f && !commit) {
            Vector3 dir=pos-tower.transform.position;dir.y=0;
            Walk(tower.transform.position+dir.normalized*(tower.range+3.7f),"避塔");return;
        }
        if(!home && !gate && hero && hp<.43f && enemies>friends+1 && Range(hero)<9 && now-hurtAt<2) {Rest();return;}
        int lockLimit=profile.locks.Length>=3 ? profile.locks[p.Level<3 ? 0 : p.Level<6 ? 1 : 2] : 3;
        if(now>=breakReady && (locks>=lockLimit || hero && enemies>friends+1 && hp<.72f)) {
            breakUntil=now+2;breakReady=now+6;
            Walk(Vector3.MoveTowards(pos,u.spawn,9),"拉开");return;
        }
        if(Tier==2 && friends>0 && enemies>0 && !gate){
            var threat=match.GuardTarget(this);
            if(threat && Range(threat)<=u.range+4 && game.CanDamage(u,threat) &&
                (game.InRange(u,threat) || SafeLanding(threat.transform.position))){
                match.peelTicks++;rotateUntil=until=0;Fight(threat,"保护后排");return;
            }
        }
        bool peel=Tier>0 && hero && enemies>=2 && Range(hero)<u.range+2 &&
            (role==3 || hp<.65f || hero.stunUntil>now || hero.rootUntil>now);
        if(!peel && building && (building.kind==Kind.Crystal || building.kind==Kind.Barracks && (friends>0 || !hero) ||
            building.kind==Kind.Tower && (covered || commit) && (plan.group || !hero)) && structure<13) {
            Fight(building,building.kind==Kind.Crystal ? "拆水晶" : building.kind==Kind.Tower ? "推塔" : "拆兵营");return;
        }
        // Finish a pulled camp before looking for a new brush or starting a patrol.
        if(role==4 && !rally && !hero && !tower && plan.pit==null &&
           (monsters<2 && match.Age<120 || camp!=null && camp.target==u) && Jungle())return;
        // Stay in shared experience range and give the last hit to the nearby carry.
        bool learning=role==3 && p.Level<4 && !rally && !tower && plan.pit==null && match.Age>20;
        bool wave=learning && creep && (!hero || Range(hero)>9 && enemies<=friends);
        if(!home && VisionPlay(hero,wave && game.Sight.Bag(actor).removing==null || tower || gate || rally && Dist(pos,plan.point)>15 || (last || exchange) && role<3,friends,enemies))return;
        if(wave) {
            rotateUntil=until=0;
            if(YieldToLaner(creep)){GuardWave(creep);return;}
            if(last)finishes++;
            Fight(creep,last ? "补刀" : "护线");return;
        }
        if(learning && hero && friends==0 && Range(hero)>7 && hp<.8f && !actor.AttackTarget) {
            Walk(Vector3.MoveTowards(pos,u.spawn,5),"等待队友");return;
        }
        if(match.Age>=16 && !rally && !exchange && !tower && (!last || role==3) && (!creep || role>=3 || until>now) && plan.pit==null && BushPlay(hero,friends,enemies))return;
        bool shared=hero && game.Heroes.Any(a=>a!=actor && a.Unit.team==team && a.Unit.Alive && a.AttackTarget==hero);
        if(hero && (Range(hero)<9 || shared || friends>0 || !creep && role!=4)) {
            if(Tier>0 && Kite(hero,friends,enemies))return;
            if(friends>0 && enemies>=2)groups++;
            if(shared)focus++;
            if(enemies>=2 && friends>0 && match.Focus(team,hero) && Range(hero)<u.range+3){
                match.assistsOnFocus++;Fight(hero,"协同集火");return;
            }
            if(!last || shared || peel || enemies>=2 && friends>0 || hero.health<hero.maxHealth*.4f || role==3) {Fight(hero,shared ? "集火" : "交战");return;}
        }
        if((covered || commit) && building && structure<=u.range+3) {Fight(building,"推塔");return;}
        if(!rally && !exchange && !hero && RiverObjective())return;
        if(!rally && role==4 && (camp!=null && camp.target==u || match.Age<85) && Jungle())return;
        if(role==3 && YieldToLaner(creep)){
            if(actor.AttackTarget && actor.AttackTarget.kind==Kind.Minion)actor.Stop();
            if(!rally && Rotate())return;
            GuardWave(creep);return;
        }
        if(last) {finishes++;Fight(creep,"补刀");return;}
        if(!rally && !exchange && !hero && !creep && Search())return;
        if(!rally && !split && Rotate())return;
        if(!rally && Jungle())return;
        if(creep) {Fight(creep,exchange ? "换线清兵" : "清线");return;}
        if(building && (building.kind!=Kind.Tower || covered || structure<12)) {Fight(building,"推进");return;}
        if(rally) {Walk(plan.point,plan.defend ? "回防" : "集结");return;}
        Lane();
        if(exchange)state="对侧推进";
    }
}
