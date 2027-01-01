using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;

public sealed partial class CombatDemo : MonoBehaviour
{
    [Serializable] public class Rules {
        public float playerHealth=555,playerDamage=51,attackRange=7,projectileSpeed=10;
        public float attackInterval=1.2f,windup=.4f,playerRespawn=5;
        public float enemyHealth=153,enemyDamage=35,enemyInterval=1.8f,enemyRespawn=3;
    }
    public MapWalkDemo demo;
    public MapLoadoutSelection selection;
    public TextAsset rulesAsset;
    public GameObject enemyPrefab,allyPrefab;
    public Vector3[] enemySpawns;
    public Vector3 allySpawn;
    public Rules rules;
    public BattleStructures structures;
    public BattleProgression progression;
    public BattleJungle jungle;
    public DemoEffects effects;
    public HeroSkills skills;
    public CombatWorld World { get; private set; } = new CombatWorld();
    public List<HeroActor> Heroes { get; private set; } = new List<HeroActor>();
    public CompanionPractice companion;
    public TeamVision Sight {get;private set;}
    public bool Seen(int team,CombatUnit target)=>target && (Sight==null ? !target.Invisible : Sight.Visible(team,target));
    public bool Compact=>Legion!=null && !Legion.developer;
    public LegionMatch Legion {get;private set;}
    public CombatUnit Player { get; private set; }
    public List<CombatUnit> Enemies { get; private set; } = new List<CombatUnit>();
    public CombatUnit Ally { get; private set; }
    public bool RoundActive { get; private set; }
    public int HitsDelivered { get; private set; }
    public int Kills { get; private set; }
    public int PlayerDeaths { get; private set; }
    public int Revivals { get; private set; }
    public int ProjectileCount { get { return projectiles.Count; } }
    // Read-only last-hit forecast. Never roll crit or run contact callbacks here.
    internal float IncomingBasic(CombatUnit target,int team,float seconds,CombatUnit attacker=null) {
        float damage=0;
        foreach(var shot in projectiles) {
            if(shot.target!=target || !shot.source || shot.source.team!=team || shot.skillRound)continue;
            if(Vector3.Distance(shot.position,target.transform.position+Vector3.up*target.aimHeight)<=seconds*shot.speed)
                damage+=ResolveDamage(shot.source,target,shot.damage,0,null,true);
        }
        foreach(var ally in Heroes){
            if(!ally || !ally.Unit || ally.Unit.team!=team || ally.Unit.pendingTarget!=target || !ally.Unit.Alive ||
               ally.Unit==attacker)continue;
            var src=ally.Unit;
            float travel=src.shotSpeed>0 ? Vector3.Distance(src.transform.position,target.transform.position)/
                (ally.Loadout.heroId=="430" ? 30 : src.shotSpeed) : 0;
            if(src.strikeAt+travel<=Time.time+seconds)damage+=ResolveDamage(src,target,src.damage,0,null,true);
        }
        foreach(var x in structures.Units) {
            if(!x || x.pendingTarget!=target || !x.Alive || x.team!=team)continue;
            float travel=x.shotSpeed>0 ? Vector3.Distance(x.transform.position,target.transform.position)/x.shotSpeed : 0;
            if(x.strikeAt+travel<=Time.time+seconds)damage+=ResolveDamage(x,target,x.damage,0,null,true);
        }
        return damage;
    }
    public int ProjectilesFrom(CombatUnit unit) { return projectiles.Count(s=>s.source==unit); }
    public CombatUnit AttackTarget { get { return Player!=null && Player.actor!=null ? Player.actor.AttackTarget : null; } }
    public string Status { get; private set; }
    GameObject arena;
    Material lineMaterial;
    int round;
    bool automated;
    public BattleMap Map { get; private set; }
    // Map 7's first wave is scheduled ten seconds after deployment.
    internal float BuySeconds=>RoundActive && structures && Legion!=null && Legion.Enabled && !automated ?
        Mathf.Max(0,10-(Time.time-structures.StartedAt)) : 0;
    internal bool ShoppingTime=>BuySeconds>0;
    public bool Paused { get; private set; }
    float savedTimeScale;
    public string PauseReason {get;private set;}="";
    public void Pause(bool value,string reason="manual") {
        confirmAction=0;
        if(value==Paused || value && (!RoundActive || selection.MenuOpen || structures!=null && structures.MatchEnded)) return;
        if(value) { DropInput();savedTimeScale=Time.timeScale;Time.timeScale=0;if(skills!=null) skills.CancelAim(); }
        else Time.timeScale=savedTimeScale;
        PauseReason=value ? reason : "";
        Paused=value;
    }
    class Projectile { public bool recycled; public CombatUnit source,target; public Vector3 position; public float damage,expires,speed,updatedAt; public bool followup,skillRound,rollAtImpact,critical; public DemoEffects.Spec impact; public int round,cast; public LineRenderer line; public GameObject effect; }
    class Number { public int tone;public bool critical;public string caption; public Vector3 position; public float amount,expires; public CombatUnit target;public int cue,frame,hits; }
    internal bool HasGearCue(CombatUnit target,int id) {
        foreach(var n in numbers) if(n.target==target && n.cue==id && n.expires>Time.time) return true;
        return false;
    }
    internal void ShowGearCue(CombatUnit target,int id) {
        if(HasGearCue(target,id)) return;
        int lane=0;
        foreach(var n in numbers) if(n.cue!=0 && n.target==target && n.expires>Time.time) lane++;
        numbers.Add(new Number {target=target,cue=id,position=target.transform.position+Vector3.up*(3.4f+lane*.75f),expires=Time.time+.8f});
    }
    readonly List<Projectile> projectiles=new List<Projectile>();
    readonly List<Number> numbers=new List<Number>();

    void Awake()
    {
        if(!Application.isPlaying) return;
        rules=JsonUtility.FromJson<Rules>(rulesAsset.text);
        if(rules.playerHealth<=0 || rules.playerDamage<=0 || rules.attackRange<=0 || rules.projectileSpeed<=0 || rules.windup<=0 || rules.attackInterval<rules.windup)
            throw new Exception("Invalid practice combat rules");
        var args=Environment.GetCommandLineArgs();
        automated=Array.IndexOf(args,"-combatSmoke")>=0 || Array.IndexOf(args,"-combatUiCapture")>=0 ||
            Array.IndexOf(args,"-structuresSmoke")>=0 || Array.IndexOf(args,"-structuresUiCapture")>=0 || Array.IndexOf(args,"-expansionSmoke")>=0 || Array.IndexOf(args,"-expansionUiCapture")>=0 || Array.IndexOf(args,"-skillsSmoke")>=0 || Array.IndexOf(args,"-skillsUiCapture")>=0 || Array.IndexOf(args,"-frameworkSmoke")>=0 || Array.IndexOf(args,"-polishSmoke")>=0 || Array.IndexOf(args,"-frameworkUiCapture")>=0 || Array.IndexOf(args,"-polishUiCapture")>=0 || Array.IndexOf(args,"-heroesSmoke")>=0 || Array.IndexOf(args,"-heroesUiCapture")>=0 || Array.IndexOf(args,"-progressionSmoke")>=0 || Array.IndexOf(args,"-progressionUiCapture")>=0;
        automated|=args.Contains("-mechanicsSmoke") || args.Contains("-mechanicsUiCapture") || args.Contains("-rosterSmoke") || args.Contains("-rosterUiCapture") || args.Contains("-waveSmoke") || args.Contains("-waveUiCapture");
        if(gameObject.scene.name=="Legion5v5" && !automated) {
            bool test=args.Any(x=>x=="-legionSight" || x=="-legionFive" || x=="-legionPool" || x=="-legionSmoke" || x=="-legionMatch" || x=="-legionUiCapture");
            Legion=new LegionMatch(this,args.Contains("-practice"));
            if(test) { automated=true;gameObject.AddComponent<LegionSmoke>().game=this; }
        }
        lineMaterial=new Material(Shader.Find("PC Demo/Transparent Effect"));
    }

