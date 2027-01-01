using System;
using System.Linq;
using UnityEngine;
using UnityEngine.AI;

public interface IHeroCommands
{
    bool MoveTo(Vector3 point);
    bool Attack(CombatUnit target);
    bool Cast(int slot,Vector3 point,CombatUnit target=null);
    void Stop(bool stopMovement=true);
    bool Recall();
}

// Input and later AI use the same commands; no actor reads the selection menu.
public sealed partial class HeroActor : MonoBehaviour,IHeroCommands
{
    public CombatDemo Combat { get; private set; }
    public CombatUnit Unit { get; private set; }
    public NavMeshAgent Agent { get; private set; }
    public HeroSkills Skills { get; private set; }
    public HeroProgression Progression { get; private set; }
    float initialSpeed;
    public float BaseDamage { get { return Progression!=null ? Progression.Stats.damage+Progression.ExtraAD : Loadout.damage; } }
    public float SpellPower { get { return (Progression!=null ? Progression.Stats.ap+Progression.ExtraAP : Loadout.ap)+(Skills!=null ? Skills.ExtraPower : 0); } }
    public float BaseArmor { get { return Progression!=null ? Progression.Stats.armor : Loadout.armor; } }
    public float BaseMagicResist { get { return Progression!=null ? Progression.Stats.magicResist : Loadout.magicResist; } }
    public float MaxMana { get { return Progression!=null ? Progression.Stats.mana : Loadout.mana; } }
    public float ManaRegen { get { return Progression!=null ? Progression.Stats.manaRegen*Progression.ManaFactor : Loadout.manaRegen; } }
    public float BaseInterval { get { return Progression!=null ? Progression.AttackInterval : Combat.rules.attackInterval; } }
    public float BaseSpeed { get { return Progression!=null ? Progression.Stats.moveSpeed*(1+Progression.DrainHaste+Progression.Freedom)+Progression.BonusMove : initialSpeed; } }
    public float CooldownMultiplier { get { return Progression!=null ? 1-Progression.Stats.cooldown : 1; } }
    public MapLoadoutSelection.Loadout Loadout { get; private set; }
    public CombatUnit AttackTarget { get; private set; }
    public bool Ready { get; private set; }
    public int Deaths { get; private set; }
    public int Revivals { get; private set; }
    float pathAt;
    public bool Active { get { return Ready && Unit!=null && Combat.RoundActive && (Combat.structures==null || !Combat.structures.MatchEnded); } }
    public bool Navigable { get { return Agent!=null && Agent.enabled && Agent.gameObject.activeInHierarchy && Agent.isOnNavMesh; } }

