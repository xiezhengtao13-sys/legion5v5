using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

public sealed partial class HeroSkills {
    // Per actor state. No stacks, charges or clocks are shared between loadouts.
    struct MarkState { public float end;public int count; }
    readonly Dictionary<CombatUnit,MarkState> marks=new Dictionary<CombatUnit,MarkState>();
    int Marks(CombatUnit u) => u!=null && marks.TryGetValue(u,out var m) && Time.time<m.end ? m.count : 0;
    void SetMark(CombatUnit u,float seconds,int count) {
        if(u!=null) marks[u]=new MarkState{end=Time.time+seconds,count=count};
    }
    int Stack(CombatUnit u,int cap,float duration) {
        int n=Mathf.Min(cap,Marks(u)+1);SetMark(u,duration,n);return n;
    }
    int pressure,souls,stacks,charge,autos,passiveRank;
    float stackEnd,nextProc,lastActive,rapidUntil,healAt,phoenix,rebirth,chargeLevel;
    bool empoweredAuto;
    CombatUnit single;
    string PassiveStatus {
        get {
            if(Time.time<guardUntil && guard>0) return guard.ToString("0");
            switch(hero) {
                case "205":case "429":case "444":case "450":case "459":case "480":case "487":return charge+" 层";
                case "302":case "418":case "421":case "506":return souls+" 层";
                case "416":case "500":case "510":return stacks+" 层";
                case "422":case "423":case "424":case "483":case "485":case "501":return nextProc>Time.time ? (nextProc-Time.time).ToString("0")+"s" : "就绪";
                case "486":return stance==0 ? "风" : stance==1 ? "火" : "冰";
                default:return "被动";
            }
        }
    }
    public float ExtraPower => !Restored ? 0 : hero=="418" ? souls : hero=="501" ? 10 : hero=="486" && stance==1 ? 10*passiveRank+(Has("48604") ? 30 : 0) : 0;
    public float Penetration => Restored && hero=="421" ? 10*souls : 0;
    void DeathBurst() {
        if(!Restored) return;
        if(hero=="421" && souls>0) {
            float raw=(150+50*passiveRank+.3f*Actor.SpellPower)*(1+.2f*souls);souls=0;
            foreach(var foe in Area(player.transform.position,4)) Bonus(foe,raw);
        }
        if(hero=="483") foreach(var foe in Area(player.transform.position,5))
            if(foe.kind==CombatUnit.Kind.Hero) { Bonus(foe,20+player.damage,0);foe.Slow(.4f,2); }
    }
    void ResetPassives(bool fresh) {
        knifeSigns.Clear();marks.Clear();pressure=stacks=charge=autos=0;single=null;
        stackEnd=rapidUntil=nextProc=rebirth=chargeLevel=0;
        lastActive=healAt=Time.time;empoweredAuto=false;passiveRank=1;
        if(fresh) { souls=0;phoenix=0; }
    }
    void SlowAttack(CombatUnit u,float fraction,float seconds) {
        u.attackSlow=Mathf.Clamp(fraction,0,.9f);u.attackSlowUntil=Time.time+seconds;
    }
    void Bonus(CombatUnit u,float amount,int type=1) {
        if(Enemy(u)) u.ReceiveDamage(player,amount,type);
    }
    void UpdatePassives() {
        if(knifeSigns.Count>0) CleanupKnives();
        float t=Time.time;
        passiveRank=0;
        foreach(int level in loadout.skills[0].thresholds) if(level<=Actor.Progression.Level) passiveRank++;
        passiveRank=Mathf.Max(1,passiveRank);
        if(t>=stackEnd) stacks=0;
        if(t<rapidUntil) player.interval/=1.4f;
        if(Has("50204") || Has("50803")) player.stunUntil=player.rootUntil=player.fearUntil=player.silenceUntil=player.tauntUntil=0;
        foreach(var ally in combat.Heroes) {
            if(!ally || !ally.Unit.Alive || ally.Unit.team!=player.team) continue;
            if(ally.Loadout.heroId=="301" && FlatDistance(player.transform.position,ally.Unit.transform.position)<=4) player.interval/=1.15f;
            if(ally.Loadout.heroId=="448" && FlatDistance(player.transform.position,ally.Unit.transform.position)<=10) player.interval/=1+.04f*ally.Skills.passiveRank;
        }
        switch(hero) {
            case "217":
                if(Actor.Agent.velocity.sqrMagnitude>.01f || player.WindingUp) {
                    if(player.Invisible) rapidUntil=t+3;
                    player.invisibleUntil=0;lastActive=t;
                }else if(t-lastActive>=2.5f) player.invisibleUntil=t+.2f;
                break;
            case "302":player.magicResist*=1.1f;player.maxHealth=Actor.Progression.Stats.health+75*souls;break;
            case "414":float missing=1-player.health/player.maxHealth;player.damage*=1+.4f*missing;player.interval/=1+.5f*missing;break;
            case "416":player.armor+=5*stacks;player.magicResist+=5*stacks;break;
            case "421":if(!Has("42102")) player.interval/=1+loadout.skills[0].attackHaste;break;
            case "425":player.damage+=4*Mana;player.interval/=1+.03f*Mana;break;
            case "427":if(t<stanceUntil) { player.range+=1;player.interval/=1.4f; }break;
            case "445":player.interval/=1+loadout.skills[0].attackHaste;break;
            case "466":chargeLevel=Mathf.Min(1,chargeLevel+Time.deltaTime/8);break;
            case "486":
                if(stance==0) { player.interval/=1+.05f*passiveRank;Actor.Agent.speed*=1+.02f*passiveRank; }
                if(stance==1) player.damage+=5*passiveRank;
                if(stance==2) { Actor.Progression.Heal(Time.deltaTime*passiveRank*3);Refill(Time.deltaTime*passiveRank); }break;
            case "487":player.damage+=5*stacks;break;
            case "500":player.armor+=8*stacks;player.magicResist+=8*stacks;Actor.Agent.speed+=.15f*stacks;break;
            case "507":
                if(t>=nextProc && t>=healAt) {
                    healAt=t+.2f;
                    foreach(var u in Area(player.transform.position,6).Where(x=>x.kind==CombatUnit.Kind.Hero)) {
                        Bonus(u,40+.2f*Actor.SpellPower);SetMark(u,3,1);nextProc=t+10;
                    }
                }break;
            case "510":player.damage+=8*stacks;break;
        }
    }
    public void RosterDeath(CombatUnit unit,CombatUnit killer) {
        if(!Restored || unit.team==player.team) return;
        bool kill=killer==player,isHero=unit.kind==CombatUnit.Kind.Hero;
        float distance=FlatDistance(player.transform.position,unit.transform.position);
        switch(hero) {
            case "302":if(isHero && (kill || distance<=10)) { souls++;player.maxHealth+=75;Actor.Progression.Heal(75); }break;
            case "418":if(kill) souls=Math.Min(80,souls+(isHero ? 10 : 2));break;
            case "421":if(isHero && kill) souls=Math.Min(5,souls+1);break;
            case "422":if(kill) nextProc-=isHero ? 3 : 1;break;
            case "437":if(kill) Refill(Actor.MaxMana*(isHero ? .1f : .02f));break;
            case "448":if(isHero && distance<=10) Actor.Progression.Heal(.1f*player.maxHealth);break;
            case "468":if(isHero && kill) Array.Clear(ready,0,3);break;
            case "501":if(kill) nextProc-=isHero ? 3 : 1;
                if(Marks(unit)>0) Actor.Progression.Heal(player.maxHealth*.05f);break;
            case "506":if(distance<=7) { souls=Math.Min(10,souls+1);Actor.Progression.Heal(isHero ? 45 : 15);Refill(isHero ? 45 : 15); }break;
        }
    }
    void Curse(CombatUnit victim) {
        SetMark(victim,5,1);victim.ReduceArmor(.3f,5);victim.ReduceMagic(.3f*victim.magicResist,5);
    }
    IEnumerator Spread(CombatUnit victim,int token) {
        yield return new WaitForSeconds(5);
        if(!Valid(token) || !victim || !victim.Alive) yield break;
        foreach(var u in Area(victim.transform.position,4)) if(u!=victim && u.kind==CombatUnit.Kind.Hero) Curse(u);
    }
    IEnumerator PhoenixRise(int token) {
        player.health=1;player.stunUntil=Time.time+5;
        yield return new WaitForSeconds(5);
        if(!Valid(token)) yield break;
        Actor.Progression.Heal(.2f*player.maxHealth);
        foreach(var u in Area(player.transform.position,4)) Knock(u,u.transform.position-player.transform.position,3);
    }
    public float Defend(float amount,bool basic,CombatUnit source) {
        if(!Restored) return amount;
        float t=Time.time;
        if(t<rebirth) { Actor.Progression.Heal(amount);return 0; }
        if(hero=="217") { lastActive=t;if(player.Invisible) rapidUntil=t+3;player.invisibleUntil=0; }
        if(hero=="423" && !basic && t>=nextProc) { nextProc=t+20;return 0; }
        if(hero=="416") {
            if(basic) { stacks=Math.Min(5,stacks+1);stackEnd=t+5; }
            if(stacks==5) {
                if(basic && source.kind==CombatUnit.Kind.Hero) { ready[0]-=.5f;ready[1]-=.5f; }
                amount*=.9f;
            }
        }
        if(hero=="417" && basic) Stack(source,10,10);
        if(hero=="466" && chargeLevel>=1) { Barrier(player.maxHealth*.15f,1.5f);chargeLevel=0; }
        if(hero=="469" && basic) SlowAttack(source,.2f,4);
        if(hero=="424" && spellGuard>0 && Has("42403")) {
            if(--spellGuard==0) foreach(var u in Area(player.transform.position,3)) Bonus(u,Amount(bonuses["42403"]));
            return 0;
        }
        if(t<shipGuard) amount*=.7f;
        foreach(var pair in bonuses) if(Has(pair.Key)) amount*=1-Mathf.Clamp01(pair.Value.mitigation);
        if(t<guardUntil) { float used=Mathf.Min(amount,guard);guard-=used;amount-=used; }
        if(t<invulnerable) amount=Mathf.Min(amount,Mathf.Max(0,player.health-1));
        return amount;
    }
    internal float AfterShields(float amount) {
        float t=Time.time;
        if(Restored && amount>=player.health && hero=="463" && t>=phoenix) {
            rebirth=t+5;phoenix=t+180;StartCoroutine(PhoenixRise(epoch));return 0;
        }
        return amount;
    }
    void PassiveCast(Definition s) {
        lastActive=Time.time;player.invisibleUntil=0;
        foreach(var a in combat.Heroes) if(a && a.Skills && a.Loadout.heroId=="480" && FlatDistance(a.Unit.transform.position,player.transform.position)<=8)
            a.Skills.charge=Math.Min(5,a.Skills.charge+1);
        switch(hero) {
            case "205":if(charge==4) { s.passiveVamp=.2f;charge=0; }else charge++;break;
            case "411":previousSlot=s.id=="41102" ? 0 : s.id=="41103" ? 1 : 2;empoweredAuto=true;break;
            case "426":
                var targets=Area(player.transform.position,3).ToArray();
                if(targets.Length>0) { var u=targets[UnityEngine.Random.Range(0,targets.Length)];Bonus(u,20+.1f*Actor.SpellPower);u.Slow(.9f,.5f); }break;
            case "427":Refill(2);break;
            case "429":case "444":case "487":charge=Math.Min(charge+1,3);break;
            case "430":stanceUntil=Time.time+5;empoweredAuto=true;break;
            case "434":rapidUntil=Time.time+4;empoweredAuto=true;break;
            case "438":StartCoroutine(PassiveAura(epoch));break;
            case "450":if(++charge==3) { charge=0;Barrier(100,2);StartCoroutine(PassiveAura(epoch)); }break;
            case "459":charge=Math.Min(2,charge+1);break;
            case "483":nextProc-=1;break;
            case "509":empoweredAuto=true;break;
        }
    }
    IEnumerator PassiveAura(int token) {
        if(hero=="450") yield return new WaitForSeconds(2);
        for(int i=0;i<(hero=="450" ? 1 : 3) && Valid(token);i++) {
            foreach(var u in Area(player.transform.position,3)) {
                Bonus(u,(hero=="450" ? 50*passiveRank : 6*passiveRank)+.15f*Actor.SpellPower);
                if(hero=="450") u.stunUntil=Time.time+1.5f;else u.Slow(.35f,1);
            }
            yield return new WaitForSeconds(1);
        }
    }
    void PassiveSpell(CombatUnit u,Definition s) {
        switch(hero) {
            case "215":Dot(u,.02f*u.maxHealth,5);break;
            case "411":if(s.id=="41104") rapidUntil=Time.time+3;break;
            case "412":u.ReduceMagic(Stack(u,5,5)*4,5);break;
            case "415":u.weaken=.05f*(passiveRank+1);u.weakenUntil=Time.time+3;break;
            case "433":if(s.id!="43304") u.ReduceArmor(.15f,3);break;
            case "449":HunterMark(u);break;
            case "459":if(charge>=2) { u.stunUntil=Time.time+1;Bonus(u,15+.1f*Actor.SpellPower);charge=1; }break;
            case "468":if(u.kind==CombatUnit.Kind.Hero) u.blindUntil=Time.time+1;break;
            case "483":if(s.id=="48302") SetMark(u,5,1);break;
            case "484":if(s.id!="48404") Refill(5);break;
            case "485":if(Stack(u,3,6)==3) { u.disarmUntil=Time.time+2;SetMark(u,0,0); }break;
            case "500":stacks=Math.Min(5,stacks+1);stackEnd=Time.time+5;break;
            case "504":if(Stack(u,2,6)==2) {
                SetMark(u,0,0);
                switch(UnityEngine.Random.Range(0,3)) {
                    case 0:SlowAttack(u,.3f,3);break;
                    case 1:u.silenceUntil=Time.time+1;break;
                    default:u.Slow(.4f,2);break;
                }
            }break;
        }
    }
    void HunterMark(CombatUnit u) {
        int n=Stack(u,5,5);SlowAttack(u,n*.08f,5);
        if(n==5) { SetMark(u,0,0);u.stunUntil=Time.time+1; }
    }
    void RosterAuto(CombatUnit u,float received) {
        if(player.Invisible && hero=="217") rapidUntil=Time.time+3;
        lastActive=Time.time;player.invisibleUntil=0;
        if(!u || u.kind==CombatUnit.Kind.Tower || u.kind==CombatUnit.Kind.Crystal || u.kind==CombatUnit.Kind.Barracks) return;
        autos++;
        foreach(var pair in bonuses) if(Has(pair.Key)) {
            var s=pair.Value;float extra=Amount(s);
            if(s.life>0) Actor.Progression.Heal(received*s.life);
            switch(s.id) {
                case "21204":case "21704":case "46804":case "44503":Bonus(u,extra,s.damageType);break;
                case "42102":Bonus(u,extra,s.damageType);u.Slow(Mathf.Min(.9f,s.slow*Stack(u,5,5)),2);break;
                case "30102":case "43803":case "50404":case "42204":
                    if(arts && s.id=="50404") {
                        if(!calibration) EmitOn(arts.Lookup(autos%2==1 ? "504_4_5" : "504_4_6"),player);
                        EmitOn(arts.Lookup("504_4_4"),u);
                    }
                    if(arts && (s.id=="42204" || s.id=="50404")) Show(s.id=="42204" ? "422_4_5" : "504_4_3",u.transform.position,player.transform.forward);
                    foreach(var other in Area(u.transform.position,2)) if(other!=u || s.id!="42204") Bonus(other,extra>0 ? extra : player.damage,s.damageType);break;
                case "43302":Bonus(u,extra,0);ready[1]--;ready[2]--;if(uses[s.id]==1) { u.stunUntil=Time.time+.6f;Actor.Progression.Heal(s.heal); }break;
                case "42602":if(focus==u) {
                    foreach(var other in Area(u.transform.position,3)) Bonus(other,Secondary(s));
                    if(Stack(u,3,6)==3) { u.stunUntil=Time.time+1;Bonus(u,Last(s));ends[s.id]=0; }
                }break;
                case "44502":if(focus==u) { Bonus(u,30+.2f*Actor.SpellPower);Actor.Progression.Heal(s.heal); }break;
                case "44902":u.ReduceArmor(.25f,3);break;
            }
            if(uses[pair.Key]>0 && --uses[pair.Key]==0) ends[pair.Key]=0;
        }
        switch(hero) {
            case "210":if(Marks(u)==0) { Bonus(u,(u.health+received)*(.04f+.02f*passiveRank),0);SetMark(u,6,1); }break;
            case "212":if(UnityEngine.Random.value<.35f) { u.Slow(.4f,1);u.ReduceArmor(.1f,1); }break;
            case "304":
                if(single && single!=u) { single.shatterUntil=0;SetMark(single,0,0); }
                single=u;u.flatArmorLoss=u.flatMagicLoss=4*Stack(u,5,5);u.shatterUntil=Time.time+5;break;
            case "410":
                Refill(KnifeEnergy);
                TriggerKnife(u);
                if(!Area(player.transform.position,3).Any(x=>x.kind==CombatUnit.Kind.Minion))
                    Bonus(u,KnifePassive+KnifeRatio*player.damage,2);
                break;
            case "411":if(empoweredAuto && previousSlot==0) Bonus(u,30+.2f*player.damage);else if(empoweredAuto && previousSlot==1) u.Slow(.4f,2);break;
            case "412":u.ReduceMagic(4*Stack(u,5,5),5);break;
            case "414":Actor.Progression.Heal(received*.3f*(1-player.health/player.maxHealth));break;
            case "417":Stack(u,10,10);Bonus(u,10+.3f*Actor.SpellPower);break;
            case "419":PassivePulse(u,"41901",passiveRank);break;
            case "422":if(Time.time>=nextProc) { nextProc=Time.time+12-passiveRank*2;Bonus(u,player.damage,0); }break;
            case "424":if(Time.time>=nextProc) { nextProc=Time.time+10-passiveRank*2;ready[0]=0;Bonus(u,40+.2f*Actor.SpellPower); }break;
            case "425":Refill(1);break;
            case "427":Refill(2);if(Mana>=Actor.MaxMana) {
                Mana=0;stanceUntil=Time.time+6;
                foreach(var other in Area(player.transform.position,3)) other.stunUntil=Time.time+.5f;
            }break;
            case "429":case "480":if(charge>=(hero=="429" ? 3 : 5)) {
                charge=0;foreach(var other in Area(u.transform.position,3)) {
                    if(hero=="480") {
                        // 4800511..20 describe the entire empowered hit, including the primary attack.
                        Bonus(other,10+10*passiveRank+(other==u ? .1f : 1.1f)*player.damage,0);other.Slow(.6f,2);
                    } else { Bonus(other,50+.4f*Actor.SpellPower);SlowAttack(other,.3f,3);other.Slow(.3f,3); }
                    if(hero=="480") { other.weaken=.2f;other.weakenUntil=Time.time+2; }
                }
            }break;
            case "430":if(!calibration && empoweredAuto && Time.time<stanceUntil) { Bonus(u,.6f*player.damage,0);Bonus(u,.6f*player.damage,0); }break;
            case "433":u.ReduceArmor(.15f,3);break;
            case "434":if(Time.time<rapidUntil) { if(empoweredAuto) Refill(40);Actor.Progression.Heal(.14f*received); }break;
            case "443":Stack(u,3,3);PassivePulse(u,"44301",passiveRank);break;
            case "444":if(charge>0) { charge--;Bonus(u,.2f*player.damage,0); }break;
            case "445":float slow=.1f*Stack(u,3,2);u.Slow(slow,2);SlowAttack(u,slow,2);break;
            case "449":HunterMark(u);ready[0]-=.5f;break;
            case "450":if(calibration && Marks(u)>0) { SetMark(u,0,0);Bonus(u,Secondary(CurrentSkill(1)),2); }break;
            case "469":u.Slow((.03f+.01f*passiveRank)*Stack(u,5,5),5);PassivePulse(u,"46902",Mathf.Max(1,Actor.Progression.Rank(0)));break;
            case "483":if(Time.time>=nextProc) { nextProc=Time.time+10;Bonus(u,20,0);PassivePulse(u,"48305",passiveRank);u.Slow(.4f,2); }break;
            case "485":if(Time.time>=nextProc) { nextProc=Time.time+8;u.rootUntil=Time.time+.8f;Bonus(u,10+15*(passiveRank-1)+.2f*player.damage,0); }break;
            case "487":stacks=Math.Min(6,stacks+1);stackEnd=Time.time+5;
                if(charge>0) { Bonus(u,player.damage,0);charge--;stacks=Math.Min(6,stacks+1); }break;
            case "501":if(Time.time>=nextProc) { nextProc=Time.time+15;Curse(u);StartCoroutine(Spread(u,epoch)); }break;
            case "502":foreach(var other in Area(u.transform.position,2)) if(other!=u) Bonus(other,(.1f+.1f*passiveRank)*player.damage,0);break;
            case "507":if(Marks(u)>0) { u.Slow(.1f,1);u.WoundUntil=Time.time+1; }break;
            case "509":if(empoweredAuto) Bonus(u,player.damage,0);break;
            case "510":stacks=Math.Min(5,stacks+1);stackEnd=Time.time+5;if(autos%3==0) Bonus(u,.6f*player.damage,0);break;
        }
        if(!calibration || hero!="430") empoweredAuto=false;
    }
}
