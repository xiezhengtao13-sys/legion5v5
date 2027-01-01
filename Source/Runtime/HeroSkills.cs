using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.AI;

// New local gameplay driven by recovered descriptions and L1 data. No original code.
public sealed partial class HeroSkills : MonoBehaviour
{
    [Serializable] public class Variant {
        public string name,description;
        public int rank,form;
        public float cost,cooldown,reach,base0,base1,scale0,scale1,attack;
    }
    [Serializable] public class Definition {
        public Variant[] variants;
        public float autoKey,bodyRadius;
        public string id,name,description,mode,nativeAnimation,animation;
        public float baseDamage,ad,ap,secondDamage,secondAd,secondAp,cost,cooldown,range,radius,width,angle,control,root;
        public float bounceRange,breakRange,heal,duration,gap,warmup,slow;
        public int count,damageType;
        public int charges;
        public float finalDamage,finalAp,finalControl,resistReduction,attackSlow,debuffDuration,stackBonus,attackBonus,moveBonus,armorBonus,resistBonus,knockback;
        public DemoEffects.Spec releaseFx,projectileFx,impactFx,areaFx;
        public Texture2D icon,passiveIcon;
        public bool restored;
        public string passiveName,passiveText;
        public int[] thresholds;
        public int resource,required,secondKind,finalKind;
        public float finalAd,healthCost,goldCost,silence,blind,armorShred,magicShred,attackHaste,shield,life,bonusRange,fear,stealth,hpRatio,mitigation,repeatWindow;
        [NonSerialized] internal int castId;
        [NonSerialized] public float passiveVamp,paid,playRate,bounceIncrease,recoveryAp,startTime;
        [NonSerialized] public int phase;
        public Definition Copy() { return (Definition)MemberwiseClone(); }
    }
    public CombatDemo combat;
    public HeroActor Actor { get; private set; }
    public void Bind(HeroActor actor) { End();Actor=actor;combat=actor.Combat;Begin(); }
    public float Mana { get; private set; }
    public string Message { get; private set; }
    public bool Busy { get; private set; }
    public bool Channeling { get; private set; }
    public bool Dashing { get; private set; }
    public bool Spinning { get; private set; }
    public int Casts { get; private set; }
    public int DamageEvents { get; private set; }
    public int SpinTicks { get; private set; }
    public int MovingShots { get; private set; }
    public Vector3 LastProjectileArrival { get; private set; }
    public int ArmedSlot { get; private set; } = -1;
    public List<CombatUnit> Decoys=new List<CombatUnit>();
    public bool PracticeTargets { get { return combat.Enemies.Count>0; } }
    readonly float[] ready=new float[3];
    readonly List<GameObject> owned=new List<GameObject>();
    readonly Dictionary<Renderer,bool> hidden=new Dictionary<Renderer,bool>();
    float baseSpeed,baseInterval,moveBuff,attackBuff,buffUntil,armorBuff,armorUntil,lifesteal,lifestealUntil;
    float CurrentSpeed { get { return Actor.Progression!=null ? Actor.BaseSpeed : baseSpeed; } }
    float CurrentInterval { get { return Actor.Progression!=null ? Actor.BaseInterval : baseInterval; } }
    public void ApplyStats(float oldMana,bool levelGain) {
        Mana=player.Alive ? (levelGain ? Mathf.Min(Actor.MaxMana,Mana+Mathf.Max(0,Actor.MaxMana-oldMana)) : Mana/Mathf.Max(1,oldMana)*Actor.MaxMana) : 0;
        ApplyCombatStats();
    }
    void ApplyCombatStats() {
        Actor.Agent.speed=CurrentSpeed*(1+(Time.time<buffUntil ? moveBuff : 0))*player.MoveMultiplier;
        player.interval=CurrentInterval/(1+(Time.time<buffUntil ? attackBuff : 0)+RelayStacks*.1f);
        if(relayFx && RelayStacks==0) Retire(relayFx);
        player.armor=Actor.BaseArmor+(Time.time<armorUntil ? armorBuff : 0);UpdateAdditional();if(Restored) UpdateRoster();
    }
    bool empowered;
    int epoch,movement;
    MapLoadoutSelection.Loadout loadout { get { return Actor!=null ? Actor.Loadout : null; } }
    CombatUnit player { get { return Actor!=null ? Actor.Unit : null; } }
    string hero { get { return loadout.heroId; } }
    bool Active { get { return Actor!=null && Actor.Active && player.Alive; } }
    public float Remaining(int slot) {
        if(loadout==null)return 0;
        RefreshCharge(slot);
        float until=ready[slot];
        if(loadout.skills[slot].charges>0 && stock[slot].count<=0)until=Mathf.Max(until,stock[slot].next);
        return Mathf.Max(0,until-Time.time);
    }
    internal bool LevelLocked(Definition s)=>Actor.Progression && Actor.Progression.Level<s.required;
    public IEnumerable<CombatUnit> Targets() { return combat.World.Units; }
    bool Enemy(CombatUnit u,bool allowInvisible=false) {
        return u!=null && u.Alive && u.team!=player.team && (u.kind==CombatUnit.Kind.Hero || u.kind==CombatUnit.Kind.Minion || u.kind==CombatUnit.Kind.Monster) &&
            (allowInvisible || !u.Invisible || combat.Sight!=null && combat.Seen(player.team,u)) && combat.CanDamage(player,u);
    }
    public void Begin() {
        End();ResetRoster(true);arts=combat.GetComponent<BattleArts>();calibration=combat.effects ? combat.effects.GetComponent<BattleCalibration>() : null;
        player.attackKey=Restored ? loadout.skills[0].autoKey : 0;
        if(Restored && loadout.skills[0].bodyRadius>0) player.targetCollider.radius=loadout.skills[0].bodyRadius;
        baseSpeed=Actor.Agent.speed;baseInterval=player.interval;Mana=Actor.MaxMana;
        player.armor=Actor.BaseArmor;player.magicResist=Actor.BaseMagicResist;Casts=DamageEvents=SpinTicks=MovingShots=0;
        // The first ten loadouts predate the rank table's required field.
        // Preserve explicit level-zero form switches such as 48604.
        if(Actor.Progression && !Restored && loadout.skills.Length==3 && loadout.skills[2].required==0)
            loadout.skills[2].required=4;
        InitializeCharges();
        Message="鼠标指定目标或方向。";
    }
    public void End() {
        pulses.Clear();relayEnd=0;relayFx=null;epoch++;movement++;StopAllCoroutines();MovingShots=0;Busy=Channeling=Dashing=Spinning=false;
        CleanupWorld();if(combat) foreach(var fake in Decoys) if(fake) combat.World.Remove(fake);
        foreach(var root in owned) Retire(root);owned.Clear();Decoys.Clear();RestoreVisibility();
        if(baseSpeed>0 && Actor!=null && Actor.Agent!=null) Actor.Agent.speed=CurrentSpeed;
        if(player!=null) { if(baseInterval>0) player.interval=CurrentInterval;player.ResetControl(); }
        ArmedSlot=-1;Array.Clear(ready,0,ready.Length);moveBuff=attackBuff=armorBuff=lifesteal=0;buffUntil=armorUntil=lifestealUntil=0;empowered=false;
        ResetAdditional();ResetRoster(false);
    }
    public void OnMove() { movement++;if(Channeling || Busy && !Dashing && !Spinning) { Message="移动中断施法。";player.motionUntil=0; } }
    public void OnDeath() { DeathBurst();End();Mana=0; }
    public void OnRevive() { Mana=Actor.MaxMana;player.armor=Actor.BaseArmor;player.magicResist=Actor.BaseMagicResist;InitializeCharges(); }
    public void Refill(float amount) { Mana=Mathf.Min(Actor.MaxMana,Mana+amount); }
    public bool MovementAllowed { get { return !LockMove && !Dashing && !player.MovementLocked; } }
    public bool AutoAllowed { get { return !Busy && !Channeling && !Spinning && !WindActive && !player.AttackLocked && (!player.Invisible || Restored); } }
    void Update() {
        if(!Active) { if(Busy || Channeling || Spinning || Dashing) End();return; }
        Refill(Actor.ManaRegen*Time.deltaTime);
        ApplyCombatStats();
    }
    public float AdjustDamage(CombatUnit target,float raw,int type) { return combat.ResolveDamage(player,target,raw,type); }
    public float AutoDamage() {float result=PreviewAuto();empowered=false;return result;}
    internal float PreviewAuto() { float value=player.damage*(empowered ? 2 : 1);if(Restored && (hero=="430" && empoweredAuto && Time.time<stanceUntil || hero=="510" && autos%3==2)) value*=hero=="430" ? BurstDamage : .6f;return value; }
    public void OnAutoHit(CombatUnit target,float received) {
        if(calibration && target && target.Alive) ApplyCorrosion(target);
        if(Restored) RosterAuto(target,received);
        if(hero=="203") Mark(target);
        if(hero=="208") for(int i=0;i<3;i++) ready[i]-=.5f;
        if(hero=="420") ready[1]-=1;
        if(Time.time<lifestealUntil) player.health=Mathf.Min(player.maxHealth,player.health+received*lifesteal);
    }
    void Mark(CombatUnit target) { target.adolfMarks=Mathf.Min(5,target.adolfMarks+1);target.markUntil=Time.time+5; }
    void Buff(float speed,float attack,float duration) { moveBuff=speed;attackBuff=attack;buffUntil=Time.time+duration; }
    // A ready ability may still require a valid target or ground point.
    public string BlockReason(int slot) {
        if(!Active)return "阵亡";
        var s=CurrentSkill(slot);
        if(LevelLocked(s))return s.required+"级解锁";
        if(combat.ShoppingTime)return "备战中";
        if(Dashing || Busy || Spinning || Channeling)return "施法中";
        if(player.AttackLocked || Time.time<player.tauntUntil)return "受控";
        if(Time.time<player.silenceUntil)return "沉默";
        if(Restored && Has("50404"))return "真身中";
        if(s.restored && slot==1 && (hero=="437" || hero=="469") && Has(s.id))return "";
        var cost=s.restored && IsRepeat(slot) ? RepeatCost(s.id) : s.cost;
        return Mana+.001f<cost ? "资源不足" : "";
    }
    public bool CastFromCursor(int slot) {
        Vector3 point;if(!combat.selection.rig.ProjectGround(Input.mousePosition,combat.demo.spawn.y,out point)) return false;
        return Actor.Cast(slot,point,combat.Pick(Input.mousePosition));
    }
    public void Arm(int slot) { if(!Active || slot<0 || slot>=loadout.skills.Length) return;ArmedSlot=slot;Message="左键目标/地面施放 "+CurrentSkill(slot).name+"；右键取消。"; }
    public void CancelAim() { ArmedSlot=-1; }
    public bool PointerOverHud(Vector2 screen) {
        float scale=Mathf.Min(Screen.width/1280f,Screen.height/720f);
        Vector2 gui=(new Vector2(screen.x,Screen.height-screen.y)-new Vector2((Screen.width-1280*scale)*.5f,(Screen.height-720*scale)*.5f))/scale;
        if(combat.Compact)return combat.Legion.HudHit(gui);
        if(combat.Sight!=null && (new Rect(14,14,300,692).Contains(gui) || new Rect(990,290,275,96).Contains(gui)))return true;
        return new Rect(287,567,658,139).Contains(gui) || new Rect(990,14,275,130).Contains(gui) || new Rect(14,250,215,40).Contains(gui) || combat.progression!=null && combat.progression.PointerOverHud(gui);
    }
    internal static bool RequiresUnit(Definition s)=>s.mode=="target" || s.mode=="strike" || s.mode=="bounce" || s.mode=="drain" || s.mode=="chain" || s.mode=="thunder" || s.mode=="wind";
    public bool TryAim(int slot,Vector3 aim,CombatUnit selected,out Vector3 direction,out Vector3 destination,out CombatUnit target,out string reason) {
        direction=Vector3.forward;destination=Vector3.zero;target=null;reason="";
        if(!Active || slot<0 || slot>=loadout.skills.Length) { reason="当前没有可施放的技能。";return false; }
        var s=CurrentSkill(slot);var origin=player.transform.position;aim.y=origin.y;destination=origin;
        bool targeted=RequiresUnit(s);
        target=selected;
        if(targeted) {
            if(target && !combat.Seen(player.team,target)) {reason="目标已脱离视野。";return false;}
            if(target!=null && (!Enemy(target) || s.mode=="wind" && target.kind!=CombatUnit.Kind.Hero)) { reason=s.mode=="wind" ? "请指定敌方英雄。" : "请指定敌方英雄、小兵或野怪。";return false; }
            if(target==null){
                float best=float.PositiveInfinity;
                foreach(var candidate in combat.World){
                    if(candidate.team==player.team || !candidate.Alive || s.mode=="wind" && candidate.kind!=CombatUnit.Kind.Hero)continue;
                    float distance=FlatDistance(aim,candidate.transform.position);
                    if(distance>=best || distance>1.5f+candidate.HitRadius || !combat.Seen(player.team,candidate) || !Enemy(candidate))continue;
                    target=candidate;best=distance;
                }
            }
            if(target==null) { reason="请将鼠标指向敌方英雄、小兵或野怪。";return false; }
            if(FlatDistance(origin,target.transform.position)>s.range+target.HitRadius) { reason="目标不在技能射程内。";return false; }
            aim=target.transform.position;
        }
        direction=Flat(aim-origin);direction=direction.sqrMagnitude>.001f ? direction.normalized : player.transform.forward;
        bool dash=s.mode=="dash" || s.mode=="cloud" || s.mode=="taunt" || s.mode=="roll" || s.mode=="charge";
        bool blink=s.mode=="leap" || s.mode=="strike" || s.mode=="doom" || s.mode=="blinkbolt";
        if(s.mode=="zone" || s.mode=="trap") destination=origin+direction*Mathf.Min(s.range,FlatDistance(origin,aim));
        if((dash || blink) && player.MovementLocked) { reason="受控制，当前不能位移。";return false; }
        if(dash || blink || s.mode=="judgment" || s.mode=="field" || s.mode=="sword") {
            Vector3 requested=origin+direction*Mathf.Min(s.range,FlatDistance(origin,aim));NavMeshHit hit;
            if(dash && NavMesh.Raycast(origin,requested,out hit,NavMesh.AllAreas)) requested=Vector3.MoveTowards(hit.position,origin,.3f);
            if(!NavMesh.SamplePosition(requested,out hit,.7f,NavMesh.AllAreas)) { reason="落点不可通行。";return false; }
            destination=hit.position;
            if(dash && NavMesh.Raycast(origin,destination,out hit,NavMesh.AllAreas)) { reason="冲刺路线受阻。";return false; }
        }
        return true;
    }
    public bool Cast(int slot,Vector3 aim,CombatUnit selected=null) {
        if(!Active || slot<0 || slot>=loadout.skills.Length) return false;
        if(combat.ShoppingTime){Message="备战中";return false;}
        var s=CurrentSkill(slot).Copy();
        if(s.restored && IsRepeat(slot) && !RepeatExists(s.id)) { Message="目标已消失";return false; }
        if(Restored && Has("50404")) { Message="真身期间无法施法";return false; }
        if(Dashing || Busy || Spinning || Channeling || player.AttackLocked || Time.time<player.silenceUntil || Time.time<player.tauntUntil) { Message="当前状态无法施法。";return false; }
        if(s.restored && slot==1 && (hero=="437" || hero=="469") && Has(s.id)) { ends[s.id]=0;ready[slot]=Time.time+s.cooldown*Actor.CooldownMultiplier;Message="已关闭 "+s.name;ArmedSlot=-1;return true; }
        if(Remaining(slot)>0) { Message=s.name+"冷却中。";return false; }
        if(LevelLocked(s)) { Message=s.required+" 级解锁";return false; }
        if(s.restored && IsRepeat(slot)) s.cost=RepeatCost(s.id);
        if(Mana+.001f<s.cost) { Message=ResourceLabel+"不足。";return false; }
        Vector3 direction,destination;CombatUnit target;string reason;
        if(!TryAim(slot,aim,selected,out direction,out destination,out target,out reason)) { Message=reason;return false; }
        if(!ConsumeSkill(slot,s)){Message="充能中";return false;}
        ArmedSlot=-1;var origin=player.transform.position;
        if(s.id=="41904") bearFocus=Actor.AttackTarget;
        Actor.Stop();movement++;int token=epoch,moveToken=movement;
        combat.Sight?.Expose(player);
        Mana=Mathf.Max(0,Mana-s.cost);if(Actor.Progression) Actor.Progression.SkillUsed(s.id);Casts++;Message=s.name;
        if(s.restored) { RosterCast(slot,s);Tune(s); }
        player.transform.rotation=Quaternion.LookRotation(direction);Actor.Agent.updateRotation=false;
        s.castId=CombatUnit.NewCast();s.startTime=Time.time;
        player.Pose(s.animation,false,true);
        var casting=player.animationPlayer[PoseAlias(s.animation)];
        casting.speed=s.playRate>0 ? s.playRate : 1;
        player.motionUntil=Time.time+Mathf.Min(.8f,casting.length/casting.speed);
        if(s.restored && arts) ReleaseArt(s,origin,destination,direction);
        else if(s.mode!="field" && s.mode!="bind") EmitOn(s.releaseFx,player,s.warmup>0 ? s.warmup : -1);
        if(hero=="305") foreach(var u in Targets().Where(u=>Enemy(u) && u.kind==CombatUnit.Kind.Hero && FlatDistance(origin,u.transform.position)<=6).ToArray()) Damage(u,u.health*.05f,1,s,false);
        StartCoroutine(Execute(s,target,origin,direction,destination,token,moveToken));return true;
    }
    bool Valid(int token) { return token==epoch && Active; }
    IEnumerator Execute(Definition s,CombatUnit target,Vector3 origin,Vector3 direction,Vector3 destination,int token,int moveToken) {
        if(s.warmup>0) {
            Busy=true;player.motionUntil=Time.time+s.warmup;float end=Time.time+s.warmup;
            if(s.id=="43004" && calibration && calibration.nativeMode) player.motionUntil=Time.time+player.animationPlayer.GetClip("skill_e").length;
            while(Time.time<end && Valid(token) && movement==moveToken && !player.AttackLocked) yield return null;
            Busy=false;
            if(!Valid(token) || movement!=moveToken || player.AttackLocked) {
                if(Valid(token) && arts && s.phase==1 && !RepeatExists(s.id)) RestoreCooldown(Array.FindIndex(loadout.skills,d=>d.id==s.id));
                yield break;
            }
        }
        if(s.restored) { yield return ExecuteRoster(s,target,origin,direction,destination,token,moveToken);yield break; }
        switch(s.mode) {
        case "bounce":case "chain":
            var visited=new HashSet<CombatUnit>();var current=target;Vector3 previous=player.ShotOrigin;
            for(int n=0;n<s.count && current!=null && Valid(token);n++) {
                yield return Travel(s,previous,current,.18f,token);
                if(!Valid(token) || !Enemy(current)) yield break;
                if(Enemy(current) && !current.AbsorbSpell(player,s.castId)) { Damage(current,Amount(s),s.damageType,s);if(s.mode=="bounce") current.silenceUntil=Time.time+s.control; }
                visited.Add(current);previous=current.transform.position+Vector3.up*current.aimHeight;
                current=Targets().Where(u=>Enemy(u) && !visited.Contains(u) && FlatDistance(previous,u.transform.position)<=s.bounceRange)
                    .OrderBy(u=>FlatDistance(previous,u.transform.position)).FirstOrDefault();
            } break;
        case "drain":
            Channeling=true;player.motionUntil=Time.time+s.duration;var aura=EmitOn(s.areaFx,player,s.duration,true);Track(aura);
            for(int i=0;i<6 && Valid(token) && movement==moveToken && Enemy(target) && FlatDistance(player.transform.position,target.transform.position)<=s.breakRange && !player.AttackLocked;i++) {
                float end=Time.time+1;while(Time.time<end && Valid(token) && movement==moveToken && Enemy(target) && FlatDistance(player.transform.position,target.transform.position)<=s.breakRange && !player.AttackLocked) yield return null;
                if(!Valid(token) || movement!=moveToken || !Enemy(target) || FlatDistance(player.transform.position,target.transform.position)>s.breakRange || player.AttackLocked) break;
                float received=Damage(target,Amount(s),1,s);player.health=Mathf.Min(player.maxHealth,player.health+received*s.heal);
            }
            Retire(aura);Channeling=false;player.motionUntil=0;break;
        case "doom":
            Actor.Agent.Warp(destination);Emit(s.impactFx,destination,player.transform.rotation);
            Track(EmitOn(s.areaFx,player,s.duration));
            foreach(var u in Area(destination,s.radius)) { if(u.AbsorbSpell(player,s.castId)) continue;u.fearUntil=Time.time+s.control;u.controlSource=player; }
            for(int i=0;i<5 && Valid(token);i++) { foreach(var u in Area(player.transform.position,s.radius)) Damage(u,Amount(s),1,s,false);yield return new WaitForSeconds(1); }break;
        case "axe":
            Track(Emit(s.areaFx,origin,Quaternion.LookRotation(direction),null,s.duration));
            StartCoroutine(Linear(s,origin,direction,1,token));
            float pathEnd=Time.time+s.duration;
            while(Time.time<pathEnd && Valid(token)) {
                if(InLine(player.transform.position,origin,direction,s.range,s.width)) Buff(.25f,0,.15f);
                foreach(var u in Line(origin,direction,s.range,s.width)) if(!u.AbsorbSpell(player,s.castId)) u.Slow(s.slow,.2f);
                yield return null;
            }break;
        case "cleave":
            foreach(var u in Cone(origin,direction,s.range,s.angle)) { if(u.AbsorbSpell(player,s.castId)) continue;Damage(u,Amount(s),0,s);u.stunUntil=Time.time+s.control; }
            lifesteal=.2f;lifestealUntil=Time.time+s.duration;break;
        case "double":
            foreach(var u in Line(origin,direction,s.range,s.width)) Damage(u,Amount(s)*(1+u.adolfMarks*.15f),0,s);
            yield return new WaitForSeconds(s.gap);if(!Valid(token)) yield break;
            EmitOn(s.impactFx,player);Emit(s.areaFx,origin,Quaternion.LookRotation(direction));
            foreach(var u in Line(origin,direction,s.range,s.width)) Damage(u,s.secondDamage+s.secondAd*player.damage+s.secondAp*Actor.SpellPower,0,s, false,1+u.adolfMarks*.15f);break;
        case "cloud":case "taunt":case "roll":
            Dashing=Busy=true;float started=Time.time;float travel=.25f;player.motionUntil=Time.time+travel;
            while(Valid(token) && Time.time-started<travel) { Actor.Agent.Warp(Vector3.Lerp(origin,destination,(Time.time-started)/travel));yield return null; }
            if(!Valid(token)) yield break;
            Actor.Agent.Warp(destination);Dashing=Busy=false;
            foreach(var u in Area(destination,s.radius)) {
                if(u.AbsorbSpell(player,s.castId)) continue;
                if(s.baseDamage>0) Damage(u,Amount(s),0,s);
                if(s.mode=="cloud") u.ReduceArmor(.15f,s.duration);
                if(s.mode=="taunt") { u.tauntUntil=Time.time+s.control;u.controlSource=player; }
                if(s.mode=="roll") { u.Slow(.2f,2);u.attackSlow=.2f;u.attackSlowUntil=Time.time+2; }
            }
            EmitOn(s.areaFx,player,s.duration);
            if(s.mode=="cloud") { Buff(0,.3f,4);empowered=true; }
            if(s.mode=="taunt") { armorBuff=20;armorUntil=Time.time+s.duration; }
            if(s.mode=="roll") Buff(.2f,.35f,s.duration);break;
        case "decoy":
            var fake=new GameObject("金蝉脱壳分身");Track(fake);var model=Instantiate(loadout.prefab,fake.transform,false);
            var decoy=fake.AddComponent<CombatUnit>();decoy.Initialize(combat,false,player.team,"悟空分身",model,origin,player.maxHealth,0,0,10);
            decoy.IsProjection=true;decoy.canRespawn=false;Decoys.Add(decoy);decoy.transform.rotation=player.transform.rotation;
            player.invisibleUntil=Time.time+s.duration;
            if(combat.Sight==null)foreach(var r in player.visual.GetComponentsInChildren<Renderer>(true)) { hidden[r]=r.enabled;r.enabled=false; }
            Emit(s.areaFx,origin,player.transform.rotation);yield return new WaitForSeconds(s.duration);
            if(Valid(token)) foreach(var u in Area(origin,s.radius)) Damage(u,Amount(s),1,s);
            RestoreVisibility();combat.World.Remove(decoy);Decoys.Remove(decoy);Retire(fake);break;
        case "spin":
            Spinning=true;Buff(.05f,0,s.duration);player.motionUntil=Time.time+s.duration;player.Pose(s.animation,true,true);
            var spin=EmitOn(s.areaFx,player,s.duration,true);Track(spin);var knocked=new HashSet<CombatUnit>();
            for(int n=0;n<8 && Valid(token);n++) {
                SpinTicks++;foreach(var u in Area(player.transform.position,s.radius)) { if(u.AbsorbSpell(player,s.castId)) continue;Damage(u,Amount(s),0,s);if(knocked.Add(u)) u.stunUntil=Time.time+s.control; }
                yield return new WaitForSeconds(.5f);
            }
            Spinning=false;Retire(spin);player.motionUntil=0;break;
        case "blinkbolt":
            Actor.Agent.Warp(destination);Emit(s.areaFx,destination,player.transform.rotation);Buff(.25f,.25f,3);
            var victim=Targets().Where(u=>Enemy(u) && FlatDistance(destination,u.transform.position)<=6).OrderBy(u=>FlatDistance(destination,u.transform.position)).FirstOrDefault();
            if(victim!=null) {
                yield return Travel(s,player.ShotOrigin,victim,Mathf.Max(.01f,FlatDistance(destination,victim.transform.position)/19f),token);
                if(Valid(token) && Enemy(victim)) {
                    float raw=80*(Actor.Progression ? Actor.Progression.Rank(0) : 1)+.75f*Actor.SpellPower;
                    if(Damage(victim,raw,1,s,false)>0) {
                        RelayContact(victim);
                        EmitImpact(arts ? arts.Lookup("208_3_5") ?? s.impactFx : s.impactFx,victim);
                    }
                }
            }break;
        case "bolt":case "cannon":case "triple":
            for(int i=0;i<(s.mode=="triple" ? 3 : 1) && Valid(token);i++) {
                StartCoroutine(Linear(s,origin,direction,1,token));
                if(s.mode=="triple") yield return new WaitForSeconds(s.gap);
            }break;
        case "blades":foreach(var u in Area(origin,s.radius)) { if(u.AbsorbSpell(player,s.castId)) continue;Damage(u,Amount(s),0,s);u.ReduceArmor(.1f,1); }break;
        case "judgment":
            Emit(s.impactFx,destination,player.transform.rotation);
            foreach(var u in Area(destination,s.radius)) { if(u.AbsorbSpell(player,s.castId)) continue;Damage(u,Amount(s),2,s,false);u.silenceUntil=Time.time+s.control; }break;
        case "thunder":if(Enemy(target) && !target.AbsorbSpell(player,s.castId)) { Damage(target,Amount(s),1,s);target.stunUntil=Time.time+s.control; }break;
        case "global":foreach(var u in Targets().Where(u=>Enemy(u) && u.kind==CombatUnit.Kind.Hero).ToArray()) { Damage(u,Amount(s),1,s);EmitOn(s.areaFx,u); }break;
        case "net":foreach(var u in Cone(origin,direction,s.range,s.angle)) {
            if(u.AbsorbSpell(player,s.castId)) continue;
            Damage(u,Amount(s),1,s);u.stunUntil=Time.time+s.control;u.rootUntil=Time.time+s.control+s.root;EmitOn(s.areaFx,u,s.control+s.root);
        }break;
        default:yield return ExecuteAdditional(s,target,origin,direction,destination,token);break;
        }
    }
    IEnumerator Travel(Definition s,Vector3 from,CombatUnit target,float duration,int token) {
        Vector3 to=target.transform.position+Vector3.up*target.aimHeight;
        var delta=to-from;var rotation=delta.sqrMagnitude>.001f ? Quaternion.LookRotation(delta) : player.transform.rotation;
        var root=combat.effects.Projectile(s.projectileFx,from,rotation,false);Track(root);MovingShots++;
        float start=Time.time;while(Valid(token) && Enemy(target) && Time.time-start<duration) {
            to=target.transform.position+Vector3.up*target.aimHeight;
            if(root!=null) { root.transform.position=Vector3.Lerp(from,to,(Time.time-start)/duration);var forward=to-root.transform.position;if(forward.sqrMagnitude>.001f) root.transform.rotation=Quaternion.LookRotation(forward); }
            yield return null;
        }
        if(Valid(token) && Enemy(target)) { LastProjectileArrival=target.transform.position+Vector3.up*target.aimHeight;if(root!=null) root.transform.position=LastProjectileArrival; }
        MovingShots--;Retire(root);
    }
    IEnumerator Linear(Definition s,Vector3 from,Vector3 direction,float multiplier,int token) {
        Vector3 previous=from;var root=combat.effects.Projectile(s.projectileFx,from+Vector3.up,Quaternion.LookRotation(direction),false);Track(root);MovingShots++;
        var hit=new HashSet<CombatUnit>();float travelled=0;
        float velocity=s.id=="20803" ? 32 : s.id=="20804" ? 19 : 22;
        while(Valid(token) && travelled<s.range) {
            float step=Mathf.Min(s.range-travelled,velocity*Time.deltaTime);Vector3 next=previous+direction*step;
            foreach(var u in Targets().Where(u=>Enemy(u) && !hit.Contains(u) && InLine(u.transform.position,previous,direction,step,s.width,u.HitRadius)).OrderBy(u=>FlatDistance(previous,u.transform.position)).ToArray()) {
                if(u.AbsorbSpell(player,s.castId)) {
                    hit.Add(u);
                    if(s.mode=="bind" || s.mode=="bolt" && hit.Count>=2) {travelled=s.range;break;}
                    continue;
                }
                float bonus=s.mode=="pierce" ? 1+(Time.time<u.arrowStackUntil ? u.arrowStacks : 0)*s.stackBonus : 1;
                if(s.id=="20803" || s.id=="20804") RelayShot(s,u,hit.Count);
                else Damage(u,Amount(s)*multiplier*bonus,s.damageType,s);
                hit.Add(u);
                if(s.mode=="pierce") { u.arrowStacks=Mathf.Min(3,(Time.time<u.arrowStackUntil ? u.arrowStacks : 0)+1);u.arrowStackUntil=Time.time+s.debuffDuration;u.Slow(s.slow,s.debuffDuration); }
                if(s.mode=="bind") { u.rootUntil=Time.time+s.root;EmitOn(s.impactFx,u,s.root,true);travelled=s.range;break; }
                if(s.mode=="bolt" && s.id!="20803") u.Slow(.3f,2);
                if(s.mode=="triple") u.ReduceArmor(.03f,3);
                if(s.mode=="axe") u.Slow(.2f,5);
                if(s.mode=="cannon" && s.id!="20804") multiplier=Mathf.Max(.3f,multiplier*.9f);
                if(s.mode=="bolt" && hit.Count>=2) { travelled=s.range;break; }
            }
            travelled+=step;previous=next;if(root!=null) root.transform.position=next+Vector3.up;yield return null;
        }
        MovingShots--;Retire(root);
    }
    float Amount(Definition s) { return s.baseDamage+s.ad*player.damage+s.ap*Actor.SpellPower; }
    float Damage(CombatUnit u,float raw,int type,Definition s,bool show=true,float multiplier=1) {
        if(!Enemy(u)) return 0;float before=u.health;
        if(type==1 && Actor.Progression && s!=null && ImpactRules.SpellCrit(s.id)) raw=Actor.Progression.RollCritical(raw,u);
        if(!u.ReceiveDamage(player,raw*multiplier,type,skill:true,skillId:s.id,cast:s.castId)) return 0;
        if(Actor.Progression!=null) Actor.Progression.OnSpellHit(before-u.health,s.radius>0 || s.width>0);
        DamageEvents++;if(hero=="203") Mark(u);if(show) EmitImpact(s.impactFx,u);return before-u.health;
    }
    IEnumerable<CombatUnit> Area(Vector3 center,float radius) { return Targets().Where(u=>Enemy(u) && FlatDistance(center,u.transform.position)<=radius+u.HitRadius).ToArray(); }
    IEnumerable<CombatUnit> Line(Vector3 origin,Vector3 direction,float range,float width) { return Targets().Where(u=>Enemy(u) && InLine(u.transform.position,origin,direction,range,width,u.HitRadius)).ToArray(); }
    IEnumerable<CombatUnit> Cone(Vector3 origin,Vector3 direction,float range,float angle) { return Area(origin,range).Where(u=>Vector3.Angle(direction,Flat(u.transform.position-origin))<=angle*.5f).ToArray(); }
    public static bool InLine(Vector3 p,Vector3 origin,Vector3 direction,float range,float width,float radius=0) {
        var delta=Flat(p-origin);float along=Mathf.Clamp(Vector3.Dot(delta,direction),0,range);
        float extent=width*.5f+radius;return (delta-direction*along).sqrMagnitude<=extent*extent;
    }
    static Vector3 Flat(Vector3 v) { v.y=0;return v; }
    static float FlatDistance(Vector3 a,Vector3 b) { return Flat(a-b).magnitude; }
    GameObject EmitOn(DemoEffects.Spec spec,CombatUnit unit,float duration=-1,bool sustain=false) {
        var root=combat.effects.OnUnit(spec,unit,duration,sustain);SpinVisuals(root,spec);Track(root);return root;
    }
    GameObject Emit(DemoEffects.Spec spec,Vector3 position,Quaternion rotation,Transform anchor=null,float duration=-1,bool sustain=false) {
        var root=combat.effects.Play(spec,position,rotation,anchor,duration,sustain);SpinVisuals(root,spec);Track(root);return root;
    }
    void EmitImpact(DemoEffects.Spec spec,CombatUnit unit) {
        if(unit!=null && !unit.Alive) Emit(spec,unit.transform.position,unit.transform.rotation);else EmitOn(spec,unit);
    }
    void Track(GameObject root) { if(root!=null) owned.Add(root);owned.RemoveAll(r=>r==null); }
    static void Retire(GameObject root) { if(root!=null) { root.SetActive(false);Destroy(root); } }
    void RestoreVisibility() { foreach(var pair in hidden) if(pair.Key!=null) pair.Key.enabled=pair.Value;hidden.Clear();if(player!=null) player.invisibleUntil=0; }
    public void TogglePractice() {
        if(!Active) return;
        if(PracticeTargets) { foreach(var u in combat.Enemies) { Retire(u.ring!=null ? u.ring.gameObject : null);Retire(u.gameObject); }combat.Enemies.Clear();Message="练习英雄已移除。";return; }
        Vector3 forward=player.transform.forward;
        for(int i=0;i<3;i++) {
            Vector3 requested=player.transform.position+forward*(3+i*1.5f)+player.transform.right*(i-1)*1.2f;NavMeshHit hit;
            if(!NavMesh.SamplePosition(requested,out hit,1.5f,NavMesh.AllAreas)) continue;
            var unit=combat.AddPracticeHero(loadout.prefab,hit.position,"练习英雄 "+(i+1));
            unit.maxHealth=unit.health=1500;unit.armor=30;unit.magicResist=30;unit.retaliates=true;
        }
        Message="练习英雄受击后会反击；F8 移除。";
    }
    public void DrawHud() {
        if(!combat.RoundActive || combat.selection.MenuOpen) return;
        var label=new GUIStyle(GUI.skin.label) { fontSize=16,wordWrap=true };
        GUI.Box(new Rect(335,567,610,139),"");
        GUI.Label(new Rect(350,575,580,25),(ResourceLabel=="" ? "" : ResourceLabel+" "+Mana.ToString("0")+" / "+Actor.MaxMana.ToString("0"))+"    "+Message,label);
        if(Restored) {
            var skill=loadout.skills[0];
            GUI.Box(new Rect(287,606,48,60),"");
            GUI.DrawTexture(new Rect(294,611,34,34),skill.passiveIcon);
            GUI.Label(new Rect(288,645,46,21),PassiveStatus,new GUIStyle(GUI.skin.label){fontSize=12,alignment=TextAnchor.MiddleCenter});
            GUI.Label(new Rect(287,606,48,60),new GUIContent("",skill.passiveName+" · "+skill.passiveText));
        }
        for(int i=0;i<loadout.skills.Length;i++) {
            var s=CurrentSkill(i);float left=Remaining(i);bool before=GUI.enabled;
            bool toggle=s.restored && i==1 && (hero=="437" || hero=="469") && Has(s.id);
            bool locked=LevelLocked(s);
            GUI.enabled=Active && !Busy && !Channeling && !Spinning && (toggle || left<=0 && !locked && Mana>=s.cost);
            var rect=new Rect(350+i*195,607,Actor.Progression!=null ? 151 : 185,60);
            var content=new GUIContent(("QWE"[i])+"  "+s.name+(Actor.Progression!=null ? " R"+Actor.Progression.Rank(i) : "")+"\n"+(s.charges>0 ? Charges(i)+"/"+s.charges+" 箭 · "+(NextCharge(i)>0 ? NextCharge(i).ToString("0.0")+" 秒" : "法力 "+s.cost.ToString("0")) : left>0 ? left.ToString("0.0")+" 秒" : "蓝 "+s.cost.ToString("0")+" · CD"+(s.cooldown*Actor.CooldownMultiplier).ToString("0.#")),s.description);
            if(s.restored) {
                string cost=s.healthCost>0 ? "生命 "+(s.healthCost*100)+"%" : s.goldCost>0 ? "金币 "+(s.goldCost*100)+"%" : s.cost>0 ? ResourceLabel+s.cost : "";
                string note=toggle ? "点击关闭" : locked ? s.required+"级解锁" : left>0 ? left.ToString("0.0")+" 秒" : IsRepeat(i) ? "再次施放"+(s.cost>0 ? " "+s.cost : "") : (s.charges>0 ? Charges(i)+"/"+s.charges+" " : cost+" ")+"CD"+(s.cooldown*Actor.CooldownMultiplier).ToString("0.#");
                content=new GUIContent("QWE"[i]+" "+s.name.Split('/')[0]+" "+Actor.Progression.Rank(i)+"\n"+note,s.description);
            }
            var style=new GUIStyle(GUI.skin.button) { fontSize=Actor.Progression!=null ? 14 : 16,padding=new RectOffset(s.icon!=null ? (Actor.Progression!=null ? 44 : 57) : 6,3,4,4) };
            if(GUI.Button(rect,content,style)) Arm(i);
            if(s.icon!=null) GUI.DrawTexture(new Rect(rect.x+5,rect.y+12,Actor.Progression!=null ? 34 : 46,Actor.Progression!=null ? 34 : 46),s.icon,ScaleMode.ScaleToFit,true);
            if(Actor.Progression!=null) { GUI.enabled=Actor.Progression.CanUpgrade(i);if(GUI.Button(new Rect(rect.x+155,607,30,60),new GUIContent("+","Ctrl + "+"QWE"[i]+" 升级技能"))) Actor.Progression.Upgrade(i); }
            GUI.enabled=before;
        }
        if(Restored && !string.IsNullOrEmpty(GUI.tooltip)) GUI.Box(new Rect(335,452,610,110),GUI.tooltip,new GUIStyle(GUI.skin.box){wordWrap=true,fontSize=16,alignment=TextAnchor.MiddleLeft,padding=new RectOffset(12,12,6,6)});
        GUI.Label(new Rect(350,674,580,25),Restored || string.IsNullOrEmpty(GUI.tooltip) ? "Q/W/E 快速施放 · 点击技能看范围，左键施放，右键取消" : GUI.tooltip,label);
    }
}
