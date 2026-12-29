using System.Collections;
using System.Linq;
using UnityEngine;
using UnityEngine.AI;
using Shot=BattleCalibration.Shot;

public sealed partial class HeroSkills {
    IEnumerator Slide(Vector3 origin,Vector3 end,float duration,int token) {
        if(NavMesh.Raycast(origin,end,out var obstruction,NavMesh.AllAreas))
            end=Vector3.MoveTowards(obstruction.position,origin,.2f);
        float start=Time.time;
        Dashing=true;
        while(Valid(token) && Time.time-start<duration && !player.AttackLocked) {
            Teleport(Vector3.Lerp(origin,end,(Time.time-start)/duration));
            yield return null;
        }
        if(Valid(token) && !player.AttackLocked) Teleport(end);
        Dashing=false;
    }
    IEnumerator ChargeWave(Definition s,Shot data,Vector3 origin,Vector3 dest,Vector3 dir,int token) {
        float distance=Mathf.Min(8,FlatDistance(origin,dest));
        var impact=Targets().Where(u=>Enemy(u)).Select(u=>new Crossed {unit=u,distance=Entry(origin,dir,distance,u,s.width*.5f)})
            .Where(x=>x.distance<=distance).OrderBy(x=>x.distance).FirstOrDefault();
        if(impact.unit) distance=impact.distance;
        yield return Slide(origin,origin+dir*distance,distance/10,token);
        if(!Valid(token) || !Enemy(impact.unit) || player.AttackLocked) yield break;
        var pos=player.transform.position;
        if(FlatDistance(pos,impact.unit.transform.position)>s.width*.5f+impact.unit.HitRadius+.25f) yield break;
        impact.unit.stunUntil=Time.time+2;
        HitRoster(impact.unit,s,Amount(s),1);
        var wave=s.Copy();wave.control=0;
        StartCoroutine(Trace(wave,data,pos,dir,Muzzle(data,pos),token,null));
        yield return Slide(pos,pos-dir*6,.6f,token);
    }
    IEnumerator Vortex(Definition s,Shot data,Vector3 origin,Vector3 dest,Vector3 dir,int token) {
        var field=calibration.Get("5040321");
        yield return FlyArt(data.model,Muzzle(data,origin),dest,data.speed,null,token,1.5f);
        if(!Valid(token)) yield break;
        Show(field.model,dest,dir,field.life);
        float start=Time.time;
        for(int tick=0;tick<4;tick++) {
            while(Valid(token) && Time.time-start<tick) yield return null;
            if(!Valid(token)) yield break;
            foreach(var u in Area(dest,field.radius)) {
                Contact();
                if(tick>0) {
                    float gap=FlatDistance(dest,u.transform.position);
                    if(gap>.05f) Knock(u,dest-u.transform.position,Mathf.Min(gap,1));
                }
                HitRoster(u,s,tick==0 ? Amount(s) : Secondary(s),1);
            }
        }
    }
    IEnumerator SeekVolley(Definition s,Shot data,Vector3 origin,Vector3 dest,int token) {
        bool dash=s.id=="20504",curse=s.id=="50102";
        if(dash) yield return Slide(origin,dest,.5f,token);
        if(!Valid(token)) yield break;
        float start=Time.time;
        // 501026x uses a 300 ms pulse, 2050301 creates three spirits in a 240 degree arc.
        for(int i=0;i<(curse ? 17 : dash ? 1 : 3);i++) {
            float at=curse ? i*.3f : i*.14f;
            while(Valid(token) && Time.time-start<at) yield return null;
            if(!Valid(token)) yield break;
            var candidates=Area(player.transform.position,s.radius).ToArray();
            if(candidates.Length==0) {
                if(!curse && !dash && Time.time-start<data.life) { i--;yield return new WaitForSeconds(.1f); }
                continue;
            }
            var foe=curse ? candidates[Random.Range(0,candidates.Length)] :
                candidates.OrderByDescending(u=>u.kind==CombatUnit.Kind.Hero).ThenBy(u=>FlatDistance(player.transform.position,u.transform.position)).First();
            var source=Muzzle(data,player.transform.position);
            if(!curse && !dash) source+=Quaternion.Euler(0,120*(i-1),0)*player.transform.forward*.6f;
            float normal=Amount(s),extra=Secondary(s);
            StartCoroutine(Home(data,source,foe,token,u=>{
                if(dash && s.phase==1) { u.tauntUntil=Time.time+1.5f;u.controlSource=player; }
                bool boosted=curse && Marks(u)>0;
                HitRoster(u,s,boosted ? extra : normal,s.damageType);
                if(curse) Actor.Progression.Heal(s.heal*(boosted ? 1.3f : 1));
            }));
        }
    }
}