    public void BeginRound() { foreach(var step in PrepareArena()){} }
    // The WebGL lobby consumes one batch per frame. In-game rematches remain atomic.
    internal IEnumerable<string> PrepareArena()
    {
        ClearOrders();orderUntil=feedbackUntil=0;confirmAction=0;
        selection.rig.shop=progression;
        EndRound(); round++; arena=new GameObject("PracticeArena");
        RoundActive=true; HitsDelivered=Kills=PlayerDeaths=Revivals=0;
        if(progression!=null) progression.PrepareRound();
        if(structures!=null && structures.waveAsset!=null && progression.Enabled && !Application.isBatchMode && Map==null) {
            Map=new BattleMap(this); Map.Capture();yield return "绘制小地图";
        }
        demo.externalControl=true; demo.agent.updateRotation=true;
        Player=demo.pawn.GetComponent<CombatUnit>() ?? demo.pawn.gameObject.AddComponent<CombatUnit>();
        var loadout=selection.Selected;bool expanded=loadout.health>0;
        Player.Initialize(this,true,0,string.IsNullOrEmpty(loadout.heroName) ? "潘多拉" : loadout.heroName,selection.PlayerVisual,demo.spawn,
            expanded ? loadout.health : rules.playerHealth,expanded ? loadout.damage : rules.playerDamage,expanded ? loadout.range : rules.attackRange,rules.attackInterval);
        Player.shotSpeed=expanded ? loadout.projectileSpeed : rules.projectileSpeed;
        if(!demo.agent.Warp(demo.spawn)) throw new Exception("Practice player spawn is outside navigation");
        demo.Stop();
        Player.ring=CreateRing("PlayerRing",.75f,arena.transform);
        var actor=Player.GetComponent<HeroActor>() ?? Player.gameObject.AddComponent<HeroActor>();
        actor.Initialize(this,Player,demo.agent,loadout,skills);Heroes.Add(actor);
        yield return "准备英雄";
        if(structures!=null) {
            foreach(var step in structures.Build(arena.transform))yield return step;
            if(progression!=null)progression.BeginRound();
            if(jungle!=null)jungle.BeginRound(arena.transform);
            Status="跟随小兵推进；先推防御塔和兵营，再摧毁主水晶。";
            if(Legion!=null && Legion.Enabled) {
                foreach(var step in Legion.Deploy())yield return step;
                yield return "部署双方英雄";
                Sight=new TeamVision(this);
                if(effects)effects.sight=Sight;
                Status="5v5 人机 · 你的位置为"+Legion.Role+"\n按 F9 查看双方英雄战况";
                yield return "建立战争迷雾";
            }
        }
        else {
            for(int i=0;i<enemySpawns.Length;i++) Enemies.Add(CreateUnit(enemyPrefab,enemySpawns[i],1,"练习敌人 "+(i+1),true));
            Ally=CreateUnit(allyPrefab,allySpawn,0,"友方练习目标",false);
            Status="右键敌人：追近并持续普攻；右键地面或 S：取消攻击。";
        }
    }

    CombatUnit CreateUnit(GameObject prefab,Vector3 position,int team,string label,bool retaliates)
    {
        var root=new GameObject(label); root.transform.SetParent(arena.transform,false);
        var model=Instantiate(prefab,root.transform,false); var unit=root.AddComponent<CombatUnit>();
        unit.Initialize(this,false,team,label,model,position,rules.enemyHealth,rules.enemyDamage,rules.attackRange,rules.enemyInterval);
        unit.retaliates=retaliates; unit.ring=CreateRing(label+"Ring",.75f,arena.transform); return unit;
    }
    public CombatUnit AddPracticeHero(GameObject prefab,Vector3 position,string label) {
        var unit=CreateUnit(prefab,position,1,label,true);unit.maxHealth=unit.health=1500;unit.damage=20;
        var agent=unit.gameObject.AddComponent<NavMeshAgent>();agent.radius=.45f;agent.height=1.8f;agent.speed=4;agent.acceleration=20;
        agent.Warp(position);agent.isStopped=true;Enemies.Add(unit);return unit;
    }

    public void EndRound()
    {
        Pause(false);
        RoundActive=false; round++;Legion?.Clear();Sight?.Dispose();Sight=null;if(effects)effects.sight=null;
        foreach(var actor in Heroes.ToArray()) if(actor!=null) actor.Shutdown();Heroes.Clear();
        if(companion!=null) companion.Clear();
        if(structures!=null) structures.EndRound();
        if(jungle!=null) jungle.EndRound();if(progression!=null) progression.EndRound();
        if(Player!=null) { Player.pendingTarget=null; if(Player.targetCollider!=null) Player.targetCollider.enabled=false; Player.ring=null; }
        ClearProjectiles(); spareLines.Clear(); if(effects!=null) effects.Clear(); numbers.Clear(); Enemies.Clear(); Ally=null;
        Retire(arena); arena=null;World.Clear();demo.externalControl=false;
    }
    public void ResetRound() { if(!selection.MenuOpen) { demo.Stop(); BeginRound(); selection.rig.SetOverview(false); } }
    static void Retire(GameObject root) { if(root!=null) { root.SetActive(false); UnityEngine.Object.Destroy(root); } }

