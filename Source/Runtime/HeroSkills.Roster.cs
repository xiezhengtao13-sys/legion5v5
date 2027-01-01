using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.AI;

public sealed partial class HeroSkills {
    bool Restored => loadout?.skills!=null && loadout.skills.Length>0 && loadout.skills[0].restored;
    string ResourceLabel => !Restored || loadout.skills[0].resource==1 ? "法力" : loadout.skills[0].resource==2 ? "能量" : "";
    readonly float[] repeatEnd=new float[3],fullReady=new float[3];
    readonly int[] phase=new int[3];
    readonly Dictionary<string,Definition> bonuses=new Dictionary<string,Definition>();
    readonly Dictionary<string,float> ends=new Dictionary<string,float>();
    readonly Dictionary<string,int> uses=new Dictionary<string,int>();
    Vector3 returnPoint,flagPoint;
    CombatUnit focus;
    float flagUntil,invulnerable,guardUntil,guard,spellGuard,stanceUntil;
    int stance,previousSlot;
    internal bool BotRepeat(int slot)=>IsRepeat(slot);
    internal bool BotMarked(CombatUnit target)=>focus==target && Marks(target)>0;
    internal Vector3 BotReturn=>returnPoint;
    internal int BotSouls=>souls;
    internal bool BotEmpowered=>empoweredAuto;
    bool IsRepeat(int i) => Restored && Time.time<repeatEnd[i];
    bool Has(string id) => ends.TryGetValue(id,out float end) && Time.time<end;
    public Definition CurrentSkill(int i) {
        var src=loadout.skills[i];
        if(src.id=="20804" || src.id=="20803") {
            var shot=src.Copy();
            if(src.id=="20804") {shot.range=300;shot.width=5;}
            else {shot.range=11;shot.width=2;shot.description="法刃穿过前两个目标，首段命中可触发众神之锋。";}
            return shot;
        }
        if(!src.restored) return src;
        if(IsRepeat(i)) {
            var extra=src.Copy();extra.cost=RepeatCost(src.id);
            if(arts && (src.id=="21004" || src.id=="21003" || src.id=="42904" || src.id=="44504" || src.id=="48303")) {
                extra.mode="self";extra.warmup=0;
                extra.name=src.id=="21004" ? "解除屏障" : src.id=="21003" ? "战旗瞬移" : src.id=="42904" ? "分身冲刺" : src.id=="44504" ? "道标降临" : "追鸦";
            }
            return extra;
        }
        int form=hero=="486" ? stance : hero=="430" && Has("43004") ? 1 : 0;
        if(form==0 || src.variants==null || src.variants.Length==0) {
            if(Projectile(src)==null && !(calibration && calibration.nativeMode && (src.id=="30402" || src.id=="41003" || src.id=="41004")) && (!calibration || (src.id!="43004" && src.id!="42902" && src.id!="41202"))) return src;
            var adjusted=src.Copy();Tune(adjusted);return adjusted;
        }
        var v=src.variants.FirstOrDefault(r=>r.form==form && r.rank==Actor.Progression.Rank(i));
        if(v==null) return src;
        var s=src.Copy();s.name=v.name;s.description=v.description;s.range=v.reach;s.cost=v.cost;s.cooldown=v.cooldown;
        if(hero=="486") {
            s.control=s.knockback=0;s.baseDamage=v.base0;s.ap=v.scale0;s.secondDamage=v.base1;s.secondAp=v.scale1;
            if(form==1 && i==0) { s.mode="buff";s.attackBonus=v.attack+Actor.SpellPower*.25f;s.duration=5; }
            if(form==1 && i==1) { s.mode="zone";s.radius=3; }
            if(form==2) { s.mode=i==0 ? "line" : "cone";s.width=2;s.angle=60; }
        }
        Tune(s);return s;
    }
    void Grant(Definition s,int count=0) {
        bonuses[s.id]=s;ends[s.id]=Time.time+s.duration;uses[s.id]=count;
    }
    void Barrier(float amount,float seconds) {
        guard=Mathf.Max(Time.time<guardUntil ? guard : 0,amount);guardUntil=Time.time+seconds;
    }
    void ResetRoster(bool fresh) {
        bonuses.Clear();ends.Clear();uses.Clear();focus=null;flagUntil=invulnerable=guardUntil=guard=spellGuard=stanceUntil=0;
        Array.Clear(repeatEnd,0,3);Array.Clear(phase,0,3);stance=0;previousSlot=-1;
        ResetPassives(fresh);
    }
    void UpdateRoster() {
        for(int i=0;i<3;i++) if(repeatEnd[i]>0 && !IsRepeat(i)) {
            ready[i]=fullReady[i];repeatEnd[i]=0;phase[i]=0;
        }
        player.range=loadout.range;
        foreach(var pair in bonuses) if(Has(pair.Key)) {
            var s=pair.Value;
            player.damage+=s.attackBonus<1 ? s.attackBonus*Actor.BaseDamage : s.attackBonus;
            player.armor+=s.armorBonus;player.magicResist+=s.resistBonus;
            Actor.Agent.speed*=1+s.moveBonus;player.interval/=1+s.attackHaste;player.range+=s.bonusRange;
        }
        UpdatePassives();WorldTick();
    }
    void RosterCast(int slot,Definition s) {
        if(s.healthCost>0) player.health=Mathf.Max(1,player.health*(1-s.healthCost));
        if(s.goldCost>0) s.paid=Actor.Progression.SpendFraction(s.goldCost);
        int times=1;
        switch(s.id) {
            case "20504":case "42304":case "44402":case "46902":case "50802":times=3;break;
            case "42303":case "44404":case "46904":case "50803":case "50903":case "51003":times=2;break;
        }
        if(arts) switch(s.id) {
            case "21003":case "21004":case "42904":case "44504":case "48303":
                times=2;
                if(s.id=="21004" || s.id=="42904" || s.id=="44504") s.repeatWindow=s.duration;
                break;
        }
        if(times>1) {
            if(!IsRepeat(slot)) {
                phase[slot]=0;fullReady[slot]=ready[slot];
                repeatEnd[slot]=Time.time+(s.repeatWindow>0 ? s.repeatWindow : 4);
            }
            s.phase=++phase[slot];
            if(s.phase<times) ready[slot]=Time.time+.35f;
            else { ready[slot]=fullReady[slot];repeatEnd[slot]=0;phase[slot]=0; }
        }
        if(hero=="484" && slot<2) {
            s.phase=Time.time<stanceUntil ? previousSlot+1 : 0;
            previousSlot=slot;stanceUntil=s.phase==0 ? Time.time+4 : 0;
            if(s.phase==0) ready[slot]=Time.time+.35f;
        }
        if(s.id=="46603")chargeLevel=Mathf.Min(1,chargeLevel+1f/3);
        PassiveCast(s);
    }
    internal bool CheckRosterResult(Definition s,CombatUnit target) {
        if(!Restored || Casts!=1 || Busy) return false;
        switch(s.id) {
            case "42904":if(arts) return Shadow && Shadow.Alive && IsRepeat(2);break;
            case "44504":if(arts) return HasBeacon && IsRepeat(2);break;
            case "41703":return Marks(target)==0 && target.health==target.maxHealth && Remaining(1)>0;
            case "30404":case "42103":return guard>0 && Time.time<guardUntil;
            case "42503":return Has(s.id) && s.mitigation>0;
            case "44502":return target.silenceUntil>0 && focus==target;
            case "51003":return IsRepeat(1) && FlatDistance(returnPoint,player.transform.position)>.1f;
            case "48604":return stance==1 && CurrentSkill(0).mode=="buff";
            case "42403":return spellGuard==5;
            case "50703":case "44902":return player.Invisible;
            case "30102":return Has(s.id) && target.MagicReduction>0;
        }
        if(s.mode=="buff" || s.id=="50803") return Has(s.id);
        return (DamageEvents>0 || s.id=="41202") && target.health<target.maxHealth;
    }
    void MarkGround(Vector3 center,float radius,float seconds) {
        var ring=combat.CreateRing("Skill area",Mathf.Clamp(radius,.35f,12),null);
        ring.transform.position=center+Vector3.up*.12f;
        ring.startColor=ring.endColor=new Color(.2f,.92f,1,.8f);
        Track(ring.gameObject);Destroy(ring.gameObject,Mathf.Max(.22f,seconds));
    }
    void HealGroup(Vector3 center,float radius,float amount,float shield=0) {
        foreach(var ally in combat.Heroes) if(ally!=null && ally.Unit.team==player.team && ally.Unit.Alive && FlatDistance(ally.Unit.transform.position,center)<=radius) {
            ally.Progression.Heal(amount<=1 ? amount*ally.Unit.maxHealth : amount);
            if(shield>0) ally.Skills.Barrier(shield,2);
        }
    }
    float Secondary(Definition s) => s.secondDamage+s.secondAd*player.damage+s.secondAp*Actor.SpellPower;
    float Last(Definition s) => s.finalDamage+s.finalAd*player.damage+s.finalAp*Actor.SpellPower;
    void HitRoster(CombatUnit u,Definition s,float value,int kind,bool control=true) {
        if(!Enemy(u) || u.AbsorbSpell(player,s.castId)) return;
        if(control) {
            float t=Time.time;
            if(s.slow>0) u.Slow(Mathf.Min(.95f,s.slow),s.debuffDuration);
            if(s.control>0) u.stunUntil=Mathf.Max(u.stunUntil,t+s.control);
            if(s.root>0) u.rootUntil=Mathf.Max(u.rootUntil,t+s.root);
            if(s.silence>0) u.silenceUntil=Mathf.Max(u.silenceUntil,t+s.silence);
            if(s.blind>0) u.blindUntil=t+s.blind;
            if(s.attackSlow>0) SlowAttack(u,s.attackSlow,s.debuffDuration);
            if(s.fear>0) { u.fearUntil=t+s.fear;u.controlSource=player; }
            if(s.knockback>0) Knock(u,u.transform.position-player.transform.position,s.knockback);
            if(s.armorShred>0) u.ReduceArmor(Mathf.Clamp01(s.armorShred),s.duration);
            if(s.magicShred>0) u.ReduceMagic(s.magicShred<=1 ? s.magicShred*u.magicResist : s.magicShred,s.duration);
        }
        if(value<=0) return;
        float dealt=Damage(u,value,kind,s,arts && control);
        if(dealt>0) {
            Actor.Progression.Heal(dealt*(s.passiveVamp+s.life));
            if(u.Alive) PassiveSpell(u,s);
        }
    }
    IEnumerator FollowDamage(CombatUnit u,float amount,int kind,int ticks,float gap,int token) {
        float start=Time.time;
        for(int n=0;n<ticks;n++) {
            while(Valid(token) && Time.time-start+.00001f<gap*(n+1)) yield return null;
            if(!Valid(token) || !Enemy(u,true)) yield break;
            u.ReceiveDamage(player,amount,kind);
        }
    }
    void Dot(CombatUnit u,float value,int ticks,int kind=1,float interval=1) {
        if(value>0) StartCoroutine(FollowDamage(u,value,kind,ticks,interval,epoch));
    }
    IEnumerator ExecuteRoster(Definition s,CombatUnit target,Vector3 origin,Vector3 dir,Vector3 dest,int token,int moveToken) {
        if(!Valid(token)) yield break;
        string id=s.id;
        if(calibration && calibration.nativeMode && id=="30402") {
            // AIObject 3040201 has a single collision. Resolve after the primary wave.
            foreach(var foe in Area(origin,s.radius)) HitRoster(foe,s,Amount(s),s.damageType);
            var close=Area(origin,3).Where(u=>FlatDistance(origin,u.transform.position)<=3).ToArray();
            if(close.Length>0) {
                var chosen=close[UnityEngine.Random.Range(0,close.Length)];
                HitRoster(chosen,s,Secondary(s),2);
            }
            yield break;
        }
        if(calibration && calibration.nativeMode && id=="41003") {
            yield return Slide(origin,dest,s.gap,token);
            if(!Valid(token) || player.AttackLocked) yield break;
            Vector3 landing=player.transform.position;
            Show("410_3_3",landing,dir);
            foreach(var foe in Area(landing,s.radius)) {
                int before=foe.hitsReceived;
                HitRoster(foe,s,Amount(s),s.damageType);
                if(foe.hitsReceived>before) MarkKnife(foe);
            }
            yield break;
        }
        var shot=Projectile(s);
        if(shot!=null) { yield return Launch(s,shot,target,origin,dir,dest,token);yield break; }
        if(SeparateWorldSkill(id)) { yield return WorldSkill(s,target,origin,dir,dest,token);yield break; }
        if(arts && (id=="43003" || id=="50403")) {
            var orb=arts.Skill(id).objects[0];
            yield return FlyArt(orb.key,player.ShotOrigin,dest,orb.Velocity,null,token,1.5f);
            if(!Valid(token)) yield break;
            if(id=="43003") Show("430_3_3",dest,dir);
            else Show("504_3_3",dest,dir,3.3f);
        } else if(arts) ObjectArt(s,origin,dir,dest,target,token);
        float value=Amount(s),second=Secondary(s),last=Last(s);
        int pulses=1;float gap=.3f;bool follow=false;
        if(s.mode=="dash" || s.mode=="leap" || s.mode=="strike") {
            if(id=="42303") { if(s.phase==1) returnPoint=origin;else { Actor.Agent.Warp(returnPoint);yield break; } }
            if(id=="51003") { if(s.phase==1) returnPoint=origin;else dest=returnPoint; }
            if(id=="50903" && s.phase==2) { dest=origin-dir*4;s.mode="line";s.width=2;value=second; }
            if(id=="48403" && s.phase==1) { s.mode="line";s.range=8;value=second;s.slow=.5f;s.attackSlow=.4f;s.debuffDuration=3;dest=origin; }
            NavMeshHit hit;
            if(NavMesh.SamplePosition(dest,out hit,1,NavMesh.AllAreas)) Actor.Agent.Warp(hit.position);
            dest=player.transform.position;
        }
        if(s.shield>0 && id!="42103") Barrier(s.shield,s.duration);
        if(s.stealth>0) player.invisibleUntil=Time.time+s.stealth;
        switch(id) {
            case "20502":case "20504":
                for(int i=0;i<(id=="20502" ? 3 : 1);i++) {
                    float limit=Time.time+(i==0 && id=="20502" ? s.duration : 0);
                    CombatUnit closest;
                    do {
                        if(!Valid(token)) yield break;
                        closest=Area(player.transform.position,s.radius).OrderByDescending(u=>u.kind==CombatUnit.Kind.Hero).ThenBy(u=>FlatDistance(u.transform.position,player.transform.position)).FirstOrDefault();
                        if(closest!=null) break;
                        yield return new WaitForSeconds(.1f);
                    } while(Time.time<limit);
                    if(closest==null) yield break;
                    if(arts) {
                        var fire=arts.Skill(id).objects[0];
                        var start=player.ShotOrigin+Quaternion.Euler(0,i*120,0)*Vector3.forward*.6f;
                        yield return FlyArt(fire.key,start,closest.transform.position,fire.Velocity,closest,token);
                        if(!Valid(token)) yield break;
                        if(!Enemy(closest)) continue;
                    } else MarkGround(closest.transform.position,.7f,.22f);
                    if(s.phase==1) { closest.tauntUntil=Time.time+1;closest.controlSource=player; }
                    HitRoster(closest,s,value,s.damageType);yield return new WaitForSeconds(.14f);
                } yield break;
            case "21003":flagPoint=dest;flagUntil=Time.time+s.duration;Grant(s);break;
            case "21002":if(Time.time<flagUntil && InLine(flagPoint,origin,dir,s.range,s.width,0)) { Teleport(flagPoint);s.control=1;RestoreCooldown(1);ready[1]=0; }break;
            case "21202":case "41702":case "50604":pulses=3;gap=.22f;break;
            case "21704":Grant(s);
                if(arts) { EmitOn(arts.Lookup("217_4_2_1"),player);EmitOn(arts.Lookup("217_4_2"),player,s.duration); }
                for(int n=0;n<5 && Valid(token);n++) {
                    yield return new WaitForSeconds(2);
                    if(Valid(token)) StartCoroutine(ExecuteRoster(loadout.skills[1].Copy(),null,origin,dir,player.transform.position,token,moveToken));
                }
                yield break;
            case "21703":case "42203":
                float lifetime=id=="21703" ? 90 : 30;
                if(arts) {
                    yield return FlyArt(id=="21703" ? "217_5_1" : "422_3_2",player.ShotOrigin,dest,13,null,token,1.5f);
                    if(!Valid(token)) yield break;
                }
                var trap=arts ? Show(id=="21703" ? "217_4_4" : "422_3_2",dest,dir,lifetime) : null;
                Traps++;
                if(!trap) MarkGround(dest,s.radius,lifetime);
                float expiry=Time.time+lifetime;
                while(Valid(token) && Time.time<expiry && !Area(dest,arts ? 2 : 1).Any(u=>id!="42203" || u.kind==CombatUnit.Kind.Hero)) yield return new WaitForSeconds(.1f);
                Retire(trap);Traps--;if(Time.time>=expiry || !Valid(token)) yield break;
                if(arts) Show(id=="21703" ? "217_4_1" : "422_3_4",dest,dir);break;
            case "30102":foreach(var u in Area(origin,s.radius)) u.ReduceMagic(second,5);s.duration=5;Grant(s,1);yield break;
            case "30103":yield return new WaitForSeconds(2);break;
            case "30203":s.armorBonus+=5*Area(dest,s.radius).Count();Grant(s);break;
            case "46804":
                if(!Enemy(target) || target.AbsorbSpell(player,s.castId)) yield break;
                s.duration=PulseData(id,Mathf.Max(1,Actor.Progression.Rank(2))).life;
                Grant(s);ApplyPulse(target,s);yield break;
            case "30204":case "50704":
                int ticks=id=="50704" ? 4 : 6;
                if(!Enemy(target) || target.AbsorbSpell(player,s.castId)) yield break;
                Channeling=true;target.stunUntil=Time.time+ticks*.5f;
                for(int n=0;n<ticks && Valid(token) && Enemy(target);n++) {
                    if(FlatDistance(player.transform.position,target.transform.position)>6 || movement!=moveToken || player.AttackLocked) {
                        target.stunUntil=Time.time;break;
                    }
                    HitRoster(target,s,id=="50704" ? target.maxHealth*s.life/ticks : value,s.damageType,false);
                    if(id=="30204") Actor.Progression.Heal(s.heal);
                    if(id=="50704") Actor.Progression.Heal((target.Alive ? target.maxHealth*s.life/ticks : player.maxHealth*.5f));
                    yield return new WaitForSeconds(.5f);
                }
                Channeling=false;yield break;
            case "30404":case "41102":case "45002":case "46803":case "50203":case "50702":Grant(s);break;
            case "41202":if(Enemy(target) && !target.AbsorbSpell(player,s.castId)) { ApplyPulse(target,s);HitRoster(target,s,0,1); }yield break;
            case "43703":case "46903":
                s.duration=36000;Grant(s);
                while(Valid(token) && Has(id)) {
                    if(id=="43703") {
                        MarkGround(player.transform.position,s.radius,.9f);
                        foreach(var foe in Area(player.transform.position,s.radius)) { HitRoster(foe,s,value,1);foe.ReduceMagic(15,1.1f); }
                    }
                    yield return new WaitForSeconds(1);
                    if(!Valid(token) || !Has(id)) yield break;
                    if(Mana<30) { ends[id]=0;ready[1]=Time.time+s.cooldown;yield break; }
                    Mana-=30;
                }
                yield break;
            case "41204":case "41904":case "44804":case "48304":case "50102":
                pulses=Mathf.RoundToInt(s.duration);gap=1;follow=s.mode=="self";break;
            case "41404":invulnerable=Time.time+5;s.attackHaste=.4f;Grant(s);if(Enemy(target)) { value=target.maxHealth*s.hpRatio;Actor.Progression.Heal(value);target.Slow(s.moveBonus,5); }break;
            case "41503":HealGroup(origin,s.range,s.heal);break;
            case "41504":case "41704":case "41804":case "41903":case "48504":case "50004":
                pulses=2;gap=id=="41504" || id=="41804" ? 3 : id=="50004" ? 1.5f : 2;
                if(id=="41804" || id=="41704" || id=="50004") { Channeling=true;player.motionUntil=Time.time+gap; }
                if(id=="41804") { HealGroup(origin,s.radius,s.heal);second=value;value=0; }
                if(id=="41504") second=last;
                break;
            case "41603":if(++pressure%3==0) s.control=1;break;
            case "41803":pulses=3;gap=1;break;
            case "42104":s.control=1;break;
            case "42103":for(int n=0;n<2 && Valid(token);n++) { HealGroup(dest,s.radius,0,s.shield);MarkGround(dest,s.radius,1);yield return new WaitForSeconds(1); }yield break;
            case "42202":Knock(player,-dir,2);break;
            case "42204":Grant(s,Actor.Progression.Rank(2)==1 ? 8 : 10);yield break;
            case "42403":HealGroup(origin,s.radius,s.heal);spellGuard=5;Grant(s);yield return new WaitForSeconds(5);if(spellGuard<=0) yield break;spellGuard=0;break;
            case "42502":Refill(2);break;
            case "42503":Refill(2);Grant(s);break;
            case "42504":value+=second*Mana;Mana=0;break;
            case "42602":case "44502":case "50603":focus=target;Grant(s);break;
            case "42703":follow=true;pulses=6;break;
            case "42904":player.invisibleUntil=Time.time+1;MarkGround(origin,2,s.duration);break;
            case "43002":s.width=2;pulses=5;gap=.1f;if(Has("43004")) value=second;break;
            case "43003":if(Has("43004")) { value=second;s.control=1; }break;
            case "43302":Grant(s,3);yield break;
            case "43803":s.bonusRange=5;Grant(s,1);yield break;
            case "44304":s.stealth=2.5f;player.invisibleUntil=Time.time+s.stealth;Grant(s);break;
            case "44403":s.mitigation=.2f;s.duration=3;Grant(s);break;
            case "44404":if(s.phase==2) { s.mode="self";s.radius=4; }break;
            case "44402":if(s.phase==3) { s.mode="self";s.radius=4;s.control=1; }break;
            case "44902":Grant(s,1);player.invisibleUntil=Time.time+2;yield break;
            case "45902":pulses=4;gap=.2f;break;
            case "46302":Actor.Progression.Heal(player.maxHealth*s.heal);break;
            case "46602":if(++pressure%3==0) s.control=1;break;
            case "46902":if(s.phase==2) value=second;if(s.phase==3) { value=last;s.radius=3; }else s.slow=0;break;
            case "46904":if(s.phase==1) { focus=target;s.root=s.silence=0;Barrier(player.maxHealth*.1f,5); }
                else if(Enemy(focus)) { Actor.Agent.Warp(focus.transform.position);target=focus;s.mode="self";s.radius=3;value=second; }break;
            case "48002":HealGroup(origin,s.range,s.heal);break;
            case "48004":pulses=7;gap=1;break;
            case "48402":if(s.phase==1) { s.mode="self";s.radius=4;value=second;Actor.Progression.Heal(10); }
                else if(s.phase==2) { s.range=6;s.armorShred=.35f;s.duration=5;value=last; }break;
            case "48403":if(s.phase==2) { s.control=.5f;value=last; }break;
            case "48503":s.moveBonus=.4f;Grant(s);s.radius=3;break;
            case "48604":stance=(stance+1)%3;
                if(stance!=1) s.attackBonus=0;if(stance!=0) s.moveBonus=s.attackHaste=0;
                if(stance==2) { Actor.Progression.Heal(player.maxHealth*s.heal);Refill(Actor.MaxMana*.1f); }
                Message=new[]{"风","火","冰"}[stance]+"元素";Grant(s);yield break;
            case "48404":Refill(50);break;
            case "48602":if(stance==0) s.control=.6f;break;
            case "48603":if(stance==1) { pulses=3+Actor.Progression.Rank(1);gap=1; }break;
            case "48704":value+=s.paid;break;
            case "50103":
                yield return new WaitForSeconds(.3f);
                if(!Valid(token)) yield break;
                value=80+40*(Mathf.Max(1,Actor.Progression.Rank(1))-1)+.35f*Actor.SpellPower;
                s.slow=.30f;s.debuffDuration=3;break;
            case "50403":pulses=4;gap=1;break;
            case "50703":player.invisibleUntil=Time.time+s.duration;Grant(s);
                yield return new WaitForSeconds(s.duration);
                for(int n=0;n<3 && Valid(token);n++) { Actor.Progression.Heal(s.heal);Refill(5);yield return new WaitForSeconds(1); }yield break;
            case "50802":if(s.phase==3) s.control=1;break;
            case "50803":if(s.phase==1) {
                Grant(s);yield return new WaitForSeconds(3);
                if(Valid(token) && ends.TryGetValue(id,out var expire) && expire>0) Actor.Progression.Heal(s.heal);
                yield break;
            }
            ends[id]=0;break;
            case "50904":pulses=8;gap=.13f;break;
            case "51004":if(Enemy(focus) && Marks(focus)>0) Actor.Agent.Warp(focus.transform.position);ready[0]=0;pulses=4;gap=.25f;follow=true;break;
        }
        if(!Valid(token)) yield break;
        if(s.mode=="buff") { Grant(s);MarkGround(origin,1,.6f);yield break; }
        if(s.mode=="bounce") {
            var seen=new HashSet<CombatUnit>();var start=player.ShotOrigin;
            var bounce=arts ? arts.Skill(id).objects.FirstOrDefault() : null;
            for(int i=0;i<(id=="21504" ? 5 : s.count) && Valid(token) && Enemy(target);i++) {
                var pos=target.transform.position;
                if(bounce!=null && bounce.Velocity>0) {
                    yield return FlyArt(bounce.key,start,pos,bounce.Velocity,target,token);
                    if(!Valid(token) || !Enemy(target)) yield break;
                    pos=target.transform.position;start=pos+Vector3.up*target.aimHeight;
                } else MarkGround(pos,1,.25f);
                seen.Add(target);HitRoster(target,s,value,s.damageType);
                if(id=="41802") HealGroup(origin,6,s.heal);
                target=Area(pos,5).Where(u=>!seen.Contains(u)).OrderBy(u=>FlatDistance(pos,u.transform.position)).FirstOrDefault();
                if(bounce==null) yield return new WaitForSeconds(.22f);
            } yield break;
        }
        for(int n=0;n<pulses && Valid(token);n++) {
            if(n>0) { yield return new WaitForSeconds(gap);if(!Valid(token)) yield break; }
            if(arts && n>0 && id=="43002") ObjectArt(s,origin,dir,dest,target,token);
            var center=follow || s.mode=="self" ? player.transform.position : dest;
            if(id=="48004" || id=="50102") HealGroup(center,s.radius,s.heal);
            IEnumerable<CombatUnit> victims=Area(center,s.radius);
            switch(s.mode) {
                case "line":case "dash":
                    float length=s.mode=="dash" ? FlatDistance(origin,dest)+.5f : s.range;
                    victims=Line(origin,dir,length,s.width).OrderBy(u=>FlatDistance(origin,u.transform.position));
                    if(arts && id=="43002" && !Has("43004")) victims=victims.Take(1);
                    if(id=="30202" || id=="21502") victims=victims.Take(1);
                    if(n==0 && !arts) {
                        var ray=combat.CreateRing("Skill line",1,null);ray.loop=false;ray.positionCount=2;
                        ray.SetPosition(0,origin+Vector3.up);ray.SetPosition(1,origin+Vector3.up+dir*length);
                        ray.startColor=ray.endColor=Color.cyan;Track(ray.gameObject);Destroy(ray.gameObject,.22f);
                    }break;
                case "target":case "strike":
                    victims=s.mode=="strike" && s.radius>0 && target!=null ? Area(target.transform.position,s.radius) : new[]{target};break;
                case "cone":victims=Cone(origin,dir,s.range,s.angle);break;
                case "map":victims=Targets().Where(u=>Enemy(u) && u.kind==CombatUnit.Kind.Hero);break;
                default:if(!arts) MarkGround(center,s.radius,pulses>1 ? gap : .42f);break;
            }
            int index=0;
            foreach(var u in victims.ToArray()) {
                if(!Enemy(u)) continue;
                if(u.AbsorbSpell(player,s.castId)) {index++;continue;}
                float hit=value;int kind=s.damageType;
                switch(id) {
                    case "20503":Dot(u,second,1,2,.45f);u.tauntUntil=Time.time+1.5f;u.controlSource=player;break;
                    case "21702":if(arts) EmitOn(arts.Lookup("217_2_2_1"),u);break;
                    case "41902":if(arts) EmitOn(arts.Lookup("419_2_4"),u,4);SetMark(u,4,1);ApplyPulse(u,s);break;
                    case "21703":case "42903":case "46303":case "48302":case "50402":ApplyPulse(u,s);break;
                    case "30202":Knock(u,origin-u.transform.position,Mathf.Max(0,FlatDistance(origin,u.transform.position)-1));break;
                    case "30402":if(FlatDistance(origin,u.transform.position)<=3) u.ReceiveDamage(player,second,2);break;
                    case "44303":if(calibration) bladeMarks[u]=Time.time+5;else SetMark(u,5,1);break;
                    case "41002":case "41003":MarkKnife(u);break;
                    case "41504":case "41804":case "41903":case "48504":case "50004":if(n>0) hit=second;break;
                    case "41604":if(u.health<u.maxHealth*.5f) hit*=2;break;
                    case "41703":if(Marks(u)==0) continue;SetMark(u,0,0);break;
                    case "41704":if(n==0) { u.tauntUntil=Time.time+2;u.controlSource=player; }else hit=second;break;
                    case "42703":if(n==2) u.rootUntil=Time.time+1;break;
                    case "42702":case "42704":if(Mana>=Actor.MaxMana) hit=second;break;
                    case "43304":case "45904":hit+=u.maxHealth*s.hpRatio;break;
                    case "43702":if(Area(center,s.radius).Count()==1) hit*=2;break;
                    case "43704":foreach(var other in Area(u.transform.position,s.radius)) if(other!=u) { Bonus(other,second);other.stunUntil=Time.time+1; }break;
                    case "43804":hit+=second*Area(center,s.radius).Count();Knock(u,center-u.transform.position,3);break;
                    case "44304":if(calibration ? ConsumeBlade(u) : Marks(u)>0) { Actor.Progression.Heal(hit);if(!calibration) SetMark(u,0,0); }break;
                    case "44802":ApplyPulse(u,s);break;
                    case "45004":Dot(u,second,3);Dot(u,last,1,1,3);break;
                    case "48303":if(Marks(u)>0) u.stunUntil=Time.time+1;break;
                    case "48502":if(index>0) hit=second;break;
                    case "48602":if(stance==2) { if(Marks(u)>0) hit+=second;if(index>0) hit*=.5f;SetMark(u,5,1); }break;
                    case "48603":if(stance==1 && n>0) hit=second;if(stance==2) { if(Marks(u)>0) u.stunUntil=Time.time+1.5f;SetMark(u,5,1); }break;
                    case "48703":u.ReceiveDamage(player,second,1);break;
                    case "50103":u.Wound(5);ApplyPulse(u,s);break;
                    case "50403":if(n<3) { hit=second;Knock(u,center-u.transform.position,1); }break;
                    case "50604":hit=(n==2 ? last : n==1 ? second : value)*(1+souls*.05f);break;
                    case "51002":if(index==0) { focus=u;SetMark(u,1,1); }ready[1]-=2;break;
                    case "50702":if(Marks(u)>0) hit*=1.5f;break;
                    case "50804":u.weaken=.3f;u.weakenUntil=Time.time+3;break;
                }
                if(arts && id=="41203") Detonate(u);
                if(arts && id=="43003" && Has("43004")) EmitOn(arts.Lookup("430_3_4"),u,1);
                if(arts && id=="50402") EmitOn(arts.Lookup("504_2_4"),u,4);
                int hitsBefore=u.hitsReceived;
                HitRoster(u,s,hit,kind,n==0 || id=="50604");index++;
                if(id=="41004" && u.hitsReceived>hitsBefore) TriggerKnife(u);
                if(id=="41604" && !u.Alive) ready[2]=0;
            }
        }
        if(id=="41804" || id=="41704" || id=="50004") Channeling=false;
    }
}
