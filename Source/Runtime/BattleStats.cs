using System;
using System.Linq;
using UnityEngine;

// Normalized, editable battle data. Original art and tables never execute gameplay code.
[Serializable] public sealed class BattleStats
{
    public float tenacity,healing;
    public float health,mana,damage,ap,armor,magicResist,healthRegen,manaRegen,attackSpeed,moveSpeed,crit,critDamage,cooldown;
    public float lifesteal,spellVamp,armorPen,magicPen,armorPenPercent,magicPenPercent,movePercent,healthRegenPercent,manaRegenPercent,respawn;
    public int level,experience,gold,rewardExperience;
    public BattleStats Copy() { return (BattleStats)MemberwiseClone(); }
    public void Add(string field,float v) {
        switch(field) {
        case "tenacity":tenacity+=v;break;case "healing":healing+=v;break;
        case "health":health+=v;break;case "mana":mana+=v;break;case "damage":damage+=v;break;case "ap":ap+=v;break;
        case "armor":armor+=v;break;case "magicResist":magicResist+=v;break;case "healthRegen":healthRegen+=v;break;case "manaRegen":manaRegen+=v;break;
        case "attackSpeed":attackSpeed+=v;break;case "moveSpeed":moveSpeed+=v;break;case "crit":crit+=v;break;case "critDamage":critDamage+=v;break;
        case "cooldown":cooldown+=v;break;case "lifesteal":lifesteal+=v;break;case "spellVamp":spellVamp+=v;break;
        case "armorPen":armorPen+=v;break;case "magicPen":magicPen+=v;break;case "armorPenPercent":armorPenPercent+=v;break;case "magicPenPercent":magicPenPercent+=v;break;
        case "movePercent":movePercent+=v;break;case "healthRegenPercent":healthRegenPercent+=v;break;case "manaRegenPercent":manaRegenPercent+=v;break;
        default:throw new ArgumentException("Unknown battle stat: "+field);
        }
    }
}
[Serializable] public sealed class BattleData
{
    [Serializable] public class Hero { public string hero,weapon;public BattleStats[] levels; }
    [Serializable] public class Unit { public string id;public BattleStats[] levels; }
    [Serializable] public class Monster : Unit { public string name,sourcePrefab;public string[] animationFolders;public float scale,range,radius,labelHeight;public GameObject prefab; }
    [Serializable] public class Spawn { public string id,monster;public int camp;public float first,respawn;public Vector3 position;public Quaternion rotation; }
    [Serializable] public class Structure { public string id,unit; }
    [Serializable] public class Modifier { public string field,unique;public float value; }
    [Serializable] public class Icon { public float x,y,width,height;public Rect Rect { get { return new Rect(x,y,width,height); } } }
    [Serializable] public class Item {
        public string id,name,category;public int cost,sell;public string[] ingredients;public Modifier[] modifiers;public Icon iconRect;
        [NonSerialized] string description;
        public string Description=>description ??= string.Join(" · ",modifiers.Select(m=>StatLabel(m.field,m.value)));
        static string StatLabel(string key,float value) {
            string name=key=="tenacity" ? "韧性" : key=="healing" ? "治疗增幅" : key=="damage" ? "攻击" : key=="ap" ? "法强" : key=="health" ? "生命" : key=="mana" ? "法力" : key=="armor" ? "护甲" : key=="magicResist" ? "魔抗" : key=="attackSpeed" ? "攻速" : key=="moveSpeed" || key=="movePercent" ? "移速" : key=="cooldown" ? "冷却" : key=="crit" ? "暴击" : key=="critDamage" ? "暴伤" : key=="lifesteal" ? "吸血" : key=="spellVamp" ? "法术吸血" : key.StartsWith("armorPen") ? "物穿" : key.StartsWith("magicPen") ? "法穿" : key.StartsWith("healthRegen") ? "回血/秒" : "回蓝/秒";
            bool percent=key.EndsWith("Percent") || new[]{"healing","tenacity","attackSpeed","movePercent","cooldown","crit","critDamage","lifesteal","spellVamp"}.Contains(key);
            return name+" +"+(percent ? (value*100).ToString("0.#")+"%" : value.ToString("0.##"));
        }
    }
    [Serializable] public class Entry { public string field;public float value; }
    [Serializable] public class Rank { public int rank;public Entry[] entries; }
    [Serializable] public class Skill { public string id;public Rank[] ranks; }
    public Hero[] heroes;public Unit[] units;public Item[] items;public Monster[] monsters;public Spawn[] spawns;public Structure[] structureStats;public Skill[] skills;
    public string atlasPath;public int initialGold,goldPerTick;public float goldInterval,waveFirst,waveInterval,experienceRadius,leashRadius,regenLevelSeconds,blueDuration,redDuration;
    public Hero ForHero(string hero,string weapon) { return heroes.First(h=>h.hero==hero && h.weapon==weapon); }
    [NonSerialized] Item[] indexed;
    [NonSerialized] System.Collections.Generic.Dictionary<string,Item> byId;
    public Item FindItem(string id) {
        if(indexed!=items || byId==null){
            indexed=items;byId=new System.Collections.Generic.Dictionary<string,Item>();
            foreach(var item in items)byId[item.id]=item;
        }
        return id!=null && byId.TryGetValue(id,out var value) ? value : null;
    }
}
