using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.AI;

// New local match rules. Native prefabs supply art, not proprietary gameplay code.
public sealed class BattleStructures : MonoBehaviour
{
    [Serializable] public class Rules {
        public float towerHealth=510,towerDamage=65,towerInterval=1.8f,towerRange=8,crystalHealth=1530,barracksHealth=408;
        public float fountainRadius=7,fountainHeal=150,fountainDamage=400,fountainInterval=.5f;
        public float waveFirst=6,waveInterval=18,minionHealth=153,minionDamage=20,minionRange=2,minionInterval=1.5f,minionSpeed=4,minionLifetime=180,barracksRespawn=30;
        public int waveSize=3,minionCapPerLane=9;
    }
    [Serializable] public class Definition {
        public string id,label; public int team,lane,tier; public CombatUnit.Kind kind;
        public Vector3 position; public Quaternion rotation; public GameObject prefab;
    }
    [Serializable] public class Lane { public int team,lane; public Vector3 spawn; public Vector3[] waypoints; }
    public CombatDemo combat;
    public TextAsset rulesAsset;
    public Definition[] definitions;
    public Lane[] lanes;
    public GameObject[] minionPrefabs;
    public TextAsset waveAsset;
    public GameObject[] wavePrefabs;
    public WaveSchedule Schedule { get; private set; }
    public bool Scheduled { get; private set; }
    int nextSlot;
    public Rules rules;
    public List<CombatUnit> Units { get; private set; } = new List<CombatUnit>();
    public bool MatchEnded { get; private set; }
    public int Winner { get; private set; } = -1;
    public int ResultCount { get; private set; }
    public int Waves { get; private set; }
    public int Spawned { get; private set; }
    public float Healed { get; private set; }
    public int PathFailures { get; private set; }
    public float NextWaveAt { get; private set; }
    public float StartedAt { get; private set; }
    class Building { public CombatUnit unit; public Collider solid; public NavMeshObstacle obstacle; public float scanAt; }
    class Soldier { public CombatUnit unit,target; public NavMeshAgent agent; public Lane route; public int point; public float scanAt,pathAt,expires,removeAt; }
    readonly List<Building> buildings=new List<Building>();
    readonly List<Soldier> soldiers=new List<Soldier>();
    Transform arena;

