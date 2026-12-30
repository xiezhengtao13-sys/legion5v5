using System;
using System.Linq;
using UnityEngine;
using UnityEngine.AI;

// A visible framework exercise: follows the player and assists their chosen target.
// Lane strategy and independent target selection belong to the following AI milestone.
public sealed class CompanionPractice : MonoBehaviour
{
    public CombatDemo combat;
    public HeroActor Companion { get; private set; }
    public bool Drive=true;
    bool automated;float commandAt,castAt;
    void Start() { automated=Environment.GetCommandLineArgs().Any(a=>a.EndsWith("Smoke") || a.EndsWith("UiCapture")); }
    public bool Toggle() {
        if(Companion!=null) { combat.RemoveHero(Companion);Companion=null;return true; }
        if(!combat.RoundActive || !combat.Player.Alive || combat.structures.MatchEnded) return false;
        var player=combat.Player.actor;var source=combat.selection.loadouts.FirstOrDefault(l=>l.heroId==player.Loadout.heroId && l.skinId!=player.Loadout.skinId && l.weaponId!=player.Loadout.weaponId)
            ?? combat.selection.loadouts.First(l=>l.heroId==player.Loadout.heroId);
        if(!source.prefab)source=player.Loadout;
        NavMeshHit hit;
        if(!NavMesh.SamplePosition(combat.Player.transform.position-combat.Player.transform.forward*3, out hit,2,NavMesh.AllAreas)) return false;
        Companion=combat.SpawnHero(source,combat.Player.team,hit.position,"协同 · "+source.heroName);
        Companion.Unit.spawn=combat.demo.spawn;commandAt=castAt=0;return true;
    }
    public void Clear() { Companion=null; }
    void Update() {
        if(combat && (combat.Legion?.Enabled ?? false)) return;
        if(combat.Paused) return;
        if(!automated && Input.GetKeyDown(KeyCode.F9)) Toggle();
        if(!Drive || Companion==null || !Companion.Active || !Companion.Unit.Alive || !combat.Player.Alive) return;
        if(Companion.Skills.Busy || Companion.Skills.Channeling || Companion.Skills.Spinning || Time.time<commandAt) return;
        commandAt=Time.time+.5f;var target=combat.AttackTarget;
        if(target!=null && target.Alive && (target.kind==CombatUnit.Kind.Hero || target.kind==CombatUnit.Kind.Minion)) {
            if(Time.time>=castAt && !Companion.Unit.WindingUp) {
                for(int i=0;i<3;i++) if(Companion.Cast(i,target.transform.position,target)) { castAt=Time.time+1.5f;return; }
            }
            Companion.Attack(target);
        } else if(target!=null && target.Alive) Companion.Attack(target);
        else if(Vector3.Distance(Companion.transform.position,combat.Player.transform.position)>4) Companion.MoveTo(combat.Player.transform.position-combat.Player.transform.forward*2);
    }
    public void DrawHud() {
        if(!combat.RoundActive || combat.selection.MenuOpen) return;
        GUI.Box(new Rect(14,450,300,100),"");var style=new GUIStyle(GUI.skin.label) {fontSize=15,wordWrap=true};
        string text=Companion==null ? "F9 召唤协同英雄\n跟随并协助攻击，独立技能与复活" : Companion.Unit.label+" · "+Companion.Loadout.skinId+" / "+Companion.Loadout.weaponId+"\n生命 "+Companion.Unit.health.ToString("0")+" / "+Companion.Unit.maxHealth.ToString("0")+" · 资源 "+Companion.Skills.Mana.ToString("0")+"\nQ/W/E 冷却 "+string.Join(" / ",Enumerable.Range(0,3).Select(i=>Companion.Skills.Remaining(i).ToString("0.0")))+" · F9 移除";
        GUI.Label(new Rect(27,458,275,85),text,style);
    }
}
