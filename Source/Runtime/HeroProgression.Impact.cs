using System.Linq;
using UnityEngine;

// Inventory state is local to one player. Debuffs live on the unit they affect.
public sealed partial class HeroProgression {
    float edgeUntil,edgeLock,bladeUntil,bladeLock,rageUntil,hasteUntil;
    int flames;
    public int FlameStacks=>Time.time<hasteUntil ? flames : 0;
    public int BladeProcs {get;private set;}
    public int SwordProcs {get;private set;}
    public int AxeProcs {get;private set;}
    public int SiphonHits {get;private set;}
    public int CritChecks {get;private set;}
    public int CritHits {get;private set;}
    public float BonusMove=>MoveGear;
    public float AttackInterval=>1/Mathf.Min(2.5f,Stats.attackSpeed+Native.attackSpeed*(FlameStacks*ImpactRules.FlameHaste+ExtraAS));
    void ResetImpact(bool fresh) {
        hasDrainSpeedUntil=drainNoticeUntil=0;if(fresh) drainReady=0;
        edgeUntil=bladeUntil=hasteUntil=rageUntil=0;flames=0;
        if(!fresh) return;
        edgeLock=bladeLock=0;
        BladeProcs=SwordProcs=AxeProcs=SiphonHits=CritChecks=CritHits=0;
    }
    void ForgetSoldEffects() {
        if(!inventory.Contains("131003")) edgeUntil=0;
        if(!inventory.Contains("331003")) bladeUntil=0;
        if(!inventory.Contains("131005")) hasteUntil=0;
    }
    internal void SkillUsed(string id) {
        GearCast(id);if(DrainRules.BlocksBlade(id)) return;
        if(inventory.Contains("131003") && Time.time>=edgeLock) edgeUntil=Time.time+ImpactRules.BladeReadyTime;
        if(inventory.Contains("331003") && Time.time>=bladeLock)
            bladeUntil=Time.time+ImpactRules.BladeReadyTime;
        RefreshWards();
    }
    public static string Passive(string id) {
        switch(id) {
            case "131004":return "普攻附加当前生命 8% 物伤。D 汲取最大生命 10%（至少 100），按实伤回血，移速 ±25% 持续 3 秒，冷却 75 秒。";
            case "132002":return "每段普攻附加 15 + 15% 法强的魔法伤害";
            case "132003":return "物理伤害降低 5% 护甲，持续 4 秒，最多 5 层";
            case "231003":return "普攻减速 40%，持续 1.5 秒";
            case "131005":return "普攻溅射 10% 攻击力，攻速每层 +6%，最多 5 层";
            case "331003":return "法刃 · 施法后普攻附加 50 + 75% 法强，冷却 2 秒";
            case "131003":return "普攻加速，施法后普攻或奥兰多法刃冲击附加 1 + 100% 攻击力，冷却 2 秒";
            case "132001":return "暴击率 +30% 为唯一属性，暴击伤害增加 30 个百分点";
            case "233001":return "普攻受击时按对方攻击力的 30% 反弹魔法伤害，暴击计入暴击倍率，先于扣盾结算。";
            case "232003":return MawMagicOnly ? "受伤后生命低于 30% 时获得 250 点魔法盾，持续 5 秒，冷却 30 秒。" :
                "受伤后生命低于 30% 时获得 250 点护盾，持续 5 秒，冷却 30 秒。按客户端扣盾路径吸收各类伤害。";
            case "233005":return "受击前生命低于 25% 时，延迟 0.2 秒减伤 30%，持续 5 秒，冷却 45 秒。期间击杀或助攻英雄回复 15% 或 5% 最大生命。";
            case "333004":return "对生命已低于 40% 的敌方英雄造成魔法伤害时，延迟 0.2 秒施加 4 秒重伤。";
            case "131006":return "物理命中非满血敌方英雄时，延迟 0.2 秒施加 2 秒重伤，回复量减半。";
            default:return ArmoryRules.Hint(id);
        }
    }
    internal static bool Combatant(CombatUnit u)=>u && (u.kind==CombatUnit.Kind.Minion || u.kind==CombatUnit.Kind.Hero || u.kind==CombatUnit.Kind.Monster);
    public float RollCritical(float raw,CombatUnit target)=>RollCritical(raw,target,out _);
    internal float RollCritical(float raw,CombatUnit target,out bool critical) {
        critical=false;
        if(!Combatant(target) || raw<=0) return raw;
        CritChecks++;
        if(Stats.crit<=0 || (Stats.crit<1 && Random.value>=Stats.crit)) return raw;
        critical=true;CritHits++;
        return raw*Stats.critDamage;
    }
    internal void PhysicalContact(CombatUnit target) {
        if(Combatant(target) && target.Alive && inventory.Contains("132003")) target.CleaveArmor();
    }
    // 43005 / 43015 use VampireType 1 even though their damage category is 2.
    internal void Siphon(CombatUnit target,float received) {
        if(!Combatant(target) || received<=0) return;
        SiphonHits++;Heal(received*(Stats.lifesteal+ExtraLife));
    }
    void GearDamage(CombatUnit target,float amount,int type,bool vamp=false) {
        if(!target || !target.Alive || amount<=0) return;
        float hp=target.health;
        if(target.ReceiveDamage(Actor.Unit,amount,type) && vamp) OnSpellHit(hp-target.health,false);
    }
    internal void ApplyGear(CombatUnit target) {
        var source=Actor.Unit;
        if(!source.Alive || !target || inventory.Count==0) return;
        float t=Time.time;
        bool combatant=Combatant(target);
        if(inventory.Contains("131003") || inventory.Contains("121003")) rageUntil=t+ImpactRules.RageTime;
        // TEventDispatcher appends listeners. Approximate registration by the
        // initial registration of each still-owned passive, within this event.
        for(int i=0;i<listeners.Count && source.Alive;i++) {
            string id=listeners[i];
            switch(id) {
                case "321003":ChargedHit(target,t);break;
                case "131003":
                    OrlandoBlade(target);
                    break;
                case "331003":
                    if(t>=bladeUntil || t<bladeLock) break;
                    bladeLock=t+ImpactRules.BladeCooldownTime;bladeUntil=0;BladeProcs++;
                    GearDamage(target,ImpactRules.BladeBase+ImpactRules.BladeRatio*Actor.SpellPower,1);
                    break;
                case "112001":if(combatant) Heal(5);break;
                case "322001":if(combatant) StackAxe();break;
                case "133002":if(combatant) ChainHit(target);break;
                case "231003":if(combatant && target.Alive) {target.frostUntil=t+ImpactRules.FrostTime;target.GearCue(63002);}break;
                case "132002":
                    if(!combatant || !target.Alive) break;
                    SwordProcs++;GearDamage(target,ImpactRules.SwordBase+ImpactRules.SwordRatio*Actor.SpellPower,1);
                    break;
                case "131004":
                    if(!target.Alive || target.kind!=CombatUnit.Kind.Hero) break;
                    AxeProcs++;GearDamage(target,ImpactRules.AxeRatio*target.health,0,true);
                    break;
                case "131005":
                    if(!combatant) break;
                    Actor.Skills.DragonSplash(target,source.damage*ImpactRules.FlameRatio);
                    flames=Mathf.Min(ImpactRules.FlameMax,FlameStacks+1);hasteUntil=t+ImpactRules.FlameTime;
                    break;
            }
        }
        RefreshWards();
    }
}
public sealed partial class HeroSkills {
    internal void DragonSplash(CombatUnit target,float damage) {
        Vector3 point=target.transform.position;
        Show("900_53",point,player.transform.forward,1.6f);
        foreach(var other in Area(point,3)) {
            if(other==target || !HeroProgression.Combatant(other)) continue;
            float hp=other.health;
            if(other.ReceiveDamage(player,damage,0)) Actor.Progression.OnSpellHit(hp-other.health,true);
        }
    }
}
