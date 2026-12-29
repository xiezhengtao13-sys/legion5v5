using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Shot=BattleCalibration.Shot;

public sealed partial class HeroSkills {
    struct Crossed {
        public CombatUnit unit;
        public float distance;
    }
    public int WaterDrops {get;private set;}
    internal int BotRedirects {get;private set;}
    public int LiveMissiles {get;private set;}
    IEnumerator Launch(Definition s,Shot data,CombatUnit target,Vector3 origin,Vector3 dir,Vector3 dest,int token) {
        switch(s.id) {
            case "20502":case "20504":case "50102":
                yield return SeekVolley(s,data,origin,dest,token);yield break;
            case "50403": yield return Vortex(s,data,origin,dest,dir,token);yield break;
            case "41104": yield return ChargeWave(s,data,origin,dest,dir,token);yield break;
            case "50903":
                if(s.phase==1) {
                    yield return Slide(origin,dest,.4f,token);
                    if(Valid(token)) foreach(var u in Area(player.transform.position,s.radius)) HitRoster(u,s,Amount(s),0);
                } else {
                    s.root=0;
                    StartCoroutine(Trace(s,data,origin,dir,Muzzle(data,origin),token,null));
                    yield return Slide(origin,origin-dir*6,.4f,token);
                }
                yield break;
            case "46602":
                if(pressure<2) {
                    var struck=Line(origin,dir,s.range,s.width);
                    bool hit=false;
                    foreach(var u in struck) { HitRoster(u,s,Amount(s),0);hit=true; }
                    if(hit) pressure++;
                    yield break;
                }
                pressure=0;s.control=1;break;
            case "44304":
                player.invisibleUntil=Time.time+s.duration;Grant(s);break;
        }
        if(s.mode=="bounce") {yield return BounceShot(s,data,target,token);yield break;}
        if(s.mode=="target") {yield return TargetShot(s,data,target,token);yield break;}
        if(s.id=="43003") {yield return Grenade(s,data,origin,dest,dir,token);yield break;}
        if(s.id=="50104") Mana=0;
        if(s.id=="50804") s.root=0;
        if(s.id=="50602") s.slow=0;
        if(s.id=="50002") s.knockback=0;
        if(s.id=="43002") {
            float start=s.startTime;
            player.motionUntil=start+data.frames[data.frames.Length-1]+.15f;
            float captured=data.id=="43012" ? Secondary(s) : Amount(s);
            for(int i=0;i<data.frames.Length && Valid(token);i++) {
                while(Valid(token) && Time.time-start+.00001f<data.frames[i]) yield return null;
                if(!Valid(token) || player.AttackLocked) yield break;
                var muzzle=Muzzle(data,player.transform.position,i);
                StartCoroutine(Trace(s,data,player.transform.position,dir,muzzle,token,null,captured,start+data.frames[i]));
            }
            yield break;
        }
        var from=Muzzle(data,origin);
        if(s.id=="42202") {Show("422_2_4",origin,dir);Knock(player,-dir,2);}
        if(s.mode=="cone" || s.id=="44304") {
            // The middle ray follows the cursor. The lateral rays test collisions independently.
            var shared=new[]{new HashSet<CombatUnit>(),new HashSet<CombatUnit>()};
            for(int i=0;i<s.count;i++) {
                float angle=s.angle==360 ? 360f*i/s.count : s.angle*(i/(s.count-1f)-.5f);
                Vector3 v=Quaternion.Euler(0,angle,0)*dir;
                StartCoroutine(Trace(s,data,origin,v,from,token,shared));
            }
        } else yield return Trace(s,data,origin,dir,from,token,null);
    }
    IEnumerator Trace(Definition s,Shot data,Vector3 origin,Vector3 dir,Vector3 muzzle,int token,HashSet<CombatUnit>[] shared,float captured=-1,float released=-1) {
        string id=s.id;
        bool turn=id=="44802" || id=="20503" || id=="51002" || id=="44302" || id=="44304";
        int maximum=id=="30202" || id=="30104" ? 1 : id=="48502" ? 3 : data.limit<=0 ? int.MaxValue : data.limit;
        float value=data.id=="43012" ? Secondary(s) : Amount(s),second=Secondary(s);
        if(captured>=0) value=captured;
        if(id=="41104") value=second;
        if(id=="50903") value=second;
        var key=data.model;
        var obj=Missile(key,muzzle,dir);LiveMissiles++;
        var crossed=new List<Crossed>();
        var seen=new HashSet<CombatUnit>();
        var pushed=new List<CombatUnit>();
        var pos=origin;
        // Integrate the partial first frame after the animation event. Secondary waves
        // from a dash instead start when the dash actually collides.
        if(released<0 && id!="41104" && s.startTime>0)
            released=Mathf.Clamp(s.startTime+s.warmup,Time.time-Time.deltaTime,Time.time);
        float last=released<0 ? Time.time : released,until=last+data.life;
        int initialVersion=lockVersion;
        float height=Mathf.Clamp(muzzle.y-origin.y,.1f,2.25f);
        int water=0;
        bool consumed=false;
        for(int leg=0;leg<(turn ? 2 : 1) && Valid(token) && obj && !consumed;leg++) {
            bool back=leg==1;
            if(back && id=="44304") {
                while(Valid(token) && Time.time<until-data.life+2.5f && player.Invisible) yield return null;
                last=Time.time;
            }
            if(back) { seen.Clear();dir=-dir; }
            // The hammer retraces the cast line, even when its owner has moved.
            float reach=back && id!="44802" ? FlatDistance(pos,player.transform.position) : data.length;
            float traveled=0;
            bool firstStep=true;
            while(obj && Valid(token) && last<until && traveled<reach) {
                // Include the fraction of the release frame that remains after the event.
                if(!firstStep && Time.time<=last) yield return null;
                if(!obj || !Valid(token)) yield break;
                if(Time.time<last) { yield return null;continue; }
                if(id=="50602" && initialVersion!=lockVersion && Time.time<spiritEnd && Enemy(spiritLock)) {
                    Redirects++;BotRedirects++;
                    yield return Home(calibration.Get("5060211"),obj.transform.position,spiritLock,token,
                        u=>HitRoster(u,s,value,s.damageType),obj);
                    LiveMissiles--;yield break;
                }
                float frameEnd=Mathf.Min(until,Time.time);
                float available=data.speed*(frameEnd-last);
                float step=Mathf.Min(reach-traveled,available);
                if(step<=0 && !firstStep) continue;
                firstStep=false;
                // Preserve sub-frame time at the turn, including short return paths.
                last=step<available ? frameEnd-(available-step)/data.speed : frameEnd;
                if(back && id!="44802") {
                    var delta=Flat(player.transform.position-pos);
                    if(delta.sqrMagnitude<.01f) break;
                    dir=delta.normalized;step=Mathf.Min(step,delta.magnitude);
                    reach=traveled+delta.magnitude;
                }
                crossed.Clear();
                foreach(var u in Targets()) {
                    if(!u || !u.Alive || seen.Contains(u)) continue;
                    if(id=="30104" && u.actor && u.actor.Skills && u.team==player.team && Entry(pos,dir,step,u,data.radius)<=step) {
                        u.actor.Skills.shipGuard=Time.time+6;u.actor.Skills.Buff(.5f,0,6);seen.Add(u);continue;
                    }
                    if(!Enemy(u)) continue;
                    float distance=Entry(pos,dir,step,u,data.radius);
                    if(distance<=step) crossed.Add(new Crossed{unit=u,distance=distance});
                }
                if(crossed.Count>1) crossed.Sort((x,y)=>x.distance.CompareTo(y.distance));
                foreach(var pair in crossed) {
                    var u=pair.unit;
                    if(!Enemy(u)) continue;
                    int index=seen.Count;seen.Add(u);
                    bool stop=id=="30104" || seen.Count>=maximum || (id=="50702" && u.kind==CombatUnit.Kind.Hero);
                    if(stop) { step=pair.distance;consumed=true; }
                    if(id!="42202" && id!="48302" && id!="30104" && (shared==null || shared[leg].Add(u))) {
                        FlightHit(s,u,origin,value,second,back,index);
                        if(id=="50002" && u.Alive) pushed.Add(u);
                    }
                    if(stop) break;
                }
                if(pushed.Count>0) foreach(var u in pushed) if(Enemy(u)) Knock(u,dir,step);
                pos+=step*dir;traveled+=step;
                if(id=="41503") {
                    while(water<4 && traveled>=3*water) {
                        StartCoroutine(TidalWater(origin+dir*(3*water),15*Actor.Progression.Rank(1)+.2f*Actor.SpellPower,token));
                        WaterDrops++;water++;
                    }
                }
                obj.transform.position=back ? pos+Vector3.up*height :
                    Vector3.Lerp(muzzle,pos+Vector3.up*height,Mathf.Clamp01(traveled/1.25f));
                if(dir.sqrMagnitude>.0001f)obj.transform.rotation=Quaternion.LookRotation(dir);
                if(consumed) break;
            }
            if(back) ReturnedShots++;
        }
        Retire(obj);LiveMissiles--;
        if(!Valid(token)) yield break;
        if(id=="42202" || id=="48302" || id=="30104") {
            float radius=id=="48302" ? 2 : 3;
            if(id=="48302") Show("483_2_3",pos,dir);
            if(id=="30104") Show("301_4_1",pos,dir);
            foreach(var u in Area(pos,radius)) FlightHit(s,u,origin,value,second,false,0);
        }
    }
}
