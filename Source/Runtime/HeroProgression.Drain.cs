using System.Linq;
using UnityEngine;

public sealed partial class HeroProgression {
    float drainReady,hasDrainSpeedUntil,drainNoticeUntil;
    string drainNotice;
    public bool OwnsAxes=>inventory.Contains("131004");
    public float DrainCooldown=>Mathf.Max(0,drainReady-Time.time);
    public float DrainHaste=>Time.time<hasDrainSpeedUntil ? DrainRules.Speed : 0;
    public string DrainLabel=>Time.time<drainNoticeUntil ? drainNotice : DrainCooldown>0 ?
        "双斧汲取  "+Mathf.CeilToInt(DrainCooldown)+" 秒" : "H  双斧汲取 · 指向敌方英雄（6 米）";
    bool Notice(string text,bool ok=false) {
        Message=drainNotice=text;drainNoticeUntil=Time.time+1.2f;return ok;
    }
    // The cooldown belongs to the actor, including after selling or dying.
    internal bool TryDrain(CombatUnit target) {
        var u=Actor.Unit;var skills=Actor.Skills;
        if(!OwnsAxes || !Actor.Active || (u.player && Owner.ShopOpen) || !u.Alive || !skills) return false;
        if(DrainCooldown>0) return Notice("双斧冷却中  "+Mathf.CeilToInt(DrainCooldown)+" 秒");
        if(u.AttackLocked || Time.time<u.silenceUntil || Time.time<u.tauntUntil ||
            skills.Busy || skills.Channeling || skills.Dashing || skills.Spinning)
            return Notice("当前状态无法汲取");
        if(!target || !target.Alive || target.kind!=CombatUnit.Kind.Hero || !Owner.combat.Seen(u.team,target) ||
            !Owner.combat.CanDamage(u,target)) return Notice("请指向可见的敌方英雄");
        Vector3 delta=target.transform.position-u.transform.position;delta.y=0;
        if(delta.sqrMagnitude>DrainRules.Range*DrainRules.Range) return Notice("超出双斧射程（6 米）");
        float before=target.health;
        drainReady=Time.time+DrainRules.Cooldown;
        float amount=Mathf.Max(DrainRules.Minimum,target.maxHealth*DrainRules.Ratio);
        bool applied=target.ReceiveDamage(u,amount,0);
        float lost=applied ? Mathf.Clamp(before-target.health,0,before) : 0;
        if(u.Alive) {
            Heal(lost*DrainRules.Heal);
            hasDrainSpeedUntil=Time.time+DrainRules.Duration;
        }
        if(target.Alive) {target.drainSlowUntil=Time.time+DrainRules.Duration;target.GearCue(63002);}
        skills.DrainEffects(target);
        return Notice("双斧汲取  "+lost.ToString("0")+" 点",true);
    }
}

public sealed partial class HeroSkills {
    internal void DrainEffects(CombatUnit target) {
        if(!arts) return;
        var hit=arts.Lookup("900_30");
        // The source string Dummy_middle-0s has no literal match on the default rig.
        var joint=target.visual.GetComponentsInChildren<Transform>(true).FirstOrDefault(t=>t.name==hit.bone)
            ?? target.visual.GetComponentsInChildren<Transform>(true).FirstOrDefault(t=>t.name=="Dummy_Middle_0" || t.name=="Dummy_middle");
        var point=joint ? joint.position : target.transform.position+Vector3.up*target.aimHeight;
        Emit(hit,point,target.transform.rotation,target.Alive ? (joint ? joint : target.transform) : null,2);
        if(player.Alive) EmitOn(arts.Lookup("217_5"),player,DrainRules.Duration,true);
        if(target.Alive) EmitOn(arts.Lookup("217_4_3"),target,DrainRules.Duration,true);
    }
}
