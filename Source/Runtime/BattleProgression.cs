using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

public sealed partial class BattleProgression : MonoBehaviour
{
    public CombatDemo combat;public TextAsset rulesAsset;public Texture2D itemAtlas;
    public BattleData Data { get; private set; }
    public bool ShopOpen { get; private set; }
    public bool LegacyHarness { get; private set; }
    public bool Enabled { get { return !LegacyHarness; } }
    public bool PauseTicks; // Only automated fixtures use this; normal matches tick continuously.
    public float StartedAt { get; private set; }
    float nextGold;int category;readonly HashSet<int> rewarded=new HashSet<int>();
    static readonly string[] Categories={"推荐","全部","物理","法术","防御","机动"};
    void Awake() {
        if(!Application.isPlaying) return;
        Data=JsonUtility.FromJson<BattleData>(rulesAsset.text);
        Data.items=ArmoryRules.Items();
        var args=Environment.GetCommandLineArgs();LegacyHarness=args.Any(a=>new[]{"-structuresSmoke","-expansionSmoke","-skillsSmoke","-frameworkSmoke","-polishSmoke","-heroesSmoke","-skillsUiCapture","-polishUiCapture","-heroesUiCapture","-frameworkUiCapture","-structuresUiCapture","-expansionUiCapture","-combatSmoke","-combatUiCapture"}.Contains(a));
        if(!(Data.heroes.Length==50 && Data.skills.Length==30 || Data.heroes.Length==328 && Data.skills.Length==198) || Data.monsters.Length!=13 || Data.spawns.Length!=34 || Data.items.Any(i=>i.cost<0 || i.sell>i.cost)) throw new Exception("Invalid battle growth/equipment data");
    }
    public void PrepareRound() {
        EndRound();quickVisible=false;planned=selected=null;recommended=null;category=0;filter=-1;quickMessage="";if(!Enabled) return;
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
    public void EndRound() { ShopOpen=false;combat.World.Died-=RewardDeath;combat.World.Revived-=RewardLife;rewarded.Clear(); }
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
        } else if(source.actor!=null && source.actor.Progression!=null) {
            source.actor.Progression.Earn(0,gold);
            if(source==combat.Player)combat.ShowBounty(victim,gold);
        }
        if(victim.kind==CombatUnit.Kind.Monster && source.actor!=null && source.actor.Progression!=null && source.Alive && (victim.nativeId=="47001" || victim.nativeId=="47003")) source.actor.Progression.GiveBuff(victim.nativeId=="47003");
    }
    public bool InShop(CombatUnit u) {
        foreach(var f in combat.structures.Units)
            if(f.kind==CombatUnit.Kind.Fountain && f.team==u.team && FlatDistance(f.transform.position,u.transform.position)<=combat.structures.rules.fountainRadius)return true;
        return false;
    }
    public void SetShop(bool value) { ShopOpen=value && Enabled && combat.RoundActive;if(ShopOpen) {
            combat.Legion?.CloseBoard();combat.skills.CancelAim();combat.Sight?.CancelEye();
            sellSlot=-1;shopNotice="";
            if(planned!=null)Choose(planned);
            else if(category==0 && combat.Legion!=null)Choose(NextGoal(combat.Player.actor.Progression) ?? Recommended()[0]);
        } }
    static float FlatDistance(Vector3 a,Vector3 b) { a.y=b.y=0;return Vector3.Distance(a,b); }
    public bool PointerOverHud(Vector2 gui) { return Enabled && (combat.Player && combat.Player.actor && combat.Player.actor.Progression && combat.Player.actor.Progression.ActiveLabel().Length>0 && new Rect(335,104,640,33).Contains(gui) || new Rect(335,14,640,86).Contains(gui) || new Rect(990,153,275,230).Contains(gui) || ShopOpen && new Rect(335,108,930,449).Contains(gui)); }
    public void DrawHud() {
        if(!Enabled || !combat.RoundActive || combat.selection.MenuOpen || combat.Player.actor.Progression==null) return;
        if(ShopOpen){ShopTree(combat.Player.actor.Progression);return;}
        var p=combat.Player.actor.Progression;var s=p.Stats;var label=new GUIStyle(GUI.skin.label) { fontSize=15,wordWrap=true };
        GUI.Box(new Rect(335,14,640,86),"");
        GUI.Label(new Rect(348,19,500,26),"Lv."+p.Level+"   经验 "+p.Experience+" / "+(p.NextExperience==0 ? "满级" : p.NextExperience.ToString())+"   金币 "+p.Gold+"   技能点 "+p.SkillPoints,label);
        GUI.Label(new Rect(348,48,490,48),"攻击 "+combat.Player.damage.ToString("0")+" / 法强 "+combat.Player.actor.SpellPower.ToString("0")+"   护甲 "+combat.Player.armor.ToString("0")+" / 魔抗 "+combat.Player.magicResist.ToString("0")+"\nCtrl + Q/W/E 升级技能"+(p.Blue ? " · 蓝增益" : "")+(p.Red ? " · 红增益" : ""),label);
        if(GUI.Button(new Rect(821,32,140,48),ShopOpen ? "关闭商店 (P)" : "装备商店 (P)",new GUIStyle(GUI.skin.button){fontSize=16})) SetShop(!ShopOpen);
        if(!combat.Compact && combat.jungle!=null) combat.jungle.DrawSummary(label);
        string active=p.ActiveLabel();
        if(!ShopOpen && active.Length>0) GUI.Box(new Rect(335,104,640,33),active,new GUIStyle(GUI.skin.box){fontSize=active.Length>48 ? 12 : 15,alignment=TextAnchor.MiddleCenter});
    }
    internal void DrawIcon(Rect rect,BattleData.Item item) { if(itemAtlas!=null) GUI.DrawTextureWithTexCoords(rect,itemAtlas,item.iconRect.Rect,true); }
}
