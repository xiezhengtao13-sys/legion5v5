using System;

using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Scripting;
using Kind = CombatUnit.Kind;

// Transport only. Navigation, targeting, resource cost, cooldowns and damage stay in Unity.
[Preserve]
public sealed class WebPilot : MonoBehaviour {
    [DllImport("__Internal")] static extern void LegionFrame(string state);
    public static bool Touch {get; private set;}
    CombatDemo game;
    Vector2 stick;
    bool moving,requested,low;
    float stepAt,reportAt,clearAt;
    string note="";
    [Serializable] sealed class Frame {
        public bool battle,menu,alive;
        public string note;
        public string[] skill=new string[3];
        public int[] cooldown=new int[3];
        public bool[] plus=new bool[3];
        public int[] rank=new int[3];
    }
    readonly Frame frame=new Frame();
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot(){
        var obj=new GameObject("LegionWebInput");
        var bridge=obj.AddComponent<WebPilot>();
        bridge.game=FindObjectOfType<CombatDemo>();
        Application.runInBackground=false;
        bridge.Quality(false);
    }
    void Quality(bool reduced){
        low=reduced;
        QualitySettings.vSyncCount=0;
        Application.targetFrameRate=low ? 30 : -1;
        QualitySettings.shadows=ShadowQuality.Disable;
        QualitySettings.antiAliasing=0;
        QualitySettings.pixelLightCount=low ? 1 : 2;
        if(game && game.demo && game.demo.view){
            game.demo.view.allowMSAA=false;
            game.demo.view.allowHDR=!low;
        }
    }
    bool Ready => game && game.RoundActive && !game.Paused && !game.selection.MenuOpen &&
        game.Player && game.Player.actor && game.skills && game.progression &&
        !game.progression.ShopOpen && !game.structures.MatchEnded;
    void StopStick(){
        stick=Vector2.zero;
        if(moving && game && game.Player && game.Player.actor && !game.Player.actor.AttackTarget &&
            !game.skills.Busy && !game.skills.Dashing && !game.skills.Channeling)game.Player.actor.Stop();
        moving=false;
    }
    void OnApplicationFocus(bool active){ if(!active)StopStick(); }
    void Update(){
        if(!game)return;
        Touch=requested && game.Compact;
        if(!Touch || !Ready || !game.Player.Alive){StopStick();return;}
        if(stick.sqrMagnitude<.01f || Time.unscaledTime<stepAt)return;
        var skills=game.skills;
        if(skills.Busy || skills.Channeling || skills.Dashing || skills.Spinning || !skills.MovementAllowed)return;
        stepAt=Time.unscaledTime+.085f;
        var p=game.Player.transform.position;
        var dir=Direction(stick);
        var to=p+dir*Mathf.Lerp(1.45f,3.6f,stick.magnitude);
        if(NavMesh.Raycast(p,to,out var hit,NavMesh.AllAreas))to=Vector3.MoveTowards(hit.position,p,.12f);
        if((to-p).sqrMagnitude>.04f && game.Player.actor.MoveTo(to))moving=true;
    }
    Vector3 Direction(Vector2 d) => Quaternion.Euler(0,game.selection.rig.yaw,0)*new Vector3(d.x,0,d.y).normalized;
    CombatUnit Pick(float range,Vector3 dir,bool basic,bool heroesOnly){
        var src=game.Player;var origin=src.transform.position;
        CombatUnit best=null;float score=float.MaxValue;
        foreach(var u in game.World.Units) {
            if(!u.Alive || u.team==src.team || heroesOnly && u.kind!=Kind.Hero)continue;
            if(!basic && u.kind!=Kind.Hero && u.kind!=Kind.Monster && u.kind!=Kind.Minion)continue;
            var delta=u.transform.position-origin;delta.y=0;
            float distance=delta.magnitude;
            if(distance>range+u.HitRadius || !game.Seen(src.team,u) || !game.CanDamage(src,u))continue;
            float dot=dir==Vector3.zero ? 1 : Vector3.Dot(dir,delta.normalized);
            if(dot<.55f)continue;
            float cost=distance+(1-dot)*25+(u.kind==Kind.Hero ? 0 : 3);
            if(basic && !game.InRange(src,u))cost+=10;
            if(cost<score){best=u;score=cost;}
        }
        return best;
    }
    void Hint(string text){note=text;clearAt=Time.unscaledTime+1.4f;}
    void Use(int slot,Vector2 aim){
        var a=game.Player.actor;
        var s=game.skills.CurrentSkill(slot);
        bool manual=aim.sqrMagnitude>.0144f;
        var dir=manual ? Direction(aim) : Vector3.zero;
        var target=Pick(Mathf.Min(20,s.range),dir,false,s.mode=="wind");
        if(!manual)dir=target ? (target.transform.position-game.Player.transform.position).normalized :
            (stick.sqrMagnitude>.01f ? Direction(stick) : game.Player.transform.forward);
        float distance=Mathf.Max(.2f,s.range)*(manual ? Mathf.Clamp01(aim.magnitude) : 1);
        var point=!manual && target ? target.transform.position : game.Player.transform.position+dir*distance;
        if(a.Cast(slot,point,target)){moving=false;stepAt=Time.unscaledTime+.17f;}
        else Hint(game.skills.Message);
    }
    [Preserve] public void InputEvent(string message){
        var fields=message.Split(',');
        if(fields[0]=="touch"){requested=fields.Length>1 && fields[1]=="1";StopStick();reportAt=0;return;}
        if(fields[0]=="quality"){Quality(fields.Length>1 && fields[1]=="1");return;}
        if(fields[0]=="reset"){StopStick();return;}
        if(!Ready || !Touch || !game.Player.Alive)return;
        int slot;
        switch(fields[0]){
            case "stop": StopStick(); game.CancelAttack(); break;
            case "attack":
                var target=Pick(Mathf.Max(9,game.Player.range+2),Vector3.zero,true,false);
                if(!target){Hint("附近没有可攻击的目标");break;}
                if(game.Attack(target)){moving=false;stepAt=Time.unscaledTime+.35f;}
                break;
            case "plus":
                if(fields.Length==2 && int.TryParse(fields[1],out slot) && slot>=0 && slot<3)
                    game.Player.actor.Progression.Upgrade(slot);
                break;
            case "walk":case "skill":
                if(fields.Length!=4 || !int.TryParse(fields[1],out slot) ||
                    !int.TryParse(fields[2],out var x) || !int.TryParse(fields[3],out var y))break;
                var d=Vector2.ClampMagnitude(new Vector2(x,y)*.001f,1);
                if(fields[0]=="skill"){if(slot>=0 && slot<3)Use(slot,d);break;}
                if(d.sqrMagnitude<.01f){StopStick();break;}
                if(game.selection.rig.Inspecting || game.selection.rig.Overview)game.selection.rig.SetOverview(false);
                stick=d;
                break;
        }
        reportAt=0;
    }
    void LateUpdate(){
        if(!game || Time.unscaledTime<reportAt)return;
        bool battle=Ready && Touch;
        bool menu=game.selection.MenuOpen;
        reportAt=Time.unscaledTime+(battle?.12f:.2f);
        if(!battle && !frame.battle && frame.menu==menu)return;
        frame.menu=menu;frame.battle=battle;frame.alive=battle && game.Player.Alive;
        if(battle){
            var p=game.Player.actor.Progression;
            for(int i=0;i<3;i++){
                var s=game.skills.CurrentSkill(i);
                frame.skill[i]=s.name.Split('/')[0];frame.rank[i]=p.Rank(i);
                frame.cooldown[i]=s.restored && p.Level<s.required ? -s.required :
                    Mathf.CeilToInt(game.skills.Remaining(i)*10);
                frame.plus[i]=p.CanUpgrade(i);
            }
            frame.note=Time.unscaledTime<clearAt ? note : "";
        }
        LegionFrame(JsonUtility.ToJson(frame));
    }
}
