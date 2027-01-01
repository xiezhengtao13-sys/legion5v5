using System;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using Kind=CombatUnit.Kind;
using static LegionMatch;

internal sealed partial class LegionBrain {
    internal readonly Dictionary<string,int> branches=new Dictionary<string,int>();
    internal int forecasts,yields,kites,rescues,epicKills,escapes;
    float hurtAt,kiteReady,rotationCheck;
    int hits;
    HeroActor rescue;
    float Danger=>profile.danger>0 ? profile.danger : u.range>=5 ? 5 : 3;

    bool SafeLanding(Vector3 q) {
        if(!NavMesh.SamplePosition(q,out var hit,1,NavMesh.AllAreas))return false;
        foreach(var x in game.structures.Units) {
            if(!x || x.team==team || !x.Alive || (x.kind!=Kind.Tower && x.kind!=Kind.Fountain))continue;
            if(Dist(x.transform.position,hit.position)<x.range+1 && x.tier!=4)return false;
            if(x.tier==4 && Dist(x.transform.position,hit.position)<x.range+1 && !match.orders[team].group)return false;
        }
        return true;
    }
    void Count(string guard) {
        branches.TryGetValue(guard,out int n);branches[guard]=n+1;
    }
    bool Escape() {
        if(now<castAt || u.MovementLocked || !skills.BotRepeat(1) || profile.id!="510")return false;
        Vector3 q=skills.BotReturn;
        if(Dist(q,u.spawn)>Dist(pos,u.spawn) || !SafeLanding(q) || !actor.Cast(1,q))return false;
        spells[1]++;escapes++;Count("return");castAt=now+.4f;return true;
    }

    // Ordered selector. Only a successful HeroActor.Cast consumes a decision.
    bool Special(CombatUnit t) {
        float d=Range(t),targetHp=t.health/t.maxHealth;
        bool repeat=skills.BotRepeat(1);
        int nearby=0,allies=0;
        foreach(var a in game.Heroes) {
            if(!a.Unit.Alive || a==actor || !game.Seen(team,a.Unit))continue;
            if(a.Unit.team==team) { if(Range(a.Unit)<10)allies++; }
            else if(Dist(a.transform.position,t.transform.position)<5)nearby++;
        }
        bool dive=hp>.5f && (allies+1>=nearby || targetHp<.28f) && SafeLanding(t.transform.position);
        var dir=t.transform.position-pos;dir.y=0;
        dir=dir.sqrMagnitude>.01f ? dir.normalized : actor.transform.forward;
        foreach(var rule in profile.casts) {
            var s=actor.Loadout.skills[rule.slot];
            if(s.required>p.Level || skills.Remaining(rule.slot)>0)continue;
            float reach=s.range;
            Vector3? aim=null;
            switch(rule.guard) {
                // 448: the den is centered on the caster, not at the cursor.
                case "den":reach=s.radius-.45f;break;
                case "hammer":break;
                case "pounce":if(!dive || d<2.3f)continue;break;
                // 502: buff before contact, put the wall behind the enemy.
                case "unseal":reach=4;if(hp<.32f && allies==0)continue;break;
                case "wall":
                    aim=t.transform.position+dir*.65f;
                    if(game.Heroes.Any(a=>a!=actor && a.Unit.team==team && a.Unit.Alive && Dist(a.transform.position,aim.Value)<1.7f))continue;
                    break;
                case "slam":break;
                // 506: reserve the lock until a spirit is in flight.
                case "redirect":if(skills.LiveMissiles==0)continue;break;
                case "consume":if(hp>.72f && nearby<2 && skills.BotSouls<3 && targetHp>.35f)continue;break;
                case "spirit":break;
                case "lock":if(skills.Remaining(0)<.5f)continue;break;
                // 509: preserve the empowered attack before casting again.
                case "flip":
                    if(!repeat || !SafeLanding(pos-dir*6))continue;
                    reach=8;break;
                case "barrage":if(d<4 && allies==0)continue;break;
                case "bolt":
                    if(skills.BotEmpowered && d<=u.range && now>=u.nextAttackAt-.35f)return false;
                    break;
                case "pin":
                    if(repeat || !dive || targetHp>.65f && allies==0 && d>3.2f)continue;
                    aim=Vector3.MoveTowards(t.transform.position,pos,1.15f);break;
                // 510: release E on the actual marked unit, then Q is refreshed.
                case "return":
                    if(!repeat || hp>.55f && nearby<=allies+1 || !SafeLanding(skills.BotReturn))continue;
                    aim=skills.BotReturn;reach=18;break;
                case "marked":
                    if(!skills.BotMarked(t) || !dive)continue;
                    reach=9;break;
                case "blade":break;
                case "dash":
                    if(repeat || !dive || d<3 || skills.BotMarked(t))continue;
                    reach=7;break;
                case "dance":if(skills.BotMarked(t) || !dive)continue;reach=2.65f;break;
                default:continue;
            }
            if(Cast(rule.slot,t,reach,rule.wait,aim)) {Count(rule.guard);return true;}
        }
        return false;
    }

