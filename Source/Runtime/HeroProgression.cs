using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

// Match-local growth and inventory belong to one actor, including the F9 companion.
public sealed partial class HeroProgression : MonoBehaviour
{
    public HeroActor Actor { get; private set; }
    public BattleProgression Owner { get; private set; }
    public BattleStats Stats { get; private set; }
    public int Level { get; private set; } = 1;
    public int Experience { get; private set; }
    public int Gold { get; private set; }
    public int SkillPoints { get; private set; }
    public int Rewards { get; private set; }
    public string Message { get; private set; }
    readonly List<string> inventory=new List<string>();readonly int[] ranks={1,1,1};
    public IReadOnlyList<string> Inventory { get { return inventory; } }
    public float BlueUntil { get; private set; }
    public float RedUntil { get; private set; }
    public bool Blue { get { return Time.time<BlueUntil; } }
    public bool Red { get { return Time.time<RedUntil; } }
    BattleData.Hero table;bool blueWasActive;
    public int NextExperience { get { return Level>=table.levels.Length ? 0 : table.levels[Level-1].experience; } }
    public int Rank(int slot) { return slot>=0 && slot<3 ? ranks[slot] : 0; }
    public BattleStats Native { get { return table.levels[Level-1]; } }
    public void Initialize(HeroActor actor,BattleProgression owner) {
        Actor=actor;Owner=owner;table=owner.Data.ForHero(actor.Loadout.heroId,actor.Loadout.weaponId);
        Level=1;Experience=SkillPoints=Rewards=0;Gold=owner.Data.initialGold;inventory.Clear();ResetImpact(true);ResetGear(true);for(int i=0;i<3;i++) ranks[i]=1;
        BlueUntil=RedUntil=0;blueWasActive=false;Message="击杀与附近兵线提供经验；P 打开装备商店。";Stats=null;Recompute(false);
    }
    internal bool PayForEye() {
        if(!Actor.Active || !Actor.Unit.Alive || !Owner.InShop(Actor.Unit) || Gold<EyeData.Price || Owner.combat.structures.MatchEnded)return false;
        Gold-=EyeData.Price;return true;
    }
    public int SpendFraction(float part) { int cost=Math.Min(150,Mathf.FloorToInt(Gold*Mathf.Clamp01(part)));Gold-=cost;return cost; }
    public void Earn(int experience,int gold) {
        if(!Actor.Active || Owner.combat.structures.MatchEnded || experience<0 || gold<0) return;
        Gold=Math.Min(1000000,Gold+gold);
        if(Actor.Unit.Alive) Experience=(int)Math.Min(1000000L,(long)Experience+experience);
        int previous=Level;
        while(Level<table.levels.Length && Experience>=NextExperience) { Level++;SkillPoints++; }
        if(Level!=previous) { Recompute(true);Message="升至 "+Level+" 级 · 获得 "+(Level-previous)+" 个技能点"; }
        if(experience>0 || gold>0) Rewards++;
    }
    public void PassiveGold(int gold) { if(Actor.Active && gold>0) Gold=Math.Min(1000000,Gold+gold); }
    public void Tick() {
        if(!Actor.Active || !Actor.Unit.Alive) return;
        if(blueWasActive!=Blue) { Recompute(false);blueWasActive=Blue; }
        GearTick();Heal(Stats.healthRegen*Time.deltaTime);
    }
    public void GiveBuff(bool blue) {
        if(!Actor.Active || !Actor.Unit.Alive) return;
        if(blue) { BlueUntil=Time.time+Owner.Data.blueDuration;blueWasActive=true; }
        else RedUntil=Time.time+Owner.Data.redDuration;
        Recompute(false);
    }
    public void OnDeath() { ResetImpact(false);ResetGear(false); BlueUntil=RedUntil=0;blueWasActive=false;Recompute(false); }
    public void Heal(float amount) { if(Actor.Unit.Alive && amount>0) Actor.Unit.health=Mathf.Min(Actor.Unit.maxHealth,Actor.Unit.health+amount*Actor.Unit.Recovery*(1+Stats.healing)); }
    public float AttackDamage(float raw,CombatUnit target) { return RollCritical(raw,target); }
    public void OnAutoHit(CombatUnit target,float received) {
        Siphon(target,received);
        ApplyGear(target);
        if(Red && Combatant(target) && target.Alive && Actor.Unit.Alive) { target.Slow(.2f,2);target.ReceiveDamage(Actor.Unit,8+Level*2,2); }
    }
    public void OnSpellHit(float received,bool area) { Heal(received*(Stats.spellVamp+ExtraVamp)*(area ? 1f/3 : 1)); }
    public void Recompute(bool levelGain) {
        ForgetSoldEffects();GearChange();var old=Stats;var extra=new BattleStats();var unique=new Dictionary<string,BattleData.Modifier>();
        foreach(string id in inventory) foreach(var m in Owner.Data.FindItem(id).modifiers) {
            if(string.IsNullOrEmpty(m.unique)) extra.Add(m.field,m.value);
            else if(!unique.TryGetValue(m.unique,out var existing) || m.value>existing.value) unique[m.unique]=m;
        }
        foreach(var m in unique.Values) extra.Add(m.field,m.value);
        Stats=Native.Copy();
        Stats.health+=extra.health;Stats.mana+=extra.mana;Stats.damage+=extra.damage;Stats.ap+=extra.ap;Stats.armor+=extra.armor;Stats.magicResist+=extra.magicResist;
        Stats.healthRegen=(Stats.healthRegen+extra.healthRegen)*(1+extra.healthRegenPercent);Stats.manaRegen=(Stats.manaRegen+extra.manaRegen)*(1+extra.manaRegenPercent)+(Blue ? 5 : 0);
        Stats.attackSpeed=Mathf.Clamp(Stats.attackSpeed*(1+extra.attackSpeed),.1f,2.5f);Stats.moveSpeed=Mathf.Clamp((Stats.moveSpeed+extra.moveSpeed)*(1+extra.movePercent),.1f,8);
        Stats.crit=Mathf.Clamp01(Stats.crit+extra.crit);Stats.critDamage=Mathf.Max(1,Stats.critDamage+extra.critDamage);Stats.cooldown=Mathf.Clamp(Stats.cooldown+extra.cooldown+(Blue ? .1f : 0),0,.4f);
        Stats.lifesteal=Mathf.Clamp(Stats.lifesteal+extra.lifesteal,0,.6f);Stats.spellVamp=Mathf.Clamp(Stats.spellVamp+extra.spellVamp,0,.6f);
        Stats.armorPen+=extra.armorPen;Stats.magicPen+=extra.magicPen;Stats.armorPenPercent=Mathf.Clamp01(Stats.armorPenPercent+extra.armorPenPercent);Stats.magicPenPercent=Mathf.Clamp01(Stats.magicPenPercent+extra.magicPenPercent);
        Stats.manaRegenPercent=extra.manaRegenPercent;Stats.healthRegenPercent=extra.healthRegenPercent;Stats.healing=extra.healing;Stats.tenacity=extra.tenacity;ItemStats();
        var u=Actor.Unit;float oldMax=u.maxHealth;u.maxHealth=Stats.health;u.stats=Stats;
        if(old==null) u.health=Stats.health;
        else if(u.Alive) u.health=levelGain ? Mathf.Min(u.maxHealth,u.health+Mathf.Max(0,u.maxHealth-oldMax)) : Mathf.Min(u.maxHealth,u.health/Mathf.Max(1,oldMax)*u.maxHealth);
        if(Actor.Skills!=null && Actor.Skills.Actor==Actor) Actor.Skills.ApplyStats(old!=null ? old.mana : Stats.mana,levelGain);
        else { u.damage=Stats.damage;u.armor=Stats.armor;u.magicResist=Stats.magicResist;u.interval=1/Stats.attackSpeed;Actor.Agent.speed=Stats.moveSpeed; }
    }
    bool Trading(out string reason) {
        reason=!Actor.Active || Owner.combat.structures.MatchEnded ? "对局已结束。" : !Actor.Unit.Alive ? "死亡时无法购买。" : !Owner.InShop(Actor.Unit) ? "请回己方泉水购买或出售。" : "";
        return reason=="";
    }
    // One bit per slot. Duplicate components must consume separate inventory slots.
    internal bool TakePart(string id,ref int mask) {
        for(int i=0;i<inventory.Count;i++)if(inventory[i]==id && (mask&(1<<i))==0){
            mask|=1<<i;return true;
        }
        return false;
    }
    int Credit(string id,ref int mask){
        var part=Owner.Data.FindItem(id);
        if(TakePart(id,ref mask))return part.cost;
        int value=0;
        foreach(var child in part.ingredients)value+=Credit(child,ref mask);
        return value;
    }
    internal int Price(BattleData.Item item,out int mask){
        int price=item.cost;mask=0;
        foreach(var part in item.ingredients)price-=Credit(part,ref mask);
        return Mathf.Max(0,price);
    }
    public bool Quote(string id,out int price,out int[] consumed,out string reason) {
        price=0;consumed=Array.Empty<int>();var item=Owner.Data.FindItem(id);
        if(item==null) { reason="装备不存在。";return false; }
        price=Price(item,out int mask);
        if(mask!=0){
            int count=0;
            for(int i=0;i<inventory.Count;i++)if((mask&(1<<i))!=0)count++;
            consumed=new int[count];
            for(int i=0;i<inventory.Count;i++)if((mask&(1<<i))!=0)consumed[--count]=i;
        }
        if(!Trading(out reason)) return false;
        if(inventory.Count-consumed.Length>=6) { reason="六个装备栏已满。";return false; }
        if(Gold<price) { reason="金币不足，还需 "+(price-Gold)+"。";return false; }
        return true;
    }
    public bool Buy(string id) {
        if(!Quote(id,out var price,out var used,out var reason)) { Message=reason;return false; }
        foreach(int slot in used) inventory.RemoveAt(slot);inventory.Add(id);Gold-=price;Recompute(false);
        Message="已购入 "+Owner.Data.FindItem(id).name+" · 花费 "+price;return true;
    }
    public bool Sell(int slot) {
        if(!Trading(out var reason)) { Message=reason;return false; }
        if(slot<0 || slot>=inventory.Count) { Message="请选择有效装备栏。";return false; }
        var item=Owner.Data.FindItem(inventory[slot]);inventory.RemoveAt(slot);Gold=Math.Min(1000000,Gold+item.sell);Recompute(false);Message="已出售 "+item.name;return true;
    }
    public bool CanUpgrade(int slot) {
        if(slot<0 || slot>=3 || SkillPoints<=0 || !Actor.Active || !Actor.Unit.Alive || Actor.Skills.Busy || Actor.Skills.Channeling || Actor.Skills.Spinning) return false;
        var data=Owner.Data.skills.First(s=>s.id==Actor.Loadout.skills[slot].id);int next=ranks[slot]+1;
        if(next>data.ranks.Length) return false;
        foreach(var e in data.ranks[next-1].entries) if(e.field=="required") return Level>=e.value;
        return Level>=(slot==2 ? 8 : next*2-1);
    }
    public bool Upgrade(int slot) {
        if(!CanUpgrade(slot)) { Message="技能点或英雄等级不足，或技能正在执行。";return false; }
        var s=Actor.Loadout.skills[slot];var data=Owner.Data.skills.First(d=>d.id==s.id);int next=ranks[slot]+1;
        int previousCharges=s.charges;
        foreach(var e in data.ranks[next-1].entries) {
            var field=typeof(HeroSkills.Definition).GetField(e.field);if(field==null) throw new Exception("Unknown rank field "+e.field);
            field.SetValue(s,field.FieldType==typeof(int) ? (object)Mathf.RoundToInt(e.value) : e.value);
        }
        ranks[slot]=next;Actor.Skills.RankChanged(slot,previousCharges);SkillPoints--;Message=s.name+"升至 "+next+" 级";return true;
    }
}
