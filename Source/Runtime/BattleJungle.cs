using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.AI;

// Local neutral-creature behavior. Camp positions, schedules, models and stats are native data.
public sealed class BattleJungle : MonoBehaviour
{
    public CombatDemo combat;public BattleData.Monster[] definitions;public BattleData.Spawn[] spawns;
    public sealed class Member { public BattleData.Spawn data;public CombatUnit unit;public NavMeshAgent agent;public bool retired;internal float repath;internal Vector3 destination; }
    public sealed class Camp { public int id;public Vector3 center;public float readyAt,interval;public bool spawned,returning;public CombatUnit target;public List<Member> members=new List<Member>(); }
    public readonly List<Camp> Camps=new List<Camp>();Transform arena;
    public IEnumerable<CombatUnit> Units { get { return Camps.SelectMany(c=>c.members).Select(m=>m.unit).Where(u=>u!=null); } }
    public int AliveCount { get { return Units.Count(u=>u.Alive); } }
    public void BeginRound(Transform parent) {
        EndRound();if(combat.progression==null || !combat.progression.Enabled) return;arena=parent;
        foreach(var group in spawns.GroupBy(s=>s.camp).OrderBy(g=>g.Key)) {
            var c=new Camp { id=group.Key,readyAt=Time.time+group.Max(s=>s.first),interval=group.Max(s=>s.respawn) };
            foreach(var s in group) c.members.Add(new Member { data=s });
            c.center=c.members.Select(m=>m.data.position).Aggregate(Vector3.zero,(a,b)=>a+b)/c.members.Count;Camps.Add(c);
        }
    }
    public void EndRound() { foreach(var c in Camps) foreach(var m in c.members) Retire(m);Camps.Clear();arena=null; }
    void Retire(Member m) {
        if(m.unit==null || m.retired) return;m.retired=true;combat.ClearProjectiles(m.unit);combat.World.Remove(m.unit);
        if(m.unit.ring!=null) { m.unit.ring.gameObject.SetActive(false);Destroy(m.unit.ring.gameObject); }
        m.unit.gameObject.SetActive(false);Destroy(m.unit.gameObject);
    }
    void Spawn(Camp c) {
        foreach(var m in c.members) {
            Retire(m);var d=definitions.First(r=>r.id==m.data.monster);var root=new GameObject(d.name);root.transform.SetParent(arena,false);
            var model=Instantiate(d.prefab,root.transform,false);model.transform.localScale*=d.scale;
            var u=root.AddComponent<CombatUnit>();u.Initialize(combat,false,2,d.name,model,m.data.position,1,1,d.range,1);
            u.markerHeight=d.labelHeight;u.aimHeight=Mathf.Clamp(d.labelHeight*.65f,1.1f,3);u.kind=CombatUnit.Kind.Monster;u.nativeId=d.id;u.canRespawn=false;u.transform.rotation=m.data.rotation;
            u.targetCollider.radius=Mathf.Clamp(d.radius*d.scale,.45f,1.5f);u.targetCollider.height=d.id=="47012" ? 4 : 2;u.targetCollider.center=Vector3.up*u.targetCollider.height*.5f;
            combat.progression.ApplyUnit(u,d.levels[Mathf.Min(combat.progression.WorldLevel-1,d.levels.Length-1)]);
            var agent=root.AddComponent<NavMeshAgent>();agent.radius=Mathf.Min(.65f,u.targetCollider.radius);agent.height=2;agent.speed=u.stats.moveSpeed;agent.acceleration=25;agent.angularSpeed=720;agent.stoppingDistance=.1f;
            if(!agent.Warp(m.data.position)) throw new Exception("Neutral spawn outside navigation: "+m.data.id);agent.isStopped=true;
            u.ring=combat.CreateRing("NeutralRing_"+m.data.id,u.targetCollider.radius,arena);m.unit=u;m.agent=agent;m.retired=false;m.repath=0;
            if(u.animationPlayer)u.animationPlayer.cullingType=AnimationCullingType.BasedOnRenderers;
            u.Pose("birth",false,true);u.motionUntil=Time.time+.5f;
        }
        c.spawned=true;c.returning=false;c.target=null;c.readyAt=0;
    }
    public void SpawnAllNow() { if(arena==null) return;foreach(var c in Camps) if(!c.spawned) Spawn(c); }
    public void OnDamaged(CombatUnit victim,CombatUnit source) {
        if(source==null || source.team==2 || !source.Alive) return;
        var c=Camps.FirstOrDefault(x=>x.members.Any(m=>m.unit==victim));if(c==null || c.returning) return;
        c.target=source;foreach(var m in c.members) if(m.unit!=null && m.unit.Alive) { m.unit.aggro=true;m.unit.lastAttacker=source; }
    }
    public void Freeze() { foreach(var c in Camps) foreach(var m in c.members) if(m.unit!=null && !m.retired) { Stop(m);m.unit.pendingTarget=null; } }
    void Stop(Member m) { if(m.agent!=null && m.agent.enabled && m.agent.isOnNavMesh && !m.agent.isStopped) { m.agent.isStopped=true;m.agent.velocity=Vector3.zero; } }
    void Return(Camp c) {
        c.returning=true;c.target=null;
        foreach(var m in c.members) if(m.unit!=null && m.unit.Alive) {
            var u=m.unit;u.neutralReturning=true;u.aggro=false;u.pendingTarget=null;u.motionUntil=0;u.ResetControl();combat.ClearProjectiles(u);
        }
    }
    public void Tick() {
        if(arena==null || !combat.RoundActive || combat.selection.MenuOpen) return;
        if(combat.structures.MatchEnded) { Freeze();return; }
        foreach(var c in Camps) {
            if(!c.spawned) { if(Time.time>=c.readyAt) Spawn(c);continue; }
            bool alive=false,beyond=false;
            foreach(var member in c.members){
                if(!member.unit || !member.unit.Alive)continue;
                alive=true;
                if(c.returning || !c.target)break;
                if(Distance(member.unit.transform.position,member.data.position)>combat.progression.Data.leashRadius){beyond=true;break;}
            }
            if(!alive) {
                foreach(var m in c.members) Retire(m);c.spawned=false;c.returning=false;c.target=null;c.readyAt=Time.time+c.interval;continue;
            }
            if(!c.returning && c.target!=null && (!c.target.Alive || c.target.Invisible || !combat.World.Contains(c.target) ||
                Distance(c.target.transform.position,c.center)>combat.progression.Data.leashRadius ||
                beyond)) Return(c);
            bool home=true;
            foreach(var m in c.members) {
                var u=m.unit;if(u==null || m.retired) continue;
                if(!u.Alive) { Stop(m);if(Time.time>u.respawnAt-combat.rules.enemyRespawn+1.2f) Retire(m);continue; }
                if(c.returning) {
                    if(Distance(u.transform.position,m.data.position)>.35f) { home=false;Move(m,m.data.position,true); }
                    else { Stop(m);u.Pose("stand",true); }
                    continue;
                }
                if(c.target==null) { Stop(m);if(Time.time>=u.motionUntil) u.Pose("stand",true);continue; }
                var target=Time.time<u.tauntUntil && u.controlSource!=null && u.controlSource.Alive ? u.controlSource : c.target;
                m.agent.speed=u.stats.moveSpeed*u.MoveMultiplier;
                if(u.WindingUp || Time.time<u.motionUntil || u.AttackLocked) {
                    Stop(m);if(u.AttackLocked) u.pendingTarget=null;combat.ResolveWindup(u);continue;
                }
                if(!target.Alive || !combat.CanDamage(u,target)) { Stop(m);continue; }
                if(combat.InRange(u,target)) { Stop(m);m.agent.updateRotation=false;combat.TryWindup(u,target); }
                else if(!u.MovementLocked) Move(m,target.transform.position,false);
                else { Stop(m);u.Pose("stand",true); }
                combat.ResolveWindup(u);
            }
            if(c.returning && home) {
                foreach(var m in c.members) if(m.unit!=null && m.unit.Alive) { m.unit.health=m.unit.maxHealth;m.unit.neutralReturning=false;m.unit.nextAttackAt=Time.time+m.unit.interval; }
                c.returning=false;
            }
        }
    }
    void Move(Member m,Vector3 point,bool returning) {
        if(!m.agent.enabled || !m.agent.isOnNavMesh) return;m.agent.speed=m.unit.stats.moveSpeed*(returning ? 1.5f : m.unit.MoveMultiplier);
        if(!m.agent.isStopped && (m.agent.hasPath || m.agent.pathPending) &&
           (Time.time<m.repath || (point-m.destination).sqrMagnitude<.04f))return;
        m.repath=Time.time+.10f;m.destination=point;
        m.agent.isStopped=false;m.agent.updateRotation=true;m.agent.SetDestination(point);m.unit.Pose("run",true);
    }
    public void DrawSummary(GUIStyle label) {
        if(Camps.Count==0) return;GUI.Box(new Rect(990,153,275,130),"");
        GUI.Label(new Rect(1000,163,253,110),"中立营地 "+Camps.Count(c=>c.spawned)+" / "+Camps.Count+" · 野怪 "+AliveCount+"\n受击才反击；离营过远回满血\n"+BossTime("47013","首领")+"\n"+BossTime("47012","大龙"),label);
    }
    string BossTime(string id,string name) { var c=Camps.First(x=>x.members.Any(m=>m.data.monster==id));return name+(c.spawned ? "：已出现" : "："+Mathf.CeilToInt(Mathf.Max(0,c.readyAt-Time.time))+" 秒后刷新"); }
    public void DrawMarkers() {
        if(arena==null || combat.selection.MenuOpen || !combat.selection.rig.Overview) return;
        // Overview positions use the same camera projection as health bars.
        foreach(var c in Camps) {
            if(combat.Sight!=null && !combat.Sight.Lit(0,c.center))continue;
            var p=combat.demo.view.WorldToScreenPoint(c.center+Vector3.up);if(p.z<0) continue;
            var text=c.spawned ? "野区 "+c.id : "野区 "+c.id+" · "+Mathf.CeilToInt(Mathf.Max(0,c.readyAt-Time.time))+"s";
            GUI.Label(new Rect(p.x-45,Screen.height-p.y-10,130,22),text,new GUIStyle(GUI.skin.label) { normal={textColor=new Color(1,.85f,.35f)},fontSize=12 });
        }
    }
    static float Distance(Vector3 a,Vector3 b) { a.y=b.y=0;return Vector3.Distance(a,b); }
}
