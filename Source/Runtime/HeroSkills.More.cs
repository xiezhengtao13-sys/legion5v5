using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.AI;

// Additional skills use the same actor, world, damage and owned effect lifecycle.
public sealed partial class HeroSkills
{
    readonly int[] chargeCounts=new int[3];readonly float[] chargeAt=new float[3];readonly float[] chargePeriod=new float[3];
    float adBonus,adUntil,resistBonus,resistUntil;
    public bool WindActive { get; private set; }
    public int WindShots { get; private set; }
    public int Charges(int slot) { RefreshCharges();return chargeCounts[slot]; }
    public float NextCharge(int slot) { RefreshCharges();return chargeAt[slot]>0 ? Mathf.Max(0,chargeAt[slot]-Time.time) : 0; }
    void InitializeCharges() { for(int i=0;i<3;i++) { chargeCounts[i]=loadout.skills[i].charges;chargeAt[i]=chargePeriod[i]=0; } }
    void RefreshCharges() {
        if(loadout==null || loadout.skills==null) return;
        for(int i=0;i<loadout.skills.Length;i++) {
            var s=loadout.skills[i];if(s.charges<=0) continue;
            while(chargeAt[i]>0 && Time.time>=chargeAt[i] && chargeCounts[i]<s.charges) { chargeCounts[i]++;chargeAt[i]=chargeCounts[i]<s.charges ? chargeAt[i]+chargePeriod[i] : 0; }
        }
    }
    void ConsumeSkill(int slot,Definition s) {
        if(s.charges<=0) { ready[slot]=Time.time+s.cooldown*Actor.CooldownMultiplier;return; }
        chargeCounts[slot]--;ready[slot]=Time.time+s.gap;
        if(chargeAt[slot]<=0) { chargePeriod[slot]=s.cooldown*Actor.CooldownMultiplier;chargeAt[slot]=Time.time+chargePeriod[slot]; }
    }
    void ResetAdditional() {
        WindActive=false;WindShots=0;adBonus=adUntil=resistBonus=resistUntil=0;Array.Clear(chargeCounts,0,3);Array.Clear(chargeAt,0,3);Array.Clear(chargePeriod,0,3);
        if(player!=null && loadout!=null) { player.damage=Actor.BaseDamage;player.armor=Actor.BaseArmor;player.magicResist=Actor.BaseMagicResist; }
    }
    void UpdateAdditional() {
        RefreshCharges();player.damage=Actor.BaseDamage+(Time.time<adUntil ? adBonus : 0);
        player.magicResist=Actor.BaseMagicResist+(Time.time<resistUntil ? resistBonus : 0);
    }
    void Knock(CombatUnit u,Vector3 away,float distance) {
        if(away.sqrMagnitude<.01f) away=player.transform.forward;away.y=0;away.Normalize();
        Vector3 from=u.transform.position,to=from+away*distance;NavMeshHit hit;
        if(NavMesh.Raycast(from,to,out hit,NavMesh.AllAreas)) to=Vector3.MoveTowards(hit.position,from,.3f);
        if(!NavMesh.SamplePosition(to,out hit,.5f,NavMesh.AllAreas)) return;
        if(u.actor!=null) u.actor.Stop();var agent=u.GetComponent<NavMeshAgent>();
        if(agent!=null && agent.enabled && agent.isOnNavMesh) agent.Warp(hit.position);else u.transform.position=hit.position;
    }
    IEnumerator ExecuteAdditional(Definition s,CombatUnit target,Vector3 origin,Vector3 direction,Vector3 destination,int token) {
        switch(s.mode) {
        case "bind":case "pierce":yield return Linear(s,origin,direction,1,token);break;
        case "field":
            var field=Emit(s.areaFx,destination,Quaternion.identity,null,s.duration,true);
            for(int i=0;i<Mathf.CeilToInt(s.duration/s.gap) && Valid(token);i++) {
                foreach(var u in Area(destination,s.radius)) { if(u.AbsorbSpell(player,s.castId)) continue;u.ReduceMagic(s.resistReduction,s.debuffDuration);u.attackSlow=s.attackSlow;u.attackSlowUntil=Time.time+s.debuffDuration;Damage(u,Amount(s),1,s,false); }
                yield return new WaitForSeconds(s.gap);
            }
            Retire(field);break;
        case "tether":
            var links=Area(origin,s.radius).Where(u=>u.kind==CombatUnit.Kind.Hero && !u.AbsorbSpell(player,s.castId)).ToList();var roots=new Dictionary<CombatUnit,GameObject>();
            var aura=EmitOn(s.areaFx,player,s.duration,true);
            foreach(var u in links) { Damage(u,Amount(s),1,s,false);u.stunUntil=Time.time+s.control;u.Slow(s.slow,.15f);roots[u]=EmitOn(s.projectileFx,u,s.duration,true); }
            float start=Time.time,next=start+s.gap;
            while(Valid(token) && Time.time-start<s.duration) {
                foreach(var u in links.ToArray()) {
                    if(!Enemy(u) || FlatDistance(player.transform.position,u.transform.position)>s.radius+u.HitRadius) { links.Remove(u);Retire(roots[u]);continue; }
                    u.Slow(s.slow,.15f);
                }
                if(Time.time>=next) { foreach(var u in links) Damage(u,s.secondDamage+s.secondAp*Actor.SpellPower,1,s,false);next+=s.gap; }
                yield return null;
            }
            if(Valid(token)) foreach(var u in links.Where(u=>Enemy(u) && FlatDistance(player.transform.position,u.transform.position)<=s.radius+u.HitRadius)) {
                Damage(u,s.secondDamage+s.secondAp*Actor.SpellPower,1,s,false);Damage(u,s.finalDamage+s.finalAp*Actor.SpellPower,1,s);u.stunUntil=Time.time+s.finalControl;
            }
            foreach(var root in roots.Values) Retire(root);Retire(aura);break;
        case "frostguard":
            adBonus=s.attackBonus;adUntil=Time.time+s.duration;player.damage=Actor.BaseDamage+adBonus;
            var guard=EmitOn(s.areaFx,player,s.duration,true);var repelled=new HashSet<CombatUnit>();float until=Time.time+s.duration;
            while(Valid(token) && Time.time<until) {
                foreach(var u in Area(player.transform.position,s.radius).Where(u=>!repelled.Contains(u))) { repelled.Add(u);if(u.AbsorbSpell(player,s.castId)) continue;Damage(u,Amount(s),0,s);Knock(u,u.transform.position-player.transform.position,s.knockback); }
                yield return null;
            }
            Retire(guard);break;
        case "wind":
            WindActive=true;WindShots=0;Buff(s.moveBonus,s.attackBonus,s.duration);var wind=EmitOn(s.areaFx,player,s.duration,true);float windEnd=Time.time+s.duration;
            while(Valid(token) && Enemy(target) && target.kind==CombatUnit.Kind.Hero && Time.time<windEnd && FlatDistance(player.transform.position,target.transform.position)<=s.range+target.HitRadius) {
                if(player.AttackLocked) { yield return null;continue; }
                float shotAt=Time.time;var aim=Flat(target.transform.position-player.transform.position);
                if(aim.sqrMagnitude>.001f) player.transform.rotation=Quaternion.LookRotation(aim);player.Pose(s.animation,true);
                yield return Travel(s,player.ShotOrigin,target,s.gap,token);
                if(!Valid(token) || !Enemy(target)) break;
                WindShots++;if(!target.AbsorbSpell(player,s.castId)) {Damage(target,Amount(s),0,s);target.Slow(s.slow,.6f);}
                if(!target.Alive) break;
                float nextShot=shotAt+CurrentInterval/(1+s.attackBonus);
                while(Time.time<nextShot && Valid(token) && Enemy(target)) yield return null;
            }
            WindActive=false;buffUntil=0;Retire(wind);break;
        case "sword":
            yield return new WaitForSeconds(s.gap);if(!Valid(token)) yield break;
            Emit(s.areaFx,destination,Quaternion.identity);foreach(var u in Area(destination,s.radius)) { if(u.AbsorbSpell(player,s.castId)) continue;Damage(u,Amount(s),0,s);u.Slow(s.slow,s.debuffDuration); }break;
        case "charge":
            Dashing=Busy=true;var charged=new HashSet<CombatUnit>();var chargeFx=EmitOn(s.areaFx,player,s.gap,true);float chargeStart=Time.time;Vector3 previous=origin;
            while(Valid(token) && !player.AttackLocked && Time.time-chargeStart<s.gap) {
                var point=Vector3.Lerp(origin,destination,(Time.time-chargeStart)/s.gap);var delta=Flat(point-previous);
                // Even sub-centimetre frame segments must sweep at high FPS.
                if(delta.sqrMagnitude>0) foreach(var u in Line(previous,delta/delta.magnitude,delta.magnitude,s.width).Where(u=>!charged.Contains(u))) { charged.Add(u);if(u.AbsorbSpell(player,s.castId)) continue;Damage(u,Amount(s),0,s);u.stunUntil=Time.time+s.control; }
                Actor.Agent.Warp(point);previous=point;yield return null;
            }
            if(Valid(token) && !player.AttackLocked) {
                var delta=Flat(destination-previous);
                if(delta.sqrMagnitude>0) foreach(var u in Line(previous,delta/delta.magnitude,delta.magnitude,s.width).Where(u=>!charged.Contains(u))) { charged.Add(u);if(u.AbsorbSpell(player,s.castId)) continue;Damage(u,Amount(s),0,s);u.stunUntil=Time.time+s.control; }
                Actor.Agent.Warp(destination);
            }
            Dashing=Busy=false;Retire(chargeFx);break;
        case "storm":
            armorBuff=s.armorBonus;armorUntil=Time.time+s.duration;resistBonus=s.resistBonus;resistUntil=armorUntil;
            player.armor=Actor.BaseArmor+armorBuff;player.magicResist=Actor.BaseMagicResist+resistBonus;
            var storm=EmitOn(s.areaFx,player,s.duration,true);
            for(int i=0;i<Mathf.CeilToInt(s.duration/s.gap) && Valid(token);i++) {
                var nearby=Area(player.transform.position,s.radius).OrderBy(u=>FlatDistance(player.transform.position,u.transform.position)).FirstOrDefault();
                if(nearby!=null) { yield return Travel(s,player.ShotOrigin,nearby,.15f,token);if(Valid(token) && Enemy(nearby)) Damage(nearby,Amount(s),0,s); }
                yield return new WaitForSeconds(Mathf.Max(.01f,s.gap-.15f));
            }
            Retire(storm);break;
        }
    }
}