    // Estimate remaining health at projectile arrival. Exclude doomed targets
    // from the attack queue while still allowing them to be used for vision.
    float Predicted(CombatUnit x,float distance) {
        float delay=Mathf.Max(0,u.nextAttackAt-now)+Mathf.Min(game.rules.windup,u.interval*.35f);
        delay+=Mathf.Max(0,distance-u.range-x.HitRadius)/Mathf.Max(.1f,actor.BaseSpeed);
        if(u.shotSpeed>0)delay+=Mathf.Min(distance,u.range+x.HitRadius)/u.shotSpeed;
        return x.health-game.IncomingBasic(x,team,Mathf.Min(delay,2),u);
    }
    bool Kite(CombatUnit hero,int friends,int enemies) {
        if(u.range<5 || !actor.Navigable || now<kiteReady || now+.34f>=u.nextAttackAt ||
           Range(hero)>Danger-.5f || enemies<friends && hp>.7f || hero.rootUntil>now || hero.stunUntil>now)return false;
        Vector3 away=pos-hero.transform.position;away.y=0;
        Vector3 q=pos+(away.normalized+(u.spawn-pos).normalized*.45f).normalized*1.7f;
        if(Tier==2 && friends>0){
            // Sidestep away from a crowded ally, unless it brings a second enemy closer.
            Vector3 space=Vector3.zero;
            foreach(var a in game.Heroes){
                if(a==actor || !a.Unit.Alive || !game.Seen(team,a.Unit))continue;
                float d=Range(a.Unit);
                if(d<(a.Unit.team==team ? 3.5f : 5f))
                    space+=(pos-a.transform.position).normalized*(a.Unit.team==team ? .7f : 1);
            }
            space.y=0;
            var side=q+Vector3.ClampMagnitude(space,1.3f);
            if(Dist(side,hero.transform.position)>Range(hero) && SafeLanding(side) &&
               !NavMesh.Raycast(pos,side,out var wall,NavMesh.AllAreas))q=side;
        }
        if(!SafeLanding(q) || NavMesh.Raycast(pos,q,out var hit,NavMesh.AllAreas))return false;
        kites++;kiteReady=now+(Tier==2 ? .82f : 1.3f);breakUntil=now+.31f;Walk(q,"走砍");return true;
    }
    bool Distress(HeroActor ally) {
        if(!ally || !ally.Unit.Alive || ally.Unit.team!=team)return false;
        foreach(var a in game.Heroes)if(a.Unit.team!=team && a.Unit.Alive && game.Seen(team,a.Unit) &&
            Dist(a.transform.position,ally.transform.position)<10)return true;
        return false;
    }
    bool RiverObjective() {
        var order=match.orders[team];
        if(order.pit==null || role==0 || hp<.38f || role==2 && Dist(pos,order.pit.center)>45)return false;
        var target=order.river;
        if(!target || !game.Seen(team,target)) {Walk(order.pit.center,"探龙");return true;}
        if(!target.Alive || target.neutralReturning || !game.CanDamage(u,target))return false;
        camp=null;rotateUntil=0;
        int need=target.nativeId=="47012" ? 3 : 2;
        int ready=game.Heroes.Count(a=>a.Unit.Alive && a.Unit.team==team && Dist(a.transform.position,target.transform.position)<11);
        if(!game.Seen(team,target) || Range(target)>10 || ready<need && target.health>.98f*target.maxHealth)
            Walk(Vector3.MoveTowards(target.transform.position,u.spawn,4),"控龙");
        else Fight(target,"控龙");
        return true;
    }
}
