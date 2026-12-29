using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Shot=BattleCalibration.Shot;

// The cast owns the timing and captured damage. Each flight owns its moving contacts.
public sealed partial class HeroSkills {
    BattleCalibration calibration;
    public int ProjectileContacts {get;private set;}
    public int ReturnedShots {get;private set;}
    public int Redirects {get;private set;}
    public float FirstContact {get;private set;}
    public float LastContact {get;private set;}
    public float LastLaunch {get;private set;}
    public float FirstLaunch {get;private set;}
    int lockVersion;
    CombatUnit spiritLock;
    float spiritEnd,shipGuard;
    void ResetFlights() {
        ResetFormAttacks();
        LastContact=FirstContact=FirstLaunch=LastLaunch=spiritEnd=shipGuard=0;
        WaterDrops=LiveMissiles=ProjectileContacts=ReturnedShots=Redirects=lockVersion=0;spiritLock=null;
    }
    Shot Projectile(Definition s) {
        if(!calibration || !s.restored || (s.phase>1 && s.id!="20504" && s.id!="50903")) return null;
        switch(s.id) {
            case "43002":case "43003":return calibration.Get(form=="43004" ? (s.id=="43002" ? "43012" : "43013") : s.id);
            case "20502":case "20504":case "41104":case "44304":case "46602":case "50102":case "50403":case "50903":
            case "20503":case "21502":case "21504":case "21702":case "30104":case "30202":
            case "30403":case "41002":case "41502":case "41503":case "41802":case "41902":
            case "42202":case "42602":case "42702":case "44302":case "44802":case "44903":
            case "44904":case "45003":case "46303":case "46802":case "46904":case "48003":
            case "48302":case "48502":case "50002":case "50104":case "50402":case "50602":
            case "50603":case "50702":case "50804":case "51002":return calibration.Get(s.id);
            default:return null;
        }
    }
    void Tune(Definition s) {
        if(calibration && s.restored && s.id.Length==5) {
            NativeRank(s,Actor.Progression.Rank(s.id[4]-'2'));
            if(s.id=="41003") s.warmup=KnifeJump/s.playRate;
            if(s.id=="41004") s.warmup=KnifeSpin/s.playRate;
            if(s.id=="43004") {s.warmup=.4f;s.moveBonus=Actor.Progression.Rank(2)==1 ? .3f : .4f;s.attackHaste=0;}
            if(s.id=="46802") {
                bool bound=Has("46804");
                s.slow=bound ? .70f : .35f;s.debuffDuration=3;
                if(bound) {s.baseDamage=s.secondDamage;s.ad=s.secondAd;s.ap=s.secondAp;s.damageType=2;}
            }
        }
        var data=Projectile(s);
        if(s.id=="42902" && calibration) data=calibration.Get(s.id);
        if(data==null) return;
        if(data.frames.Length>0) s.warmup=data.frames[0];
        if(s.mode=="cone" || s.id=="44304") { FanPattern(s);s.range=data.length; }
        if(s.id=="46602" && pressure<2) return;
        if(s.mode=="line") { s.range=data.length;s.width=2*data.radius; }
        if(s.id=="43003") {
            if(data.id=="43013") { s.radius=data.radius;s.control=1;s.slow=0; }
            else { s.slow=.8f;s.debuffDuration=.8f; }
        }
    }
    void Contact() {
        LastContact=Time.time;
        if(ProjectileContacts++==0) FirstContact=LastContact;
    }
    Vector3 Muzzle(Shot data,Vector3 origin,int barrel=0) {
        if(data.id=="43012" && avatar) FitArmWeapons();
        string bone=data.id=="43012" ? NativeCore ? "Dummy_shoot" : "Dummy_shoot_"+(1+barrel%2) : data.bone;
        if(string.IsNullOrEmpty(bone) || bone.ToLowerInvariant().Contains("ground")) return origin+Vector3.up*.12f;
        var t=player.visual.GetComponentsInChildren<Transform>(true).FirstOrDefault(x=>string.Equals(x.name,bone,StringComparison.OrdinalIgnoreCase));
        return t ? t.position : player.ShotOrigin;
    }
    GameObject Missile(string key,Vector3 pos,Vector3 dir) {
        // Common/20202 is a collider-only object. The animation owns the visible shot.
        GameObject obj;
        if(key=="20202") {
            obj=new GameObject("Flight_20202");
            obj.transform.position=pos;Track(obj);
        } else obj=Show(key,pos,dir,float.PositiveInfinity);
        if(!obj) throw new InvalidOperationException("Missing flight effect "+key);
        if(Flights++==0) FirstLaunch=Time.time;
        LastLaunch=Time.time;
        return obj;
    }
    // Segment-circle entry, ordered by contact distance rather than registration order.
    static float Entry(Vector3 pos,Vector3 dir,float step,CombatUnit u,float radius) {
        var delta=Flat(u.transform.position-pos);
        float along=Vector3.Dot(delta,dir),limit=radius+u.HitRadius;
        float squared=limit*limit-(delta-dir*along).sqrMagnitude;
        if(squared<0) return float.PositiveInfinity;
        float half=Mathf.Sqrt(squared);
        return along+half<0 || along-half>step ? float.PositiveInfinity : Mathf.Max(0,along-half);
    }
    // Lock-on missiles continuously turn toward the target; their speed never scales with the initial distance.
    IEnumerator Home(Shot data,Vector3 start,CombatUnit u,int token,Action<CombatUnit> arrive,GameObject existing=null,float released=-1,Action<float> arrivedAt=null) {
        if(!u || !u.Alive) {Retire(existing);yield break;}
        var pos=start;
        var obj=existing ? existing : Missile(data.model,start,Flat(u.transform.position-start));
        float last=released<0 ? Time.time : Mathf.Min(Time.time,released);
        float until=last+Mathf.Min(data.life,15);
        bool friendly=u==player;
        while(Valid(token) && obj && last<until && u && u.Alive && (friendly || Enemy(u,true))) {
            float begin=last;last=Mathf.Min(until,Time.time);
            float step=data.speed*(last-begin);
            var dest=u.transform.position+Vector3.up*(data.id=="42902" ? 0 : u.aimHeight);
            float distance=FlatDistance(pos,dest);
            if(distance<=step+.0001f) {
                obj.transform.position=dest;Retire(obj);
                if(friendly) ReturnedShots++;else Contact();
                arrivedAt?.Invoke(Mathf.Min(last,begin+distance/Mathf.Max(.001f,data.speed)));
                arrive(u);yield break;
            }
            var dir=Flat(dest-pos).normalized;
            if(dir.sqrMagnitude>.0001f)obj.transform.rotation=Quaternion.LookRotation(dir);
            pos=Vector3.Lerp(pos,dest,step/distance);obj.transform.position=pos;
            yield return null;
        }
        Retire(obj);
    }
    IEnumerator BounceShot(Definition s,Shot data,CombatUnit target,int token) {
        var seen=new HashSet<CombatUnit>();Vector3 point=Muzzle(data,player.transform.position);
        float power=Actor.SpellPower,nextRelease=s.startTime+s.warmup;
        int limit=Mathf.Max(1,s.count);
        float value=Amount(s);
        for(int i=0;i<limit && Valid(token) && Enemy(target);i++) {
            bool arrived=false;
            yield return Home(data,point,target,token,u=>{
                arrived=true;point=u.transform.position+Vector3.up*u.aimHeight;
                seen.Add(u);HitRoster(u,s,value*(1+s.bounceIncrease*i),s.damageType);
            },released:nextRelease,arrivedAt:t=>nextRelease=t);
            if(!arrived || !Valid(token)) yield break;
            var previous=target;
            var others=Area(point,s.bounceRange).Where(u=>u!=previous).OrderBy(u=>seen.Contains(u)).ThenBy(u=>FlatDistance(u.transform.position,point));
            target=others.FirstOrDefault(u=>s.id=="21504" || !seen.Contains(u));
        }
        if(!Valid(token)) yield break;
        if(s.id=="41802" || s.id=="48003") yield return Home(data,point,player,token,u=>{
            if(s.id=="41802") Actor.Progression.Heal(s.heal+power*s.recoveryAp);
            else Barrier(s.shield+power*s.recoveryAp,2);
        },released:nextRelease);
    }
    IEnumerator TargetShot(Definition s,Shot data,CombatUnit target,int token) {
        float value=Amount(s);bool returnShield=s.id=="42702";
        bool arrived=false;var point=Muzzle(data,player.transform.position);
        if(returnShield && Time.time<stanceUntil) value=Secondary(s);
        yield return Home(data,point,target,token,u=>{
            arrived=true;point=u.transform.position+Vector3.up*u.aimHeight;
            if(!returnShield && u.AbsorbSpell(player,s.castId)) return;
            switch(s.id) {
                case "21702":EmitOn(arts.Lookup("217_2_2_1"),u);break;
                case "41902":
                    EmitOn(arts.Lookup("419_2_4"),u,3.2f);SetMark(u,3.2f,1);ApplyPulse(u,s);break;
                case "42602":focus=u;Grant(s);break;
                case "46904":focus=u;s.root=s.silence=0;Barrier(player.maxHealth*.1f,5);break;
                case "50603":spiritLock=u;spiritEnd=Time.time+3;lockVersion++;SetMark(u,3,1);break;
                case "42702":foreach(var other in Area(point,s.radius)) HitRoster(other,s,value,s.damageType);return;
            }
            HitRoster(u,s,value,s.damageType);
        },released:s.startTime+s.warmup);
        if(arrived && returnShield && Valid(token)) yield return Home(data,point,player,token,u=>{Barrier(s.shield+.5f*player.damage,2);Grant(s);});
    }
    IEnumerator Grenade(Definition s,Shot data,Vector3 origin,Vector3 dest,Vector3 dir,int token) {
        bool enhanced=data.id=="43013";
        float damage=enhanced ? Secondary(s) : Amount(s);
        var from=Muzzle(data,origin);
        if(enhanced) {
            from=origin;
        }
        float release=s.startTime+s.warmup;
        float duration=Mathf.Max(.01f,FlatDistance(from,dest)/data.speed);
        var grenade=Missile(data.model,from,dir);
        while(Valid(token) && grenade && Time.time<release+duration) {
            float t=Mathf.Clamp01((Time.time-release)/duration);
            grenade.transform.position=Vector3.Lerp(from,dest,t)+Vector3.up*(enhanced ? 0 : 6*t*(1-t));
            yield return null;
        }
        Retire(grenade);
        // 4301311 damage is attached to destruction 100 ms after reaching the destination.
        if(enhanced) while(Valid(token) && Time.time+.00001f<release+duration+.1f) yield return null;
        if(!Valid(token)) yield break;
        Show(enhanced ? "430_3_7" : "430_3_3",dest,dir);
        foreach(var foe in Area(dest,s.radius)) {
            Contact();if(enhanced) EmitOn(arts.Lookup("430_3_4"),foe,1);
            HitRoster(foe,s,damage,1);
        }
    }
    IEnumerator TidalWater(Vector3 point,float heal,int token) {
        var fx=Show("415_1_1_1",point,Vector3.forward,5);
        float expire=Time.time+5;
        while(Valid(token) && Time.time<expire) {
            var ally=combat.Heroes.FirstOrDefault(a=>a && a.Unit.Alive && a.Unit.team==player.team &&
                a.Unit.health<a.Unit.maxHealth && FlatDistance(point,a.Unit.transform.position)<1.2f);
            if(ally) {
                ally.Progression.Heal(heal+.03f*ally.Unit.maxHealth);break;
            }
            yield return new WaitForSeconds(.1f);
        }
        Retire(fx);
    }
    void FlightHit(Definition s,CombatUnit u,Vector3 origin,float value,float second,bool returning,int index) {
        Contact();
        if(u.AbsorbSpell(player,s.castId)) return;
        int kind=s.damageType;
        switch(s.id) {
            case "20503":
                if(returning) { value=second;kind=2; }
                else if(index==0) { u.tauntUntil=Time.time+1.5f;u.controlSource=player; }
                break;
            case "30202":Knock(u,origin-u.transform.position,Mathf.Max(0,FlatDistance(origin,u.transform.position)-1));break;
            case "41002":
                int before=u.hitsReceived;
                HitRoster(u,s,value,kind);
                if(u.hitsReceived>before) MarkKnife(u);
                return;
            case "44302":
                if(returning) value=second;
                if(ConsumeBlade(u)) u.stunUntil=Mathf.Max(Time.time+1,u.stunUntil);
                break;
            case "44304":if(ConsumeBlade(u)) Actor.Progression.Heal(value);break;
            case "44802":
                if(returning) ApplyPulse(u,s);
                else {
                    var outbound=s.Copy();outbound.slow=0;
                    HitRoster(u,outbound,value,kind);
                    return;
                }
                break;
            case "44903":HunterMark(u);break;
            case "45003":SetMark(u,6,1);break;
            case "46303":SetMark(u,5,1);ApplyPulse(u,s);break;
            case "48302":ApplyPulse(u,s);break;
            case "48502":if(index>0) value=second;break;
            case "50402":corrosion[u]=Time.time+5.2f;ApplyPulse(u,s);u.Slow(.99f,2);EmitOn(arts.Lookup("504_2_4"),u,5.2f);break;
            case "50602":u.Slow(Mathf.Min(.95f,.2f*Stack(u,5,1)),1);break;
            case "50702":if(Marks(u)>0) value*=1.5f;s.duration=3;Grant(s);break;
            case "50804":u.weaken=.3f;u.weakenUntil=Time.time+3;break;
            case "51002":if(index==0 && !returning) {focus=u;SetMark(u,3,1);}ready[1]-=2;break;
        }
        HitRoster(u,s,value,kind);
    }
}
