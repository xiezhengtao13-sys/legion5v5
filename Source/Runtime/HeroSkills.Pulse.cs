using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public sealed partial class HeroSkills {
    struct PulseRule {
        public readonly int effect,flat,attribute,percent,cap;
        public readonly float gap,life;
        public PulseRule(int id,int value,int stat,int ratio,float interval,float duration,int stacks) {
            cap=stacks;
            effect=id;flat=value;attribute=stat;percent=ratio;gap=interval;life=duration;
        }
    }
    sealed class Pulse {
        public int stacks;
        public GameObject visual;
        public float start,next,finish;
        public Definition spell;
        public PulseRule rule;
    }
    // Each HeroSkills belongs to one caster. A refresh resets lifetime only,
    // preserving the pending CD of the existing single-stack effect.
    readonly Dictionary<(CombatUnit,int),Pulse> pulses=new Dictionary<(CombatUnit,int),Pulse>();
    internal void PassivePulse(CombatUnit target,string id,int rank) {
        if(!Enemy(target,true)) return;
        SchedulePulse(target,new Definition { id=id,castId=CombatUnit.NewCast() },rank);
    }
    internal void ApplyPulse(CombatUnit target,Definition spell) {
        if(!Enemy(target) || target.AbsorbSpell(player,spell.castId)) return;
        int rank=Mathf.Clamp(Actor.Progression.Rank(spell.id[4]-'2'),1,5);
        SchedulePulse(target,spell,rank);
    }
    void SchedulePulse(CombatUnit target,Definition spell,int rank) {
        var rule=PulseData(spell.id,rank);
        var key=(target,rule.effect);
        float t=Time.time;
        bool fresh=!pulses.TryGetValue(key,out var pulse);
        if(fresh) pulses.Add(key,pulse=new Pulse {next=t+rule.gap,rule=rule});
        pulse.stacks=Mathf.Min(pulse.stacks+1,rule.cap);
        if(fresh) {
            var fx=spell.id=="41901" ? "419_1_7" : spell.id=="46902" ? "469_2_1" :
                spell.id=="48305" ? "483_1_3" : null;
            if(fx!=null) {
                pulse.visual=ItemFx(fx,target,float.PositiveInfinity,true);
                target.GearCue(spell.id=="41901" ? 63017 : 63006);
            }
        }
        pulse.start=t;
        pulse.spell=spell;
        // 412023x expires separately and invokes a second damage effect.
        pulse.finish=spell.id=="41202" ? t+4 : float.PositiveInfinity;
        if(fresh) StartCoroutine(RunPulse(target,pulse,epoch));
    }
    IEnumerator RunPulse(CombatUnit target,Pulse pulse,int token) {
        var r=pulse.rule;
        while(Valid(token) && Enemy(target,true)) {
            yield return null;
            if(!Valid(token) || !Enemy(target,true)) break;
            float now=Time.time;
            var s=pulse.spell;
            bool expired=now+.00001f>=pulse.start+r.life;
            if(!expired && s.id=="46804" && FlatDistance(player.transform.position,target.transform.position)>6) {
                ends[s.id]=0;
                target.stunUntil=Mathf.Max(target.stunUntil,now+2.5f);
                break;
            }
            if(!expired && now+.00001f>=pulse.next) {
                pulse.next=now+r.gap;
                // BuffAction21703 re-reads the attacker's attribute every tick.
                int stat=(int)(r.attribute==1 ? player.damage : Actor.SpellPower);
                int amount=(r.flat+stat*r.percent/100)*pulse.stacks;
                // The effect was admitted once at application. A later shield
                // cannot consume a tick as a newly cast spell.
                if(target.ReceiveDamage(player,amount,1,skill:true,skillId:s.id,cast:s.castId,periodic:true)) {
                    DamageEvents++;
                    if(s.id=="46804" && target.Alive && target.kind==CombatUnit.Kind.Hero) target.blindUntil=now+1;
                }
            }
            if(now+.00001f>=pulse.finish && Enemy(target,true)) {
                pulse.finish=float.PositiveInfinity;
                Damage(target,Secondary(s),1,s,false);
            }
            if(expired) break;
        }
        if(pulse.visual) Retire(pulse.visual);
        if(target && r.effect/100==46804) ends["46804"]=0;
        pulses.Remove((target,r.effect));
    }
}
