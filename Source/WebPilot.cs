using System;

using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Scripting;
using Kind = CombatUnit.Kind;

// Transport only. Navigation, targeting, resource cost, cooldowns and damage stay in Unity.
[Preserve,DefaultExecutionOrder(100)]
public sealed class WebPilot : MonoBehaviour {
    [DllImport("__Internal")] static extern void LegionFrame(string state);
    public static bool Touch {get; private set;}
    public static bool Economy {get; private set;}
    public static bool Saver {get; private set;}
    public static Camera View {get; private set;}
    CombatUnit locked;
    CombatDemo game;
    SkillAimPreview preview;
    Vector2 aim;
    int slotHeld=-1;
    float retargetAt,statAt,slowest;
    int samples,stalls;
    readonly int[] frameTimes=new int[1001];
    bool aiming;
    void Cancel() {
        if(slotHeld<0)return;
        slotHeld=-1;aiming=false;locked=null;
        if(preview)preview.EndTouch();
    }
    Vector2 stick;
    bool moving,requested,low;
    float stepAt,reportAt,clearAt;
    string note="";
    [Serializable] sealed class Frame {
        public bool battle,menu,alive,aiming,valid,playing;
        public int fps,slow,p95,stalls,units,fx,shots,managed,castCount,slot,points,meters;
        public string why;
        public int[] charges=new int[3];
        public string[] blocked=new string[3];
        public string target;
        public int[] cost=new int[3];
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
        bridge.preview=FindObjectOfType<SkillAimPreview>();
        Application.runInBackground=false;
        bridge.Quality(0);
    }
    void Quality(int level){
        Saver=level==2;
        Economy=low=level!=0;
        QualitySettings.vSyncCount=0;
        SetRate();
        QualitySettings.shadows=ShadowQuality.Disable;
        QualitySettings.antiAliasing=0;
        QualitySettings.pixelLightCount=low ? 1 : 2;
        if(game && game.demo && game.demo.view){
            View=game.demo.view;
            game.demo.view.allowMSAA=false;
            game.demo.view.allowHDR=!low;
        }
    }
    int appliedRate=-2;
    void SetRate(){
        int cap=game && game.Paused ? 10 : game && game.selection && game.selection.MenuOpen ? (low ? 15 : 30) :
            Saver ? 20 : low ? 30 : -1;
        if(appliedRate!=cap){Application.targetFrameRate=cap;appliedRate=cap;}
    }
    bool Ready => game && game.RoundActive && !game.Paused && !game.selection.MenuOpen &&
        game.Player && game.Player.actor && game.skills && game.progression &&
        !game.progression.ShopOpen && !game.structures.MatchEnded;
    void StopStick(){
        stick=Vector2.zero;stepAt=0;
        if(moving && game && game.Player && game.Player.actor && !game.Player.actor.AttackTarget &&
            !game.skills.Busy && !game.skills.Dashing && !game.skills.Channeling)game.Player.actor.Stop();
        moving=false;
    }
    void OnApplicationFocus(bool active){if(!active){StopStick();Cancel();}}
    void Update(){
        if(!game)return;
        SetRate();
        Touch=requested && game.Compact;
        if(!Touch || !Ready || !game.Player.Alive){if(moving || stick!=Vector2.zero)StopStick();Cancel();return;}
        if(slotHeld>=0 && Time.unscaledTime>=retargetAt) {
            retargetAt=Time.unscaledTime+.06f;
            Resolve(slotHeld,aim,true);
        }
        if(stick.sqrMagnitude<.01f || Time.unscaledTime<stepAt)return;
        var skills=game.skills;
        if(skills.Busy || skills.Channeling || skills.Dashing || skills.Spinning || !skills.MovementAllowed)return;
        stepAt=Time.unscaledTime+.145f;
        var p=game.Player.transform.position;
        var dir=Direction(stick);
        var to=p+dir*Mathf.Lerp(1.45f,3.6f,stick.magnitude);
        if(NavMesh.Raycast(p,to,out var hit,NavMesh.AllAreas)){
            if(hit.distance>.8f)to=Vector3.MoveTowards(hit.position,p,.12f);
            else {
                // Keep the tangential component on the same side of an impassable edge.
                var tangent=Vector3.ProjectOnPlane(dir,hit.normal);tangent.y=0;
                to=tangent.sqrMagnitude>.035f ? p+tangent.normalized*2.6f : p;
                if(to!=p && NavMesh.Raycast(p,to,out hit,NavMesh.AllAreas))to=Vector3.MoveTowards(hit.position,p,.12f);
            }
        }
        if((to-p).sqrMagnitude>.04f && game.Player.actor.MoveTo(to))moving=true;
        else if(moving){game.Player.actor.Stop();moving=false;}
    }
    Vector3 Direction(Vector2 d) {
        var rig=game.selection.rig;
        return Quaternion.Euler(0,rig.yaw,0)*new Vector3(d.x,0,d.y/Mathf.Max(.5f,Mathf.Sin(rig.pitch*Mathf.Deg2Rad))).normalized;
    }
    CombatUnit Pick(float range,Vector3 dir,bool basic,bool heroesOnly,float reach=0){
        var src=game.Player;var origin=src.transform.position;
        CombatUnit best=null;float score=float.MaxValue;
        foreach(var u in game.World.Units) {
            if(!u.Alive || u.team==src.team || heroesOnly && u.kind!=Kind.Hero)continue;
            if(!basic && u.kind!=Kind.Hero && u.kind!=Kind.Monster && u.kind!=Kind.Minion)continue;
            var delta=u.transform.position-origin;delta.y=0;
            float distance=delta.magnitude;
            if(distance>range+u.HitRadius || !game.Seen(src.team,u) || !game.CanDamage(src,u))continue;
            float dot=dir==Vector3.zero ? 1 : Vector3.Dot(dir,delta.normalized);
            bool held=!basic && aiming && locked==u;
            if(dot<(held ? .79f : .84f))continue;
            float cost=(dir==Vector3.zero ? distance : Mathf.Abs(distance-reach))+(1-dot)*42+(u.kind==Kind.Hero ? 0 : 3);
            // Manual placement prioritizes proximity to the reticle, including
            // a minion or monster deliberately selected next to a hero.
            if(dir!=Vector3.zero && u.kind!=Kind.Hero)cost-=2.65f;
            if(held)cost-=.45f;
            if(basic && !game.InRange(src,u))cost+=10;
            if(cost<score){best=u;score=cost;}
        }
        return best;
    }
    void Hint(string text){note=text;clearAt=Time.unscaledTime+1.4f;}
    void Resolve(int slot,Vector2 aim,bool showing){
        var a=game.Player.actor;
        var s=game.skills.CurrentSkill(slot);
        bool manual=aim.sqrMagnitude>.0004f;
        var dir=manual ? Direction(aim) : Vector3.zero;
        float distance=Mathf.Max(.2f,s.range)*(manual ? Mathf.Clamp01(aim.magnitude) : 1);
        bool targeted=s.mode=="target" || s.mode=="strike" || s.mode=="bounce" || s.mode=="drain" || s.mode=="chain" || s.mode=="thunder" || s.mode=="wind";
        // On release keep the confirmed unit even if another one has moved
        // closer since the last preview. A deliberate flick still retargets.
        bool confirmed=!showing && targeted && slotHeld==slot && aiming && preview &&
            preview.PreviewValid && preview.Resolved && (aim-this.aim).sqrMagnitude<.0064f;
        var target=confirmed ? preview.Resolved : manual && !targeted ? null :
            Pick(Mathf.Min(20,s.range),dir,false,s.mode=="wind",distance);
        if(!manual)dir=target ? (target.transform.position-game.Player.transform.position).normalized :
            (stick.sqrMagnitude>.01f ? Direction(stick) : game.Player.transform.forward);
        var point=(!manual || targeted) && target ? target.transform.position : game.Player.transform.position+dir*distance;
        if(showing){
            locked=target;
            frame.target=target ? target.label : "";
            aiming=true;
            if(preview)preview.TouchPoint(slot,point,target);
            return;
        }
        Cancel();
        if(a.Cast(slot,point,target)){moving=false;stepAt=Time.unscaledTime+.17f;}
        else Hint(game.skills.Message);
    }
    [Preserve] public void InputEvent(string message){
        var fields=message.Split(',');
        if(fields[0]=="touch"){requested=fields.Length>1 && fields[1]=="1";StopStick();reportAt=0;return;}
        if(fields[0]=="quality"){Quality(fields.Length>1 && int.TryParse(fields[1],out int mode) ? mode : 0);return;}
        if(fields[0]=="background"){
            StopStick();Cancel();
            if(game && game.RoundActive && !game.selection.MenuOpen && !game.Paused)game.Pause(true);
            return;
        }
        if(fields[0]=="reset"){StopStick();Cancel();return;}
        if(fields[0]=="cancel"){Cancel();reportAt=0;return;}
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
            case "walk":case "skill":case "aim":
                if(fields.Length!=4 || !int.TryParse(fields[1],out slot) ||
                    !int.TryParse(fields[2],out var x) || !int.TryParse(fields[3],out var y))break;
                var d=Vector2.ClampMagnitude(new Vector2(x,y)*.001f,1);
                if(fields[0]!="walk"){
                    if(slot<0 || slot>=3)return;
                    if(fields[0]=="skill"){Resolve(slot,d,false);break;}
                    if(slotHeld!=slot){game.Player.actor.CancelTravel();game.Sight?.CancelEye();locked=null;reportAt=0;}
                    aim=d;slotHeld=slot;retargetAt=0;return;
                }
                if(d.sqrMagnitude<.01f){StopStick();break;}
                if(game.selection.rig.Inspecting || game.selection.rig.Overview)game.selection.rig.SetOverview(false);
                if(stick.sqrMagnitude<.01f || Vector2.Dot(stick.normalized,d.normalized)<.978f)stepAt=0;
                stick=d;
                return;
        }
        reportAt=0;
    }
    void LateUpdate(){
        if(!game)return;
        bool playing=Ready;
        float now=Time.unscaledTime;
        if(!playing){
            if(samples!=0)Array.Clear(frameTimes,0,frameTimes.Length);
            samples=stalls=0;slowest=0;statAt=now;frame.fps=frame.slow=0;
        }
        else {
            samples++;slowest=Mathf.Max(slowest,Time.unscaledDeltaTime);
            frameTimes[Mathf.Clamp(Mathf.RoundToInt(Time.unscaledDeltaTime*1000),0,1000)]++;
            if(Time.unscaledDeltaTime>=.1f)stalls++;
            if(now-statAt>=1.5f){
                int rank=Mathf.CeilToInt(samples*.95f);
                for(int i=0;i<frameTimes.Length;i++)if((rank-=frameTimes[i])<=0){frame.p95=i;break;}
                Array.Clear(frameTimes,0,frameTimes.Length);
                frame.stalls=stalls;stalls=0;
                frame.units=game.World.Count;frame.shots=game.ProjectileCount;
                frame.fx=game.effects ? game.effects.ActiveCount : 0;
                frame.managed=(int)(GC.GetTotalMemory(false)/1048576);
                frame.fps=Mathf.RoundToInt(samples/(now-statAt));
                frame.slow=Mathf.RoundToInt(slowest*1000);samples=0;slowest=0;statAt=now;
            }
        }
        bool battle=playing && Touch;
        bool menu=game.selection.MenuOpen;
        if(frame.battle==battle && frame.playing==playing && frame.menu==menu && now<reportAt)return;
        reportAt=now+(battle ? (aiming ? .075f : .145f) : .75f);
        if(!playing && !frame.playing && frame.menu==menu)return;
        frame.playing=playing;frame.menu=menu;frame.battle=battle;frame.alive=battle && game.Player.Alive;
        frame.slot=slotHeld;frame.aiming=aiming;frame.valid=aiming && preview && preview.PreviewValid;
        frame.why=aiming && preview && !frame.valid ? preview.Reason : "";
        frame.meters=aiming && preview ? Mathf.RoundToInt(preview.Distance*10) : 0;
        if(!aiming)frame.target="";
        else if(preview && preview.Resolved && frame.valid)frame.target=preview.Resolved.label;
        if(battle){
            var p=game.Player.actor.Progression;frame.points=p.SkillPoints;
            for(int i=0;i<3;i++){
                var s=game.skills.CurrentSkill(i);
                frame.blocked[i]=game.skills.BlockReason(i);frame.skill[i]=s.name;frame.rank[i]=p.Rank(i);
                frame.charges[i]=s.charges>0 ? game.skills.Charges(i) : -1;
                frame.cost[i]=game.skills.Mana<s.cost ? 1 : 0;
                frame.cooldown[i]=s.restored && p.Level<s.required ? -s.required :
                    Mathf.CeilToInt(game.skills.Remaining(i)*10);
                frame.plus[i]=p.CanUpgrade(i);
            }
            frame.note=Time.unscaledTime<clearAt ? note : "";frame.castCount=game.skills.Casts;
        }
        LegionFrame(JsonUtility.ToJson(frame));
    }
}
