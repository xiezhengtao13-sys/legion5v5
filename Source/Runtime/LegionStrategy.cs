using System;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using Kind=CombatUnit.Kind;
using static LegionMatch;

public sealed partial class LegionMatch {
    // One short-lived focus for the hard side. Only visible, locally contested targets qualify.
    CombatUnit teamFocus,diver,protectedAlly;
    LegionBrain guard;
    internal int peelTicks,zonePlans;
    // Assign just one nearby protector. The remaining allies can keep their focus.
    void ProtectCarry(){
        var previous=guard;
        guard=null;diver=protectedAlly=null;
        float best=float.NegativeInfinity;
        foreach(var enemy in game.Heroes){
            var x=enemy.Unit;
            if(!x.Alive || x.team!=0 || x.Stasis || !game.Seen(1,x))continue;
            var ally=enemy.AttackTarget;
            if(!ally || !ally.Alive || ally.team!=1 || !ally.actor || ally.range<5 || ally.Stasis)continue;
            float gap=Dist(ally.transform.position,x.transform.position);
            if(gap>5 || gap>x.range+ally.HitRadius+1.5f || gap>3 && ally.health>ally.maxHealth*.7f)continue;
            foreach(var bot in bots){
                var a=bot.actor;
                var u=a.Unit;
                if(u==ally || u.team!=1 || !u.Alive || u.AttackLocked || a.Travelling ||
                   u.health<u.maxHealth*.36f || bot.role!=3 && bot.role!=0 && bot.role!=4)continue;
                float d=Dist(u.transform.position,x.transform.position);
                if(d>u.range+4 || d>9)continue;
                float score=(bot.role==3 ? 3 : 0)+(bot==previous ? 1.5f : 0)+
                    6*(1-ally.health/ally.maxHealth)-Mathf.Max(0,d-u.range)-gap*.4f;
                if(score>best){guard=bot;diver=x;protectedAlly=ally;best=score;}
            }
        }
    }
    internal CombatUnit GuardTarget(LegionBrain bot){
        if(bot!=guard || !diver || !diver.Alive || !protectedAlly || !protectedAlly.Alive ||
           !game.Seen(1,diver) || Dist(diver.transform.position,protectedAlly.transform.position)>5.5f)return null;
        return diver;
    }
    float focusCheck;
    readonly Dictionary<CombatUnit,float> pendingControl=new Dictionary<CombatUnit,float>();
    internal int assistsOnFocus,controlDelays;
    void ResetFocus(){
        teamFocus=protectedAlly=diver=null;guard=null;peelTicks=zonePlans=0;focusCheck=0;pendingControl.Clear();assistsOnFocus=controlDelays=0;
    }
    void SelectFocus(){
        if(difficulty!=2 || Time.time<focusCheck)return;
        focusCheck=Time.time+.22f;
        ProtectCarry();
        CombatUnit best=null;float score=float.NegativeInfinity;
        foreach(var enemy in game.Heroes){
            var x=enemy.Unit;
            if(x.team!=0 || !x.Alive || !game.Seen(1,x) || x.Stasis)continue;
            int nearby=0,ready=0,defenders=0;
            var q=x.transform.position;
            foreach(var a in game.Heroes){
                var u=a.Unit;
                if(!u.Alive || u==x || !game.Seen(1,u))continue;
                float d=Dist(u.transform.position,q);
                if(u.team==0){if(d<=9)defenders++;continue;}
                if(d>12 || a.Travelling || u.health<u.maxHealth*.25f)continue;
                nearby++;
                if(!u.AttackLocked && d<=u.range+x.HitRadius+2)ready++;
            }
            if(nearby<2 || ready==0 || defenders==0)continue;
            // Do not spend a full team's cooldowns on a kill already in flight.
            if(x.health<=game.IncomingBasic(x,1,.28f,null))continue;
            var victim=enemy.AttackTarget;
            bool pressure=victim && victim.team==1 && victim.actor && victim.range>=5 &&
                victim.health<victim.maxHealth*.65f && Dist(q,victim.transform.position)<x.range+2;
            float value=Mathf.Min(3,ready)*2+nearby-defenders*1.4f+7*(1-x.health/x.maxHealth)+
                (x==teamFocus ? 2 : 0)+(pressure ? 5 : 0)+(x.stunUntil>Time.time || x.rootUntil>Time.time ? 3 : 0);
            if(value>score){best=x;score=value;}
        }
        teamFocus=best;
    }
    internal bool Focus(int side,CombatUnit target)=>side==1 && difficulty==2 && target && teamFocus==target;
    internal bool SaveControl(CombatUnit target,float delay){
        pendingControl.TryGetValue(target,out var until);
        float held=Mathf.Max(Mathf.Max(target.stunUntil,target.rootUntil),Mathf.Max(target.fearUntil,target.tauntUntil));
        if(Time.time>=until && held<=Time.time+delay+.12f)return false;
        controlDelays++;return true;
    }
    internal void ClaimControl(CombatUnit target,float delay){
        pendingControl[target]=Time.time+Mathf.Clamp(delay+.16f,.22f,.85f);
    }
    internal int difficulty=1;
    internal bool developer;
    internal static readonly string[] tiers={"简单","标准","困难"};
    internal int Tier(int side)=>side==0 ? 1 : difficulty;
    internal static float Think(int tier)=>tier==0 ? .44f : tier==2 ? .125f : .19f;
    internal static float Memory(int tier)=>tier==0 ? 1.5f : tier==2 ? 7 : 4;
    internal class Scout {
        internal Vector3 point;
        internal float seen=-100;
    }
    readonly Dictionary<HeroActor,Scout> tracks=new Dictionary<HeroActor,Scout>();
    internal Scout Last(int side,Vector3 from,float limit) {
        Scout best=null;
        foreach(var pair in tracks) {
            var s=pair.Value;
            if(pair.Key.Unit.team==side || Time.time-s.seen>Memory(Tier(side)))continue;
            float d=Dist(s.point,from);
            if(d<limit){best=s;limit=d;}
        }
        return best;
    }
    void Observe() {
        foreach(var a in game.Heroes) {
            var x=a.Unit;
            if(!x.Alive || !game.Seen(1-x.team,x))continue;
            if(!tracks.TryGetValue(a,out var s))tracks.Add(a,s=new Scout());
            s.point=x.transform.position;s.seen=Time.time;
        }
    }
    // A confirmed concentration on a flank gives the opposite side time to trade.
    internal bool Trade(int side,int lane,float age) {
        if(Tier(side)==0 || lane==1 || age<70 || orders[side].defend)return false;
        int close=0,far=0;
        foreach(var e in tracks) {
            if(e.Key.Unit.team==side || Time.time-e.Value.seen>Memory(Tier(side)))continue;
            float z=e.Value.point.z*(lane==0 ? 1 : -1);
            if(z>18)close++;else if(z< -18)far++;
        }
        if(close>0 || far<2)return false;
        // A smaller diversion is worthwhile if our wave is already on the flank.
        return Tier(side)==2 || far>=3 || game.structures.Units.Any(x=>x.Alive && x.team==side &&
            x.kind==Kind.Minion && x.lane==lane && Mathf.Abs(x.transform.position.z)>25);
    }
}