    void Awake() {
        if(!Application.isPlaying) return;
        rules=JsonUtility.FromJson<Rules>(rulesAsset.text);
        if(waveAsset!=null) {
            Schedule=JsonUtility.FromJson<WaveSchedule>(waveAsset.text);
            Schedule.Validate();
        }
    }
    public void BeginRound(Transform parent) { foreach(var step in Build(parent)){} }
    internal IEnumerable<string> Build(Transform parent)
    {
        EndRound(); arena=parent; MatchEnded=false; Winner=-1; ResultCount=Waves=Spawned=PathFailures=0; Healed=0;
        Scheduled=Schedule!=null && combat.progression!=null && combat.progression.Enabled;
        nextSlot=0;
        StartedAt=Time.time; NextWaveAt=StartedAt+(Scheduled ? Schedule.At(0) : rules.waveFirst);
        foreach(var definition in definitions) {
            var unit=Create(definition.prefab,definition.position,definition.team,definition.label);
            unit.transform.rotation=definition.rotation; unit.kind=definition.kind; unit.nativeId=definition.id;
            unit.lane=definition.lane; unit.tier=definition.tier;
            bool tower=unit.kind==CombatUnit.Kind.Tower,crystal=unit.kind==CombatUnit.Kind.Crystal,fountain=unit.kind==CombatUnit.Kind.Fountain;
            unit.maxHealth=unit.health=tower ? rules.towerHealth : crystal ? rules.crystalHealth : fountain ? 1 : rules.barracksHealth;
            unit.damage=fountain ? rules.fountainDamage : rules.towerDamage;
            unit.range=fountain ? rules.fountainRadius : rules.towerRange;
            unit.interval=fountain ? rules.fountainInterval : rules.towerInterval;
            unit.canRespawn=unit.kind==CombatUnit.Kind.Barracks; unit.aimHeight=tower ? 3 : fountain ? 1.5f : 1.1f; unit.shotSpeed=tower ? 4 : 18;
            float radius=tower ? 1.2f : 2;
            unit.targetCollider.radius=radius; unit.targetCollider.height=tower ? 5 : 3; unit.targetCollider.center=Vector3.up*unit.targetCollider.height*.5f;
            unit.ring=combat.CreateRing(definition.label,fountain ? rules.fountainRadius : radius+.3f,parent);
            if(fountain) CreateFountainIndicator(unit);
            if(!tower) unit.Pose("stand_1",true,true);
            var building=new Building { unit=unit,scanAt=-.016f*(buildings.Count%12) };
            if(!fountain) {
                var footprint=new GameObject("BuildingFootprint"); footprint.transform.SetParent(unit.transform,false); footprint.layer=28;
                var box=footprint.AddComponent<CapsuleCollider>(); box.radius=radius; box.height=Mathf.Max(2,radius*2); box.center=Vector3.up*box.height*.5f;
                building.solid=box;
                var obstacle=unit.gameObject.AddComponent<NavMeshObstacle>(); obstacle.shape=NavMeshObstacleShape.Capsule;
                obstacle.radius=radius; obstacle.height=2; obstacle.center=Vector3.up; obstacle.carving=true; obstacle.carveOnlyStationary=true;
                building.obstacle=obstacle;
            }
            buildings.Add(building);
            if(buildings.Count%6==0)yield return "布置防御塔与兵营";
        }
    }
    void CreateFountainIndicator(CombatUnit unit)
    {
        Color color=unit.team==0 ? new Color(.2f,.85f,1,.65f) : new Color(1,.25f,.2f,.65f);
        for(int i=0;i<3;i++) {
            var ring=combat.CreateRing("FountainEnergy",1.8f+i*.35f,unit.visual.transform);
            ring.transform.localPosition=Vector3.up*(.25f+i*.8f); ring.startWidth=ring.endWidth=.1f;
            ring.startColor=ring.endColor=color;
        }
    }
    CombatUnit Create(GameObject prefab,Vector3 position,int team,string label)
    {
        var root=new GameObject(label); root.transform.SetParent(arena,false);
        var visual=Instantiate(prefab,root.transform,false); visual.transform.localPosition=Vector3.zero;
        var unit=root.AddComponent<CombatUnit>();
        unit.Initialize(combat,false,team,label,visual,position,rules.minionHealth,rules.minionDamage,rules.minionRange,rules.minionInterval);
        Units.Add(unit); return unit;
    }
    public void EndRound() { Units.Clear(); buildings.Clear(); soldiers.Clear(); arena=null; MatchEnded=false; Winner=-1; }
    public CombatUnit Find(string id) { return Units.FirstOrDefault(u=>u.nativeId==id); }
    public bool IsProtected(CombatUnit unit)
    {
        if(unit==null || !unit.Alive) return false;
        if(unit.kind==CombatUnit.Kind.Tower) {
            if(unit.tier==4) return buildings.Where(b=>b.unit.team==unit.team && b.unit.kind==CombatUnit.Kind.Barracks).All(b=>b.unit.Alive);
            return buildings.Any(b=>b.unit.Alive && b.unit.team==unit.team && b.unit.kind==CombatUnit.Kind.Tower && b.unit.lane==unit.lane && b.unit.tier<unit.tier);
        }
        if(unit.kind==CombatUnit.Kind.Barracks) return buildings.Any(b=>b.unit.Alive && b.unit.team==unit.team && b.unit.kind==CombatUnit.Kind.Tower && b.unit.lane==unit.lane);
        if(unit.kind==CombatUnit.Kind.Crystal) return buildings.Any(b=>b.unit.Alive && b.unit.team==unit.team && b.unit.kind==CombatUnit.Kind.Tower && b.unit.tier==4) ||
            buildings.Where(b=>b.unit.team==unit.team && b.unit.kind==CombatUnit.Kind.Barracks).All(b=>b.unit.Alive);
        return false;
    }
    public Vector3 Approach(CombatUnit target,Vector3 from)
    {
        Vector3 direction=from-target.transform.position; direction.y=0;
        if(direction.sqrMagnitude<.01f) direction=target.team==0 ? Vector3.right : Vector3.left;
        Vector3 requested=target.transform.position+direction.normalized*(target.targetCollider.radius+1.5f);
        NavMeshHit hit; return NavMesh.SamplePosition(requested,out hit,3,NavMesh.AllAreas) ? hit.position : requested;
    }
    public void Tick()
    {
        if(MatchEnded) return;
        foreach(var building in buildings) {
            var unit=building.unit;
            if(!unit.Alive) {
                if(unit.canRespawn && Time.time>=unit.respawnAt) {
                    unit.visual.SetActive(true); unit.Revive(); building.solid.enabled=true; building.obstacle.enabled=true;
                    unit.Pose("stand_1",true,true);
                }
                continue;
            }
            if(unit.kind==CombatUnit.Kind.Fountain) {
                var center=unit.transform.position;
                foreach(var target in combat.World)
                    if(target.kind==CombatUnit.Kind.Hero || target.kind==CombatUnit.Kind.Minion && target.health<target.maxHealth)
                        Heal(unit,target,center);
            }
            if(unit.kind!=CombatUnit.Kind.Tower && unit.kind!=CombatUnit.Kind.Fountain) continue;
            if(building.scanAt<0)building.scanAt=Time.time-building.scanAt;
            if(Time.time>=building.scanAt && !unit.WindingUp) {
                building.scanAt=Time.time+.2f;
                var target=AcquireDefenceTarget(unit);
                if(target!=null) combat.TryWindup(unit,target);
            }
            combat.ResolveWindup(unit);
        }
        if(Scheduled) AdvanceBirths(Time.time-StartedAt);
        else if(Time.time>=NextWaveAt) { SpawnWave(); NextWaveAt=Time.time+rules.waveInterval; }
        for(int i=soldiers.Count-1;i>=0;i--) {
            var soldier=soldiers[i]; var unit=soldier.unit;
            if(!unit.Alive || Time.time>=soldier.expires) {
                if(soldier.removeAt==0) { soldier.removeAt=Time.time+1.2f; soldier.agent.enabled=false; unit.targetCollider.enabled=false; }
                if(Time.time>=soldier.removeAt) { Units.Remove(unit); unit.gameObject.SetActive(false); Destroy(unit.gameObject); soldiers.RemoveAt(i); }
                continue;
            }
            TickSoldier(soldier);
        }
    }

