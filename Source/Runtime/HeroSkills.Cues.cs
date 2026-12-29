using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

public sealed partial class HeroSkills {
    public int CueCount { get; private set; }
    public int Flights { get; private set; }
    public int SeedBursts { get; private set; }
    public int Traps { get; private set; }
    readonly Dictionary<CombatUnit,GameObject> seeds=new Dictionary<CombatUnit,GameObject>();
    float prisonUntil,prisonReduction;
    Vector3 prisonCenter;
    void ClearCues() {
        seeds.Clear();CueCount=Flights=SeedBursts=Traps=0;prisonUntil=0;
    }
    IEnumerator FrameArt(BattleArts.Cue cue,Vector3 pos,Vector3 dir,int token,int moveToken,float windup) {
        float due=Time.time+cue.time;
        while(Valid(token) && Time.time+.00001f<due) yield return null;
        if(!Valid(token) || (cue.time<windup && moveToken!=movement)) yield break;
        var spec=arts.Lookup(cue.key);
        if(!cue.bind) Show(cue.key,pos,dir);
        else EmitOn(new DemoEffects.Spec{id=spec.id,prefab=spec.prefab,scale=spec.scale,duration=spec.duration,bone=cue.bone},player);
        CueCount++;
    }
    // A projectile is retired by its own flight, even if the caster starts another action.
    IEnumerator FlyArt(string key,Vector3 start,Vector3 end,float speed,CombatUnit target,int token,float arc=0) {
        float time=Mathf.Max(.055f,FlatDistance(start,end)/Mathf.Max(speed,1));
        var go=Show(key,start,end-start,time+.15f);
        if(!go) yield break;
        Flights++;
        float begin=Time.time;
        while(Valid(token) && go && Time.time-begin<time) {
            if(target && target.Alive) end=target.transform.position+Vector3.up*target.aimHeight;
            float f=(Time.time-begin)/time;
            go.transform.position=Vector3.Lerp(start,end,f)+Vector3.up*(4*arc*f*(1-f));
            yield return null;
        }
        Retire(go);
    }
    void ObjectArt(Definition s,Vector3 origin,Vector3 dir,Vector3 dest,CombatUnit target,int token) {
        var row=arts.Skill(s.id);
        if(row==null || row.objects.Length==0) return;
        var body=row.objects[0];string key=body.key;
        if(s.id=="43002" && form=="43004") body=row.objects[1];
        if(s.mode=="line" || s.mode=="cone") {
            if(body.Velocity<=0) { Show(key,origin,dir,Mathf.Min(4,body.Life));return; }
            float y=body.ObjectDummy.ToLowerInvariant().Contains("ground") ? .12f : .85f;
            int count=s.mode=="cone" ? 3 : 1;
            for(int i=0;i<count;i++) {
                Vector3 v=Quaternion.Euler(0,(i-(count-1)*.5f)*s.angle*.4f,0)*dir;
                var start=origin+Vector3.up*y;
                StartCoroutine(FlyArt(body.key,start,start+v*s.range,body.Velocity,null,token));
            }
        } else if(s.mode=="zone") {
            if(body.MoveType=="8") StartCoroutine(FlyArt(key,player.ShotOrigin,dest,body.Velocity,null,token,1.5f));
            else Show(key,dest,dir,Mathf.Min(s.duration,body.Life));
        } else if(s.mode=="self" && body.Velocity==0) Show(key,origin,dir,Mathf.Min(s.duration,body.Life));
        else if(s.mode=="target" && target && body.Velocity>0 && s.id!="46804")
            StartCoroutine(FlyArt(key,player.ShotOrigin,target.transform.position,body.Velocity,target,token));
    }
    IEnumerator PlantSeed(Definition s,CombatUnit u,int token) {
        if(!Enemy(u)) yield break;
        if(calibration) {
            bool arrived=false;
            yield return Home(calibration.Get(s.id),player.ShotOrigin,u,token,hit=>arrived=true);
            if(!arrived) yield break;
        } else yield return FlyArt("412_2_1",player.ShotOrigin,u.transform.position,19,u,token);
        if(!Valid(token) || !Enemy(u)) yield break;
        Detonate(u);
        var fx=EmitOn(arts.Lookup("412_2_2"),u,4.15f);
        seeds[u]=fx;
        for(int n=0;n<4;n++) {
            if(!Valid(token) || !Enemy(u,true) || !seeds.TryGetValue(u,out var mark) || mark!=fx) yield break;
            u.Slow(s.slow,1);HitRoster(u,s,Amount(s),1,false);
            yield return new WaitForSeconds(1);
        }
        if(Valid(token) && u && seeds.TryGetValue(u,out var pending) && pending==fx) Detonate(u);
    }
    void Detonate(CombatUnit u) {
        if(!u || !seeds.TryGetValue(u,out var fx)) return;
        seeds.Remove(u);Retire(fx);SeedBursts++;
        var s=loadout.skills[0];var point=u.transform.position;
        Show("412_2_4",point,Vector3.forward);
        foreach(var foe in Area(point,2.5f)) {
            HitRoster(foe,s,Secondary(s),1,false);
            foe.stunUntil=Mathf.Max(foe.stunUntil,Time.time+s.control);
            EmitOn(arts.Lookup("412_2_3"),foe,s.control);
        }
    }
    IEnumerator Prison(Definition s,Vector3 point,Vector3 dir,int token) {
        EmitOn(arts.Lookup("412_4_2"),player);
        Block(Show("412_4_3",point,dir,4),false,point);
        prisonCenter=point;prisonUntil=Time.time+3.2f;prisonReduction=s.mitigation;
        var ticks=new Dictionary<CombatUnit,int>();
        float start=Time.time;
        for(int i=0;i<5;i++) {
            while(Valid(token) && Time.time<start+.7f*i) yield return null;
            if(!Valid(token)) yield break;
            foreach(var u in Area(point,3.5f)) {
                Detonate(u);ticks.TryGetValue(u,out int n);ticks[u]=n+1;
                HitRoster(u,s,Amount(s)*(1+.1f*n),1);
            }
        }
    }
}
