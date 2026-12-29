using System.Collections;
using UnityEngine;

public sealed partial class CombatUnit {
    float relayUntil;
    int relayCuts;
    internal float RelayPenalty=>Time.time<relayUntil ? relayCuts*.05f : 0;
    internal void RelayCut() {
        relayCuts=Time.time<relayUntil ? Mathf.Min(5,relayCuts+1) : 1;
        relayUntil=Time.time+5*ControlScale;
    }
    [System.NonSerialized] internal GameObject woundFx,iceFx;
    internal void ClearRelay() {
        relayUntil=0;
        if(woundFx) Destroy(woundFx);
        if(iceFx) Destroy(iceFx);
    }
    internal float WoundDuration=>equipmentWound-Time.time;
}

public sealed partial class HeroSkills {
    float relayEnd;
    int relayCount;
    GameObject relayFx;
    internal int RelayStacks=>Time.time<relayEnd ? relayCount : 0;
    internal void WoundArt(CombatUnit target) {
        if(!target.woundFx) StartCoroutine(WoundDelay(target));
    }
    IEnumerator WoundDelay(CombatUnit target) {
        yield return new WaitForSeconds(.2f);
        if(!target || !target.Alive || target.WoundDuration<=0 || target.woundFx) yield break;
        target.GearCue(63050);
        var root=ItemFx("900_52",target,float.PositiveInfinity,true);
        target.woundFx=root;
        while(root && target && target.Alive && target.WoundDuration>0) yield return null;
        Retire(root);
    }
    void RelayContact(CombatUnit u) {
        relayCount=Mathf.Min(5,RelayStacks+1);relayEnd=Time.time+5;
        if(!relayFx) relayFx=ItemFx("208_1_3",player,float.PositiveInfinity,true);
        if(u.Alive) u.RelayCut();
    }
    // The two components of the same collision share one spell-interception
    // decision. Only the first effect ID belongs to 2080101 and 1075.
    void RelayShot(Definition s,CombatUnit u,int index) {
        if(!Enemy(u) || u.AbsorbSpell(player,s.castId)) return;
        bool blade=s.id=="20803";
        int slot=blade ? 1 : 2;
        int rank=Actor.Progression ? Actor.Progression.Rank(slot) : 1;
        float ratio=blade ? 1 : 1-.1f*Mathf.Min(5,index);
        float baseDamage=blade ? 50+35*(rank-1) : 350+250*(rank-1);
        int type=blade ? 0 : 1;
        float ap=Actor.SpellPower;
        float first=Damage(u,(baseDamage+player.damage)*ratio,type,s,false);
        if(first>0) {
            RelayContact(u);
            if(blade && Actor.Progression) Actor.Progression.OrlandoBlade(u);
        }
        if(ap>0 && Enemy(u)) Damage(u,ap*ratio,type,s,false);
        if(arts) EmitImpact(arts.Lookup("208_2_3") ?? s.impactFx,u);
    }
}

public sealed partial class HeroProgression {
    internal void OrlandoBlade(CombatUnit target) {
        float t=Time.time;
        if(!target.Alive || !Actor.Unit.Alive || !HasItem("131003") || t>=edgeUntil || t<edgeLock) return;
        edgeLock=t+ImpactRules.BladeCooldownTime;edgeUntil=0;BladeProcs++;
        GearDamage(target,ImpactRules.EdgeBase+ImpactRules.EdgeRatio*Actor.Unit.damage,0);
        RefreshWards();
    }
}
