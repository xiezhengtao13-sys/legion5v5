using UnityEngine;
using UnityEngine.AI;

// Movement, attacks, skills, damage and displacement interrupt a channel.
public sealed partial class HeroActor {
    public const float RecallSeconds=6,TeleportSeconds=4,FlashCooldown=90,TeleportCooldown=120,FlashRange=5;
    float finishAt,flashAt,teleportAt,noticeAt;
    int hitStamp,castStamp;
    Vector3 startPoint,anchor;
    CombatUnit tower;
    TeamVision.Eye ward;
    bool teleport;
    string notice="";
    public int TravelAim {get;private set;} // 1 flash, 2 teleport
    public bool Travelling=>finishAt>0;
    public float FlashCD=>Mathf.Max(0,flashAt-Time.time);
    public float TeleportCD=>Mathf.Max(0,teleportAt-Time.time);
    public float Progress=>1-Mathf.Clamp01((finishAt-Time.time)/(teleport ? TeleportSeconds : RecallSeconds));
    public string TravelText=>Travelling ? (teleport ? "传送  " : "回城  ")+Mathf.Max(0,finishAt-Time.time).ToString("0.0")+" 秒 · 移动或受伤中断" :
        TravelAim==2 ? "点击己方塔或眼位传送 · 可点小地图" : TravelAim==1 ? "点击地面闪现 · 最远 5 米" : Time.time<noticeAt ? notice : "";
    void ResetTravel(){finishAt=flashAt=teleportAt=noticeAt=0;TravelAim=0;tower=null;ward=null;}
    bool Feedback(string text){notice=text;noticeAt=Time.time+1.6f;return false;}
    public void CancelTravel(){
        if(Travelling)Feedback("吟唱中断");
        finishAt=0;TravelAim=0;tower=null;ward=null;
    }
    bool Available()=>Active && !Combat.ShoppingTime && !Combat.Paused && Unit.Alive && Navigable && !Unit.MovementLocked && !Unit.AttackLocked &&
        Time.time>=Unit.tauntUntil && Time.time>=Unit.silenceUntil &&
        (!Skills || !Skills.Dashing && !Skills.Channeling && !Skills.Busy && !Skills.Spinning && !Skills.LockRecall);
    public void AimTravel(int mode){
        if(TravelAim==mode){CancelTravel();return;}
        if(!Available() || (mode==1 ? FlashCD : TeleportCD)>0){Feedback("当前无法使用");return;}
        CancelTravel();Combat.Sight?.CancelEye();Skills?.CancelAim();TravelAim=mode;
    }
    public bool Recall(){
        if(Travelling && !teleport){CancelTravel();return false;}
        if(!Available())return Feedback("当前无法回城");
        BeginTravel(null,null);return true;
    }
    void BeginTravel(CombatUnit building,TeamVision.Eye eye){
        Stop();Skills?.CancelAim();
        if(Unit.player)Combat.Sight?.CancelEye();
        tower=building;ward=eye;teleport=building!=null || eye!=null;
        anchor=building ? building.transform.position : eye!=null ? eye.point : Unit.spawn;
        startPoint=transform.position;hitStamp=Unit.hitsReceived;castStamp=Skills ? Skills.Casts : 0;
        finishAt=Time.time+(teleport ? TeleportSeconds : RecallSeconds);
        Unit.Pose("stand",true);
    }
    public bool TravelTo(Vector3 point,bool mini=false){
        int mode=TravelAim;TravelAim=0;
        if(mode==1)return Flash(point);
        if(mode!=2 || !Available() || TeleportCD>0)return false;
        float closest=mini ? 9 : 4;
        CombatUnit building=null;TeamVision.Eye eye=null;
        foreach(var u in Combat.structures.Units) {
            if(!u || u.team!=Unit.team || !u.Alive || u.kind!=CombatUnit.Kind.Tower)continue;
            float d=LegionMatch.Dist(point,u.transform.position);
            if(d<closest){closest=d;building=u;}
        }
        if(Combat.Sight!=null)foreach(var e in Combat.Sight.eyes){
            if(e.team!=Unit.team || e.expires<=Time.time)continue;
            float d=LegionMatch.Dist(point,e.point);
            if(d<closest){closest=d;eye=e;building=null;}
        }
        if(!building && eye==null){Feedback("需要己方防御塔或眼位");return false;}
        BeginTravel(building,eye);return true;
    }
    public bool Flash(Vector3 point){
        if(!Available() || FlashCD>0)return Feedback("闪现暂不可用");
        var from=transform.position;var dir=point-from;dir.y=0;
        var requested=from+Vector3.ClampMagnitude(dir,FlashRange);
        if(!NavMesh.SamplePosition(requested,out var hit,1.1f,NavMesh.AllAreas) ||
            LegionMatch.Dist(hit.position,from)>FlashRange+.01f || LegionMatch.Dist(hit.position,from)<.25f)return Feedback("落点不可达");
        Stop();Skills?.CancelAim();if(Unit.player)Combat.Sight?.CancelEye();
        if(!Agent.Warp(hit.position))return Feedback("闪现失败");
        flashAt=Time.time+FlashCooldown;Feedback("闪现");return true;
    }
    bool TickTravel(){
        if(!Available() || Unit.hitsReceived!=hitStamp || Skills && Skills.Casts!=castStamp ||
            (transform.position-startPoint).sqrMagnitude>.04f ||
            teleport && (ward!=null ? Combat.Sight==null || !Combat.Sight.eyes.Contains(ward) || ward.expires<=Time.time :
                !tower || !tower.Alive || tower.team!=Unit.team)){
            CancelTravel();return false;
        }
        if(Time.time<finishAt)return true;
        var dest=anchor;
        finishAt=0;
        if(teleport){
            if(tower)dest+=(Unit.spawn-anchor).normalized*(tower.HitRadius+1.1f);
            if(!NavMesh.SamplePosition(dest,out var hit,3,NavMesh.AllAreas))return Feedback("传送落点不可达");
            dest=hit.position;
        }
        tower=null;ward=null;
        if(!Agent.Warp(dest))return Feedback("落点不可达");
        Halt();if(teleport)teleportAt=Time.time+TeleportCooldown;
        if(Unit.player)Combat.selection.rig.SetOverview(false);
        Feedback(teleport ? "传送完成" : "已回到泉水");return true;
    }
}
