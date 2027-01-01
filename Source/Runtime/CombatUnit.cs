using UnityEngine;

// Per-instance combat state. Visual prefabs provide art and animation, never game logic.
public sealed partial class CombatUnit : MonoBehaviour
{
    public enum Kind { Hero, Tower, Crystal, Barracks, Fountain, Minion, Monster }
    public BattleStats stats;
    public int rewardGold,rewardExperience;
    public bool neutralReturning;
    public Kind kind;
    public bool canRespawn=true;
    public bool IsProjection { get; set; }
    public float aimHeight=1.1f,shotSpeed=10,markerHeight;
    public int lane=-1,tier;
    public string nativeId;
    public CombatDemo owner;
    public HeroActor actor;
    public int instanceId;
    public CombatUnit lastAttacker;
    public int team;
    public bool player, retaliates, aggro;
    public string label;
    public float maxHealth, health, damage, range, interval, nextAttackAt, respawnAt;
    public int hitsReceived, shots;
    public Vector3 spawn;
    public float armor,magicResist,invisibleUntil;
    public float slowUntil,slowAmount,armorReduction,armorReductionUntil,attackSlow,markUntil;
    public float vulnerableUntil,weakenUntil,weaken,shatterUntil,flatArmorLoss,flatMagicLoss;
    public float WoundUntil { get => vulnerableUntil; set => vulnerableUntil=value; }
    public int adolfMarks;
    public int arrowStacks;
    public float arrowStackUntil,magicReduction,magicReductionUntil;
    public float MagicReduction { get { return Time.time<magicReductionUntil ? magicReduction : 0; } }
    public void ReduceMagic(float amount,float duration) { magicReduction=amount;magicReductionUntil=Time.time+duration; }
    public CombatUnit controlSource;
    public bool Invisible { get { return Stasis || Time.time<invisibleUntil; } }
    public bool AttackLocked { get { return Stasis || Time.time<stunUntil || Time.time<fearUntil; } }
    public bool MovementLocked { get { return AttackLocked || Time.time<rootUntil; } }
    [System.NonSerialized] public float frostUntil,drainSlowUntil;
    float cleaveUntil;
    int cutCount;
    public int ArmorCuts=>Time.time<cleaveUntil ? cutCount : 0;
    public void CleaveArmor() { cutCount=Mathf.Min(ImpactRules.ArmorMax,ArmorCuts+1);cleaveUntil=Time.time+ImpactRules.ArmorTime; }
    public float MoveMultiplier=>1-Mathf.Max(IceSlow,Mathf.Max(Time.time<drainSlowUntil ? DrainRules.Speed : 0,Mathf.Max(Time.time<slowUntil ? slowAmount : 0,Time.time<frostUntil ? ImpactRules.FrostSlow : 0)));
    public float ArmorReduction { get { return Mathf.Max(Time.time<armorReductionUntil ? armorReduction : 0,Time.time<markUntil ? adolfMarks*.03f : 0); } }
    public void Slow(float amount,float duration) { if(Stasis) return;slowAmount=amount;slowUntil=Time.time+duration*ControlScale; }
    public void ReduceArmor(float amount,float duration) { armorReduction=amount;armorReductionUntil=Time.time+duration; }
    public void ResetControl() { ResetEquipmentStatus(); cleaveUntil=drainSlowUntil=frostUntil=vulnerableUntil=blindUntil=disarmUntil=weakenUntil=shatterUntil=stunUntil=silenceUntil=rootUntil=fearUntil=tauntUntil=invisibleUntil=slowUntil=armorReductionUntil=attackSlowUntil=markUntil=arrowStackUntil=magicReductionUntil=0;adolfMarks=arrowStacks=0;controlSource=null; }
    public GameObject visual;
    public Animation animationPlayer;
    public CapsuleCollider targetCollider;
    public float HitRadius { get { return targetCollider!=null ? targetCollider.radius*Mathf.Max(Mathf.Abs(transform.lossyScale.x),Mathf.Abs(transform.lossyScale.z)) : 0; } }
    public LineRenderer ring;
    public CombatUnit pendingTarget;
    public float strikeAt, motionUntil;
    public float attackKey;
    public bool Alive { get { return health>0; } }
    public bool WindingUp { get { return pendingTarget!=null; } }
    Transform turretMuzzle;
    bool turretChecked;
    public Vector3 ShotOrigin {
        get {
            if(kind==Kind.Tower && visual!=null) {
                if(!turretChecked) {
                    turretChecked=true;
                    foreach(var t in visual.GetComponentsInChildren<Transform>(true))
                        if(t.name=="Dummy_attack1"){turretMuzzle=t;break;}
                }
                if(turretMuzzle)return turretMuzzle.position;
            }
            return transform.position+Vector3.up*aimHeight;
        }
    }
    string motion;