    public void Initialize(CombatDemo combat,CombatUnit unit,NavMeshAgent agent,MapLoadoutSelection.Loadout source,HeroSkills skills)
    {
        Combat=combat;Unit=unit;Agent=agent;Skills=skills;Loadout=Snapshot(source);
        ResetTravel();Unit.actor=this;AttackTarget=null;pathAt=0;Deaths=Revivals=0;Ready=true;initialSpeed=agent.speed;Progression=null;
        if(combat.progression!=null && combat.progression.Enabled) {
            Progression=GetComponent<HeroProgression>() ?? gameObject.AddComponent<HeroProgression>();Progression.Initialize(this,combat.progression);
        }
        if(unit.player && combat.structures){
            agent.acceleration=Mathf.Max(agent.acceleration,82);
            agent.angularSpeed=Mathf.Max(agent.angularSpeed,1200);
            agent.stoppingDistance=Mathf.Min(agent.stoppingDistance,.12f);
        }
        if(Skills!=null) Skills.Bind(this);
        if(!Application.isBatchMode && combat.structures)DressHero();
    }
    static MapLoadoutSelection.Loadout Snapshot(MapLoadoutSelection.Loadout s) {
        return new MapLoadoutSelection.Loadout {
            heroId=s.heroId,heroName=s.heroName,skinId=s.skinId,weaponId=s.weaponId,prefab=s.prefab,previewYaw=s.previewYaw,
            health=s.health,damage=s.damage,range=s.range,projectileSpeed=s.projectileSpeed,respawn=s.respawn,
            projectile=s.projectile,muzzle=s.muzzle,muzzle2=s.muzzle2,impact=s.impact,cast=s.cast,
            mana=s.mana,manaRegen=s.manaRegen,ap=s.ap,armor=s.armor,magicResist=s.magicResist,
            skills=s.skills==null ? null : s.skills.Select(d=>d.Copy()).ToArray()
        };
    }
    NavMeshPath cachedPath;
    bool SetPath(Vector3 requested) {
        NavMeshHit hit;if(!Navigable || !NavMesh.SamplePosition(requested,out hit,2,NavMesh.AllAreas)) return false;
        var path=cachedPath ?? (cachedPath=new NavMeshPath());
        if(!NavMesh.CalculatePath(Unit.transform.position,hit.position,NavMesh.AllAreas,path) || path.status!=NavMeshPathStatus.PathComplete) return false;
        if(!Agent.SetPath(path)) return false;
        Agent.isStopped=false;return true;
    }
    public bool MoveTo(Vector3 point) {
        if(!Active || Combat.ShoppingTime || !Unit.Alive || Skills!=null && !Skills.MovementAllowed || Unit.MovementLocked || Time.time<Unit.tauntUntil) return false;
        if(!SetPath(point)) return false;
        Stop(false);return true;
    }
    public bool Attack(CombatUnit target) {
        if(!Active || Combat.ShoppingTime || !Unit.Alive || Skills!=null && Skills.LockMove || target==null || !target.Alive || !Combat.Seen(Unit.team,target) || !Combat.CanDamage(Unit,target) ||
            Time.time<Unit.tauntUntil && Unit.controlSource!=target) return false;
        if(AttackTarget!=target) Stop();AttackTarget=target;pathAt=0;return true;
    }
    public bool Cast(int slot,Vector3 point,CombatUnit target=null) { return Active && Unit.Alive && Skills!=null && Skills.Cast(slot,point,target); }
    internal void ReleaseTarget(CombatUnit fired){
        if(AttackTarget!=fired)return;
        AttackTarget=null;
        if(Agent)Agent.updateRotation=true;
    }
    public void Stop(bool stopMovement=true) {
        CancelTravel();AttackTarget=null;if(Skills!=null) Skills.OnMove();
        // A cancelled wind-up has not fired. Keep the cooldown once the shot is committed.
        if(Unit && Unit.player && Unit.WindingUp && Unit.Alive && !Unit.AttackLocked && Time.time<Unit.strikeAt)
            Unit.nextAttackAt=Time.time;
        if(Unit!=null) { Unit.pendingTarget=null;if(Skills==null || !Skills.Spinning) Unit.motionUntil=0; }
        if(Agent!=null) Agent.updateRotation=true;
        if(stopMovement) Halt();
    }
    void Halt() { if(Navigable && (!Agent.isStopped || Agent.hasPath || Agent.velocity.sqrMagnitude>.0001f)) { Agent.ResetPath();Agent.isStopped=true;Agent.velocity=Vector3.zero; } }
    public void Tick() {
        if(!Active) return;
        if(!Unit.Alive) { if(Unit.canRespawn && Time.time>=Unit.respawnAt) Unit.Revive();return; }
        if(Travelling && TickTravel())return;
        if(Unit.AttackLocked) {
            Unit.pendingTarget=null;
            if(Time.time<Unit.fearUntil && Unit.controlSource!=null && Unit.controlSource.Alive) {
                var away=Unit.transform.position-Unit.controlSource.transform.position;if(away.sqrMagnitude<.01f) away=Unit.transform.forward;
                SetPath(Unit.transform.position+away.normalized*3);
            } else Halt();return;
        }
        if(Unit.MovementLocked) Halt();
        if(Skills!=null && (Skills.Busy || Skills.Channeling || Skills.Spinning)) return;
        var target=Time.time<Unit.tauntUntil && Unit.controlSource!=null ? Unit.controlSource : AttackTarget;
        if(target!=null && (!target.Alive || !Combat.Seen(Unit.team,target) || !Combat.CanDamage(Unit,target))) { Stop();target=null; }
        if(target!=null) {
            if(Combat.InRange(Unit,target)) { Halt();if(Agent!=null) Agent.updateRotation=false;Combat.TryWindup(Unit,target); }
            else if(!Unit.MovementLocked && !Unit.WindingUp && Time.time>=pathAt) {
                if(Agent!=null) Agent.updateRotation=true;pathAt=Time.time+(Unit.player ? .12f : .3f);
                var point=Combat.structures!=null ? Combat.structures.Approach(target,Unit.transform.position) : target.transform.position;
                if(!SetPath(point)) Stop();
            }
        }
        Combat.ResolveWindup(Unit);
        if(!Unit.WindingUp && Time.time>=Unit.motionUntil){
            bool moving=Navigable && !Agent.isStopped && (Agent.velocity.sqrMagnitude>.03f ||
                Agent.hasPath && Agent.remainingDistance>Agent.stoppingDistance+.05f);
            Unit.Pose(moving ? "run" : "stand",true);
        }
    }
    public void OnDeath() { if(contact)contact.enabled=false;Deaths++;Stop();if(Progression!=null) Progression.OnDeath();if(Skills!=null) Skills.OnDeath();Combat.ClearProjectiles(Unit); }
    public void OnRevive() {
        if(contact)contact.enabled=true;
        Revivals++;AttackTarget=null;pathAt=0;
        if(Agent!=null && Agent.enabled) {
            if(!Agent.Warp(Unit.spawn)) throw new Exception("Hero respawn is outside navigation");Halt();
        }
        if(Skills!=null) Skills.OnRevive();
    }
    public void Freeze() { Stop();if(Skills!=null) Skills.End(); }
    public void Shutdown() { if(contact)contact.enabled=false;Freeze();Ready=false; }
    void OnDisable() { if(Ready) Shutdown(); }
}
