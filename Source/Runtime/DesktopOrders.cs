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
    // Two quick casts can follow the current action. Keep a separate exit order.
    struct CastRequest {
        internal int slot;
        internal Vector3 point;
        internal CombatUnit target;
    }
    CastRequest firstCast,secondCast;
    int castCount;
    bool heroesOnly;
    internal bool HeroStride=>holdA && heroesOnly;
    internal int SecondSkill=>castCount==2 ? secondCast.slot : -1;
    int queuedSlot=>castCount==0 ? -1 : firstCast.slot;
    void ClearCasts(){castCount=0;firstCast=secondCast=default;}
    enum InputOrder { None, Move, Attack, Advance }
    InputOrder waiting;
    float expires,dragAt,windStarted,bountyUntil,castExpiry,heldSince,kiteScan,kitePath;
    bool dragging,holdA;
    Vector3 queuedPoint,kiteDestination;
    CombatUnit queuedTarget,finisher,kiteLock;
    internal string ExitOrder=>waiting==InputOrder.Move ? "  →  移动" : waiting==InputOrder.Attack ? "  →  普攻" : waiting==InputOrder.Advance ? "  →  攻击移动" : "";
    internal string StrideTarget=>kiteLock && kiteLock.Alive && Seen(Player.team,kiteLock) && InRange(Player,kiteLock) ? kiteLock.label : "";
    internal bool Striding=>holdA && (heroesOnly || Time.time-heldSince>=.14f);
    internal int BufferedSkill=>queuedSlot;
    void DropInput(){
        waiting=InputOrder.None;ClearCasts();queuedTarget=null;
        dragging=holdA=false;kiteLock=null;
    }
    void ClearOrders(){DropInput();attackWalking=false;finisher=null;}
    void StartStride(Vector3 point,bool heroes){
        dragging=false;heroesOnly=heroes;
        kiteLock=Player.WindingUp ? Player.pendingTarget : null;
        if(!heroes && !Player.WindingUp)GroundOrder(point,Pick(Input.mousePosition),true);
        else if(!heroes){
            // A tap during wind-up should take effect after the current strike.
            waiting=InputOrder.Advance;queuedPoint=point;queuedTarget=Pick(Input.mousePosition);
            expires=Mathf.Max(Time.time+.48f,Player.strikeAt+.1f);
        }
        else {waiting=InputOrder.None;attackWalking=false;finisher=null;}
        holdA=true;heldSince=Time.time;kiteScan=kitePath=0;
    }
    void TickStride(bool field){
        if(!holdA)return;
        if(!Input.GetKey(heroesOnly ? KeyCode.X : KeyCode.A)){
            // Release the lock without cancelling a missile or swing already underway.
            if(Striding && Player.Alive && !skills.Busy && !skills.Dashing && !skills.Channeling && !skills.Spinning){
                attackWalking=false;
                var a=Player.actor;
                if(a.AttackTarget)a.ReleaseTarget(a.AttackTarget);
                if(a.Navigable && a.Agent.hasPath && !Player.WindingUp)a.Stop();
            }
            holdA=false;return;
        }
        if(!Player.Alive || !skills || Player.actor.Travelling ||
           skills.ArmedSlot>=0 || Player.actor.TravelAim>0 || Sight!=null && Sight.armed ||
           progression && progression.ShopOpen){holdA=false;return;}
        if(!Striding || !field || queuedSlot>=0 || waiting!=InputOrder.None || Player.WindingUp ||
           skills.Dashing || !skills.AutoAllowed || Time.time<Player.tauntUntil || Time.time<kiteScan)return;
        if(!selection.rig.ProjectGround(Input.mousePosition,demo.spawn.y,out var point))return;
        attackWalking=false;
        var actor=Player.actor;
        float now=Time.time;
        if(heroesOnly && actor.AttackTarget && !actor.AttackTarget.actor)actor.Stop();
        // A held command never chases an enemy outside basic attack range.
        if(now>=Player.nextAttackAt && now>=Player.disarmUntil){
            var best=AttackCandidate(point,heroesOnly);
            if(best){
                if(actor.AttackTarget==best || Attack(best))kiteLock=best;
                kiteScan=now+.025f;return;
            }
        }
        kiteScan=Mathf.Min(now+.055f,Mathf.Max(now+.012f,Player.nextAttackAt));
        if(!actor.Navigable || Player.MovementLocked)return;
        if(LegionMatch.Dist(Player.transform.position,point)<.42f){
            if(actor.AttackTarget || actor.Agent.hasPath)actor.Stop();
            return;
        }
        // Releasing a shot or turning sharply should not wait for the path throttle.
        bool pivot=actor.Agent.hasPath && Vector3.Dot(point-actor.transform.position,kiteDestination-actor.transform.position)<0;
        if((now>=kitePath || pivot || actor.AttackTarget) && (actor.AttackTarget || !actor.Agent.hasPath || LegionMatch.Dist(point,kiteDestination)>.36f)){
            kitePath=now+.08f;
            if(actor.AttackTarget)actor.ReleaseTarget(actor.AttackTarget);
            kiteDestination=point;
            if(actor.MoveTo(point)){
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
        float cd=skills.Remaining(slot);
        if(skills.LevelLocked(skills.CurrentSkill(slot))){Notify(skills.BlockReason(slot));return;}
        bool commit=Player.WindingUp && Player.strikeAt-Time.time<=.075f;
        if(CanQueue() && cd<=.22f && (castCount>0 || skills.Busy || skills.Dashing || cd>0 || commit)){
            if(HeroSkills.RequiresUnit(skills.CurrentSkill(slot)) && !target &&
               skills.TryAim(slot,point,null,out _,out _,out var resolved,out _))target=resolved;
            var request=new CastRequest {slot=slot,point=point,target=target};
            if(castCount==0 || firstCast.slot==slot){
                firstCast=request;castExpiry=Time.time+.46f;if(castCount==0)castCount=1;
            }else {secondCast=request;castCount=2;}
            dragging=false;finisher=null;attackWalking=false;
            skills.CancelAim();feedbackUntil=0;return;
        }
        if(Player.actor.Cast(slot,point,target)){
            waiting=InputOrder.None;queuedTarget=finisher=null;ClearCasts();
            attackWalking=dragging=false;feedbackUntil=0;
        }
        else Notify(skills.Message);
    }
    void GroundOrder(Vector3 point,CombatUnit target,bool advance){
        waiting=InputOrder.None;
        bool lateMove=!advance && !target && Player.WindingUp && Player.strikeAt-Time.time<=.075f;
        if(CanQueue() && (queuedSlot>=0 || skills.Busy || skills.Dashing || lateMove)){
            waiting=advance ? InputOrder.Advance : target ? InputOrder.Attack : InputOrder.Move;
            queuedPoint=point;queuedTarget=target;expires=Time.time+.58f;return;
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
        if(castCount>0 && Time.time>castExpiry){ClearCasts();Notify("连招窗口已过");}
        if(Time.time>expires)waiting=InputOrder.None;
        if(skills.Busy || skills.Dashing || castCount>0 && Player.WindingUp && Player.strikeAt-Time.time<=.075f)return;
        if(queuedSlot>=0){
            if(skills.Remaining(queuedSlot)>0)return;
            var request=firstCast;
            var target=request.target;
            firstCast=secondCast;secondCast=default;castCount--;
            bool lost=!object.ReferenceEquals(target,null) && (!target || !target.Alive || !Seen(Player.team,target));
            if(lost)target=null;
            if(lost && HeroSkills.RequiresUnit(skills.CurrentSkill(request.slot)))
                Notify("目标已丢失");
            else if(Player.actor.Cast(request.slot,request.point,target)){
                attackWalking=false;finisher=null;feedbackUntil=0;
                if(castCount>0)castExpiry=Time.time+.46f;
                if(waiting!=InputOrder.None)expires=Time.time+.58f;
                return;
            }else Notify(skills.Message);
            // A lost unit must not discard an independently aimed follow-up.
            if(castCount>0){castExpiry=Time.time+.46f;return;}
            ClearCasts();
        }
        if(waiting==InputOrder.None || Player.WindingUp && (waiting==InputOrder.Advance ||
           waiting==InputOrder.Move && Player.strikeAt-Time.time<=.075f))return;
        if(waiting==InputOrder.Advance && Striding){waiting=InputOrder.None;queuedTarget=null;return;}
        var kind=waiting;waiting=InputOrder.None;
        if(kind!=InputOrder.Attack || queuedTarget && queuedTarget.Alive && Seen(Player.team,queuedTarget))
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
    CombatUnit AttackCandidate(Vector3 point,bool onlyHeroes=false){
        CombatUnit best=null;
        float distance=float.MaxValue;
        foreach(var unit in World){
            if(!unit || unit.team==Player.team || !unit.Alive || !unit.targetCollider ||
                onlyHeroes && !unit.actor || unit.kind==CombatUnit.Kind.Fountain || unit.team==2 && LegionMatch.Dist(unit.transform.position,point)>2)continue;
            float d=LegionMatch.Dist(unit.transform.position,point);
            // Resist tiny cursor and animation movements when two opponents overlap.
            if(holdA && unit==kiteLock && d>1.5f)d=Mathf.Max(1.5f,d-.85f);
            else if(unit==Player.actor.AttackTarget)d-=.35f;
            if(d>=distance ||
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