    public void Initialize(CombatDemo host,bool isPlayer,int side,string name,GameObject model,Vector3 position,
                           float hp,float attack,float attackRange,float attackInterval)
    {
        recentLoss=lossUntil=0;
        owner=host; player=isPlayer; team=side; label=name; visual=model; spawn=position;
        stats=null;rewardGold=rewardExperience=0;markerHeight=0;neutralReturning=false;actor=null;
        owner.World.Register(this);lastAttacker=null;
        armor=magicResist=0;ResetControl();
        maxHealth=health=hp; damage=attack; range=attackRange; interval=attackInterval;
        hitsReceived=shots=0; aggro=false; pendingTarget=null; respawnAt=0; motionUntil=0;
        nextAttackAt=Time.time+.25f; transform.position=position;
        animationPlayer=model.GetComponent<Animation>(); motion=null;
        targetCollider=GetComponent<CapsuleCollider>() ?? gameObject.AddComponent<CapsuleCollider>();
        gameObject.layer=26; targetCollider.isTrigger=true; targetCollider.radius=.55f;
        targetCollider.height=2; targetCollider.center=Vector3.up; targetCollider.enabled=true;
        Pose("stand",true,true);
    }

    public bool Pose(string name,bool loop,bool restart=false)
    {
        if(actor && actor.Skills) name=actor.Skills.PoseAlias(name);
        if(animationPlayer==null)return false;
        if(motion==name && !restart) return true;
        var state=animationPlayer[name];
        if(state==null)return false;
        state.wrapMode=loop ? WrapMode.Loop : WrapMode.ClampForever;
        if(restart)state.time=0;
        float fade=.08f;
        if(actor){
            if(name=="run")fade=player ? .04f : .055f;
            else if(name=="stand")fade=.10f;
            else if(restart)fade=Mathf.Clamp(interval*.065f,.025f,.065f);
        }
        animationPlayer.CrossFade(name,fade);motion=name;return true;
    }

    public bool ReceiveDamage(CombatUnit source,float amount,int damageType=0,bool basic=false,bool skill=false,string skillId=null,int cast=0,bool periodic=false,bool critical=false)
    {
        if(!owner.CanDamage(source,this) || !Alive || amount<=0) return false;
        if(skill && !periodic && AbsorbSpell(source,cast)) return false;
        if(basic && (Time.time<source.blindUntil || Time.time<source.disarmUntil)) return false;
        if(basic && source.actor!=null && source.actor.Loadout.heroId=="508") { damageType=2;amount*=kind==Kind.Tower ? .4f : .8f; }
        if(source.actor && source.actor.Loadout.heroId=="469" && (kind==Kind.Tower || kind==Kind.Barracks || kind==Kind.Crystal)) amount*=.7f;
        amount=owner.ResolveDamage(source,this,amount,damageType,skillId,basic);
        foreach(var a in owner.Heroes) if(a && a.Skills) amount*=a.Skills.DomeFactor(this);
        if(actor!=null && actor.Skills!=null) amount=actor.Skills.Defend(amount,basic,source);
        var defender=actor ? actor.Progression : null;
        if(amount<=0) return false;
        if(source.actor && source.actor.Progression) source.actor.Progression.RequestWound(this,damageType);
        if(basic && defender) defender.ReflectRequest(source,critical);
        if(defender) amount=defender.DefendGear(source,amount,damageType,basic);
        if(actor && actor.Skills && amount>=health) amount=actor.Skills.AfterShields(amount);
        if(amount<=0) return false;
        float received=Mathf.Min(health,amount);
        if(actor){
            recentLoss=Mathf.Max(health,Time.time<lossUntil ? recentLoss : 0);
            lossUntil=Time.time+.38f;
        }
        health-=received; hitsReceived++;
        if(defender) defender.AfterGearDamage(source);
        if(damageType==0 && source.actor && source.actor.Progression) source.actor.Progression.PhysicalContact(this);
        if(source.actor && source.actor.Progression) source.actor.Progression.Contact(this,damageType,skill);
        if(basic && defender) defender.Retaliate(source);
        if(team<2 && source.team<2 && !periodic)owner.Sight?.Expose(source,true);
        owner.ShowDamage(this,received,source,damageType,critical); aggro=true;lastAttacker=source;
        if(kind==Kind.Monster && owner.jungle!=null) owner.jungle.OnDamaged(this,source);
        if(!Alive) {
            health=0; pendingTarget=null; targetCollider.enabled=false;
            if(owner.effects!=null && (kind==Kind.Tower || kind==Kind.Barracks || kind==Kind.Crystal))
                owner.effects.Play(owner.effects.buildingDestruction,transform.position,transform.rotation);
            respawnAt=Time.time+(actor!=null ? (actor.Progression!=null ? actor.Progression.Stats.respawn : actor.Loadout.respawn>0 ? actor.Loadout.respawn : owner.rules.playerRespawn) : owner.rules.enemyRespawn);
            Pose("death",false,true); owner.UnitDied(this,source);
        }
        return true;
    }