    public bool Attack(CombatUnit target) {
        attackWalking=false;
        bool accepted=Player!=null && Player.actor!=null && Player.actor.Attack(target);
        if(accepted)MarkOrder(target.transform.position,true);else Notify("目标不可攻击或受保护");
        Status=accepted ? "正在攻击 "+target.label : "目标不可攻击或受建筑保护。";return accepted;
    }
    public void CancelAttack(bool stopMovement=true) {
        attackWalking=false;orderUntil=0;
        if(Player!=null && Player.actor!=null) Player.actor.Stop(stopMovement);
        Status="已停止移动和攻击。";
    }
    public bool Move(Vector3 position) {
        attackWalking=false;
        bool accepted=Player!=null && Player.actor!=null && Player.actor.MoveTo(position);
        if(accepted) MarkOrder(position,false);
        else if(Player==null || !Player.Alive) Notify("等待复活");
        else if(Player.MovementLocked || Time.time<Player.tauntUntil) {
            Notify("受控中，暂时无法移动");
            feedbackUntil=Time.unscaledTime+.32f;
        }
        else if(skills && !skills.MovementAllowed) Notify("技能施放中，暂时无法移动");
        else Notify("无法到达该位置");
        Status=accepted ? "正在移动。" : "点击位置不可达或当前状态不能移动。";return accepted;
    }
    public HeroActor SpawnHero(MapLoadoutSelection.Loadout loadout,int team,Vector3 position,string label) {
        if(!RoundActive || loadout==null || loadout.prefab==null || team<0 || team>1) throw new ArgumentException("Invalid hero spawn");
        NavMeshHit hit;if(!NavMesh.SamplePosition(position,out hit,2,NavMesh.AllAreas)) throw new ArgumentException("Hero spawn is outside navigation");
        var unit=CreateUnit(loadout.prefab,hit.position,team,label,false);
        unit.maxHealth=unit.health=loadout.health;unit.damage=loadout.damage;unit.range=loadout.range;unit.interval=rules.attackInterval;unit.shotSpeed=loadout.projectileSpeed;
        var agent=unit.gameObject.AddComponent<NavMeshAgent>();agent.radius=demo.agent.radius;agent.height=demo.agent.height;
        agent.speed=10;agent.acceleration=demo.agent.acceleration;agent.angularSpeed=demo.agent.angularSpeed;agent.stoppingDistance=demo.agent.stoppingDistance;
        agent.avoidancePriority=35+unit.instanceId%35;
        if(!agent.Warp(hit.position)) throw new Exception("Hero navigation spawn failed");agent.isStopped=true;
        var actor=unit.gameObject.AddComponent<HeroActor>();var powers=loadout.skills!=null ? unit.gameObject.AddComponent<HeroSkills>() : null;
        actor.Initialize(this,unit,agent,loadout,powers);Heroes.Add(actor);return actor;
    }
    public void RemoveHero(HeroActor actor) {
        if(actor==null || actor.Unit==Player) return;
        actor.Shutdown();Heroes.Remove(actor);World.Remove(actor.Unit);ClearProjectiles(actor.Unit);
        Retire(actor.Unit.ring!=null ? actor.Unit.ring.gameObject : null);Retire(actor.gameObject);
    }
    public void FreezeHeroes() { if(jungle!=null) jungle.Freeze(); foreach(var actor in Heroes) if(actor!=null) actor.Freeze();ClearProjectiles(); }
    public float ResolveDamage(CombatUnit source,CombatUnit target,float raw,int type,string skillId=null,bool basic=false) {
        if(Time.time<source.weakenUntil) raw*=1-source.weaken;
        if(type==2 || raw<=0) return raw;
        bool tower=type==0 && target.kind==CombatUnit.Kind.Tower;
        if(tower && source.actor) raw+=.4f*source.actor.SpellPower;
        float aura=target.HasAura("233004",true,5) ? 20 : 0;
        float resist=type==0 ? (target.armor+aura)*(1-target.ArmorReduction)*(1-target.ArmorCuts*ImpactRules.ArmorStep) :
            (target.magicResist+aura)*(1-target.MaskReduction)-target.MagicReduction-(target.HasAura("232002",false,6) ? 20 : 0);
        if(type==1 && target.kind==CombatUnit.Kind.Hero && Heroes.Any(a=>a!=null && a.Active && a.Unit.Alive && a.Unit.team!=target.team && a.Loadout.heroId=="202" &&
            new Vector2(a.Unit.transform.position.x-target.transform.position.x,a.Unit.transform.position.z-target.transform.position.z).sqrMagnitude<=64)) resist-=10;
        if(Time.time<target.shatterUntil) resist-=type==0 ? target.flatArmorLoss : target.flatMagicLoss;
        if(!tower && source.stats!=null)
            resist=resist*(1-(type==0 ? source.stats.armorPenPercent : source.stats.magicPenPercent))-(type==0 ? source.stats.armorPen : source.stats.magicPen);
        if(type==1 && source.actor && source.actor.Skills) resist-=source.actor.Skills.Penetration;
        float result=raw*100/(100+Mathf.Max(0,resist));
        if(source.kind==CombatUnit.Kind.Hero && target.kind==CombatUnit.Kind.Minion) {
            if(type==0 && (skillId=="21103" || skillId=="42703" || skillId=="42713") ||
               type==1 && skillId=="21404") result*=.5f;
            if(type==0 && skillId=="21202" && source.actor && source.actor.Progression)
                result+=50+25*Mathf.Clamp(source.actor.Progression.Rank(0),1,5);
        }
        result=Mathf.Max(1,result);
        if(type==0 && basic && source.actor && source.actor.Loadout.heroId=="420") {
            Vector3 delta=source.transform.position-target.transform.position;delta.y=0;
            result*=delta.sqrMagnitude>=25 && delta.sqrMagnitude<=49 ? 1 : delta.sqrMagnitude>=9 && delta.sqrMagnitude<25 ? 1.2f : 1.4f;
        }
        return result;
    }
    readonly RaycastHit[] picks=new RaycastHit[16];
    public CombatUnit Pick(Vector2 screenPoint)
    {
        if(Sight!=null){
            var ray=demo.view.ScreenPointToRay(screenPoint);
            int n=Physics.RaycastNonAlloc(ray,picks,500,1<<26,QueryTriggerInteraction.Collide);
            var hits=picks;
            if(n==picks.Length){hits=Physics.RaycastAll(ray,500,1<<26,QueryTriggerInteraction.Collide);n=hits.Length;}
            float best=float.PositiveInfinity;
            CombatUnit target=null;
            for(int i=0;i<n;i++){
                if(hits[i].distance>=best)continue;
                var u=hits[i].collider.GetComponent<CombatUnit>();
                if(!u || !u.Alive || u.team==0 || !Seen(0,u))continue;
                best=hits[i].distance;target=u;
            }
            return target;
        }
        RaycastHit hit;
        return Physics.Raycast(demo.view.ScreenPointToRay(screenPoint),out hit,500,1<<26,QueryTriggerInteraction.Collide) ? hit.collider.GetComponent<CombatUnit>() : null;
    }
    readonly RaycastHit[] lineHits=new RaycastHit[16];
    public bool InRange(CombatUnit source,CombatUnit target)
    {
        Vector3 delta=target.transform.position-source.transform.position; delta.y=0;
        float range=source.range+(structures!=null ? target.targetCollider.radius : 0);
        if(delta.sqrMagnitude>range*range) return false;
        if(structures==null) return !Physics.Linecast(source.transform.position+Vector3.up*1.1f,target.transform.position+Vector3.up*1.1f,~((1<<26)|(1<<27)),QueryTriggerInteraction.Ignore);
        Vector3 from=source.ShotOrigin,to=target.transform.position+Vector3.up*target.aimHeight;
        var ray=to-from;
        int count=Physics.RaycastNonAlloc(from,ray.normalized,lineHits,ray.magnitude,~(1<<27),QueryTriggerInteraction.Ignore);
        var hits=lineHits;
        if(count==lineHits.Length) {
            hits=Physics.RaycastAll(from,ray.normalized,ray.magnitude,~(1<<27),QueryTriggerInteraction.Ignore);
            count=hits.Length;
        }
        for(int i=0;i<count;i++) {
            var hit=hits[i];
            var unit=hit.collider.GetComponentInParent<CombatUnit>();
            if(unit!=source && unit!=target) return false;
        }
        return true;
    }
    public bool CanDamage(CombatUnit source,CombatUnit target) {
        return RoundActive && source!=null && target!=null && source.owner==this && target.owner==this && World.Contains(source) && World.Contains(target) && source.team!=target.team &&
            !target.Stasis && !source.neutralReturning && !target.neutralReturning && (structures==null || (!structures.MatchEnded && target.kind!=CombatUnit.Kind.Fountain && !structures.IsProtected(target)));
    }
    public void ClearProjectiles(CombatUnit source=null) {
        for(int i=projectiles.Count-1;i>=0;i--) if(source==null || projectiles[i].source==source) {
            var shot=projectiles[i];Recycle(shot);Retire(shot.effect);projectiles.RemoveAt(i);
        }
    }
    public bool ShowEffect()
    {
        if(!RoundActive || !Player.Alive || effects==null || selection.Selected.cast==null || (structures!=null && structures.MatchEnded)) return false;
        CancelAttack();Player.Pose("cast",false,true);
        Player.motionUntil=Time.time+Mathf.Max(.5f,Player.animationPlayer.GetClip("cast").length);
        effects.OnUnit(selection.Selected.cast,Player);Status="特效展示。";return true;
    }