    public CombatUnit AcquireDefenceTarget(CombatUnit unit) {
        return BestTarget(unit,true);
    }
    // Preserve stable minion-first, distance-second ordering without allocating a sorted list.
    CombatUnit BestTarget(CombatUnit unit,bool defense) {
        var origin=unit.transform.position;
        CombatUnit winner=null;
        bool soldier=false;
        float best=float.PositiveInfinity;
        foreach(var t in combat.World) {
            if(t.team==unit.team || !t.Alive)continue;
            bool minion=t.kind==CombatUnit.Kind.Minion;
            if(!minion && (soldier || t.kind!=CombatUnit.Kind.Hero))continue;
            var pos=t.transform.position;
            float d=(pos-origin).sqrMagnitude;
            if((!defense && d>=36) || minion==soldier && d>=best)continue;
            if(defense) {
                float radius=unit.range+t.targetCollider.radius;
                // InRange ignores elevation for the range check. Discard only
                // targets outside that horizontal circle before visibility/rays.
                float dx=pos.x-origin.x,dz=pos.z-origin.z;
                if(dx*dx+dz*dz>radius*radius)continue;
            }
            if(!combat.Seen(unit.team,t) || defense && !combat.InRange(unit,t))continue;
            best=d;winner=t;soldier=minion;
        }
        return winner;
    }
    void Heal(CombatUnit fountain,CombatUnit target,Vector3 center)
    {
        if(target.team!=fountain.team || !target.Alive || (target.transform.position-center).sqrMagnitude>rules.fountainRadius*rules.fountainRadius) return;
        float restored=Mathf.Min(target.maxHealth-target.health,rules.fountainHeal*Time.deltaTime); target.health+=restored; Healed+=restored;
        if(target.actor!=null && target.actor.Skills!=null) target.actor.Skills.Refill(40*Time.deltaTime);
    }
    internal void AdvanceBirths(float elapsed)
    {
        if(!Scheduled || MatchEnded || !combat.RoundActive) return;
        while(elapsed>=Schedule.At(nextSlot)) {
            if(Schedule.StartsWave(nextSlot)) {
                Waves++;
                NextWaveAt=StartedAt+Schedule.NextStart(nextSlot);
            }
            foreach(var lane in lanes) {
                if(!BarracksAlive(lane)) continue;
                SpawnSoldier(lane,lane.spawn,Schedule.Get(nextSlot,lane.team,lane.lane));
            }
            nextSlot++;
        }
    }
    bool BarracksAlive(Lane lane) {
        return buildings.Any(b=>b.unit.team==lane.team && b.unit.lane==lane.lane && b.unit.kind==CombatUnit.Kind.Barracks && b.unit.Alive);
    }
    // Older scenes and their isolated regression fixtures use the original three-unit wave.
    public void SpawnWave()
    {
        if(Scheduled || MatchEnded || !combat.RoundActive) return; Waves++;
        foreach(var lane in lanes) {
            if(!BarracksAlive(lane)) continue;
            int alive=soldiers.Count(s=>s.unit.Alive && s.unit.team==lane.team && s.unit.lane==lane.lane);
            for(int i=0;i<Mathf.Min(rules.waveSize,rules.minionCapPerLane-alive);i++) {
                SpawnSoldier(lane,lane.spawn+new Vector3(0,0,(i-1)*1.3f),null);
            }
        }
    }
    void SpawnSoldier(Lane lane,Vector3 position,WaveSchedule.Profile profile)
    {
        if(!NavMesh.SamplePosition(position,out var hit,2,NavMesh.AllAreas)) { PathFailures++; return; }
        var prefab=profile==null ? minionPrefabs[lane.team] : wavePrefabs[profile.modelIndex];
        var unit=Create(prefab,hit.position,lane.team,(lane.team==0 ? "蓝" : "红")+LaneName(lane.lane)+(profile?.label ?? "小兵"));
        if(unit.animationPlayer)unit.animationPlayer.cullingType=AnimationCullingType.BasedOnRenderers;
        unit.kind=CombatUnit.Kind.Minion; unit.lane=lane.lane; unit.canRespawn=false;
        unit.shotSpeed=0;unit.targetCollider.radius=.4f;
        if(profile!=null) {
            unit.nativeId=profile.id;
            combat.progression.ApplyUnit(unit,profile.stats);
            unit.shotSpeed=profile.speed;unit.range=profile.range;unit.attackKey=profile.strike;
            unit.targetCollider.radius=profile.radius;
            unit.visual.transform.localScale*=profile.scale;
        } else if(combat.progression!=null) combat.progression.ConfigureCommon(unit,"31000",combat.progression.WorldLevel);
        unit.ring=combat.CreateRing(unit.label,unit.targetCollider.radius+.05f,unit.transform);
        var agent=unit.gameObject.AddComponent<NavMeshAgent>(); agent.radius=.45f; agent.height=1.8f;
        agent.speed=unit.stats!=null ? unit.stats.moveSpeed : rules.minionSpeed; agent.acceleration=20; agent.angularSpeed=720; agent.stoppingDistance=.15f; agent.avoidancePriority=30+(Spawned%35);
        if(!agent.Warp(hit.position)) throw new Exception("Soldier navigation spawn failed");
        soldiers.Add(new Soldier { unit=unit,agent=agent,route=lane,scanAt=Time.time+.015f*(Spawned%12),expires=Time.time+rules.minionLifetime }); Spawned++;
    }
    void TickSoldier(Soldier soldier)
    {
        var unit=soldier.unit;
        float speed=(unit.stats!=null ? unit.stats.moveSpeed : rules.minionSpeed)*unit.MoveMultiplier;
        if(soldier.agent.speed!=speed)soldier.agent.speed=speed;
        if(Time.time<unit.fearUntil && unit.controlSource!=null) {
            unit.pendingTarget=null;Vector3 requested=unit.transform.position+(unit.transform.position-unit.controlSource.transform.position).normalized*3;NavMeshHit hit;
            if(NavMesh.SamplePosition(requested,out hit,1,NavMesh.AllAreas)) MoveSoldier(soldier,hit.position);return;
        }
        if(unit.MovementLocked) { soldier.agent.isStopped=true;soldier.agent.velocity=Vector3.zero;unit.pendingTarget=null;
            if(!unit.AttackLocked && soldier.target!=null && soldier.target.Alive && combat.InRange(unit,soldier.target)) { combat.TryWindup(unit,soldier.target);combat.ResolveWindup(unit); }return; }
        // A committed attack already has a target. ResolveWindup rechecks
        // range, line of sight and life at impact; never spend a ray per idle frame.
        if(unit.WindingUp){combat.ResolveWindup(unit);return;}
        if(Time.time>=soldier.scanAt) {
            soldier.scanAt=Time.time+.3f;
            soldier.target=BestTarget(unit,false);
            if(soldier.target==null && soldier.point>=soldier.route.waypoints.Length) soldier.target=Objective(unit.team,unit.lane,unit.transform.position);
        }
        if(Time.time<unit.tauntUntil && unit.controlSource!=null && unit.controlSource.Alive) soldier.target=unit.controlSource;
        if(soldier.target!=null && soldier.target.Alive && combat.Seen(unit.team,soldier.target) && combat.CanDamage(unit,soldier.target)) {
            if(combat.InRange(unit,soldier.target)) {
                if(!soldier.agent.isStopped){soldier.agent.isStopped=true;soldier.agent.velocity=Vector3.zero;}
                if(soldier.agent.updateRotation)soldier.agent.updateRotation=false;
                combat.TryWindup(unit,soldier.target);
            } else MoveSoldier(soldier,Approach(soldier.target,unit.transform.position));
        } else if(soldier.point<soldier.route.waypoints.Length) {
            Vector3 point=soldier.route.waypoints[soldier.point];
            if(Vector3.Distance(unit.transform.position,point)<2) soldier.point++;
            else MoveSoldier(soldier,point);
        }
        combat.ResolveWindup(unit);
        if(!unit.WindingUp && Time.time>=unit.motionUntil) unit.Pose(soldier.agent.velocity.sqrMagnitude>.03f ? "run" : "stand",true);
    }
    void MoveSoldier(Soldier soldier,Vector3 point)
    {
        if(soldier.unit.WindingUp || Time.time<soldier.pathAt) return; soldier.pathAt=Time.time+.4f;
        soldier.agent.updateRotation=true; soldier.agent.isStopped=false;
        if(!soldier.agent.SetDestination(point)) PathFailures++;
    }
    internal CombatUnit Objective(int team,int lane,Vector3 position)
    {
        return buildings.Select(b=>b.unit).Where(u=>u.Alive && u.team!=team && u.kind!=CombatUnit.Kind.Fountain && !IsProtected(u) &&
                ((u.kind==CombatUnit.Kind.Tower && (u.lane==lane || u.tier==4)) || (u.kind==CombatUnit.Kind.Barracks && u.lane==lane) || u.kind==CombatUnit.Kind.Crystal))
            .OrderBy(u=>u.kind==CombatUnit.Kind.Crystal ? 2 : u.kind==CombatUnit.Kind.Barracks ? 1 : 0)
            .ThenBy(u=>(u.transform.position-position).sqrMagnitude).FirstOrDefault();
    }
    public void UnitDied(CombatUnit unit)
    {
        var building=buildings.FirstOrDefault(b=>b.unit==unit);
        if(building==null) return;
        unit.visual.SetActive(false); if(building.solid!=null) building.solid.enabled=false; if(building.obstacle!=null) building.obstacle.enabled=false;
        if(unit.kind==CombatUnit.Kind.Barracks) unit.respawnAt=Time.time+rules.barracksRespawn;
        if(unit.kind==CombatUnit.Kind.Crystal && !MatchEnded) {
            MatchEnded=true; Winner=1-unit.team; ResultCount++; combat.FreezeHeroes();
            foreach(var soldier in soldiers) { soldier.unit.pendingTarget=null; if(soldier.agent.enabled && soldier.agent.isOnNavMesh) { soldier.agent.isStopped=true; soldier.agent.velocity=Vector3.zero; } }
            foreach(var other in buildings) other.unit.pendingTarget=null;
        }
    }
    public static string LaneName(int lane) { return lane==0 ? "上路" : lane==1 ? "中路" : "下路"; }
    public void DrawSummary()
    {
        var style=new GUIStyle(GUI.skin.label) { fontSize=16,wordWrap=true };
        GUI.Box(new Rect(14,300,300,135),"");
        GUI.Label(new Rect(27,311,275,28),"防御塔  蓝 "+buildings.Count(b=>b.unit.Alive && b.unit.team==0 && b.unit.kind==CombatUnit.Kind.Tower)+"  /  红 "+buildings.Count(b=>b.unit.Alive && b.unit.team==1 && b.unit.kind==CombatUnit.Kind.Tower),style);
        GUI.Label(new Rect(27,341,275,28),"兵营  蓝 "+buildings.Count(b=>b.unit.Alive && b.unit.team==0 && b.unit.kind==CombatUnit.Kind.Barracks)+"  /  红 "+buildings.Count(b=>b.unit.Alive && b.unit.team==1 && b.unit.kind==CombatUnit.Kind.Barracks),style);
        GUI.Label(new Rect(27,371,275,52),"第 "+Waves+" 波 · 存活小兵 "+soldiers.Count(s=>s.unit.Alive)+"\n"+
            (MatchEnded ? "对局已结束" : "下一波 "+Mathf.Max(0,Mathf.CeilToInt(NextWaveAt-Time.time))+" 秒"),style);
    }
    public void DrawResult()
    {
        if(!MatchEnded) return;
        Color previous=GUI.color; GUI.color=new Color(.04f,.07f,.1f,.96f);
        GUI.DrawTexture(new Rect(450,250,380,180),Texture2D.whiteTexture); GUI.color=previous;
        GUI.Box(new Rect(450,250,380,180),"");
        var style=new GUIStyle(GUI.skin.label) { fontSize=27,alignment=TextAnchor.MiddleCenter };
        GUI.Label(new Rect(470,270,340,55),Winner==0 ? "胜利 · 敌方水晶已摧毁" : "失败 · 己方水晶已摧毁",style);
        if(GUI.Button(new Rect(475,350,145,48),"再来一局（T）")) combat.ResetRound();
        if(GUI.Button(new Rect(650,350,145,48),"返回换装")) combat.selection.OpenMenu();
    }
}