internal sealed partial class LegionBrain {
    int Tier=>match.Tier(team);
    internal int setups,ambushes,trades,searches;
    Vector3 hiding;
    float until,tryAfter,tradeReady,searchUntil;
    Vector3 investigate;
    float planEye,placeAfter;
    void Restock() {
        var v=game.Sight;
        if(v==null || role!=3 && (Tier==0 || role!=4 && (Tier<2 || match.Age<100)))return;
        int want=role==3 && Tier>0 && match.Age>60 ? 2 : 1;
        if(v.Bag(actor).count<want && (role>=3 || p.Gold>=400))v.Buy(actor);
    }
    internal bool CheckWards(CombatUnit enemy,bool urgent,int friends,int enemies) {
        var v=game.Sight;var b=v.Bag(actor);
        bool pressing=enemy && (Range(enemy)<7 || enemy.pendingTarget==u || enemies>friends || enemy.health<enemy.maxHealth*.35f);
        if(pressing || urgent || now-hurtAt<1.4f || hp<.47f || match.orders[team].defend) {
            b.claimUntil=0;return false;
        }
        if(b.removing!=null) {actor.Stop();state="排眼";return true;}
        var eye=v.Threat(actor,Tier==0 ? 3.8f : Tier==2 ? 11 : 8);
        if(eye!=null && !v.Assigned(actor,eye.point) && SafeLanding(eye.point)) {
            if(b.pursuit!=eye || b.claimUntil<=now)b.approaches++;
            b.pursuit=eye;
            b.claim=eye.point;b.claimUntil=now+.85f;
            if(Dist(pos,eye.point)>TeamVision.RemoveRange-.1f)Walk(eye.point,"接近敌眼");
            else {state="排眼";actor.Stop();}
            return true;
        }
        return false;
    }
    bool VisionPlay(CombatUnit enemy,bool urgent,int friends,int enemies) {
        var v=game.Sight;
        if(v==null || match.Age<12 || hp<.43f || match.orders[team].defend)return false;
        var b=v.Bag(actor);
        var last=match.Last(team,pos,9);
        bool risk=last!=null && now-last.seen>.12f;
        if(now>=planEye) {
            planEye=now+(Tier==2 ? .45f : 1);
            bool brush=v.Brush(pos)>0;
            var pit=match.orders[team].pit;
            bool river=pit!=null && Dist(pos,pit.center)<12;
            if(b.count>0 && now>=placeAfter && !v.NearWard(team,pos,5)) {
                float best=float.NegativeInfinity;Vector3 spot=pos;
                foreach(var q in v.sites) {
                    float d=Dist(q,pos);
                    if(d>EyeData.Reach || v.NearWard(team,q,8) || !v.Site(actor,q,out var hit))continue;
                    // Keep a charge for river crossings unless we observed pressure closer to home.
                    if(Tier>0 && !river && !risk && Dist(q,match.home[team])<57 && match.Last(team,q,19)==null)continue;
                    float score=-d*.55f+(v.Brush(hit)>0 ? 3 : 0)+(v.Lit(team,hit) ? 0 : 3)+(Mathf.Abs(q.x-3)<16 ? 3 : 0);
                    if(risk)score-=Dist(last.point,hit)*.5f;
                    if(river)score-=Dist(pit.center,hit)*.8f;
                    if(score>best){spot=hit;best=score;}
                }
                if(best>float.NegativeInfinity && v.Place(actor,spot,true))placeAfter=now+(Tier==2 ? 15 : 30);
            }
        }
        return CheckWards(enemy,urgent,friends,enemies);
    }
    internal bool BushPlay(CombatUnit enemy,int friends,int enemies) {
        if(Tier==0 || game.Sight==null || hp<.5f || now<tryAfter)return false;
        var vision=game.Sight;
        bool inside=vision.Brush(pos)!=0;
        if(vision.Revealed(u) || vision.Threat(actor,5)!=null || vision.Lead(team,pos,5)!=null || enemies>friends+1) {
            until=0;tryAfter=now+3;return false;
        }
        if(enemy) {
            if(!game.Seen(team,enemy) || !game.CanDamage(u,enemy))return false;
            bool backup=friends>0 && (Tier==2 || game.Heroes.Any(x=>x!=actor && x.Unit.team==team && x.AttackTarget==enemy));
            float engage=Mathf.Max(5,u.range+.5f);
            if(!inside && until>now && !backup && Range(enemy)>engage+1 && Dist(pos,hiding)<4 && SafeLanding(hiding)) {
                Walk(hiding,"入草");return true;
            }
            // Preserve an unbroken approach. Release a held attack only with a real target.
            if(inside && until<=now && until==0 && !actor.AttackTarget && Range(enemy)>engage && !backup && role!=1) {
                hiding=pos;setups++;until=now+2.2f;
            }
            if(inside && until>now) {
                if(!backup && Range(enemy)>engage && now<until-.4f) {state="伏击";actor.Stop();return true;}
                until=0;tryAfter=now+8;ambushes++;Fight(enemy,"突袭");return true;
            }
            until=0;tryAfter=now+.8f;return false;
        }
        if(until<=now) {
            if(until>0) {until=0;tryAfter=now+24;return false;}
            if(role!=3 && role!=4 && role!=0)return false;
            var last=match.Last(team,pos,23);
            if(last==null && role==3 && p.Level<4 && !inside)return false;
            if(last==null && role!=3 && (match.Age<55 || role!=4))return false;
            float best=last==null ? 10 : 19;
            bool found=false;
            foreach(var q in game.Sight.hides) {
                float d=Dist(pos,q);
                if(d>13 || vision.Lead(team,q,5)!=null || !SafeLanding(q))continue;
                if(last!=null)d+=Dist(last.point,q)*.45f;
                // Prefer an approach near a visible wave over an isolated patch.
                if(game.structures.Units.Any(x=>x.Alive && x.team!=team && x.kind==Kind.Minion && game.Seen(team,x) && Dist(q,x.transform.position)<10))d-=3;
                if(game.Heroes.Any(x=>x!=actor && x.Unit.team==team && x.Unit.Alive && vision.Brush(x.transform.position)==vision.Brush(q)))d+=5;
                if(Tier==2 && game.Sight.NearWard(team,q,8))d-=2;
                if(d>=best)continue;
                best=d;hiding=q;found=true;
            }
            if(!found) {tryAfter=now+2;return false;}
            setups++;until=now+Dist(pos,hiding)/Mathf.Max(2,actor.BaseSpeed)+(Tier==2 ? 5 : 3.6f);
        }
        if(!inside || vision.Brush(pos)!=vision.Brush(hiding))Walk(hiding,"入草");
        else {actor.Stop();state="伏击";}
        return true;
    }
    bool Search() {
        if(Tier==0 || hp<.55f || game.Sight==null || role<3)return false;
        var last=match.Last(team,pos,16);
        if(last!=null && now-last.seen<.65f && now>searchUntil && !game.Sight.Lit(team,last.point)) {
            searches++;searchUntil=now+1.8f;investigate=last.point;
        }
        if(now>=searchUntil || Dist(pos,investigate)<1.6f)return false;
        if(!SafeLanding(investigate))return false;
        Walk(investigate,"侦查");return true;
    }
}
