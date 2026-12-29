using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.AI;

// End-to-end checks run with growth, inventory and jungle enabled.
public sealed class ProgressionSmoke : MonoBehaviour
{
    [Serializable] public class Report { public bool passed,captured;public int checks,growthRows,weaponProfiles,equipment,neutralModels,campRespawns,upgradedSkills,rankedCasts;public string error;public List<string> images=new List<string>(); }
    public CombatDemo combat;Report report;string output;bool done;
    BattleProgression P { get { return combat.progression; } }HeroActor A { get { return combat.Player.actor; } }HeroProgression G { get { return A.Progression; } }
    MapLoadoutSelection S { get { return combat.selection; } }
    void Start() {
        var args=Environment.GetCommandLineArgs();bool capture=args.Contains("-progressionUiCapture");
        if(!capture && !args.Contains("-progressionSmoke")) { enabled=false;return; }
        output=args[Array.IndexOf(args,"-smokeOutput")+1];report=new Report();combat.companion.Drive=false;StartCoroutine(capture ? CaptureRun() : Run());
    }
    bool Check(bool value,string error) { report.checks++;if(!value) { report.error=error;Finish(false); }return value; }
    bool Near(float a,float b) { return Mathf.Abs(a-b)<.025f; }
    void Select(string hero="202",string weapon=null) {
        S.OpenMenu();
        int index=Array.FindIndex(S.loadouts,l=>l.heroId==hero && (weapon==null || l.weaponId==weapon));
        // Only the default art is included for new heroes. Exercise every stat table
        // on the hero's own model, restoring the menu immediately after snapshot.
        if(index<0) index=Array.FindIndex(S.loadouts,l=>l.heroId==hero && l.skills[0].restored);
        if(index<0 || !S.Select(index)) throw new Exception("Missing test hero "+hero);
        var source=S.Selected;string original=source.weaponId;
        if(weapon!=null) source.weaponId=weapon;
        try { if(!S.EnterMap()) throw new Exception("Entry failed "+hero); }
        finally { source.weaponId=original; }
        if(A.Loadout.heroId!=hero || weapon!=null && A.Loadout.weaponId!=weapon) throw new Exception("Incorrect fixture "+hero);
        P.PauseTicks=true;combat.structures.rules.waveFirst=combat.structures.rules.waveInterval=10000;
        foreach(var u in combat.structures.Units) { u.nextAttackAt=Time.time+10000;u.damage=0; }
        S.rig.SetOverview(false);S.rig.SetZoom(12);S.rig.SetPitch(55);S.rig.Snap();
    }
    Vector3 Point(Vector3 point) { NavMeshHit hit;if(!NavMesh.SamplePosition(point,out hit,3,NavMesh.AllAreas)) throw new Exception("Progression fixture off navigation "+point);return hit.position; }
    CombatUnit Target(Vector3 point,int team=1) {
        var u=combat.AddPracticeHero(A.Loadout.prefab,Point(point),"数值测试目标");u.team=team;u.retaliates=false;u.canRespawn=false;u.GetComponent<NavMeshAgent>().enabled=false;u.maxHealth=u.health=100000;u.armor=u.magicResist=0;return u;
    }
    Vector3 Mid { get { return combat.GetComponent<ExpansionSmoke>().crossings[0].from; } }
    bool StatsEqual(BattleStats n) {
        // Compare the underlying growth sheet before passive auras alter live combat values.
        if(A.Loadout.skills[0].restored) {
            var b=G.Stats;
            return Near(A.Unit.maxHealth,n.health) && Near(b.damage,n.damage) && Near(b.ap,n.ap) && Near(b.armor,n.armor)
                && Near(b.magicResist,n.magicResist) && Near(A.Skills.Mana,n.mana) && Near(b.moveSpeed,n.moveSpeed)
                && Near(b.attackSpeed,n.attackSpeed) && Near(b.healthRegen,n.healthRegen) && Near(b.manaRegen,n.manaRegen);
        }
        return Near(A.Unit.maxHealth,n.health) && Near(A.Unit.damage,n.damage) && Near(G.Stats.ap,n.ap) && Near(A.Unit.armor,n.armor) && Near(A.Unit.magicResist,n.magicResist) &&
            Near(A.Skills.Mana,n.mana) && Near(A.Agent.speed,n.moveSpeed) && Near(A.Unit.interval,1/n.attackSpeed) && Near(G.Stats.healthRegen,n.healthRegen) && Near(G.Stats.manaRegen,n.manaRegen);
    }
    IEnumerator Run() {
        yield return null;
        if(!Check(P.Enabled && !P.LegacyHarness && P.Data.items.Length==86 && P.Data.spawns.Length==34,"Full battle system did not start")) yield break;
        Select();
        foreach(var b in combat.structures.Units.Where(b=>b.kind!=CombatUnit.Kind.Fountain)) {
            var id=P.Data.structureStats.First(r=>r.id==b.nativeId).unit;var row=P.Data.units.First(r=>r.id==id).levels[0];
            if(!Check(Near(b.maxHealth,row.health) && Near(b.armor,row.armor) && Near(b.magicResist,row.magicResist) && (b.kind!=CombatUnit.Kind.Tower || Near(b.interval,1/row.attackSpeed)) && Near(b.stats.damage,row.damage) && b.rewardGold==row.gold,"Native building stats failed "+b.nativeId)) yield break;
        }
        bool scheduled=combat.structures.Scheduled;
        if(scheduled) combat.structures.AdvanceBirths(12);else combat.structures.SpawnWave();
        var minions=combat.structures.Units.Where(u=>u.kind==CombatUnit.Kind.Minion).ToArray();
        if(!Check(minions.Length==18 && minions.All(u=>Near(u.maxHealth,scheduled ? 400 : 445) && Near(u.damage,12) && Near(u.armor,scheduled ? 0 : 3) && Near(u.magicResist,scheduled ? 0 : 25) && Near(u.interval,.8f) && u.rewardGold==(scheduled ? 25 : 50) && u.rewardExperience==(scheduled ? 50 : 60)),"Native soldier stats failed")) yield break;
        foreach(var table in P.Data.heroes) {
            Select(table.hero,table.weapon);yield return null;
            if(!Check(G.Level==1 && G.Gold==450 && StatsEqual(table.levels[0]),"Native initial profile mismatch "+table.hero+"/"+table.weapon)) yield break;report.growthRows++;
            for(int level=2;level<=10;level++) {
                G.Earn(Mathf.Max(0,G.NextExperience-G.Experience),0);
                if(!Check(G.Level==level && G.SkillPoints==level-1 && StatsEqual(table.levels[level-1]),"Growth mismatch "+table.weapon+" L"+level)) yield break;report.growthRows++;
            }
            G.Earn(1000000,0);if(!Check(G.Level==10 && G.NextExperience==0,"Terminal level exceeded")) yield break;report.weaponProfiles++;
        }
        Select();yield return null;
        var ally=combat.SpawnHero(S.loadouts.First(l=>l.heroId=="413"),0,Point(A.Unit.spawn+Vector3.right*2),"独立成长伙伴");
        G.Earn(200,20000);
        if(!Check(G.Level==2 && ally.Progression.Level==1 && ally.Progression.Gold==450 && ally.Progression.Inventory.Count==0,"Actor growth leaked")) yield break;
        float max=G.Stats.health,mana=G.Stats.mana;A.Unit.health=max*.5f;A.Skills.ApplyStats(mana*2,false);
        foreach(var item in P.Data.items) {
            if(!Check(G.Buy(item.id) && G.Inventory.Count==1,"Equipment buy failed "+item.id+" "+G.Message)) yield break;
            foreach(var m in item.modifiers) {
                float value=(float)typeof(BattleStats).GetField(m.field).GetValue(G.Stats),baseValue=(float)typeof(BattleStats).GetField(m.field).GetValue(G.Native);
                float expected=m.field=="attackSpeed" ? Mathf.Min(2.5f,baseValue*(1+m.value)) : m.field=="movePercent" ? 0 : m.field=="cooldown" ? Mathf.Min(.4f,baseValue+m.value) : baseValue+m.value;
                if(m.field=="movePercent") { value=G.Stats.moveSpeed;expected=G.Native.moveSpeed*(1+m.value); }
                if(m.field=="manaRegenPercent" || m.field=="healthRegenPercent") expected=m.value;
                if(item.id=="332003" && m.field=="ap") expected*=1.3f;
                if(item.id=="333001" && m.field=="ap") expected+=G.Stats.mana*.03f;
                if(!Check(Near(value,expected),"Equipment attribute mismatch "+item.id+" "+m.field+" actual="+value+" expected="+expected)) yield break;
            }
            if(!Check(Near(A.Unit.health/A.Unit.maxHealth,.5f) && Near(A.Skills.Mana/A.MaxMana,.5f) && G.Sell(0) && Near(A.Unit.maxHealth,max) && Near(A.Unit.health/max,.5f) && ally.Progression.Inventory.Count==0,"Buy/sell healed actor or leaked inventory "+item.id)) yield break;
            report.equipment++;
        }
        Select();yield return null;
        int gold=G.Gold;float hp=A.Unit.health;CombatUnit t;
        if(!Check(!G.Buy("332001") && G.Gold==gold && G.Inventory.Count==0 && !G.Buy("invalid") && !G.Sell(-1) && A.Unit.health==hp,"Rejected trade mutated state")) yield break;
        G.Earn(0,10000);G.Buy("111001");for(int i=0;i<5;i++) G.Buy("113001");
        gold=G.Gold;string reason="";int price;int[] slots;
        if(!Check(G.Inventory.Count==6 && !G.Buy("211001") && G.Gold==gold && G.Quote("121001",out price,out slots,out reason) && price==470 && slots.Length==1 && G.Buy("121001") && G.Inventory.Count==6 && !G.Inventory.Contains("111001") && G.Gold==gold-470,"Six-slot component upgrade/credit failed "+reason)) yield break;
        G.Sell(0);G.Sell(0);A.Agent.Warp(Mid);gold=G.Gold;
        if(!Check(!G.Buy("111001") && !G.Sell(0) && G.Gold==gold,"Trading allowed outside friendly fountain")) yield break;
        // Unique movement effects, CDR and crit caps, and actual damage-based recovery.
        Select();G.Earn(0,20000);G.Buy("422001");G.Buy("422001");G.Buy("222003");
        if(!Check(Near(G.Stats.moveSpeed,G.Native.moveSpeed+.95f),"Unique boots stacked movement")) yield break;
        G.Buy("323003");G.Buy("221001");G.Buy("223002");
        if(!Check(Near(G.Stats.cooldown,.4f),"Cooldown cap failed")) yield break;
        Select();G.Earn(0,20000);for(int i=0;i<6;i++) G.Buy("133003");
        if(!Check(Near(G.Stats.crit,1) && Near(G.Stats.attackSpeed,2.5f),"Crit/attack speed caps failed")) yield break;
        Select("413");G.Earn(0,20000);G.Buy("121002");A.Agent.Warp(Mid);t=Target(Mid+Vector3.forward);A.Unit.health=G.Stats.health*.5f;
        hp=A.Unit.health;float before=t.health;A.Unit.nextAttackAt=0;A.Unit.shotSpeed=0;combat.TryWindup(A.Unit,t);A.Unit.strikeAt=0;combat.ResolveWindup(A.Unit);
        if(!Check(Near(A.Unit.health-hp,(before-t.health)*.1f),"Equipment lifesteal did not heal from received damage")) yield break;
        Select();G.Earn(0,20000);G.Buy("321002");A.Agent.Warp(Mid);t=Target(Mid+Vector3.forward*3);A.Unit.health=G.Stats.health*.5f;hp=A.Unit.health;before=t.health;
        if(!Check(A.Cast(0,t.transform.position,t),"Spell vamp fixture cast rejected")) yield break;yield return new WaitForSeconds(.4f);
        if(!Check(Near(A.Unit.health-hp,(before-t.health)*.12f),"Equipment spell vamp did not heal from received damage")) yield break;
        // Actual physical, magical and true damage, penetration and guaranteed critical autos.
        Select("413");G.Earn(0,10000);G.Buy("121001");G.Buy("131001");G.Buy("321001");G.Buy("332002");A.Agent.Warp(Mid);
        t=Target(Point(Mid+Vector3.forward));t.armor=t.magicResist=100;
        if(!Check(Near(combat.ResolveDamage(A.Unit,t,100,0),100/1.6f) && Near(combat.ResolveDamage(A.Unit,t,100,1),100/1.55f) && Near(combat.ResolveDamage(A.Unit,t,100,2),100),"Resistance / penetration formula failed")) yield break;
        t.armor=-50;if(!Check(Near(combat.ResolveDamage(A.Unit,t,100,0),100),"Negative armor failed")) yield break;
        var savedKind=t.kind;t.kind=CombatUnit.Kind.Tower;t.armor=100;
        if(!Check(Near(combat.ResolveDamage(A.Unit,t,100,0),(100+.4f*A.SpellPower)*.5f),"Tower armor failed")) yield break;
        t.kind=savedKind;
        t.armor=0;G.Stats.crit=1;A.Unit.nextAttackAt=0;A.Unit.shotSpeed=0;hp=t.health;combat.TryWindup(A.Unit,t);A.Unit.strikeAt=0;combat.ResolveWindup(A.Unit);
        if(!Check(Near(hp-t.health,A.Unit.damage*G.Stats.critDamage),"Critical attack did not use equipment stats")) yield break;
        // Live rank, AP scaling, CDR and independent cooldown snapshots.
        Select();G.Earn(0,10000);G.Buy("311001");G.Buy("323003");G.Earn(500,0);A.Agent.Warp(Mid);t=Target(Mid+Vector3.forward*3);t.magicResist=10;
        if(!Check(G.Level==3 && G.Upgrade(0) && G.Rank(0)==2 && Near(A.Loadout.skills[0].baseDamage,140) && !G.Upgrade(0),"Rank / level gate failed")) yield break;
        ally=combat.SpawnHero(S.loadouts.First(l=>l.heroId=="202"),0,Point(Mid+Vector3.right*2),"独立技能伙伴");hp=t.health;var skill=A.Loadout.skills[0];float raw=skill.baseDamage+skill.ap*A.SpellPower+skill.ad*A.Unit.damage;
        if(!Check(A.Cast(0,t.transform.position,t) && A.Skills.Remaining(0)<=skill.cooldown*.9f+.025f && A.Skills.Remaining(0)>skill.cooldown*.9f-.025f && ally.Progression.Rank(0)==1 && Near(ally.Loadout.skills[0].baseDamage,105),"Rank/cooldown leaked across actors")) yield break;
        yield return new WaitForSeconds(.4f);
        if(!Check(Near(hp-t.health,raw) && A.Skills.DamageEvents==1,"Ranked AP skill damage mismatch actual="+(hp-t.health)+" expected="+raw)) yield break;
        float cooldown=A.Skills.Remaining(0);A.Recall();G.Buy("222003");if(!Check(Near(A.Skills.Remaining(0),cooldown),"Buying CDR rewrote active cooldown")) yield break;
        // Every hero exposes all native rank patches and maintains per-actor snapshots.
        foreach(string hid in S.loadouts.Select(l=>l.heroId).Distinct()) {
            Select(hid);G.Earn(1000000,0);
            for(int slot=0;slot<3;slot++) {
                var rank=P.Data.skills.First(s=>s.id==A.Loadout.skills[slot].id);while(G.CanUpgrade(slot)) G.Upgrade(slot);
                if(!Check(G.Rank(slot)==rank.ranks.Length && rank.ranks.Last().entries.All(e=>Near(Convert.ToSingle(typeof(HeroSkills.Definition).GetField(e.field).GetValue(A.Loadout.skills[slot])),e.value)),"Rank patch failed "+hid+" slot "+slot)) yield break;report.upgradedSkills++;
            }
        }
        // Exercise all ranked active skills with real purchased AP/AD/boots, using native geometry.
        foreach(string hid in S.loadouts.Select(l=>l.heroId).Distinct()) for(int slot=0;slot<3;slot++) {
            Select(hid);G.Earn(1000000,10000);G.Buy("111001");G.Buy("322003");G.Buy("222003");while(G.CanUpgrade(slot)) G.Upgrade(slot);
            var cross=combat.GetComponent<ExpansionSmoke>().crossings[0];var dir=(cross.to-cross.from).normalized;A.Agent.Warp(cross.from);
            var u=Target(cross.from+dir*(A.Loadout.skills[slot].id=="50202" ? 4 : A.Loadout.skills[slot].restored ? 1.5f : hid=="214" && slot==0 ? 1 : 3));var s=A.Loadout.skills[slot];float mp=A.Skills.Mana;
            if(s.restored) { Time.captureFramerate=20;Time.timeScale=2; }
            if(!Check(A.Cast(slot,u.transform.position,u) && Near(mp-A.Skills.Mana,s.cost),"Ranked equipped cast rejected "+s.id)) yield break;
            yield return new WaitForSeconds(s.id=="41202" ? 2 : s.id=="30103" || s.id=="41804" ? 4 : s.mode=="decoy" ? 1.8f : s.mode=="drain" ? 1.2f : s.mode=="sword" ? .6f : s.warmup+0.7f);
            if(!Check(s.restored ? A.Skills.CheckRosterResult(s,u) : s.mode=="roll" ? A.Agent.speed>G.Stats.moveSpeed : A.Skills.DamageEvents>0 && u.health<u.maxHealth,"Ranked equipped skill produced no result "+s.id)) yield break;report.rankedCasts++;Time.captureFramerate=0;Time.timeScale=1;
        }
        // Reward exactly once, share nearby XP, retain level/inventory through death.
        Select();A.Agent.Warp(Mid);ally=combat.SpawnHero(S.loadouts.First(l=>l.heroId=="211"),0,Point(Mid+Vector3.right*2),"经验分享伙伴");
        var far=combat.SpawnHero(S.loadouts.First(l=>l.heroId=="305"),0,A.Unit.spawn,"远处伙伴");
        t=Target(Mid+Vector3.forward);t.kind=CombatUnit.Kind.Minion;t.rewardExperience=60;t.rewardGold=50;t.health=1;gold=G.Gold;
        if(!Check(t.ReceiveDamage(A.Unit,100,2) && G.Experience==30 && ally.Progression.Experience==30 && far.Progression.Experience==0 && G.Gold==gold+50 && ally.Progression.Gold==450,"Kill / nearby XP / last-hit gold failed")) yield break;
        P.RewardDeath(t,A.Unit);if(!Check(G.Experience==30 && G.Gold==gold+50 && !t.ReceiveDamage(A.Unit,100,2),"Duplicate death rewarded again")) yield break;
        var respawning=combat.SpawnHero(S.loadouts.First(l=>l.heroId=="202"),1,Point(Mid+Vector3.forward*2),"重复复活奖励目标");
        int previousGold=G.Gold,previousXp=G.Experience;
        respawning.Unit.ReceiveDamage(A.Unit,100000,2);respawning.Unit.Revive();respawning.Agent.Warp(Point(Mid+Vector3.forward*2));respawning.Unit.ReceiveDamage(A.Unit,100000,2);
        if(!Check(G.Gold==previousGold+240 && G.Experience==previousXp+100,"Revived hero did not award a new life bounty")) yield break;
        G.Earn(500,10000);A.Recall();G.Buy("211001");G.GiveBuff(true);G.GiveBuff(false);gold=G.Gold;
        var killer=combat.structures.Units.First(u=>u.team==1 && u.kind==CombatUnit.Kind.Tower);
        if(!Check(A.Unit.ReceiveDamage(killer,100000,2) && !A.Unit.Alive && !G.Blue && !G.Red && !G.Buy("111001") && G.Inventory.Count==1 && G.Level==3 && G.Gold==gold && Near(A.Unit.respawnAt-Time.time,G.Stats.respawn),"Death lost growth/equipment or permitted trading")) yield break;
        A.Unit.Revive();if(!Check(Near(A.Unit.health,G.Stats.health) && Near(A.Skills.Mana,G.Stats.mana) && G.Inventory.Count==1,"Revival restored obsolete stats")) yield break;
        // Native models, reachable camps, group aggro, attacks, leash and whole-camp respawn.
        Select("413");combat.jungle.SpawnAllNow();yield return new WaitForSeconds(.6f);
        if(!Check(combat.jungle.AliveCount==34 && combat.jungle.Camps.Count==14 && combat.jungle.Units.All(u=>u.team==2 && u.stats!=null && u.animationPlayer.GetClip("attack1")!=null && u.visual.GetComponentsInChildren<Renderer>().Any(r=>r.enabled)),"Neutral catalog / runtime binding failed")) yield break;
        report.neutralModels=combat.jungle.Units.Select(u=>u.nativeId).Distinct().Count();
        var camp=combat.jungle.Camps.First(c=>c.members.Any(m=>m.data.monster=="47001"));var red=camp.members.First(m=>m.data.monster=="47001").unit;
        A.Agent.Warp(Point(red.spawn+Vector3.forward*2));A.Unit.maxHealth=A.Unit.health=10000;hp=A.Unit.health;
        if(!Check(!combat.CanDamage(red,camp.members.First(m=>m.unit!=red).unit) && red.ReceiveDamage(A.Unit,10,2) && camp.members.All(m=>m.unit.aggro),"Neutral team safety / group aggro failed")) yield break;
        yield return new WaitForSeconds(2.1f);
        if(!Check(A.Unit.health<hp && red.shots>0,"Neutral retaliating attack did not land")) yield break;
        A.Agent.Warp(Point(camp.center+Vector3.forward*18));combat.jungle.Tick();gold=G.Gold;int xp=G.Experience;
        if(!Check(camp.returning && camp.members.Where(m=>m.unit.Alive).All(m=>m.unit.neutralReturning) && !red.ReceiveDamage(A.Unit,100000,2),"Leash did not reset safely")) yield break;
        yield return new WaitForSeconds(4);
        if(!Check(!camp.returning && Near(red.health,red.maxHealth) && G.Gold==gold && G.Experience==xp,"Returning camp granted rewards or failed healing")) yield break;
        A.Agent.Warp(Point(camp.center));A.Unit.maxHealth=A.Unit.health=10000;
        var oldIds=camp.members.Select(m=>m.unit.instanceId).ToArray();
        foreach(var m in camp.members) m.unit.ReceiveDamage(A.Unit,100000,2);
        if(!Check(G.Red && G.Experience>xp && G.Gold>gold,"Neutral bounty/red buff missing")) yield break;
        yield return null;
        if(!Check(!camp.spawned && camp.readyAt>Time.time+70 && combat.jungle.AliveCount==31,"Native whole-camp respawn schedule incorrect")) yield break;
        camp.readyAt=Time.time+.05f;yield return new WaitForSeconds(.15f);
        if(!Check(camp.spawned && camp.members.All(m=>m.unit.Alive && !oldIds.Contains(m.unit.instanceId)) && combat.jungle.AliveCount==34,"Camp respawn duplicated or lost members")) yield break;report.campRespawns++;
        var blue=combat.jungle.Units.First(u=>u.nativeId=="47003");A.Agent.Warp(Point(blue.spawn));blue.ReceiveDamage(A.Unit,100000,2);
        if(!Check(G.Blue && G.Stats.cooldown>=.1f && G.Stats.manaRegen>=G.Native.manaRegen+5,"Blue buff did not enter active stats")) yield break;
        // Skills can hit neutral bodies; regular attacks earn their reward too.
        Select("202");combat.jungle.SpawnAllNow();yield return new WaitForSeconds(.6f);
        var neutral=combat.jungle.Units.First(u=>u.nativeId=="47011");A.Agent.Warp(Point(neutral.spawn+Vector3.right*3));neutral.nextAttackAt=Time.time+100;hp=neutral.health;
        if(!Check(A.Cast(0,neutral.transform.position,neutral),"Targeted skill rejected a neutral")) yield break;yield return new WaitForSeconds(.4f);
        if(!Check(neutral.health<hp && neutral.silenceUntil>Time.time,"Neutral skill damage/control missing")) yield break;
        A.Stop();A.Unit.health=A.Unit.maxHealth;neutral.health=1;gold=G.Gold;
        if(!Check(A.Attack(neutral),"Auto attack rejected neutral")) yield break;yield return new WaitForSeconds(2);
        if(!Check(!neutral.Alive && G.Gold>gold && G.Experience>0,"Neutral auto attack/bounty missing")) yield break;
        // The normal passive economy and recovery tick, without fixture shortcuts.
        Select();P.PauseTicks=false;G.Earn(0,10000);G.Buy("212001");A.Agent.Warp(Mid);A.Unit.health=G.Stats.health*.5f;hp=A.Unit.health;gold=G.Gold;
        yield return new WaitForSeconds(2.2f);int earnedTicks=Mathf.FloorToInt((Time.time-P.StartedAt)/P.Data.goldInterval);
        if(!Check(G.Gold==gold+earnedTicks*3 && earnedTicks>=1 && A.Unit.health>hp+G.Stats.healthRegen*2 && Near(combat.structures.NextWaveAt-combat.structures.StartedAt,scheduled ? 10 : 40),"Normal passive tick failed: gold="+(G.Gold-gold)+" ticks="+earnedTicks+" healing="+(A.Unit.health-hp)+" rate="+G.Stats.healthRegen+" wave="+(combat.structures.NextWaveAt-combat.structures.StartedAt))) yield break;
        for(int i=0;i<3;i++) { combat.ResetRound();yield return null;if(!Check(G.Level==1 && G.Gold==450 && G.Inventory.Count==0 && combat.jungle.Camps.Count==14 && combat.jungle.AliveCount==0,"Reset retained progression or neutral bodies")) yield break; }
        S.OpenMenu();yield return null;
        if(!Check(combat.World.Count==0 && combat.jungle.Camps.Count==0 && combat.effects.ActiveCount==0,"Menu retained units/effects")) yield break;
        Finish(report.growthRows==P.Data.heroes.Length*10 && report.weaponProfiles==P.Data.heroes.Length && report.equipment==86 && report.neutralModels==13 && report.upgradedSkills==P.Data.skills.Length && report.rankedCasts==P.Data.skills.Length);
    }
    IEnumerator CaptureRun() {
        yield return null;Select("202");P.SetShop(true);yield return new WaitForSeconds(.3f);yield return Capture("progression_shop_start.png");
        G.Earn(1000000,20000);G.Buy("332001");G.Buy("332002");G.Buy("222003");G.Buy("121002");while(G.CanUpgrade(0)) G.Upgrade(0);while(G.CanUpgrade(1)) G.Upgrade(1);while(G.CanUpgrade(2)) G.Upgrade(2);
        yield return new WaitForSeconds(.3f);yield return Capture("progression_shop_equipped.png");P.SetShop(false);
        combat.jungle.SpawnAllNow();yield return new WaitForSeconds(.6f);
        foreach(string id in new[]{"47001","47003","47005","47007","47009","47011","47013","47012"}) {
            var u=combat.jungle.Units.First(n=>n.nativeId==id);A.Agent.Warp(Point(u.spawn+Vector3.back*4));A.Stop();A.Unit.health=A.Unit.maxHealth;
            S.rig.SetOverview(false);S.rig.SetZoom(id=="47012" ? 17 : 12);S.rig.Snap();u.ReceiveDamage(A.Unit,5,2);A.Attack(u);
            yield return new WaitForSeconds(.8f);A.Stop();yield return Capture("progression_neutral_"+id+".png");
            if(id=="47001" || id=="47003") u.ReceiveDamage(A.Unit,100000,2);
        }
        S.rig.SetOverview(true);S.rig.Snap();yield return new WaitForSeconds(.3f);yield return Capture("progression_overview.png");
        report.captured=report.images.Count==11;Finish(report.captured);
    }
    IEnumerator Capture(string name) {
        yield return new WaitForEndOfFrame();var rt=S.InterfaceCapture;RenderTexture.active=rt;var t=new Texture2D(rt.width,rt.height,TextureFormat.RGB24,false);
        t.ReadPixels(new Rect(0,0,rt.width,rt.height),0,0);t.Apply();RenderTexture.active=null;var path=Path.Combine(Path.GetDirectoryName(output),name);
        File.WriteAllBytes(path,t.EncodeToPNG());Destroy(t);report.images.Add(path);
    }
    void Finish(bool passed) { if(done) return;done=true;report.passed=passed;File.WriteAllText(output,JsonUtility.ToJson(report,true));Application.Quit(passed ? 0 : 1); }
}
