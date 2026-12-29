using System.Collections.Generic;
using System.Linq;
using UnityEngine;

public sealed partial class CombatUnit {
    [System.NonSerialized] public float stasisEnd,nextMask;
    static int castSequence;
    internal static int NewCast()=>++castSequence;
    float iceEnd,maskEnd,equipmentWound,coldEnd,coldPower,woundStart;
    [System.NonSerialized] internal GameObject maskVisual;
    int iceLayers,maskLayers;
    internal void GearCue(int id) { if(owner && Alive) owner.ShowGearCue(this,id); }
    public bool Stasis=>Time.time<stasisEnd;
    public float ControlScale=>actor && actor.Progression ? 1-actor.Progression.Toughness : 1;
    float ControlTime(float old,float next) {
        if(next<=Time.time || old==next) return next;
        if(Stasis) return old;
        return Mathf.Max(old,Time.time+(next-Time.time)*ControlScale);
    }
    float gearstun;
    public float stunUntil {get=>gearstun;set=>gearstun=ControlTime(gearstun,value);}
    float gearsilence;
    public float silenceUntil {get=>gearsilence;set=>gearsilence=ControlTime(gearsilence,value);}
    float gearroot;
    public float rootUntil {get=>gearroot;set=>gearroot=ControlTime(gearroot,value);}
    float gearfear;
    public float fearUntil {get=>gearfear;set=>gearfear=ControlTime(gearfear,value);}
    float geartaunt;
    public float tauntUntil {get=>geartaunt;set=>geartaunt=ControlTime(geartaunt,value);}
    float gearblind;
    public float blindUntil {get=>gearblind;set=>gearblind=ControlTime(gearblind,value);}
    float geardisarm;
    public float disarmUntil {get=>geardisarm;set=>geardisarm=ControlTime(geardisarm,value);}
    float gearattackSlow;
    public float attackSlowUntil {get=>gearattackSlow;set=>gearattackSlow=ControlTime(gearattackSlow,value);}
    public float IceSlow=>Time.time<iceEnd ? .1f+.05f*iceLayers : 0;
    public float MaskReduction=>Time.time<maskEnd ? maskLayers*.05f : 0;
    public float Recovery=>Time.time>=woundStart && Time.time<equipmentWound ? .5f : Time.time<WoundUntil ? .9f : 1;
    public void Ice() {iceLayers=Time.time<iceEnd ? Mathf.Min(4,iceLayers+1) : 1;iceEnd=Time.time+2*ControlScale;}
    public void Mask() {maskLayers=Time.time<maskEnd ? Mathf.Min(4,maskLayers+1) : 1;maskEnd=Time.time+5;nextMask=Time.time+.5f;}
    public void Wound(float duration) {
        if(Time.time>=equipmentWound) woundStart=Time.time+.2f;
        equipmentWound=Mathf.Max(equipmentWound,Time.time+.2f+duration);
    }
    public void Cold(float amount,float time) {coldPower=amount;coldEnd=Time.time+time*ControlScale;}
    public bool AbsorbSpell(CombatUnit source,int cast=0)=>actor && actor.Progression && actor.Progression.BlockSpell(source,cast);
    public bool HasAura(string item,bool allies,float distance) {
        if(!owner || !HeroProgression.Combatant(this)) return false;
        foreach(var a in owner.Heroes) {
            if(!a || !a.Active || !a.Unit.Alive || (a.Unit.team==team)!=allies || !a.Progression || !a.Progression.HasItem(item)) continue;
            Vector3 d=transform.position-a.Unit.transform.position;d.y=0;
            if(d.sqrMagnitude<=distance*distance) return true;
        }
        return false;
    }
    public float GearAttackRate=>Mathf.Max(.15f,1-RelayPenalty-Mathf.Max(Time.time<attackSlowUntil ? attackSlow : 0,Time.time<coldEnd ? coldPower : 0)-(HasAura("233002",false,5) ? .15f : 0));
    internal void CleanseGear() {
        stunUntil=silenceUntil=rootUntil=fearUntil=tauntUntil=blindUntil=disarmUntil=slowUntil=attackSlowUntil=0;
        if(iceFx) Destroy(iceFx);
        drainSlowUntil=frostUntil=iceEnd=coldEnd=0;controlSource=null;
    }
    void ResetEquipmentStatus() {
        ClearRelay();if(maskVisual) Destroy(maskVisual);
        stasisEnd=iceEnd=maskEnd=nextMask=coldEnd=equipmentWound=0;
    }
}