    public void Revive()
    {
        health=maxHealth; aggro=false; pendingTarget=null; motionUntil=0;
        ResetControl();lastAttacker=null;if(actor!=null) actor.OnRevive();
        nextAttackAt=Time.time+interval; targetCollider.enabled=true;
        if(actor==null) transform.position=spawn;
        Pose("stand",true,true); respawnAt=0;
        owner.UnitRevived(this);
    }

    void OnDisable() { if(owner!=null) owner.World.Remove(this); }
    void OnDestroy() { if(owner!=null) owner.World.Remove(this); }

    readonly System.Collections.Generic.List<Renderer> fogParts=new System.Collections.Generic.List<Renderer>();
    bool fogHidden,partsDirty=true;
    internal int RenderRevision {get;private set;}
    GameObject rigRoot;
    System.Collections.Generic.Dictionary<string,Transform> mounts;
    internal Transform FindMount(string key,System.Collections.Generic.List<Transform> scratch){
        if(rigRoot!=visual){rigRoot=visual;mounts?.Clear();}
        if(string.IsNullOrEmpty(key))return visual.transform;
        if(mounts==null)mounts=new System.Collections.Generic.Dictionary<string,Transform>();
        if(mounts.TryGetValue(key,out var bone) && bone && bone.IsChildOf(visual.transform))return bone;
        visual.GetComponentsInChildren<Transform>(true,scratch);
        foreach(var item in scratch){
            if(item.name!=key)continue;
            mounts[key]=item;scratch.Clear();return item;
        }
        scratch.Clear();return visual.transform;
    }
    GameObject lastVisual;
    LineRenderer tinted;int lastTint=-1;
    internal float recentLoss,lossUntil;
    internal float finisherAt;
    internal bool lastHitReady;
    public void DirtyRenderers(){partsDirty=true;}
    void OnTransformChildrenChanged(){partsDirty=true;}
    void LateUpdate()
    {
        if(owner && team!=0 && !Application.isBatchMode) {
            bool hide=owner.Sight!=null && !owner.Seen(0,this);
            if(hide!=fogHidden || partsDirty || lastVisual!=visual) {
                if(partsDirty || lastVisual!=visual) {
                    GetComponentsInChildren<Renderer>(true,fogParts);
                    partsDirty=false;lastVisual=visual;
                }
                RenderRevision++;
                foreach(var r in fogParts)if(r)r.forceRenderingOff=hide;
                if(ring)ring.forceRenderingOff=hide;
            }
            fogHidden=hide;
        }
        // The navigation actor owns world movement; retain the clip's actual bone curves.
        if(visual!=null){
            var root=visual.transform;
            if(root.localPosition.sqrMagnitude>1e-10f)root.localPosition=Vector3.zero;
        }
        if(ring!=null) {
            var at=transform.position+Vector3.up*.04f;
            if((ring.transform.position-at).sqrMagnitude>1e-8f)ring.transform.position=at;
            int tint=Alive ? team : -2;
            if(tinted==ring && tint==lastTint)return;
            tinted=ring;lastTint=tint;
            ring.startColor=ring.endColor=Alive ? (team==2 ? new Color(1,.8f,.2f) : team==0 ? new Color(.2f,.85f,1) : new Color(1,.25f,.2f)) : Color.gray;
        }
    }
}