    // Elapsed CPU-side time for the current battle update. WebPilot pairs
    // this with the following frame interval, not a later reporting frame.
    internal double updateMs,visionMs,decisionMs;
    void Update()
    {
        updateMs=visionMs=decisionMs=0;
        if(!RoundActive || selection.MenuOpen) return;
        if(!automated && Input.GetKeyDown(KeyCode.Escape)) {
            DropInput();
            if(Paused)Pause(false);
            else if(progression!=null && progression.ShopOpen) progression.SetShop(false);
            else if(Legion!=null && Legion.Pinned)Legion.CloseBoard();
            else if(skills && skills.ArmedSlot>=0)skills.CancelAim();
            else if(Player.actor.TravelAim>0)Player.actor.CancelTravel();
            else if(Sight!=null && Sight.armed)Sight.CancelEye();
            else Pause(true,"escape");
            return;
        }
        if(Paused) return;
        double begin=Time.realtimeSinceStartupAsDouble;
        Sight?.Update();
        visionMs=1000*(Time.realtimeSinceStartupAsDouble-begin);
        if(!automated && Legion!=null && Legion.developer && Input.GetKeyDown(KeyCode.F7))Legion.trace=!Legion.trace;
        if(!automated && Legion!=null && Input.GetKeyDown(KeyCode.F10))Legion.developer=!Legion.developer;
        if(!automated) {
            var traveler=Player.actor;
            if(Player.WindingUp && Time.time>=Player.strikeAt)ResolveWindup(Player);
            if(!Input.GetMouseButton(1) || !Player.Alive || progression && progression.ShopOpen)dragging=false;
            if(Input.GetKeyDown(KeyCode.B)||Input.GetKeyDown(KeyCode.D)||Input.GetKeyDown(KeyCode.F)||
               Input.GetKeyDown(KeyCode.Z)||Input.GetKeyDown(KeyCode.S))ClearOrders();
            if(progression!=null && progression.Enabled && Input.GetKeyDown(KeyCode.P))progression.SetShop(!progression.ShopOpen);
            if(ShoppingTime){
                if(Input.GetKeyDown(KeyCode.Y))progression.QuickBuy(traveler.Progression);
                if(Input.GetKeyDown(KeyCode.F9))Legion.Toggle();
                if(Input.GetKeyDown(KeyCode.G))Sight?.Buy(traveler);
                DropInput();
            }else if(progression && progression.ShopOpen){
                if(Input.GetKeyDown(KeyCode.Y))progression.QuickBuy(traveler.Progression);
                if(Input.GetKeyDown(KeyCode.G))Sight?.Buy(traveler);
            }else {
            if(Input.GetKeyDown(KeyCode.Y) && progression && progression.Enabled && traveler.Progression)
                progression.QuickBuy(traveler.Progression);
            if(Input.GetKeyDown(KeyCode.B)){attackWalking=false;traveler.Recall();}
            if(Input.GetKeyDown(KeyCode.F))traveler.AimTravel(2);
            if(Input.GetKeyDown(KeyCode.D) && selection.rig.ProjectGround(Input.mousePosition,demo.spawn.y,out var blink))
                traveler.Flash(blink);
            if(traveler.TravelAim>0 && (Input.GetKeyDown(KeyCode.Z) || Input.GetKeyDown(KeyCode.Q) || Input.GetKeyDown(KeyCode.W) || Input.GetKeyDown(KeyCode.E)))traveler.CancelTravel();
            bool onMap=Map!=null && Map.HandleMouse();
            if(!onMap && traveler.TravelAim>0) {
                if(Input.GetMouseButtonDown(1)){traveler.CancelTravel();onMap=true;}
                else if(Input.GetMouseButtonDown(0) && !skills.PointerOverHud(Input.mousePosition) &&
                    selection.rig.ProjectGround(Input.mousePosition,demo.spawn.y,out var ground)){
                    traveler.TravelTo(ground);onMap=true;
                }
            }
            bool eyeClick=Sight!=null && Sight.InputEyes(onMap);
            if(!eyeClick && !onMap && skills!=null && skills.ArmedSlot>=0 && Input.GetMouseButtonDown(0) && !skills.PointerOverHud(Input.mousePosition)) DesktopCast(skills.ArmedSlot);
            if(Input.GetMouseButtonDown(1))holdA=false;
            bool field=!eyeClick && !onMap && (!skills || !skills.PointerOverHud(Input.mousePosition));
            if(field && (Input.GetKeyDown(KeyCode.A) || Input.GetKeyDown(KeyCode.X)) && Player.Alive && skills && skills.ArmedSlot<0 && traveler.TravelAim==0 &&
                selection.rig.ProjectGround(Input.mousePosition,demo.spawn.y,out var attackPoint))StartStride(attackPoint,Input.GetKeyDown(KeyCode.X));
            if(field && Input.GetKeyDown(KeyCode.C) && Player.Alive && skills && skills.ArmedSlot<0 && traveler.TravelAim==0 &&
               selection.rig.ProjectGround(Input.mousePosition,demo.spawn.y,out var lastPoint))LastHit(lastPoint);
            if(field && Input.GetMouseButtonDown(1)) {
                if(skills!=null && skills.ArmedSlot>=0)skills.CancelAim();
                else {
                    var target=Pick(Input.mousePosition);
                    dragging=!target;dragAt=Time.time+.16f;
                    if(target)GroundOrder(target.transform.position,target,false);
                    else if(selection.rig.ProjectGround(Input.mousePosition,demo.spawn.y,out var point))GroundOrder(point,null,false);
                }
            }else if(dragging && field && Time.time>=dragAt && traveler.TravelAim==0 && skills.ArmedSlot<0){
                dragAt=Time.time+.09f;
                if(selection.rig.ProjectGround(Input.mousePosition,demo.spawn.y,out var cursor) &&
                   LegionMatch.Dist(cursor,orderPoint)>.38f)GroundOrder(cursor,null,false);
            }
            if(!onMap && skills && Player.actor.Progression && Player.actor.Progression.OwnsAxes &&
                Input.GetKeyDown(KeyCode.H) && !skills.PointerOverHud(Input.mousePosition))
                Player.actor.Progression.TryDrain(Pick(Input.mousePosition));
            if(!onMap && skills && Player.actor.Progression && !progression.ShopOpen) {
                var gear=Player.actor.Progression;
                for(int slot=0;slot<gear.Inventory.Count;slot++)
                    if(Input.GetKeyDown((KeyCode)((int)KeyCode.Alpha1+slot))) gear.UseItem(gear.Inventory[slot],Pick(Input.mousePosition));
            }
            if(Input.GetKeyDown(KeyCode.S)){CancelAttack();skills?.CancelAim();Sight?.CancelEye();}
            if(Input.GetKeyDown(KeyCode.T) && (Legion==null || !Legion.Enabled || structures && structures.MatchEnded)){ ResetRound();return; }
            if(Input.GetKeyDown(KeyCode.U) && Legion!=null && traveler.Progression){
                int suggested=Legion.SuggestedSkill(traveler.Progression);
                if(suggested>=0){traveler.Progression.Upgrade(suggested);Notify(traveler.Progression.Message);}
                else Notify(traveler.Progression.SkillPoints>0 ? "当前没有可升级的技能" : "没有可用技能点");
            }
            if(skills!=null) {
                bool upgrade=Player.actor.Progression!=null && (Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl));
                for(int i=0;i<3;i++) if(Input.GetKeyDown(i==0 ? KeyCode.Q : i==1 ? KeyCode.W : KeyCode.E)) {
                    if(upgrade) { traveler.Progression.Upgrade(i);Notify(traveler.Progression.Message); }
                    else if(Input.GetKey(KeyCode.LeftShift)||Input.GetKey(KeyCode.RightShift)){
                        var block=skills.BlockReason(i);
                        if(block!="" || skills.Remaining(i)>0)Notify(block!="" ? block : "冷却中");
                        else {traveler.CancelTravel();Sight?.CancelEye();skills.Arm(i);}
                    } else DesktopCast(i);
                }
                if(Legion!=null && Legion.Enabled) { if(Input.GetKeyDown(KeyCode.F9)) Legion.Toggle(); }
                else if(Input.GetKeyDown(KeyCode.F8)) skills.TogglePractice();
                if(Input.GetKeyDown(KeyCode.V) && Time.time>=Player.motionUntil) ShowEffect();
            } else if(Input.GetKeyDown(KeyCode.Q) && Time.time>=Player.motionUntil) ShowEffect();
            }
        }
        if(structures!=null && structures.MatchEnded) { ClearProjectiles();return; }
        if(!automated){
            FlushOrder();FinishSingleAttack();
            if(holdA)TickStride(skills && !skills.PointerOverHud(Input.mousePosition));
        }
        if(attackWalking && !ShoppingTime)TickAttackMove();
        double deciding=Time.realtimeSinceStartupAsDouble;
        Legion?.Tick();
        decisionMs=1000*(Time.realtimeSinceStartupAsDouble-deciding);
        activeHeroes.Clear();activeHeroes.AddRange(Heroes);
        foreach(var actor in activeHeroes) if(actor!=null) actor.Tick();
        if(structures!=null) { structures.Tick();foreach(var enemy in Enemies) TickUnit(enemy); }
        else { foreach(var enemy in Enemies) TickUnit(enemy); TickUnit(Ally); }
        TickProjectiles();
        if(progression!=null) progression.Tick();if(jungle!=null) jungle.Tick();
        numbers.RemoveAll(n=>Time.time>n.expires);
        updateMs=1000*(Time.realtimeSinceStartupAsDouble-begin);
    }

    void TickUnit(CombatUnit unit)
    {
        if(unit==null) return;
        if(!unit.Alive) { if(unit.canRespawn && Time.time>=unit.respawnAt) unit.Revive(); return; }
        var agent=unit.GetComponent<NavMeshAgent>();
        if(agent!=null && agent.enabled && agent.isOnNavMesh) {
            if(Time.time<unit.fearUntil && unit.controlSource!=null) {
                unit.pendingTarget=null;Vector3 requested=unit.transform.position+(unit.transform.position-unit.controlSource.transform.position).normalized*3;NavMeshHit hit;
                if(NavMesh.SamplePosition(requested,out hit,1,NavMesh.AllAreas)) { agent.isStopped=false;agent.SetDestination(hit.position); }return;
            }
            agent.isStopped=true;agent.velocity=Vector3.zero;
        }
        if(unit.AttackLocked) { unit.pendingTarget=null;return; }
        var target=Time.time<unit.tauntUntil && unit.controlSource!=null ? unit.controlSource : unit.lastAttacker!=null ? unit.lastAttacker : Player;
        if(unit.retaliates && (unit.aggro || Time.time<unit.tauntUntil) && target.Alive && !target.Invisible && InRange(unit,target)) TryWindup(unit,target);
        ResolveWindup(unit);
        if(!unit.WindingUp && Time.time>=unit.motionUntil) unit.Pose("battlestand",true);
    }
    public void TryWindup(CombatUnit unit,CombatUnit target)
    {
        if(unit==null || target==null || unit.WindingUp || Time.time<unit.nextAttackAt || Time.time<unit.motionUntil ||
            Time.time<unit.disarmUntil || unit.AttackLocked || !unit.Alive || !target.Alive ||
            unit.actor && unit.actor.Skills && !unit.actor.Skills.AutoAllowed ||
            !CanDamage(unit,target) || !Seen(unit.team,target) || !InRange(unit,target))return;
        Vector3 delta=target.transform.position-unit.transform.position; delta.y=0;
        if(delta.sqrMagnitude>.001f && (unit.actor!=null || unit.player || unit.kind==CombatUnit.Kind.Minion || unit.kind==CombatUnit.Kind.Monster || structures==null)) unit.transform.rotation=Quaternion.LookRotation(delta);
        string clip=unit.kind==CombatUnit.Kind.Minion || unit.kind==CombatUnit.Kind.Monster ? "attack1" : unit.shots%2==0 ? "attack1_1" : "attack1_2";
        if(unit.actor && unit.actor.Skills) clip=unit.actor.Skills.PoseAlias(clip);
        bool tower=unit.kind==CombatUnit.Kind.Tower || unit.kind==CombatUnit.Kind.Fountain;
        if(!tower && !unit.Pose(clip,false,true)) throw new Exception("Attack animation is missing: "+clip);
        Sight?.Expose(unit);
        if(unit==Player)windStarted=Time.time;
        unit.pendingTarget=target; unit.strikeAt=Time.time+rules.windup; unit.nextAttackAt=Time.time+unit.interval/unit.GearAttackRate;
        var anim=tower ? null : unit.animationPlayer[clip];
        float length=tower ? rules.windup : anim.length;
        unit.motionUntil=Time.time+length;
        if(unit.stats!=null) {
            float windup=Mathf.Min(rules.windup,unit.interval*.35f);unit.strikeAt=Time.time+windup;
            if(!tower){
                anim.speed=Mathf.Max(1,length/Mathf.Max(.01f,unit.interval));
                unit.motionUntil=Time.time+Mathf.Min(unit.interval,length/anim.speed);
            }
            if(unit.attackKey>0) unit.strikeAt=Time.time+(unit.motionUntil-Time.time)*unit.attackKey;
        }
        if(unit.actor && unit.actor.Skills && unit.actor.Skills.TimeAttack(clip)) return;
        if(effects!=null && unit.actor!=null) { var loadout=unit.actor.Loadout;effects.Muzzle(unit.shots%2==1 && loadout.muzzle2!=null ? loadout.muzzle2 : loadout.muzzle,unit); }
    }
    public void ResolveWindup(CombatUnit unit)
    {
        if(!unit.WindingUp || Time.time<unit.strikeAt) return;
        var target=unit.pendingTarget; unit.pendingTarget=null;
        if(!unit.Alive || unit.AttackLocked || target==null || !target.Alive || !Seen(unit.team,target) || !InRange(unit,target) || !CanDamage(unit,target)){
            if(unit==Player && unit.Alive && !unit.AttackLocked){
                // No hit or projectile was committed. Do not burn a whole attack interval.
                unit.nextAttackAt=unit.motionUntil=Time.time;
                if(holdA || target==finisher)unit.actor.ReleaseTarget(target);
                kiteScan=0;
                if(target==finisher)finisher=null;
            }
            return;
        }
        if(unit==Player && target==finisher){finisher=null;unit.actor.ReleaseTarget(target);}
        float damage=unit.actor!=null && unit.actor.Skills!=null ? unit.actor.Skills.AutoDamage() : unit.damage;
        if(unit.actor && unit.actor.Skills && unit.actor.Skills.LaunchBurst(target,damage)) return;
        bool critical=false;
        if(unit.actor!=null && unit.actor.Progression!=null) damage=unit.actor.Progression.RollCritical(damage,target,out critical);
        if(unit.kind==CombatUnit.Kind.Monster || (unit.kind==CombatUnit.Kind.Minion || unit.actor!=null) && unit.shotSpeed<=0) { float hp=target.health;if(target.ReceiveDamage(unit,damage,0,true,critical:critical)) { HitsDelivered++;Impact(unit,target);float dealt=hp-target.health;if(unit.actor!=null && unit.actor.Skills!=null) unit.actor.Skills.OnAutoHit(target,dealt);if(unit.actor!=null && unit.actor.Progression!=null) unit.actor.Progression.OnAutoHit(target,dealt); } unit.shots++; return; }
        var origin=unit.actor && unit.actor.Skills ? unit.actor.Skills.BasicOrigin() : unit.ShotOrigin;
        bool gunner=unit.actor && unit.actor.Loadout.heroId=="430";
        FireProjectile(unit,target,damage,origin,gunner ? 30f : structures!=null ? unit.shotSpeed : rules.projectileSpeed,
            launched:gunner ? unit.strikeAt : -1,critical:critical);
    }
    public void FireProjectile(CombatUnit unit,CombatUnit target,float damage,Vector3 position,float speed,
        DemoEffects.Spec art=null,DemoEffects.Spec impact=null,bool followup=false,float launched=-1,bool invisible=false,bool skillRound=false,bool rollAtImpact=false,int cast=0,bool critical=false) {
        bool tower=unit.kind==CombatUnit.Kind.Tower;
        var forward=target.transform.position+Vector3.up*target.aimHeight-position;
        bool detailed=!invisible && effects!=null;
#if UNITY_WEBGL
        // Keep flight, interception and hit callbacks intact for distant attacks.
        // A pooled line remains available if the camera catches up to the shot.
        if(detailed && !unit.player && WebPilot.View && !skillRound){
            var v=WebPilot.View.WorldToViewportPoint(position);
            if(v.z<0 || v.x<-.4f || v.x>1.4f || v.y<-.45f || v.y>1.45f)detailed=false;
        }
#endif
        var visual=detailed ? effects.Projectile(art ?? (tower ? effects.TowerSpec(unit.team) : unit.actor!=null ? unit.actor.Loadout.projectile : null),position,
            forward.sqrMagnitude>.0001f ? Quaternion.LookRotation(forward) : unit.transform.rotation,tower) : null;
        LineRenderer line=null;
        if(!visual && !invisible){
            line=spareLines.Count>0 ? spareLines.Pop() : CreateLine("PracticeProjectile",arena.transform);
            line.gameObject.SetActive(true);
            line.forceRenderingOff=Sight!=null && !Sight.Lit(0,position);
            Color color=unit.team==0 ? new Color(.8f,.4f,1) : new Color(1,.35f,.12f);
            line.startColor=line.endColor=color; line.startWidth=tower ? .32f : .16f; line.endWidth=tower ? .12f : .06f; line.positionCount=2; line.useWorldSpace=true;
            line.SetPosition(0,position); line.SetPosition(1,position);
        }
        float travel=Vector3.Distance(position,target.transform.position+Vector3.up*target.aimHeight)/Mathf.Max(.1f,speed);
        projectiles.Add(new Projectile { source=unit,target=target,damage=damage,position=position,expires=Time.time+Mathf.Max(12,travel+8),line=line,effect=visual,round=round,speed=speed,updatedAt=launched,impact=impact,followup=followup,skillRound=skillRound,cast=cast,critical=critical,rollAtImpact=rollAtImpact }); if(!followup) unit.shots++;
    }
    readonly Stack<LineRenderer> spareLines=new Stack<LineRenderer>();
    void Recycle(Projectile shot) {
        shot.recycled=true;
        var line=shot.line;shot.line=null;
        if(!line)return;
        if(spareLines.Count>=32)Retire(line.gameObject);
        else {line.gameObject.SetActive(false);spareLines.Push(line);}
    }
    void Impact(CombatUnit source,CombatUnit target) {
        if(effects!=null) effects.Impact(source.kind==CombatUnit.Kind.Tower ? effects.towerImpact : source.actor!=null ? source.actor.Loadout.impact : null,target);
    }
    readonly List<HeroActor> activeHeroes=new List<HeroActor>(12);
    readonly List<Projectile> activeShots=new List<Projectile>();
    void TickProjectiles()
    {
        activeShots.Clear();
        activeShots.AddRange(projectiles);
        foreach(var shot in activeShots) {
            if(shot.recycled)continue; // earlier impacts may clear other shots
            bool remove=shot.round!=round || shot.source==null || !World.Contains(shot.source) || shot.target==null || !shot.target.Alive || Time.time>=shot.expires;
            if(!remove) {
                Vector3 target=shot.target.transform.position+Vector3.up*shot.target.aimHeight, previous=shot.position;
                float speed=shot.speed;
                float elapsed=shot.updatedAt<0 ? Time.deltaTime : Mathf.Max(0,Time.time-shot.updatedAt);
                if(shot.updatedAt>=0) shot.updatedAt=Time.time;
                shot.position=Vector3.MoveTowards(previous,target,speed*elapsed);
                if(shot.line){
                    if(Sight!=null)shot.line.forceRenderingOff=!Sight.Lit(0,shot.position);
                    shot.line.SetPosition(0,shot.position-((target-previous).normalized*.65f)); shot.line.SetPosition(1,shot.position);
                }
                if(shot.effect!=null) { shot.effect.transform.position=shot.position;if((target-previous).sqrMagnitude>.001f) shot.effect.transform.rotation=Quaternion.LookRotation(target-previous); }
                if((target-shot.position).sqrMagnitude<(shot.updatedAt>=0 ? .000001f : .01f)) {
                    float hp=shot.target.health;
                    bool blocked=(shot.skillRound || shot.rollAtImpact) && (Time.time<shot.source.blindUntil || Time.time<shot.source.disarmUntil);
                    if(shot.rollAtImpact && !blocked && shot.source.actor && shot.source.actor.Progression && CanDamage(shot.source,shot.target))
                        shot.damage=shot.source.actor.Progression.RollCritical(shot.damage,shot.target,out shot.critical);
                    if(!blocked && shot.target.ReceiveDamage(shot.source,shot.damage,0,!shot.skillRound,shot.skillRound,cast:shot.cast,critical:shot.critical)) { HitsDelivered++;
                        if(shot.impact!=null) effects.Impact(shot.impact,shot.target);else Impact(shot.source,shot.target);
                        // Use the primary loss only. Nested passives can also reduce the target's health.
                        float dealt=hp-shot.target.health;
                        var actor=shot.source.actor;
                        if(actor && !shot.skillRound && !shot.followup && actor.Skills)
                            actor.Skills.OnAutoHit(shot.target,dealt);
                        if(actor && actor.Progression) {
                            if(shot.skillRound) actor.Progression.Siphon(shot.target,dealt);
                            else actor.Progression.OnAutoHit(shot.target,dealt);
                        }
                     }
                    if(structures!=null && structures.MatchEnded) { ClearProjectiles(); return; }
                    remove=true;
                }
            }
            if(remove && !shot.recycled) { Recycle(shot);Retire(shot.effect);projectiles.Remove(shot); }
        }
    }
    public void UnitDied(CombatUnit unit,CombatUnit source=null) {
        if(unit.IsProjection) return;
        foreach(var a in Heroes.ToArray()) if(a!=null && a.Skills!=null && a.Unit!=unit && a.Unit.Alive) a.Skills.RosterDeath(unit,source);
        if(unit.actor!=null) unit.actor.OnDeath();
        if(unit.player) { ClearOrders();PlayerDeaths++;Status="已死亡，稍后在己方出生点复活。"; }
        else if(Player!=null && source==Player && unit.team!=Player.team) Kills++;
        World.NotifyDeath(unit,source);
        if(structures!=null) { structures.UnitDied(unit);if(structures.MatchEnded) numbers.Clear(); }
    }
    public void UnitRevived(CombatUnit unit) {
        World.NotifyRevive(unit);
        if(unit.player) { Revivals++;Status="已在己方出生点复活。"; }
    }
    internal void ShowBounty(CombatUnit victim,int gold){
        if(gold<=0 || !Player || !Player.Alive)return;
        if(victim.kind==CombatUnit.Kind.Minion){
            Notify("补刀成功   +"+gold+" 金");bountyUntil=Time.time+.7f;
        }
        numbers.Add(new Number {target=Player,cue=-1,caption=(victim.kind==CombatUnit.Kind.Minion ? "补刀 " : "")+"+"+gold+" 金",
            position=Player.transform.position+Vector3.up*3.85f,expires=Time.time+.8f});
    }
    public void ShowDamage(CombatUnit unit,float amount,CombatUnit source=null,int type=0,bool critical=false) {
        // Keep hero trades and player hits readable. The health bars already show wave attrition.
        if(Compact && source && source!=Player && unit!=Player && !source.actor && !unit.actor && !critical)return;
        int tone=unit==Player ? 1 : source==Player ? (type==1 ? 3 : type==2 ? 4 : 2) : 0;
        // Aggregate only the display. Combat, shields, debuffs and healing
        // have already been resolved independently for each component.
        int lane=0;
        for(int i=numbers.Count-1;i>=0;i--) {
            var n=numbers[i];
            if(n.cue!=0 || n.target!=unit) continue;
            if(n.frame==Time.frameCount && n.tone==tone) { n.critical|=critical;n.amount+=amount;n.hits++;n.caption=null;return; }
            if(n.expires>Time.time+.55f) lane++;
        }
        numbers.Add(new Number {target=unit,frame=Time.frameCount,hits=1,tone=tone,critical=critical,
            position=unit.transform.position+Vector3.up*(2.1f+.5f*(lane%3)),amount=amount,expires=Time.time+.8f});
    }
    internal bool HasDamageTotal(CombatUnit unit,int count,float loss) =>
        numbers.Any(n=>n.cue==0 && n.target==unit && n.hits==count && Mathf.Abs(n.amount-loss)<.1f);
    LineRenderer CreateLine(string label,Transform parent)
    {
        var root=new GameObject(label); root.transform.SetParent(parent,false); var line=root.AddComponent<LineRenderer>();
        line.sharedMaterial=lineMaterial; line.numCapVertices=4; line.shadowCastingMode=ShadowCastingMode.Off; line.receiveShadows=false; return line;
    }
    readonly Vector3[] ringVertices=new Vector3[48];
    static readonly Vector3[] circle=Enumerable.Range(0,48).Select(i=>{
        float angle=i*Mathf.PI*2/48;
        return new Vector3(Mathf.Cos(angle),0,Mathf.Sin(angle));
    }).ToArray();
    public LineRenderer CreateRing(string label,float radius,Transform parent)
    {
        var ring=CreateLine(label,parent); ring.useWorldSpace=false; ring.loop=true; ring.positionCount=48;
        ring.startWidth=ring.endWidth=.07f;
        for(int i=0;i<circle.Length;i++)ringVertices[i]=circle[i]*radius;
        ring.SetPositions(ringVertices);
        return ring;
    }

    GUIStyle numberStyle,healthLabel;
    public void DrawHud()
    {
        if(!RoundActive || selection.MenuOpen) return;
        if(Paused) {
            Color before=GUI.color;
            GUI.color=new Color(.02f,.04f,.065f,.72f);
            GUI.DrawTexture(new Rect(0,0,1280,720),Texture2D.whiteTexture);
            GUI.color=before;
            GUI.Box(new Rect(455,175,370,370),"");
            GUI.Label(new Rect(470,195,340,54),"对局暂停",new GUIStyle(GUI.skin.label) { fontSize=28,alignment=TextAnchor.MiddleCenter });
            var button=new GUIStyle(GUI.skin.button) { fontSize=19 };
            if(GUI.Button(new Rect(500,260,280,50),"继续游戏（Esc）",button)) Pause(false);
            if(GUI.Button(new Rect(500,322,280,50),confirmAction==1 ? "确认结束本局并重开" : "重新开局",button)){
                if(confirmAction==1)ResetRound();else confirmAction=1;
            }
            if(GUI.Button(new Rect(500,384,280,50),confirmAction==2 ? "确认结束本局并选人" : "返回选人",button)){
                if(confirmAction==2)selection.OpenMenu();else confirmAction=2;
            }
            #if !UNITY_WEBGL
            if(GUI.Button(new Rect(500,446,280,50),"退出游戏",button)) Application.Quit();
#endif
            return;
        }
        if(progression && progression.ShopOpen && !structures.MatchEnded){progression.DrawHud();return;}
        if(!Compact && Map!=null) Map.DrawStatus();
        else if(!Compact)DrawLegacyStatus();
        if(Event.current.type==EventType.Repaint) {
        var matrix=GUI.matrix; GUI.matrix=Matrix4x4.identity;
        plateCount=0;
        if(structures==null || !structures.MatchEnded) {
            if(Player)DrawHealth(Player);
            foreach(var unit in World) if(unit!=Player && (structures==null || !selection.rig.Overview || unit.kind==CombatUnit.Kind.Hero)) DrawHealth(unit);
        }
        if(numberStyle==null)numberStyle=new GUIStyle(GUI.skin.label) { fontSize=18,alignment=TextAnchor.MiddleCenter };
        if(!selection.rig.Overview) foreach(var number in numbers) {
            if(Sight!=null && (number.target ? !Seen(0,number.target) : !Sight.Lit(0,number.position)))continue;
            var point=demo.view.WorldToScreenPoint(number.position+Vector3.up*(.8f-(number.expires-Time.time)));
            if(point.z<=0 || point.x< -65 || point.x>Screen.width+65 || point.y< -50 || point.y>Screen.height || UnderPanel(point))continue;
            // Reserve screen space for the nameplate regardless of camera zoom.
            string caption=number.caption ??= number.cue==0 ? (number.critical ? "暴击 -" : "-")+number.amount.ToString("0")+(number.hits>1 ? " ("+number.hits+"段)" : "") :
                number.cue==63050 ? "重伤" : number.cue==63020 ? "法术吸收" :
                number.cue==63006 ? "生命流失" : number.cue==63017 ? "燃烧" : "减速";
            numberStyle.fontSize=number.critical ? 22 : number.tone==0 && number.cue==0 ? 15 : 18;
            var original=numberStyle.normal.textColor;
            var box=DamageBox(point,caption.Length);
            if(box.y<0 || UnderPanel(new Vector3(box.center.x,Screen.height-box.center.y,0)))continue;
            if(plateCount<plates.Length)plates[plateCount++]=box;
            numberStyle.normal.textColor=Color.black;
            GUI.Label(box,caption,numberStyle);
            box.y-=2;
            numberStyle.normal.textColor=number.cue==-1 ? new Color(1,.84f,.24f) : number.critical && number.tone==2 ? new Color(1,.55f,.13f) :
                number.cue==0 ? (number.tone==1 ? new Color(1,.38f,.32f) : number.tone==2 ? new Color(1,.75f,.4f) :
                number.tone==3 ? new Color(.47f,.85f,1) : number.tone==4 ? Color.white : new Color(.82f,.86f,.92f,.77f)) : (number.cue==63050 || number.cue==63017 || number.cue==63006) ? new Color(1,.47f,.35f) : new Color(.45f,.93f,1);
            GUI.Label(box,caption,numberStyle);
            numberStyle.normal.textColor=original;
        }
        DrawOrder();
        if(jungle!=null && !Compact) jungle.DrawMarkers();
        if(Sight!=null && !progression.ShopOpen && !structures.MatchEnded)Legion.EyeLabels();
        GUI.matrix=matrix;
        }
        if(structures!=null) structures.DrawResult();
        if(Compact)Legion.PlayerHud();
        else if(skills!=null && (Map==null || !selection.rig.Overview)) skills.DrawHud();
        if(!Compact && companion!=null && !(Legion?.Enabled ?? false)) companion.DrawHud();
        if(progression!=null && (!Compact || progression.ShopOpen)) progression.DrawHud();
        if(Map!=null && !progression.ShopOpen) Map.Draw();
        if(Sight!=null && !structures.MatchEnded)Legion.EyeHud();
        if(Legion!=null && Legion.Enabled && !progression.ShopOpen && !structures.MatchEnded) Legion.Draw();
    }
    bool UnderPanel(Vector3 point) {
        if(Map==null) return false;
        float scale=Mathf.Min(Screen.width/1280f,Screen.height/720f);
        float x=(point.x-Screen.width*.5f)/scale+640,y=(Screen.height*.5f-point.y)/scale+360;
        if(Compact)return Legion.HudHit(new Vector2(x,y));
        return x<335 && (y<560 || Sight!=null) || x>967 && y<310 || y<115 || x>315 && x<970 && y>560 && !selection.rig.Overview;
    }
    void DrawLegacyStatus() {
        var style=new GUIStyle(GUI.skin.label) { fontSize=18,wordWrap=true };
        bool growth=progression!=null && progression.Enabled;float panel=growth ? 306 : 420,inside=panel-30;
        GUI.Box(new Rect(14,14,panel,190),"");
        GUI.Label(new Rect(28,23,inside,26),(structures==null ? "中路练习区 · " : "三路推塔 · ")+Player.label,style);
        GUI.Label(new Rect(28,51,inside,44),"生命 "+Player.health.ToString("0")+" / "+Player.maxHealth.ToString("0")+"   击倒 "+Kills+"   死亡 "+PlayerDeaths,style);
        GUI.Label(new Rect(28,growth ? 96 : 81,inside,growth ? 35 : 50),Status,style);
        GUI.Label(new Rect(28,133,inside,58),skills!=null ? "S 停止 · B 回泉水 · Tab 战绩\nQ/W/E 技能 · F8 练习英雄" : structures==null ? "S 取消攻击 · B 回出生点 · T 重置练习\n技能尚未接入；练习敌人受击后会反击。" : "S 停止 · B 回泉水 · Tab 战绩\n"+(effects!=null ? "Q 特效展示 · " : "")+"泉水为友军持续回血。",style);
        if(GUI.Button(new Rect(14,250,210,36),structures==null ? "重置练习（T）" : "重新开局（T）")) ResetRound();
        if(structures!=null) structures.DrawSummary();
    }
    // Fixed storage for nearby nameplates. Crowd damage should not obscure names or health.
    readonly Rect[] plates=new Rect[48];
    int plateCount;
    Rect DamageBox(Vector3 point,int glyphs){
        float w=Mathf.Clamp(14*glyphs,40,140);
        var rect=new Rect(point.x-w*.5f,Screen.height-point.y-50,w,26);
        for(int pass=0;pass<5;pass++){
            float y=rect.y;
            for(int i=0;i<plateCount;i++)if(plates[i].Overlaps(rect))
                rect.y=plates[i].y-rect.height-2;
            if(y==rect.y)break;
        }
        if(rect.y<Screen.height-point.y-176)rect.y=-1;
        return rect;
    }
    void DrawHealth(CombatUnit unit)
    {
        if(!unit)return;
        bool fountain=structures!=null && unit.kind==CombatUnit.Kind.Fountain;
        float rise=fountain ? 2.3f : Mathf.Max(unit.markerHeight,Mathf.Max(2.15f,unit.aimHeight+1));
        var point=demo.view.WorldToScreenPoint(unit.transform.position+Vector3.up*rise);
        if(point.z<=0 || point.x<0 || point.x>Screen.width || point.y<0 || point.y>Screen.height || !unit.player && UnderPanel(point))return;
        if(Sight!=null && (!Seen(0,unit) || unit.team!=0 && !Sight.Lit(0,unit.transform.position) && !Sight.Revealed(unit) && unit.kind!=CombatUnit.Kind.Hero)) return;
        if(fountain){
            GUI.Label(new Rect(point.x-80,Screen.height-point.y-20,160,24),unit.label+" · 恢复区",new GUIStyle(GUI.skin.label) { alignment=TextAnchor.MiddleCenter });
            return;
        }
        bool minion=unit.kind==CombatUnit.Kind.Minion;
        if((minion || unit.kind==CombatUnit.Kind.Monster) && !unit.Alive) return;
        float width=minion ? 45 : unit.player ? 112 : 96,height=minion ? 5 : unit.player ? 10 : 7,x=point.x-width*.5f,y=Screen.height-point.y;
        if(plateCount<plates.Length && !minion){
            var plate=new Rect(x-15,y-26,width+30,height+35);
            if(!selection.rig.Overview){
                float originalTop=plate.y;
                for(int k=0;k<2;k++){
                    for(int i=0;i<plateCount;i++)if(plate.Overlaps(plates[i]))
                        plate.y=plates[i].y-plate.height-2;
                }
                if(plate.y<0 || originalTop-plate.y>68 || UnderPanel(new Vector3(point.x,Screen.height-plate.center.y,0)))
                    plate.y=originalTop;
                y=plate.y+26;
            }
            plates[plateCount++]=plate;
        }
        if(healthLabel==null)healthLabel=new GUIStyle(GUI.skin.label) { fontSize=13,alignment=TextAnchor.MiddleCenter };
        var label=healthLabel;
        if(!minion) GUI.Label(new Rect(point.x-73,y-25,146,24),unit.Alive ? unit.label+(structures!=null && structures.IsProtected(unit) ? " · 保护" : "") :
            unit.canRespawn ? "复活 "+Mathf.CeilToInt(unit.respawnAt-Time.time) : "已摧毁",label);
        if(skills!=null && unit.Alive) {
            string control=Time.time<unit.stunUntil ? "眩晕" : Time.time<unit.fearUntil ? "恐惧" : Time.time<unit.rootUntil ? "定身" : Time.time<unit.tauntUntil ? "嘲讽" : Time.time<unit.silenceUntil ? "沉默" : Time.time<unit.slowUntil ? "减速" : "";
            if(control!="") GUI.Label(new Rect(point.x-73,y+(unit.player ? 17 : 9),146,22),control,label);
        }
        Color color=GUI.color; GUI.color=new Color(.12f,.12f,.12f,.9f); GUI.DrawTexture(new Rect(x,y,width,height),Texture2D.whiteTexture);
        if(unit.player || Player.actor && Player.actor.AttackTarget==unit){
            GUI.color=unit.player ? new Color(1,.86f,.43f) : new Color(1,.51f,.23f);
            GUI.DrawTexture(new Rect(x-2,y-2,width+4,height+4),Texture2D.whiteTexture);
            GUI.color=new Color(.02f,.04f,.06f);
            GUI.DrawTexture(new Rect(x,y,width,height),Texture2D.whiteTexture);
        }
        // Cache only the visual hint. C always evaluates the live damage and flight data.
        bool candidate=minion && unit.team==1 && Player.Alive;
        if(candidate && Time.time>=unit.finisherAt){
            unit.finisherAt=Time.time+.065f;
            unit.lastHitReady=InRange(Player,unit) && LastHitMargin(unit)<=0;
        }
        bool finish=candidate && unit.lastHitReady;
        if(unit.actor && unit.Alive && unit.lossUntil>Time.time && unit.recentLoss>unit.health){
            float tail=Mathf.Clamp01((unit.lossUntil-Time.time)/.26f);
            GUI.color=new Color(1,.82f,.47f,.92f*tail);
            GUI.DrawTexture(new Rect(x+width*unit.health/unit.maxHealth,y,
                width*(unit.recentLoss-unit.health)/unit.maxHealth*tail,height),Texture2D.whiteTexture);
        }
        if(unit.player && unit.WindingUp){
            GUI.color=new Color(.04f,.08f,.13f,.95f);
            GUI.DrawTexture(new Rect(x,y+height+3,width,4),Texture2D.whiteTexture);
            GUI.color=new Color(1,.83f,.36f);
            GUI.DrawTexture(new Rect(x,y+height+3,width*Mathf.InverseLerp(windStarted,unit.strikeAt,Time.time),4),Texture2D.whiteTexture);
        }
        GUI.color=finish ? new Color(1,.84f,.25f) : unit.player ? new Color(.29f,1,.61f) : unit.team==2 ? new Color(1,.75f,.2f) : unit.team==0 ? new Color(.25f,.85f,.5f) : new Color(1,.25f,.25f);
        GUI.DrawTexture(new Rect(x,y,width*unit.health/unit.maxHealth,height),Texture2D.whiteTexture);
        if(unit.player && !unit.WindingUp && unit.Alive && Time.time<unit.nextAttackAt && unit.strikeAt<unit.nextAttackAt){
            GUI.color=new Color(.04f,.08f,.13f,.94f);
            GUI.DrawTexture(new Rect(x,y+height+3,width,3),Texture2D.whiteTexture);
            GUI.color=new Color(.28f,.82f,.93f);
            GUI.DrawTexture(new Rect(x,y+height+3,width*Mathf.InverseLerp(unit.strikeAt,unit.nextAttackAt,Time.time),3),Texture2D.whiteTexture);
        }
        if(finish)GUI.DrawTexture(new Rect(x-5,y-2,3,height+4),Texture2D.whiteTexture);
        GUI.color=color;
    }
    void OnDestroy() { EndRound(); if(Map!=null) Map.Dispose(); if(lineMaterial!=null) Destroy(lineMaterial); }
}