public sealed partial class HeroProgression {
    readonly Dictionary<string,float> readyGear=new Dictionary<string,float>();
    readonly Dictionary<CombatUnit,float> assisted=new Dictionary<CombatUnit,float>();
    readonly Dictionary<string,GameObject> wards=new Dictionary<string,GameObject>();
    float cleanEnd,reapTime,hasteEnd,enrageReady,regenEnd,nextHeart,nextFire,nextSnake,chargedEnd,chargedLock,manaLock;
    float crownLock,magicLock,staffLock,helmLock,helmStart,helmEnd,spellReady;
    float charge;
    // Separate source IDs, even when two layers share the same visual.
    sealed class Pool {
        float remaining,expires;
        public float Left=>Time.time<expires ? remaining : 0;
        public void Clear() { remaining=expires=0; }
        public void Start(float capacity,float expiry) {
            remaining=Mathf.Floor(capacity);expires=expiry;
        }
        public void Take(ref float hit,bool partial) {
            if(Left<=0 || hit<=0) return;
            // The shield pass operates on the integer damage record. A partial
            // shield truncates the part deducted and the part passed on separately.
            float damage=Mathf.Floor(hit);
            float share=partial ? Mathf.Floor(damage*.3f) : damage;
            float absorbed=Mathf.Min(share,Left);
            remaining-=absorbed;
            hit=(partial ? Mathf.Floor(damage*.7f) : 0)+(share-absorbed);
        }
    }
    readonly Pool maw=new Pool(),pillar=new Pool(),crown=new Pool(),helmet=new Pool();
    readonly List<Pool> layers=new List<Pool>(4);
    void Grant(Pool layer,float capacity,float expiry) {
        if(layer.Left>0) return;
        layers.Remove(layer);
        layer.Start(capacity,expiry);
        layers.Add(layer);
    }
    internal float Layer(int effect)=>effect==1401 ? maw.Left : effect==1464 ? pillar.Left : effect==1683 ? crown.Left : 0;
    int reaped,snake,stacks,manaStacks;
    Vector3 lastPosition;
    readonly List<string> listeners=new List<string>(6);
    CombatUnit blockedSource;
    int blockedCast;
    float blockedUntil,breakHealUntil;
    internal float GearRegen=>(Time.time<regenEnd ? 3 : 0)+(Time.time<breakHealUntil ? 9 : 0);
    void ForgetShield() {
        blockedSource=null;blockedCast=0;blockedUntil=breakHealUntil=0;
    }
    string notice;
    float noticeEnd;
    public bool HasItem(string id)=>inventory.Contains(id);
    bool Tome=>HasItem("333001") || HasItem("323001");
    bool Berserk;
    public int AxeStacks=>Time.time<hasteEnd ? stacks : 0;
    public float ExtraAP=>4*AxeStacks;
    public float ExtraAD=>reaped*2+(HasItem("131007") ? Mathf.Min(70,Actor.Unit.range*10) : 0);
    public float ExtraAS=>.04f*AxeStacks+(Berserk ? .2f : 0);
    public float ExtraVamp=>Berserk ? .1f : 0;
    public float ExtraLife=>ExtraVamp+Mathf.Floor(reaped*1f/100f)*.01f;
    public float MoveGear=>snake*.08f+(Time.time<reapTime ? .6f : Time.time<rageUntil ? ImpactRules.RageSpeed : 0);
    public float Freedom=>Time.time<cleanEnd ? .5f : 0;
    public float Toughness=>Mathf.Min(.8f,Stats.tenacity+Freedom);
    public float ManaFactor=>(HasItem("323002") || HasItem("333002")) && Actor.Skills ? 2-Mathf.Clamp01(Actor.Skills.Mana/Mathf.Max(1,Stats.mana)) : 1;
    public bool SpellReady=>HasItem("232001") && Time.time>=spellReady;
    public float ShieldLeft=>maw.Left+pillar.Left+crown.Left;
    public int ManaStacks=>manaStacks;
    public int Reaped=>reaped;
    public float Charge=>charge;
    public bool Helmet=>Time.time>=helmStart && Time.time<helmEnd;
    static float Distance(CombatUnit u,CombatUnit v) {
        Vector3 d=u.transform.position-v.transform.position;d.y=0;return d.magnitude;
    }
    void ResetGear(bool fresh) {
        cleanEnd=reapTime=hasteEnd=regenEnd=chargedEnd=helmEnd=noticeEnd=0;
        foreach(var pool in layers) pool.Clear();layers.Clear();charge=snake=stacks=0;
        ForgetShield();Berserk=false;assisted.Clear();reaped=fresh ? 0 : reaped/2;
        foreach(var go in wards.Values) if(go) Destroy(go);
        wards.Clear();lastPosition=Actor.Unit.transform.position;
        nextHeart=nextFire=nextSnake=Time.time;
        if(!fresh) return;
        listeners.Clear();manaStacks=0;enrageReady=0;
        crownLock=magicLock=staffLock=helmLock=spellReady=chargedLock=manaLock=0;readyGear.Clear();
    }
    void GearChange() {
        // An existing listener stays registered while another copy survives.
        for(int i=listeners.Count-1;i>=0;i--) if(!HasItem(listeners[i])) listeners.RemoveAt(i);
        foreach(string item in inventory) if(!listeners.Contains(item)) listeners.Add(item);
        if(!HasItem("232001")) ForgetShield();
        if(!Tome) manaStacks=0;
        if(!HasItem("131002")) reaped=0;
        if(!HasItem("132004")) snake=0;
        if(!HasItem("133002")) charge=0;
        if(!HasItem("321003")) chargedEnd=0;
        if(!HasItem("322001")) {hasteEnd=0;Berserk=false;}
        if(!HasItem("233005")) {helmEnd=0;helmet.Clear();}
        if(!HasItem("121003") && !HasItem("131003")) rageUntil=reapTime=0;
        if(!HasItem("232001") && !HasItem("222001")) regenEnd=0;
        if(!HasItem("232003")) maw.Clear();
        if(!HasItem("132005")) crown.Clear();
        if(!HasItem("333001")) pillar.Clear();
        RefreshWards();

        if(!HasItem("233005")) Ward("900_55",false);
    }
    void ItemStats() {
        if(Tome) Stats.mana+=manaStacks*(HasItem("333001") ? 10 : 8);
        if(HasItem("333001")) Stats.ap+=.03f*Stats.mana;
        if(HasItem("332003")) Stats.ap*=1.3f;
        if(HasItem("133001")) Stats.damage+=.025f*Stats.health;
        if(HasItem("331002")) Stats.spellVamp=Mathf.Min(.6f,Stats.spellVamp+.2f);
    }
    void RefreshWards() {
        Ward("900_9",SpellReady);
        Ward("002_zhiliao",Time.time<breakHealUntil);
        Ward("900_1",Time.time<rageUntil);
        Ward("900_11",HasItem("233003"));
        Ward("900_54",HasItem("233004"));
        Ward("201_1_1",HasItem("233005"));
        Ward("416_3_2",HasItem("131007"));
        Ward("900_10",maw.Left+crown.Left>0);
        Ward("424_1_6",pillar.Left>0);
        float t=Time.time;
        Hands("900_4",t<chargedEnd || t<edgeUntil);
        Hands("900_7",t<bladeUntil);
    }
    void Hands(string key,bool show) {
        Ward(key,show);
        Ward(key,show,"Dummy_RightHand_0");
    }
    void Ward(string key,bool show,string bone=null) {
        string fx=key;
        if(bone!=null) key=key=="900_4" ? "900_4R" : "900_7R";
        wards.TryGetValue(key,out var go);
        if(!show) { if(go) Destroy(go);wards.Remove(key);return; }
        if(!go && Actor.Skills && Actor.Unit.Alive) wards[key]=Actor.Skills.ItemFx(fx,Actor.Unit,float.PositiveInfinity,true,bone);
    }
    internal void GearTick() {
        var u=Actor.Unit;float t=Time.time;
        if(inventory.Count==0) {lastPosition=u.transform.position;return;}
        if(HasItem("133002")) {
            float dist=Vector3.Distance(u.transform.position,lastPosition);
            if(dist<2) charge=Mathf.Min(100,charge+5*dist);
        }
        lastPosition=u.transform.position;
        if(HasItem("132004") && t>=nextSnake) {snake=Mathf.Min(10,snake+1);nextSnake=t+ArmoryRules.SnakePeriod;}
        if(HasItem("231002") && t>=nextHeart) {Heal(.01f*u.maxHealth);nextHeart=t+ArmoryRules.HeartPeriod;}
        if(HasItem("233003") && t>=nextFire) {
            nextFire=t+ArmoryRules.FlamePeriod;
            foreach(var enemy in Actor.Skills.GearArea(u.transform.position,4)) GearDamage(enemy,30,1);
        }
        if(GearRegen>0) Heal(GearRegen*Time.deltaTime);
        RefreshWards();
        if(Helmet || wards.ContainsKey("900_55")) Ward("900_55",Helmet);
    }
    void StackAxe() {
        if(!HasItem("322001")) return;
        stacks=Mathf.Min(8,AxeStacks+1);hasteEnd=Time.time+8;
    }
    void GearCast(string id) {
        if(id=="1030000" || id!="21402" && DrainRules.BlocksBlade(id)) return;
        StackAxe();
        if(Tome && Time.time>=manaLock && manaStacks<75) {
            manaLock=Time.time+2;manaStacks++;
            if(HasItem("333001")) Actor.Skills.ItemFx("900_8",Actor.Unit,1);
            float mana=Actor.Skills.Mana;Recompute(false);Actor.Skills.SetGearMana(mana);
        }
        if(HasItem("321003") && Time.time>=chargedLock && !DrainRules.BlocksBlade(id)) chargedEnd=Time.time+6;
    }
    void ChargedHit(CombatUnit target,float t) {
        if(t<chargedEnd && t>=chargedLock) {
            chargedLock=t+2;chargedEnd=0;BladeProcs++;GearDamage(target,1+.75f*Actor.Unit.damage,0);
        }
    }
    void ChainHit(CombatUnit target) {
        if(charge<100) { charge=Mathf.Min(100,charge+10);return; }
        charge=0;
        foreach(var other in Actor.Skills.GearArea(target.transform.position,5).OrderBy(x=>x==target ? -1 : Distance(x,target)).Take(4)) {
            Actor.Skills.ItemFx("900_3",other,.5f);
            GearDamage(other,RollCritical(100,other),1);
        }
    }
    internal void Contact(CombatUnit target,int type,bool skill) {
        if(!Combatant(target) || inventory.Count==0) return;
        float t=Time.time;
        if(target.kind==CombatUnit.Kind.Hero) assisted[target]=t+10;
        if(!target.Alive) return;
        if(!skill) return;
        StackAxe();
        if(HasItem("333003")) {
            target.Ice();target.GearCue(63002);
            if(target.iceFx) Destroy(target.iceFx);
            target.iceFx=Actor.Skills.ItemFx("217_4_3",target,2*target.ControlScale,true);
        }
        if(HasItem("331001") && t>=target.nextMask) {
            target.Mask();
            if(target.maskVisual) Destroy(target.maskVisual);
            target.maskVisual=Actor.Skills.ItemFx("900_6",target,5,true);
        }
    }
    internal void GearDeath(CombatUnit victim,CombatUnit killer) {
        if(!Combatant(victim) || victim.team==Actor.Unit.team) return;
        bool mine=killer==Actor.Unit;
        bool credit=mine || assisted.TryGetValue(victim,out float until) && Time.time<until && killer.team==Actor.Unit.team;
        assisted.Remove(victim);
        if(!credit || !Actor.Unit.Alive || !Actor.Skills) return;
        if(mine) {
            if(HasItem("131002")) reaped=Mathf.Min(15,reaped+1);
            if(HasItem("121003") || HasItem("131003")) reapTime=Time.time+2;
            if(HasItem("312001")) Actor.Skills.Refill(10);
        }
        if(victim.kind!=CombatUnit.Kind.Hero) return;
        if(HasItem("333002")) Actor.Skills.Refill(.5f*Stats.mana);
        if(Helmet) Heal((mine ? .15f : .05f)*Stats.health);
    }
    internal bool BlockSpell(CombatUnit source,int cast) {
        if(!source || source.kind!=CombatUnit.Kind.Hero || source.team==Actor.Unit.team) return false;
        float now=Time.time;
        // SkillShield.TargetSourceID is a cast instance, not a skill table ID.
        if(cast!=0 && cast==blockedCast && source==blockedSource && now<blockedUntil) return true;
        if(!SpellReady) return false;
        blockedCast=cast;blockedSource=source;blockedUntil=now+1;
        spellReady=now+ArmoryRules.SpellTime;
        breakHealUntil=now+10;
        RefreshWards();
        return true;
    }
    // The client stores type 2 on Shield but the capacity walk does not read it.
    // Retain the description-based interpretation as an explicit comparison.
    internal static readonly bool MawMagicOnly=System.Array.IndexOf(System.Environment.GetCommandLineArgs(),"-mawMagicOnly")>=0;

