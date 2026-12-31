using UnityEngine;

public sealed partial class CombatDemo {
    int confirmAction;
    bool attackWalking,orderAttack;
    Vector3 destination,orderPoint;
    float scanAt,orderUntil,feedbackUntil;
    string feedback;
    internal string Feedback=>Time.unscaledTime<feedbackUntil ? feedback : "";
    void Notify(string text){feedback=text;feedbackUntil=Time.unscaledTime+1.55f;}
    void MarkOrder(Vector3 point,bool attack){
        orderPoint=point;orderAttack=attack;orderUntil=Time.unscaledTime+.45f;
    }
    void DrawOrder(){
        if(Time.unscaledTime>=orderUntil || selection.rig.Overview)return;
        var at=demo.view.WorldToScreenPoint(orderPoint);
        if(at.z<=0 || UnderPanel(at))return;
        float t=(orderUntil-Time.unscaledTime)/.45f,offset=6+12*t;
        var old=GUI.color;
        GUI.color=orderAttack ? new Color(1,.49f,.24f,Mathf.Min(1,t*4)) : new Color(.35f,1,.79f,Mathf.Min(1,t*4));
        for(int i=-1;i<=1;i+=2){
            GUI.DrawTexture(new Rect(at.x+i*offset-1,Screen.height-at.y-5,3,10),Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(at.x-5,Screen.height-at.y+i*offset-1,10,3),Texture2D.whiteTexture);
        }
        GUI.color=old;
    }
    // Snapshot the cursor on key-down. Only one short-lived intent may be pending.
    enum InputOrder { None, Move, Attack, Cast, Advance }
    InputOrder waiting;
    float expires,dragAt,windStarted,bountyUntil;
    bool dragging;
    Vector3 queuedPoint;
    CombatUnit queuedTarget,finisher;
    int queuedSlot;
    void DropInput(){waiting=InputOrder.None;queuedTarget=null;dragging=false;}
    void ClearOrders(){DropInput();attackWalking=false;finisher=null;}
    void FinishSingleAttack(){
        if(!finisher)return;
        if(AttackTarget!=finisher){finisher=null;return;}
        if(!finisher.Alive || !Seen(0,finisher) || !InRange(Player,finisher) ||
           !Player.WindingUp && LastHitMargin(finisher)>0){
            Player.actor.Stop();finisher=null;
        }
    }
    bool CanQueue()=>Player.Alive && !Player.AttackLocked && Time.time>=Player.tauntUntil &&
        skills && !skills.Channeling && !skills.Spinning && !Player.actor.Travelling;
    void Queue(InputOrder kind,Vector3 point,CombatUnit target=null,int slot=-1){
        waiting=kind;queuedPoint=point;queuedTarget=target;queuedSlot=slot;
        expires=Time.time+(kind==InputOrder.Cast ? .18f : .28f);
    }
    void DesktopCast(int slot){
        DropInput();
        if(!selection.rig.ProjectGround(Input.mousePosition,demo.spawn.y,out var point)){Notify("请指向战场");return;}
        var target=Pick(Input.mousePosition);
        if(CanQueue() && skills.Remaining(slot)<=.16f && (skills.Busy || skills.Dashing || skills.Remaining(slot)>0)){
            Queue(InputOrder.Cast,point,target,slot);skills.CancelAim();return;
        }
        if(Player.actor.Cast(slot,point,target))ClearOrders();else Notify(skills.Message);
    }
    void GroundOrder(Vector3 point,CombatUnit target,bool advance){
        waiting=InputOrder.None;
        if(CanQueue() && (skills.Busy || skills.Dashing)){
            Queue(advance ? InputOrder.Advance : target ? InputOrder.Attack : InputOrder.Move,point,target);return;
        }
        finisher=null;
        if(advance)AttackMove(point,target);
        else if(target)Attack(target);
        else Move(point);
    }
    void FlushOrder(){
        if(waiting==InputOrder.None)return;
        if(Time.time>expires || !CanQueue() || skills.ArmedSlot>=0 || Player.actor.TravelAim>0 ||
           Sight!=null && Sight.armed || progression && progression.ShopOpen){waiting=InputOrder.None;return;}
        if(skills.Busy || skills.Dashing || waiting==InputOrder.Cast && skills.Remaining(queuedSlot)>0)return;
        var kind=waiting;waiting=InputOrder.None;
        if(kind==InputOrder.Cast){
            if(!object.ReferenceEquals(queuedTarget,null) && (!queuedTarget || !queuedTarget.Alive || !Seen(Player.team,queuedTarget)))return;
            if(Player.actor.Cast(queuedSlot,queuedPoint,queuedTarget))ClearOrders();else Notify(skills.Message);
        }else if(kind!=InputOrder.Attack || queuedTarget && queuedTarget.Alive)
            GroundOrder(queuedPoint,queuedTarget,kind==InputOrder.Advance);
        queuedTarget=null;
    }
    // Estimate the next basic impact using allied projectiles already committed to this wave.
    float LastHitMargin(CombatUnit creep){
        float hit=skills ? skills.PreviewAuto() : Player.damage;
        bool pure=Player.actor && Player.actor.Loadout.heroId=="508";
        hit=ResolveDamage(Player,creep,pure ? hit*.8f : hit,pure ? 2 : 0,null,true);
        if(!structures || creep.health>hit*4)return creep.health-hit;
        float delay=Player.pendingTarget==creep ? Mathf.Max(0,Player.strikeAt-Time.time) :
            (Player.WindingUp ? 0 : Mathf.Max(0,Player.nextAttackAt-Time.time))+Mathf.Min(rules.windup,Player.interval*.35f);
        float dist=LegionMatch.Dist(Player.transform.position,creep.transform.position);
        if(Player.shotSpeed>0)delay+=dist/(Player.actor.Loadout.heroId=="430" ? 30 : Player.shotSpeed);
        float before=creep.health-IncomingBasic(creep,Player.team,Mathf.Min(delay,1.6f),Player);
        return before<=0 ? float.PositiveInfinity : before-hit;
    }
    void LastHit(Vector3 point){
        CombatUnit best=null;
        float nearest=float.PositiveInfinity;
        foreach(var unit in World){
            if(!unit || unit.kind!=CombatUnit.Kind.Minion || unit.team!=1 || !unit.Alive || !unit.targetCollider ||
               !Seen(0,unit) || !CanDamage(Player,unit) || !InRange(Player,unit))continue;
            float d=LegionMatch.Dist(point,unit.transform.position);
            if(d<nearest && LastHitMargin(unit)<=0){best=unit;nearest=d;}
        }
        if(best){
            if(skills.Busy || skills.Dashing || skills.Channeling || Player.AttackLocked){Notify("当前无法补刀");return;}
            ClearOrders();if(Attack(best)){finisher=best;feedbackUntil=0;}
        }
        else if(!finisher && Time.time>=bountyUntil)Notify("射程内没有可补刀的小兵");
    }
    CombatUnit AttackCandidate(Vector3 point){
        CombatUnit best=null;
        float distance=float.MaxValue;
        foreach(var unit in World){
            if(!unit || unit.team==Player.team || !unit.Alive || !unit.targetCollider ||
                unit.kind==CombatUnit.Kind.Fountain || unit.team==2 && LegionMatch.Dist(unit.transform.position,point)>2)continue;
            float d=LegionMatch.Dist(unit.transform.position,point);
            if(d>=distance || LegionMatch.Dist(Player.transform.position,unit.transform.position)>Player.range+unit.targetCollider.radius ||
                !Seen(Player.team,unit) || !CanDamage(Player,unit) || !InRange(Player,unit))continue;
            best=unit;distance=d;
        }
        return best;
    }
    void AttackMove(Vector3 point,CombatUnit direct){
        if(!Player.Alive)return;
        dragging=false;
        if(direct && direct.Alive && CanDamage(Player,direct)){Attack(direct);return;}
        var target=AttackCandidate(point);
        if(target){Attack(target);return;}
        if(!Move(point))return;
        attackWalking=true;destination=point;scanAt=Time.time+.08f;MarkOrder(point,true);
    }
    void TickAttackMove(){
        var a=Player.actor;
        if(!Player.Alive || !a || a.Travelling || !a.Navigable || a.AttackTarget || structures && structures.MatchEnded){
            attackWalking=false;return;
        }
        if(Time.time<scanAt)return;
        scanAt=Time.time+.08f;
        var target=AttackCandidate(destination);
        if(target)Attack(target);
        else if(!a.Agent.pathPending && (!a.Agent.hasPath || a.Agent.remainingDistance<.3f))attackWalking=false;
    }
}
