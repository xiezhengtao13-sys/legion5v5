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
    void AttackMove(Vector3 point){
        if(!Player.Alive)return;
        var direct=Pick(Input.mousePosition);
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
