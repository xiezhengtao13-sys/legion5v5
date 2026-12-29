using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

public sealed class BattleProgression : MonoBehaviour
{
    public CombatDemo combat;public TextAsset rulesAsset;public Texture2D itemAtlas;
    public BattleData Data { get; private set; }
    public bool ShopOpen { get; private set; }
    public bool LegacyHarness { get; private set; }
    public bool Enabled { get { return !LegacyHarness; } }
    public bool PauseTicks; // Only automated fixtures use this; normal matches tick continuously.
    public float StartedAt { get; private set; }
    float nextGold;Vector2 scroll;int category;readonly HashSet<int> rewarded=new HashSet<int>();
    static readonly string[] Categories={"全部","物理","法术","防御","机动"};
    void Awake() {
        if(!Application.isPlaying) return;
        Data=JsonUtility.FromJson<BattleData>(rulesAsset.text);
        Data.items=ArmoryRules.Items();
        var args=Environment.GetCommandLineArgs();LegacyHarness=args.Any(a=>new[]{"-structuresSmoke","-expansionSmoke","-skillsSmoke","-frameworkSmoke","-polishSmoke","-heroesSmoke","-skillsUiCapture","-polishUiCapture","-heroesUiCapture","-frameworkUiCapture","-structuresUiCapture","-expansionUiCapture","-combatSmoke","-combatUiCapture"}.Contains(a));
        if(!(Data.heroes.Length==50 && Data.skills.Length==30 || Data.heroes.Length==328 && Data.skills.Length==198) || Data.monsters.Length!=13 || Data.spawns.Length!=34 || Data.items.Any(i=>i.cost<0 || i.sell>i.cost)) throw new Exception("Invalid battle growth/equipment data");
    }
    public void PrepareRound() {
        EndRound();if(!Enabled) return;
        StartedAt=Time.time;nextGold=Time.time+Data.goldInterval;rewarded.Clear();
        combat.structures.rules.waveFirst=Data.waveFirst;combat.structures.rules.waveInterval=Data.waveInterval;
        combat.World.Died+=RewardDeath;
        combat.World.Revived+=RewardLife;
    }
    public void BeginRound() {
        if(!Enabled) return;
        foreach(var u in combat.structures.Units) {
            var r=Data.structureStats.FirstOrDefault(s=>s.id==u.nativeId);
            if(r!=null && u.kind!=CombatUnit.Kind.Fountain) ConfigureCommon(u,r.unit,1);
        }
    }
    void RewardLife(CombatUnit unit) { rewarded.Remove(unit.instanceId); }
    public void EndRound() { ShopOpen=false;scroll=Vector2.zero;combat.World.Died-=RewardDeath;combat.World.Revived-=RewardLife;rewarded.Clear(); }
    public int WorldLevel { get { return Mathf.Clamp(1+Mathf.FloorToInt((Time.time-StartedAt)/Data.regenLevelSeconds),1,10); } }
    public void ConfigureCommon(CombatUnit u,string id,int level) {
        if(!Enabled) return;var data=Data.units.First(s=>s.id==id);ApplyUnit(u,data.levels[Mathf.Clamp(level-1,0,data.levels.Length-1)]);
    }
    public void ApplyUnit(CombatUnit u,BattleStats row) {
        u.stats=row.Copy();u.maxHealth=u.health=row.health;u.damage=row.damage;u.armor=row.armor;u.magicResist=row.magicResist;
        u.interval=1/Mathf.Max(.1f,row.attackSpeed);u.rewardGold=row.gold;u.rewardExperience=row.rewardExperience;
    }
    public void Tick() {
        if(!Enabled || PauseTicks || !combat.RoundActive || combat.selection.MenuOpen || combat.structures.MatchEnded) return;
        if(Time.time>=nextGold) {
            int ticks=1+Mathf.FloorToInt((Time.time-nextGold)/Data.goldInterval);nextGold+=ticks*Data.goldInterval;
            foreach(var a in combat.Heroes) if(a!=null && a.Progression!=null) a.Progression.PassiveGold(ticks*Data.goldPerTick);
        }
        foreach(var a in combat.Heroes) if(a!=null && a.Progression!=null) a.Progression.Tick();
    }
    public void RewardDeath(CombatUnit victim,CombatUnit source) {
        if(!Enabled || source==null || victim==null || source.team==victim.team || !rewarded.Add(victim.instanceId)) return;
        foreach(var a in combat.Heroes) if(a && a.Progression) a.Progression.GearDeath(victim,source);
        int xp=victim.rewardExperience,gold=victim.rewardGold;
        if(victim.actor!=null && victim.actor.Progression!=null) { var r=victim.actor.Progression.Native;xp=r.rewardExperience;gold=r.gold; }
        if(xp==0 && gold==0) return; // F8 training targets and decoys have no bounty.
        var recipients=combat.Heroes.Where(a=>a!=null && a.Active && a.Unit.Alive && a.Unit.team==source.team && a.Progression!=null &&
            FlatDistance(a.Unit.transform.position,victim.transform.position)<=Data.experienceRadius).ToArray();
        for(int i=0;i<recipients.Length;i++) recipients[i].Progression.Earn(xp/recipients.Length+(i<xp%recipients.Length ? 1 : 0),0);
        bool building=victim.kind==CombatUnit.Kind.Tower || victim.kind==CombatUnit.Kind.Barracks || victim.kind==CombatUnit.Kind.Crystal;
        if(building) {
            var team=combat.Heroes.Where(a=>a!=null && a.Active && a.Unit.team==source.team && a.Progression!=null).ToArray();
            for(int i=0;i<team.Length;i++) team[i].Progression.Earn(0,gold/team.Length+(i<gold%team.Length ? 1 : 0));
        } else if(source.actor!=null && source.actor.Progression!=null) source.actor.Progression.Earn(0,gold);
        if(victim.kind==CombatUnit.Kind.Monster && source.actor!=null && source.actor.Progression!=null && source.Alive && (victim.nativeId=="47001" || victim.nativeId=="47003")) source.actor.Progression.GiveBuff(victim.nativeId=="47003");
    }
    public bool InShop(CombatUnit u) { return combat.structures.Units.Any(f=>f.kind==CombatUnit.Kind.Fountain && f.team==u.team && FlatDistance(f.transform.position,u.transform.position)<=combat.structures.rules.fountainRadius); }
    public void SetShop(bool value) { ShopOpen=value && Enabled && combat.RoundActive;if(ShopOpen) { combat.Player.actor.Stop();combat.skills.CancelAim(); } }
    static float FlatDistance(Vector3 a,Vector3 b) { a.y=b.y=0;return Vector3.Distance(a,b); }
    public bool PointerOverHud(Vector2 gui) { return Enabled && (combat.Player && combat.Player.actor && combat.Player.actor.Progression && combat.Player.actor.Progression.ActiveLabel().Length>0 && new Rect(335,104,640,33).Contains(gui) || new Rect(335,14,640,86).Contains(gui) || new Rect(990,153,275,230).Contains(gui) || ShopOpen && new Rect(335,108,930,449).Contains(gui)); }
    public void DrawHud() {
        if(!Enabled || !combat.RoundActive || combat.selection.MenuOpen || combat.Player.actor.Progression==null) return;
        var p=combat.Player.actor.Progression;var s=p.Stats;var label=new GUIStyle(GUI.skin.label) { fontSize=15,wordWrap=true };
        GUI.Box(new Rect(335,14,640,86),"");
        GUI.Label(new Rect(348,19,500,26),"Lv."+p.Level+"   经验 "+p.Experience+" / "+(p.NextExperience==0 ? "满级" : p.NextExperience.ToString())+"   金币 "+p.Gold+"   技能点 "+p.SkillPoints,label);
        GUI.Label(new Rect(348,48,490,48),"攻击 "+combat.Player.damage.ToString("0")+" / 法强 "+combat.Player.actor.SpellPower.ToString("0")+"   护甲 "+combat.Player.armor.ToString("0")+" / 魔抗 "+combat.Player.magicResist.ToString("0")+"\nCtrl + Q/W/E 升级技能"+(p.Blue ? " · 蓝增益" : "")+(p.Red ? " · 红增益" : ""),label);
        if(GUI.Button(new Rect(821,32,140,48),ShopOpen ? "关闭商店 (B)" : "装备商店 (B)",new GUIStyle(GUI.skin.button){fontSize=16})) SetShop(!ShopOpen);
        if(!combat.Compact && combat.jungle!=null) combat.jungle.DrawSummary(label);
        string active=p.ActiveLabel();
        if(!ShopOpen && active.Length>0) GUI.Box(new Rect(335,104,640,33),active,new GUIStyle(GUI.skin.box){fontSize=active.Length>48 ? 12 : 15,alignment=TextAnchor.MiddleCenter});
        if(!ShopOpen) return;
        Color color=GUI.color;GUI.color=new Color(.04f,.07f,.1f,.98f);GUI.DrawTexture(new Rect(335,108,930,449),Texture2D.whiteTexture);GUI.color=color;
        GUI.Box(new Rect(335,108,930,449),"");
        GUI.Label(new Rect(350,117,500,28),"装备商店 · 金币 "+p.Gold+" · "+(InShop(combat.Player) ? "己方泉水可购买/出售" : "回己方泉水交易"),label);
        category=GUI.Toolbar(new Rect(750,114,493,28),category,Categories);GUI.Label(new Rect(350,151,365,25),"装备栏 "+p.Inventory.Count+" / 6 · 合成自动抵扣组件",label);
        for(int i=0;i<6;i++) {
            float x=350+(i%2)*189,y=182+(i/2)*84;GUI.Box(new Rect(x,y,179,77),"");
            if(i>=p.Inventory.Count) { GUI.Label(new Rect(x+8,y+20,165,25),"空装备栏",label);continue; }
            var item=Data.FindItem(p.Inventory[i]);DrawIcon(new Rect(x+6,y+6,36,36),item);
            GUI.Label(new Rect(x+46,y+6,127,42),new GUIContent((i+1)+" "+item.name,HeroProgression.Passive(item.id)+" "+item.Description),label);
            bool before=GUI.enabled;GUI.enabled=combat.Player.Alive && InShop(combat.Player) && !combat.structures.MatchEnded;
            if(GUI.Button(new Rect(x+6,y+47,167,25),"出售 +"+item.sell)) p.Sell(i);GUI.enabled=before;
        }
        GUI.Label(new Rect(350,437,378,105),"攻速 "+s.attackSpeed.ToString("0.00")+" /秒 · 移速 "+s.moveSpeed.ToString("0.00")+"\n暴击 "+(s.crit*100).ToString("0")+"% · 暴伤 "+(s.critDamage*100).ToString("0")+"% · 冷却 "+(s.cooldown*100).ToString("0")+"%\n吸血 "+(s.lifesteal*100).ToString("0")+"% · 法术吸血 "+(s.spellVamp*100).ToString("0")+"%\n"+p.Message,label);
        var list=Data.items.Where(i=>category==0 || i.category==Categories[category]).OrderBy(i=>i.cost).ToArray();
        scroll=GUI.BeginScrollView(new Rect(745,152,503,338),scroll,new Rect(0,0,477,list.Length*68));
        for(int i=0;i<list.Length;i++) {
            var item=list[i];float y=i*68;DrawIcon(new Rect(6,y+4,45,45),item);GUI.Label(new Rect(60,y,305,24),item.name+" · 总价 "+item.cost,label);
            string passive=HeroProgression.Passive(item.id);
            if(ArmoryRules.Cooldown(item.id)>0) passive="装备栏数字键 · "+ArmoryRules.Cooldown(item.id)+" 秒冷却  "+passive;
            GUI.Label(new Rect(60,y+24,305,42),new GUIContent(item.Description,passive),new GUIStyle(label) { fontSize=13,wordWrap=true });
            bool before=GUI.enabled;GUI.enabled=p.Quote(item.id,out var price,out var used,out var reason);
            if(GUI.Button(new Rect(367,y+6,104,45),new GUIContent("购买 "+price,item.ingredients.Length>0 ? "组件抵扣；需要："+string.Join("、",item.ingredients.Select(id=>Data.FindItem(id).name)) : reason))) p.Buy(item.id);
            GUI.enabled=before;
        }
        GUI.EndScrollView();GUI.Label(new Rect(745,491,501,64),string.IsNullOrEmpty(GUI.tooltip) ? "装备属性实时生效；同名唯一效果取最高值。回己方泉水购买或出售。" : GUI.tooltip,new GUIStyle(label){fontSize=13});
    }
    internal void DrawIcon(Rect rect,BattleData.Item item) { if(itemAtlas!=null) GUI.DrawTextureWithTexCoords(rect,itemAtlas,item.iconRect.Rect,true); }
}