    // Event 17 runs before the shield walk. Both predicates see current HP.
    internal void RequestWound(CombatUnit target,int type) {
        if(target.kind!=CombatUnit.Kind.Hero || !target.Alive || target.team==Actor.Unit.team) return;
        float duration=type==0 && HasItem("131006") && target.health<target.maxHealth ? 2 :
            type==1 && HasItem("333004") && target.health*5<target.maxHealth*2 ? 4 : 0;
        if(duration>0) {target.Wound(duration);Actor.Skills.WoundArt(target);}
    }
    internal float DefendGear(CombatUnit source,float incoming,int type,bool basic) {
        if(inventory.Count==0 || incoming<=0) return incoming;
        float t=Time.time;var u=Actor.Unit;
        if(HasItem("233005") && t>=helmLock && u.health*4<u.maxHealth &&
           source.team!=u.team && source.kind!=CombatUnit.Kind.Barracks && source.kind!=CombatUnit.Kind.Fountain) {
            helmLock=t+45;helmStart=t+.2f;helmEnd=helmStart+5;
        }
        snake=0;nextSnake=t+ArmoryRules.SnakePeriod;
        // _NotifyDamageSkill walks ShieldDataList from index zero. Only
        // materialize the delayed helmet once it can affect a hit.
        if(Helmet && helmet.Left<=0) Grant(helmet,999999,helmEnd);
        foreach(var layer in layers) {
            if(MawMagicOnly && layer==maw && type!=1) continue;
            layer.Take(ref incoming,layer==helmet);
            if(incoming<=0) break;
        }
        if(incoming>=u.health && HasItem("132005") && t>=crownLock) {
            crownLock=t+ArmoryRules.CrownTime;Grant(crown,1+.15f*u.maxHealth,t+3);
            incoming=Mathf.Max(0,u.health-1);
        }
        RefreshWards();
        return incoming;
    }
    // _NotifyDamage modifies HP (2101) before emitting event 19. The two
    // type-1001 listeners compare current / maximum HP, not predicted HP.
    internal void AfterGearDamage(CombatUnit source) {
        var u=Actor.Unit;
        if(!u.Alive || inventory.Count==0) return;
        float t=Time.time;
        if(source.kind==CombatUnit.Kind.Hero && source.team!=u.team) {
            if(HasItem("222001") || HasItem("232001")) regenEnd=t+10;
            if(HasItem("232001") && !SpellReady) spellReady=t+ArmoryRules.SpellTime;
        }
        // Cross multiplication keeps exact 20/30/40 percent boundaries stable on Mono.
        float percent=u.health*100f;
        foreach(string item in listeners) {
            if(item=="232003" && t>=magicLock && percent<30*u.maxHealth) {
                Grant(maw,250,t+5);u.GearCue(63020);magicLock=t+ArmoryRules.MagicTime;
            }
            if(item=="333001" && t>=staffLock && percent<20*u.maxHealth) {
                Grant(pillar,.2f*Stats.mana,t+3);staffLock=t+ArmoryRules.StaffTime;
            }
        }
        if(HasItem("322001")) {
            if(percent>=50*u.maxHealth) Berserk=false;
            else if(!Berserk && t>=enrageReady) {Berserk=true;enrageReady=t+30;}
        }
        RefreshWards();
    }
    // 1150 is a type-15 listener on request event 17. The reflected
    // DamageInfo is a separate magic hit, never another basic attack.
    internal void ReflectRequest(CombatUnit source,bool critical) {
        if(!HasItem("233001") || !Combatant(source) || !source.Alive || source.team==Actor.Unit.team) return;
        float multiplier=critical ? (source.actor && source.actor.Progression ? source.actor.Progression.Stats.critDamage : 2f) : 1;
        int reflected=(int)((int)source.damage*30/100f*multiplier);
        if(reflected>0) GearDamage(source,reflected,1);
    }
    internal void Retaliate(CombatUnit source) {
        if(!Combatant(source) || !source.Alive) return;
        if(HasItem("411001")) {source.Cold(.25f,2);source.Slow(.2f,2);source.GearCue(63002);}
        else if(HasItem("223001")) source.Cold(.15f,1);
    }
    public float RemainingItem(string id)=>id=="131004" ? DrainCooldown :
        readyGear.TryGetValue(id,out float due) ? Mathf.Max(0,due-Time.time) : 0;
    public bool UseItem(string id,CombatUnit target=null) {
        if(id=="131004") return TryDrain(target);
        var u=Actor.Unit;var s=Actor.Skills;
        if(!Actor.Active || !u.Alive || !HasItem(id) || !s || (u.player && Owner.ShopOpen) || u.Stasis || ArmoryRules.Cooldown(id)<=0) return false;
        if(RemainingItem(id)>0) return ItemNotice("装备冷却中");
        if(id!="131007" && (u.AttackLocked || Time.time<u.silenceUntil || Time.time<u.tauntUntil || s.Busy || s.Channeling || s.Dashing || s.Spinning)) return ItemNotice("当前状态无法使用装备");
        switch(id) {
            case "131007":
                u.CleanseGear();cleanEnd=Time.time+ArmoryRules.Free;s.ItemFx("900_56",u,2);break;
            case "332001":
                Actor.Stop();u.pendingTarget=null;u.stasisEnd=Time.time+ArmoryRules.Stasis;
                // 2077 specifies sound only. The stasis state has no shield capacity.
                break;
            case "411001":
                s.ItemFx("900_31",u,2);
                foreach(var foe in s.GearArea(u.transform.position,ArmoryRules.GuardRange)) {foe.Slow(ArmoryRules.GuardSlow,3);foe.GearCue(63002);}
                break;
            case "121004":
                if(!target || !Combatant(target) || !target.Alive || !Owner.combat.Seen(u.team,target) || !Owner.combat.CanDamage(u,target) || Distance(u,target)>ArmoryRules.CutRange)
                    return ItemNotice("请指向 3 米内的敌人");
                s.ItemFx("900_0",target,1);GearDamage(target,100,0);
                if(target.Alive) {target.Slow(.25f,2);target.GearCue(63002);s.ItemFx("217_4_3",target,2*target.ControlScale,true);}
                break;
            default:return false;
        }
        readyGear[id]=Time.time+ArmoryRules.Cooldown(id);
        return true;
    }
    bool ItemNotice(string text) {notice=text;noticeEnd=Time.time+1;return false;}
    public string ActiveLabel() {
        if(Time.time<noticeEnd) return notice;
        if(Time.time<drainNoticeUntil && OwnsAxes) return DrainLabel;
        var result=new List<string>();
        for(int i=0;i<inventory.Count;i++) {
            string id=inventory[i];if(ArmoryRules.Cooldown(id)<=0) continue;
            float left=RemainingItem(id);
            result.Add("["+(i+1)+(id=="131004" ? "/D" : "")+"] "+Owner.Data.FindItem(id).name+(left>0 ? " "+Mathf.CeilToInt(left)+"秒" : ""));
        }
        return string.Join("    ",result);
    }
}

public sealed partial class HeroSkills {
    internal void SetGearMana(float value) {Mana=Mathf.Min(value,Actor.MaxMana);}
    internal CombatUnit[] GearArea(Vector3 point,float range)=>Area(point,range).Where(x=>HeroProgression.Combatant(x) && FlatDistance(point,x.transform.position)<=range).ToArray();
    internal GameObject ItemFx(string key,CombatUnit u,float life,bool loop=false,string bone=null) {
        if(!arts || !u || !u.Alive) return null;
        var spec=arts.Lookup(key);
        if(bone!=null && spec!=null)
            spec=new DemoEffects.Spec{id=key,bone=bone,prefab=spec.prefab,scale=spec.scale,duration=spec.duration};
        return EmitOn(spec,u,life,loop);
    }
}
