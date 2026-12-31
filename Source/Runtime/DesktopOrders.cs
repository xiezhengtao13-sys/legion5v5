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
    // One queued cast plus one follow-up order. A newer cast supersedes an older one.
    enum InputOrder { None, Move, Attack, Advance }
    InputOrder waiting;
    float expires,dragAt,windStarted,bountyUntil,castExpiry,heldSince,kiteScan,kitePath;
    bool dragging,holdA;
    Vector3 queuedPoint,castPoint,kiteDestination;
    CombatUnit queuedTarget,finisher,castTarget;
    int queuedSlot=-1;
    internal bool Striding=>holdA && Time.time-heldSince>=.16f;
    internal int BufferedSkill=>queuedSlot;
    void DropInput(){
        waiting=InputOrder.None;queuedSlot=-1;queuedTarget=castTarget=null;
        dragging=holdA=false;
    }
    void ClearOrders(){DropInput();attackWalking=false;finisher=null;}
    void StartStride(Vector3 point){
        GroundOrder(point,Pick(Input.mousePosition),true);
        holdA=true;heldSince=Time.time;kiteScan=kitePath=0;
    }
    void TickStride(bool field){
        if(!holdA)return;
        if(!Input.GetKey(KeyCode.A) || !Player.Alive || !skills || Player.actor.Travelling ||
           skills.ArmedSlot>=0 || Player.actor.TravelAim>0 || Sight!=null && Sight.armed ||
           progression && progression.ShopOpen){holdA=false;return;}
        if(!Striding || !field || queuedSlot>=0 || waiting!=InputOrder.None || Player.WindingUp ||
           !skills.AutoAllowed || Time.time<Player.tauntUntil || Time.time<kiteScan)return;
        if(!selection.rig.ProjectGround(Input.mousePosition,demo.spawn.y,out var point))return;
        attackWalking=false;
        var actor=Player.actor;
        float now=Time.time;
        // A held command never chases an enemy outside basic attack range.
        if(now>=Player.nextAttackAt && now>=Player.disarmUntil){
            var best=AttackCandidate(point);
            if(best){
                if(actor.AttackTarget!=best)Attack(best);
                kiteScan=now+.025f;return;
            }
        }
        kiteScan=Mathf.Min(now+.055f,Mathf.Max(now+.012f,Player.nextAttackAt));
        if(!actor.Navigable || Player.MovementLocked)return;
        if(LegionMatch.Dist(Player.transform.position,point)<.42f){
            if(actor.AttackTarget || actor.Agent.hasPath)actor.Stop();
            return;
        }
        if(actor.AttackTarget || now>=kitePath && (!actor.Agent.hasPath || LegionMatch.Dist(point,kiteDestination)>.36f)){
            kitePath=now+.08f;
            if(actor.MoveTo(point)){
                kiteDestination=point;
                if(Time.unscaledTime>=orderUntil-.19f)MarkOrder(point,false);
            }
        }
    }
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
    void DesktopCast(int slot){
        if(!selection.rig.ProjectGround(Input.mousePosition,demo.spawn.y,out var point)){Notify("请指向战场");return;}
        var target=Pick(Input.mousePosition);
        if(CanQueue() && skills.Remaining(slot)<=.22f && (skills.Busy || skills.Dashing || skills.Remaining(slot)>0)){
            DropInput();queuedSlot=slot;castPoint=point;castTarget=target;
            castExpiry=Time.time+.28f;skills.CancelAim();feedbackUntil=0;return;
        }
        if(Player.actor.Cast(slot,point,target)){ClearOrders();feedbackUntil=0;}
        else Notify(skills.Message);
    }
    void GroundOrder(Vector3 point,CombatUnit target,bool advance){
        waiting=InputOrder.None;
        bool lateMove=!advance && !target && Player.WindingUp && Player.strikeAt-Time.time<=.075f;
        if(CanQueue() && (queuedSlot>=0 || skills.Busy || skills.Dashing || lateMove)){
            waiting=advance ? InputOrder.Advance : target ? InputOrder.Attack : InputOrder.Move;
            queuedPoint=point;queuedTarget=target;expires=Time.time+.48f;return;
        }
        finisher=null;
        if(advance)AttackMove(point,target);
        else if(target)Attack(target);
        else Move(point);
    }
    void FlushOrder(){
        if(waiting==InputOrder.None && queuedSlot<0)return;
        if(!CanQueue() || skills.ArmedSlot>=0 || Player.actor.TravelAim>0 ||
           Sight!=null && Sight.armed || progression && progression.ShopOpen){DropInput();return;}
        if(queuedSlot>=0 && Time.time>castExpiry){queuedSlot=-1;castTarget=null;Notify("连招窗口已过");}
        if(Time.time>expires)waiting=InputOrder.None;
        if(skills.Busy || skills.Dashing)return;
        if(queuedSlot>=0){
            if(skills.Remaining(queuedSlot)>0)return;
            int slot=queuedSlot;queuedSlot=-1;
            var target=castTarget;castTarget=null;
            if(!object.ReferenceEquals(target,null) && (!target || !target.Alive || !Seen(Player.team,target)))
                Notify("目标已丢失");
            else if(Player.actor.Cast(slot,castPoint,target)){
                attackWalking=false;finisher=null;feedbackUntil=0;
                if(waiting!=InputOrder.None)expires=Time.time+.48f;
                return;
            }else Notify(skills.Message);
        }
        if(waiting==InputOrder.None || Player.WindingUp && waiting==InputOrder.Move && Player.strikeAt-Time.time<=.075f)return;
        var kind=waiting;waiting=InputOrder.None;
        if(kind!=InputOrder.Attack || queuedTarget && queuedTarget.Alive)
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
