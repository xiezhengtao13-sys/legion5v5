using System;
using System.Linq;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

// Temporary native objects belong to one hero and one match. Their clocks use scaled game time.
public sealed partial class HeroSkills {
    BattleArts arts;
    GameObject wallRoot,flag,beacon,bird,avatar,normalVisual;
    readonly List<GameObject> formFx=new List<GameObject>();
    readonly List<CombatUnit> summons=new List<CombatUnit>();
    CombatUnit shadow,bear,bearFocus;
    Vector3 beaconPoint,birdPoint;
    float domeUntil,denUntil,avatarEnd;
    Vector3 domeCenter,denCenter;
    string form="";
    int wallCount;
    public GameObject WallRoot => wallRoot;
    public int Walls => wallRoot && wallRoot.activeSelf ? wallCount : 0;
    public CombatUnit Shadow => shadow;
    public CombatUnit Bear => bear;
    public bool HasBeacon => beacon && beacon.activeSelf;
    public bool HasBird => bird && bird.activeSelf;
    public string Form => form;
    public int Mirrored { get; private set; }
    public int Bursts { get; private set; }
    public bool LockRecall => form=="50404" || form=="41804";
    public bool LockMove => form=="41804";
    bool NativeCore=>calibration && calibration.nativeMode && form=="43004";
    public string PoseAlias(string name) {
        if(NativeCore && player.animationPlayer) {
            if(name=="skill_q") name="attack2";
            if(name=="skill_w") name="attack3";
            if(BurstReady && (name=="attack1_1" || name=="attack1_2")) name="attack5";
            if(player.animationPlayer["s2_"+name]!=null) return "s2_"+name;
        }
        if(BurstReady && (name=="attack1_1" || name=="attack1_2") && player.animationPlayer && player.animationPlayer["attack5"]!=null) return "attack5";
        if(form=="50404" && player.animationPlayer && player.animationPlayer["s2_"+name]!=null) return "s2_"+name;
        if(avatar && name=="skill_q") return "attack2";
        if(avatar && name=="skill_w") return "attack3";
        return name;
    }
    void CleanupWorld() {
        ResetFlights();ClearCues();ExitForm();
        foreach(var u in summons.ToArray()) Drop(u);
        shadow=bear=bearFocus=null;wallRoot=flag=beacon=bird=null;wallCount=Mirrored=Bursts=0;
        domeUntil=denUntil=0;
    }
    void Drop(CombatUnit u) {
        summons.Remove(u);Decoys.Remove(u);
        if(!u) return;
        combat.World.Remove(u);Retire(u.gameObject);
    }
    GameObject Show(string key,Vector3 point,Vector3 dir,float life=-1,Transform anchor=null) {
        if(!arts) return null;
        var spec=arts.Lookup(key);
        if(spec==null) return null;
        var go=Emit(spec,point,Quaternion.LookRotation(dir.sqrMagnitude<.0001f ? Vector3.forward : dir),anchor,life);
        return go;
    }
    IEnumerator CoreCues(Definition s,int token,int moveToken,Vector3 dir) {
        var times=s.id=="43002" ? ImpactRules.SweepCues : ImpactRules.BombCues;
        for(int i=0;i<times.Length;i++) {
            while(Valid(token) && Time.time-s.startTime+.00001f<times[i]) yield return null;
            if(!Valid(token) || form!="43004" || (times[i]<s.warmup && movement!=moveToken)) yield break;
            if(s.id=="43003") CoreEmit("430_3_5",dir,1);
            else {
                var shot=calibration.Get("43012");
                if(NativeCore) CoreEmit("430_2_1_1",dir,1.5f,true);
                else for(int side=0;side<2;side++) Show("430_2_1_1",Muzzle(shot,player.transform.position,side),player.transform.forward,.28f);
            }
            CueCount++;
        }
    }
    void ReleaseArt(Definition s,Vector3 origin,Vector3 dest,Vector3 dir) {
        if(!arts || s.phase>1 || s.id=="43802") return;
        if(s.id=="50404") return;
        if(s.id=="21702") { EmitOn(arts.Lookup("217_2_1_1"),player);return; }
        if(form=="43004" && (s.id=="43002" || s.id=="43003")) {
            if(calibration) {
                StartCoroutine(CoreCues(s,epoch,movement,dir));return;
            }
            EmitOn(arts.Lookup(s.id=="43002" ? "430_2_1_1" : "430_3_5"),player);return;
        }
        var row=arts.Skill(s.id);
        if(row!=null && row.events.Length>0) {
            foreach(var cue in row.events) if(cue.key!="418_4_2")
                StartCoroutine(FrameArt(cue,origin,dir,epoch,movement,s.warmup));
            return;
        }
        if(s.id=="21703" || s.id=="21704" || s.id=="41903" || s.id=="21004" || s.id=="41202") return;
        if(row!=null && row.objects.Any(o=>o.key==s.releaseFx.id)) return;
        if(arts.Ground(s.id)) Show(s.releaseFx.id,s.id=="50202" ? origin : dest,dir);
        else EmitOn(s.releaseFx,player);
    }
    Vector3 OnGround(Vector3 point) {
        return NavMesh.SamplePosition(point,out var hit,1.5f,NavMesh.AllAreas) ? hit.position : point;
    }
    void Teleport(Vector3 point) {
        if(Actor.Navigable && NavMesh.SamplePosition(point,out var hit,2,NavMesh.AllAreas)) Actor.Agent.Warp(hit.position);
    }
    void RestoreCooldown(int slot) {
        if(repeatEnd[slot]>0) ready[slot]=fullReady[slot];
        repeatEnd[slot]=0;phase[slot]=0;
    }
    bool RepeatExists(string id) {
        switch(id) {
            case "21003":return flag;
            case "21004":return Walls>0;
            case "42904":return shadow && shadow.Alive;
            case "44504":return HasBeacon;
            case "48303":return HasBird;
        }
        return true;
    }
    static float RepeatCost(string id) => id=="21003" ? 40 : id=="44504" ? 100 : 0;
    void WorldTick() {
        if(!arts) return;
        if(form!="" && (Time.time>=avatarEnd || form!="41804" && !Has(form))) ExitForm();
        if(hero=="504" && form=="50404") player.range=3;
        if(hero=="430" && form=="43004") player.range=5;
        if(hero=="448" && Time.time<denUntil && FlatDistance(player.transform.position,denCenter)<=4.5f)
            player.armor+=loadout.skills[2].armorBonus;
        if(hero=="210") {
            var skill=loadout.skills[1];player.armor+=skill.armorBonus;player.interval/=1+skill.attackHaste;
        }
        foreach(var a in combat.Heroes) if(a && a.Skills && a.Unit.team==player.team && a.Skills.flag && a.Skills.flagUntil>Time.time &&
            FlatDistance(player.transform.position,a.Skills.flagPoint)<=7) {
            var buff=a.Loadout.skills[1];player.armor+=buff.armorBonus;player.interval/=1+buff.attackHaste;
        }
    }
    public float DomeFactor(CombatUnit unit) {
        if(arts && Time.time<prisonUntil && player.team==unit.team && FlatDistance(prisonCenter,unit.transform.position)<=3.5f)
            return 1-prisonReduction;
        if(!arts || Time.time>=domeUntil || player.team!=unit.team || FlatDistance(domeCenter,unit.transform.position)>4) return 1;
        return .7f; // 4180471..3, reduction parameter 30
    }
    void ExitForm() {
        if(form=="") return;
        spiritBones.Clear();
        foreach(var go in formFx) Retire(go);
        coreCues.Clear();formFx.Clear();form="";
        if(avatar) {
            if(player && player.visual==avatar && normalVisual) {
                normalVisual.SetActive(true);player.visual=normalVisual;player.animationPlayer=normalVisual.GetComponent<Animation>();
            }
            Retire(avatar);
        }
        avatar=normalVisual=null;
        if(player) {
            RestoreVisibility();
            if(player.animationPlayer && player.animationPlayer.isActiveAndEnabled) player.Pose(player.Alive ? "stand" : "death",player.Alive,true);
        }
    }
    void EnterForm(Definition s) {
        ExitForm();form=s.id;avatarEnd=Time.time+s.duration;
        if(NativeCore) {
            // attack4 reveals the shoulder shells and backpack on the very same skin.
            // Its last frames continue to play after the gameplay action at 0.4 s.
            player.motionUntil=Mathf.Max(player.motionUntil,s.startTime+player.animationPlayer.GetClip("skill_e").length);
            formFx.Add(EmitOn(arts.Lookup("430_4_2"),player,s.duration,true));
            AttachCoreLights(s.duration);
            return;
        }
        if(s.id=="43004") {
            normalVisual=player.visual;normalVisual.SetActive(false);
            avatar=Instantiate(arts.core,player.transform,false);avatar.transform.localPosition=Vector3.zero;
            avatar.transform.localRotation=Quaternion.identity;Track(avatar);
            player.visual=avatar;player.animationPlayer=avatar.GetComponent<Animation>();FitArmWeapons();
            player.Pose("stand",true,true);
        }
        if(s.id=="41804") {
            foreach(var r in player.visual.GetComponentsInChildren<Renderer>(true)) { hidden[r]=r.enabled;r.enabled=false; }
            formFx.Add(Show("418_4_2",player.transform.position,player.transform.forward,s.duration,player.transform));return;
        }
        if(s.id=="50404") player.Pose("stand",true,true);
        string[] keys=s.id=="43004" ? new[]{"430_4_2","430_4_3"} :
            s.id=="50404" ? new[]{"504_4_1"} : s.id=="42204" ? new[]{"422_4_2"} : new[]{"502_4_2","502_4_3"};
        foreach(string k in keys) formFx.Add(EmitOn(arts.Lookup(k),player,s.duration,true));
        if(calibration && s.id=="50404") BindSpirit(formFx[0]);
        if(calibration && s.id=="43004") {
            var fx=arts.Lookup("430_4_3");
            var left=new DemoEffects.Spec{id=fx.id,prefab=fx.prefab,scale=fx.scale,duration=fx.duration,bone="Dummy_shoot_1"};
            formFx.Add(EmitOn(left,player,s.duration,true));
        }
    }
    CombatUnit CreateProjection(GameObject prefab,string label,Vector3 position,bool moving) {
        var root=new GameObject(label);Track(root);
        root.transform.SetPositionAndRotation(OnGround(position),player.transform.rotation);
        var body=Instantiate(prefab,root.transform,false);body.transform.localPosition=Vector3.zero;
        var unit=root.AddComponent<CombatUnit>();
        unit.Initialize(combat,false,player.team,label,body,root.transform.position,player.maxHealth,0,0,10);
        unit.IsProjection=true;unit.canRespawn=false;unit.armor=player.armor;unit.magicResist=player.magicResist;
        summons.Add(unit);Decoys.Add(unit);unit.Pose("battlestand",true,true);
        if(moving) {
            var agent=root.AddComponent<NavMeshAgent>();agent.radius=.4f;agent.height=1.5f;
            agent.speed=Actor.BaseSpeed;agent.acceleration=30;agent.stoppingDistance=1;agent.angularSpeed=650;
        }
        return unit;
    }
    IEnumerator SummonBear(Definition s,Vector3 dest,int token) {
        if(bear) Drop(bear);
        var pet=CreateProjection(arts.bear,"魔焰巨熊",dest,true);bear=pet;
        var agent=pet.GetComponent<NavMeshAgent>();
        Show("419_3_3",dest,player.transform.forward);
        Show("419_3_4",dest,player.transform.forward,s.duration,pet.transform);
        float end=Time.time+s.duration,next=0,seek=0;
        foreach(var u in Area(dest,s.radius)) u.stunUntil=Mathf.Max(u.stunUntil,Time.time+1);
        while(Valid(token) && pet && pet.Alive && Time.time<end) {
            var pos=pet.transform.position;
            if(Time.time>=seek) {
                var mark=Actor.AttackTarget;
                if(Enemy(mark) && combat.Seen(player.team,mark)) bearFocus=mark;else mark=Enemy(bearFocus) && combat.Seen(player.team,bearFocus) ? bearFocus : null;
                if(!Enemy(mark)) mark=Area(pos,10).Where(x=>combat.Seen(player.team,x)).OrderByDescending(u=>u.kind==CombatUnit.Kind.Hero).ThenBy(u=>FlatDistance(pos,u.transform.position)).FirstOrDefault();
                if(agent.enabled && agent.isOnNavMesh) {
                    agent.isStopped=pet.MovementLocked;agent.speed=Actor.BaseSpeed*pet.MoveMultiplier;
                    if(!agent.isStopped) agent.SetDestination(mark ? mark.transform.position : player.transform.position);
                }
                seek=Time.time+.2f;
            }
            foreach(var u in Area(pos,s.radius)) {
                u.Slow(s.slow,.8f);u.silenceUntil=Mathf.Max(u.silenceUntil,Time.time+.8f);
                if(Time.time>=next) HitRoster(u,s,s.baseDamage+.05f*Actor.SpellPower,1,false);
            }
            if(Time.time>=next) next=Time.time+1;
            yield return null;
        }
        if(!Valid(token) || !pet) yield break;
        var last=pet.transform.position;
        Show("419_3_5",last,player.transform.forward);
        foreach(var u in Area(last,3)) HitRoster(u,s,150+.4f*Actor.SpellPower,1,false);
        Drop(pet);if(bear==pet) bear=null;Bursts++;
    }
    IEnumerator SummonShadow(Definition s,Vector3 dest,int token) {
        if(shadow) Drop(shadow);
        var twin=CreateProjection(arts.clone,"影分身",dest,false);shadow=twin;
        twin.Pose("attack4",false,true);
        float end=Time.time+s.duration;
        while(Valid(token) && twin && twin.Alive && Time.time<end) yield return null;
        if(!Valid(token) || !twin) yield break;
        var p=twin.transform.position;
        Show("429_4_2",p,player.transform.forward);
        foreach(var u in Area(p,2)) HitRoster(u,s,s.secondDamage+.5f*Actor.SpellPower,1,false);
        Drop(twin);if(shadow==twin) { shadow=null;RestoreCooldown(2); }Bursts++;
    }
    IEnumerator MirrorSkill(Definition s,CombatUnit target,Vector3 origin,Vector3 dest,Vector3 dir,int token) {
        bool horse=s.id=="42902";var twin=shadow;
        if(horse && !Enemy(target)) yield break;
        Vector3 point=horse ? target.transform.position : dest;
        bool echo=twin && twin.Alive && FlatDistance(twin.transform.position,point)<=s.range+(horse ? target.HitRadius : 0);
        var offset=echo ? twin.transform.position : origin;
        if(echo) {
            Mirrored++;
            var toward=Flat(point-offset);
            if(toward.sqrMagnitude>.001f) twin.transform.rotation=Quaternion.LookRotation(toward);
            twin.Pose(horse ? "attack2" : "attack3",false,true);
        }
        if(horse && calibration) {
            var hits=new HashSet<CombatUnit>();
            int tier=Actor.Progression.Rank(0);
            float damage=Amount(s),copyDamage=new float[]{56,91,140,182}[Mathf.Clamp(tier-1,0,3)]+.25f*Actor.SpellPower;
            Action<CombatUnit,bool> impact=(aim,clone)=>{
                var at=aim.transform.position;
                Show("429_2_3",at,dir);
                foreach(var u in Area(at,2)) {
                    HitRoster(u,s,clone ? copyDamage : damage,1);
                    if(!hits.Add(u)) u.stunUntil=Mathf.Max(u.stunUntil,Time.time+2);
                }
                if(clone && twin && twin.Alive) twin.Pose("battlestand",true,true);
            };
            var shot=calibration.Get("42902");
            if(echo) StartCoroutine(Home(shot,offset,target,token,u=>impact(u,true)));
            yield return Home(shot,origin,target,token,u=>impact(u,false));
            yield break;
        }
        var key=horse ? "429_2_2" : "429_3_3";
        float travel=horse ? Mathf.Clamp(FlatDistance(origin,point)/20,.07f,.5f) : .5f;
        var main=Show(key,horse ? origin : point,dir,travel+.1f);
        var copy=echo ? Show(key,horse ? offset : point+Vector3.right*.45f,point-offset,travel+.1f) : null;
        float started=Time.time;
        while(Valid(token) && Time.time-started<travel) {
            if(horse) {
                if(Enemy(target)) point=target.transform.position;
                float t=(Time.time-started)/travel;
                if(main) main.transform.position=Vector3.Lerp(origin,point,t);
                if(copy) copy.transform.position=Vector3.Lerp(offset,point,t);
            }
            yield return null;
        }
        if(!Valid(token)) yield break;
        Show(horse ? "429_2_3" : "429_3_4",point,dir);
        if(echo && twin && twin.Alive) twin.Pose("battlestand",true,true);else echo=false;
        int rank=Actor.Progression.Rank(horse ? 0 : 1);
        float extra=horse ? new float[]{56,91,140,182}[rank-1]+.25f*Actor.SpellPower : 70+35*(rank-1)+.3f*Actor.SpellPower;
        if(echo && !horse) Show("429_3_5",point,dir,s.duration);
        foreach(var u in Area(point,horse ? 2 : s.radius)) {
            HitRoster(u,s,Amount(s),1);
            if(!echo || !Enemy(u) || u.AbsorbSpell(player,s.castId)) continue;
            HitRoster(u,s,extra,1,false);
            if(horse) u.stunUntil=Mathf.Max(u.stunUntil,Time.time+2);
            else { EmitOn(arts.Lookup("429_3_6"),u,s.duration);ApplyPulse(u,s); }
        }
    }
    // Prefabs have intentionally disabled native colliders after import.
    // Project each oriented native box onto the baked navigation surface.
    void Block(GameObject source,bool pivotAtTarget,Vector3 dest) {
        if(wallRoot) Retire(wallRoot);
        wallRoot=source;wallCount=0;
        var boxes=source.GetComponentsInChildren<BoxCollider>(true);
        if(boxes.Length==0) throw new InvalidOperationException("Missing barrier geometry "+source.name);
        if(pivotAtTarget) {
            var box=boxes[0];var diff=Flat(dest-box.transform.TransformPoint(box.center));source.transform.position+=diff;
        }
        foreach(var b in boxes) {
            var node=new GameObject("Barrier_"+wallCount++);
            var size=Vector3.Scale(b.size,b.transform.lossyScale);
            var pos=b.transform.TransformPoint(b.center);pos.y=dest.y;
            var forward=Flat(b.transform.forward);
            node.transform.SetPositionAndRotation(pos,Quaternion.LookRotation(forward.sqrMagnitude>.01f ? forward : Vector3.forward));
            node.transform.SetParent(source.transform,true);
            var obstacle=node.AddComponent<NavMeshObstacle>();obstacle.shape=NavMeshObstacleShape.Box;
            obstacle.center=Vector3.up;obstacle.size=new Vector3(Mathf.Max(.3f,Mathf.Abs(size.x)),3,Mathf.Max(.3f,Mathf.Abs(size.z)));
            obstacle.carving=true;obstacle.carveOnlyStationary=false;obstacle.carvingTimeToStationary=0;
        }
    }
    IEnumerator SwordWall(Definition s,Vector3 dest,Vector3 dir,int token) {
        var field=Show("502_2_2",dest,dir,s.duration);Block(field,true,dest);
        var box=field.GetComponentInChildren<BoxCollider>(true);
        float length=Mathf.Abs(box.size.x*box.transform.lossyScale.x),width=Mathf.Abs(box.size.z*box.transform.lossyScale.z);
        Vector3 axis=Flat(box.transform.right).normalized;
        for(int n=0;n<4 && Valid(token) && field && field.activeSelf;n++) {
            foreach(var foe in Line(dest-axis*length*.5f,axis,length,width+1)) {
                if(n==0) HitRoster(foe,s,Amount(s),0);
                else { HitRoster(foe,s,Secondary(s),1,false);foe.Slow(s.slow,1); }
            }
            yield return new WaitForSeconds(1);
        }
    }
    IEnumerator FlagField(Definition s,Vector3 dest,Vector3 dir,int token) {
        if(flag) Retire(flag);
        flagPoint=dest;flagUntil=Time.time+s.duration;
        var mark=Show("210_3_5",dest,dir,s.duration);flag=mark;
        foreach(var u in Area(dest,s.radius)) HitRoster(u,s,Amount(s),s.damageType);
        while(Valid(token) && mark && mark.activeSelf && flag==mark && Time.time<flagUntil) {
            foreach(var u in Area(dest,7)) u.Slow(.2f,.3f);
            yield return new WaitForSeconds(.2f);
        }
    }
    IEnumerator Totem(Definition s,Vector3 point,Vector3 dir,int token) {
        bool bubble=s.id=="41804";float end=Time.time+3;
        if(bubble) {
            Channeling=true;domeCenter=point;domeUntil=end;EnterForm(s);
            for(int i=0;i<3 && Valid(token);i++) {
                HealGroup(point,s.radius,s.heal/3);
                foreach(var friend in combat.Heroes) if(friend && friend.Unit.team==player.team && FlatDistance(point,friend.transform.position)<=s.radius)
                    EmitOn(arts.Lookup("418_4_3"),friend.Unit);
                yield return new WaitForSeconds(1);
            }
            if(!Valid(token)) yield break;
            Channeling=false;ExitForm();
        } else {
            Show("415_4_2",point,dir,3.5f);
            foreach(var foe in Area(point,s.radius)) {
                float fraction=Mathf.Clamp01(FlatDistance(foe.transform.position,point)/s.radius);
                HitRoster(foe,s,Mathf.Lerp(Amount(s),Secondary(s),fraction),1);
            }
            yield return new WaitForSeconds(3);
        }
        if(!Valid(token)) yield break;
        foreach(var foe in Area(point,s.radius)) {
            HitRoster(foe,s,bubble ? Amount(s) : Last(s),1,false);
            foe.stunUntil=Mathf.Max(foe.stunUntil,Time.time+(bubble ? 1.5f : 2));
        }
    }
    IEnumerator ThrowBear(Definition s,Vector3 origin,Vector3 dest,int token) {
        float flight=Mathf.Max(.1f,FlatDistance(origin,dest)/13);
        var toy=Show("419_3_2",origin,player.transform.forward,flight+.1f);
        float start=Time.time;
        while(Valid(token) && Time.time-start<flight) {
            float t=(Time.time-start)/flight;
            if(toy) toy.transform.position=Vector3.Lerp(origin,dest,t)+Vector3.up*(3*t*(1-t)*3+1-t);
            yield return null;
        }
        if(!Valid(token)) yield break;
        Retire(toy);
        if(s.id=="41904") { yield return SummonBear(s,dest,token);yield break; }
        Show("419_3_3",dest,player.transform.forward);
        var victims=Area(dest,s.radius);bool ignite=victims.Any(u=>Marks(u)>0);
        foreach(var foe in victims) {
            HitRoster(foe,s,Amount(s),1,false);foe.Slow(s.slow,2);
            if(ignite) { EmitOn(arts.Lookup("419_2_5"),foe);HitRoster(foe,s,Secondary(s),1); }
        }
    }
    IEnumerator Raven(Definition s,Vector3 origin,Vector3 dir,int token) {
        var crow=Show("483_3_2",origin,dir,2);bird=crow;
        var seen=new HashSet<CombatUnit>();float start=Time.time;birdPoint=origin;
        while(Valid(token) && crow && bird==crow && Time.time-start<1.7f) {
            Vector3 prev=birdPoint;birdPoint=origin+dir*Mathf.Min(s.range,(Time.time-start)*12);
            crow.transform.position=birdPoint;
            foreach(var u in Line(prev,dir,FlatDistance(prev,birdPoint),s.width)) if(seen.Add(u)) {
                if(Marks(u)>0) u.stunUntil=Time.time+1;
                HitRoster(u,s,Amount(s),1);
            }
            yield return null;
        }
        if(Valid(token) && bird==crow) {
            Show("483_3_3",birdPoint,dir);Retire(crow);bird=null;RestoreCooldown(1);
        }
    }
    IEnumerator Flock(Definition s,int token) {
        var hit=new HashSet<CombatUnit>();
        for(int i=0;i<3 && Valid(token);i++) {
            foreach(var u in Area(player.transform.position,s.radius)) {
                if(hit.Add(u)) EmitOn(arts.Lookup("483_4_2"),u,3-i);
                if(Marks(u)>0) SetMark(u,5,1);
                u.silenceUntil=Mathf.Max(u.silenceUntil,Time.time+1);
                HitRoster(u,s,Amount(s),1);
            }
            yield return new WaitForSeconds(1);
        }
        if(!Valid(token)) yield break;
        var centers=hit.Where(u=>u!=null).Select(u=>u.transform.position).ToArray();
        foreach(var center in centers) {
            Show("483_4_3",center,Vector3.forward);
            foreach(var u in Area(center,3)) HitRoster(u,s,Secondary(s),1,false);
        }
    }
    // Ground markers, projections and active zones use their own lifetimes.
    IEnumerator WorldSkill(Definition s,CombatUnit target,Vector3 origin,Vector3 dir,Vector3 dest,int token) {
        switch(s.id) {
            case "21003":
                if(s.phase==2) {
                    Teleport(flagPoint);Show("210_3_6",flagPoint,dir);
                    foreach(var u in Area(flagPoint,s.radius)) u.Slow(.5f,1);
                } else yield return FlagField(s,dest,dir,token);
                break;
            case "21004":
                if(s.phase==2) { Retire(wallRoot);wallRoot=null;break; }
                Teleport(dest);dest=player.transform.position;
                foreach(var u in Area(dest,s.radius)) HitRoster(u,s,Amount(s),0);
                Block(Show("210_4_1",dest,dir,s.duration),false,dest);break;
            case "41202":yield return PlantSeed(s,target,token);break;
            case "41204":yield return Prison(s,dest,dir,token);break;
            case "41504":case "41804":yield return Totem(s,s.id=="41804" ? origin : dest,dir,token);break;
            case "41903":case "41904":yield return ThrowBear(s,origin,dest,token);break;
            case "42904":
                if(s.phase==2) {
                    if(!shadow) yield break;
                    shadow.Pose("attack4_1",false,true);
                    var point=shadow.transform.position;
                    float start=Time.time;Dashing=true;
                    while(Valid(token) && Time.time-start<.2f) { Teleport(Vector3.Lerp(origin,point,(Time.time-start)/.2f));yield return null; }
                    Dashing=false;if(!Valid(token)) yield break;
                    Teleport(point);Show("429_4_2",point,dir);
                    foreach(var u in Area(point,s.radius)) HitRoster(u,s,Amount(s),1);
                } else yield return SummonShadow(s,dest,token);
                break;
            case "42902":case "42903":yield return MirrorSkill(s,target,origin,dest,dir,token);break;
            case "43802":
                foreach(var u in Line(origin,dir,s.range,s.width)) HitRoster(u,s,Amount(s),1);
                Block(Show("438_2_1",origin+dir*1.1f,dir,4),false,origin);break;
            case "44504":
                if(s.phase==1) {
                    beaconPoint=OnGround(dest);beacon=Show("445_4_2",beaconPoint,dir,s.duration);
                    var anchor=beacon;
                    yield return new WaitForSeconds(s.duration-6);
                    if(Valid(token) && anchor && beacon==anchor) Show("445_4_7",beaconPoint,dir,6,anchor.transform);
                } else if(beacon) {
                    Teleport(beaconPoint);Retire(beacon);beacon=null;
                    Show("445_4_6",beaconPoint,dir);
                    foreach(var u in Area(beaconPoint,s.radius)) { HitRoster(u,s,Amount(s),1);EmitOn(arts.Lookup("445_4_5"),u,s.root); }
                }break;
            case "44804":
                yield return new WaitForSeconds(.2f);if(!Valid(token)) yield break;
                denUntil=Time.time+s.duration;denCenter=origin;Show("448_4_2",origin,dir,s.duration);
                for(int n=0;n<s.duration && Valid(token);n++) {
                    foreach(var u in Area(origin,s.radius)) HitRoster(u,s,Amount(s),s.damageType);
                    yield return new WaitForSeconds(1);
                }break;
            case "48303":
                if(s.phase==2) {
                    var end=birdPoint;Retire(bird);bird=null;
                    float start=Time.time,time=Mathf.Max(.08f,FlatDistance(origin,end)/32);
                    Show("483_3_6",origin,dir,time,player.transform);
                    Dashing=true;
                    while(Valid(token) && Time.time-start<time) {
                        Teleport(Vector3.Lerp(origin,end,(Time.time-start)/time));yield return null;
                    }
                    Dashing=false;if(Valid(token)) Teleport(end);
                }
                else yield return Raven(s,origin,dir,token);
                break;
            case "48304":yield return Flock(s,token);break;
            case "50202":yield return SwordWall(s,dest,dir,token);break;
            case "42204":case "43004":case "50204":case "50404":
                Grant(s,s.id=="42204" ? (Actor.Progression.Rank(2)==1 ? 8 : 10) : 0);
                EnterForm(s);break;
        }
    }
    bool SeparateWorldSkill(string id) {
        if(!arts) return false;
        switch(id) {
            case "21003":case "21004":case "41202":case "41204":case "41504":case "41804":case "41903":case "41904":
            case "42204":case "42902":case "42903":case "42904":case "43004":case "43802":
            case "44504":case "44804":case "48303":case "48304":case "50202":case "50404":case "50204":return true;
            default:return false;
        }
    }
}
