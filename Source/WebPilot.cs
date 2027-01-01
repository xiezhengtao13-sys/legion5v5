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
    [DllImport("__Internal")] static extern double LegionPriorWork();
    double lastTick,lastBrain,lastVision,workSum,logicSum;
    int lastGC=-1;
    int peakWork,peakLogic,peakBrain,peakVision,peakGC,peakAt;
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
    bool pendingTrial,trial,natural;
    LegionBrain testPlayer;
    int completedHits,completedGames,blueWins,completedCS,completedCasts,completedGroups,totalFocus,totalControl,totalPeels,totalPlans;
    float matchStart;
    void Pilot(){
        var m=game.Legion;
        testPlayer=new LegionBrain(m,game.Player.actor,m.PlayerPlan,m.position,m.Role);
        matchStart=game.structures.StartedAt;
    }
    float regroupAt,trialStart;
    int trialLength;
    float ignoreUntil;
    void Suspend(string reason){
        if(restart!=null){suspendAfter=reason;return;}
        StopStick();Cancel();locked=null;
        if(game && game.RoundActive && !game.selection.MenuOpen){
            game.skills?.CancelAim();
            game.Sight?.CancelEye();
            if(!game.Paused)game.Pause(true,reason);
        }
        DiscardTimings();
    }
    void DiscardTimings(){
        ignoreUntil=Time.unscaledTime+.45f;
        Array.Clear(frameTimes,0,frameTimes.Length);workSum=logicSum=0;samples=stalls=0;slowest=0;
        frame.fps=frame.slow=frame.p95=frame.stalls=frame.frames=0;statAt=Time.unscaledTime;
    }
    void OnApplicationPause(bool paused){
        // A WebGL host may suspend frames while the tab is still visible.
        // Only explicit browser lifecycle notifications pause an active match.
        if(paused){StopStick();Cancel();}
        DiscardTimings();
    }
    // Optional stress scenario only. Normal battles never enter this path.
    System.Collections.Generic.IEnumerator<string> restart;
    float restartScale;
    string suspendAfter;
    void NextBatch(){
        try{
            if(restart.MoveNext())return;
        }catch(Exception){
            FinishRestart();trial=false;game.selection.OpenMenu();throw;
        }
        FinishRestart();
        game.selection.rig.SetOverview(false);Pilot();
        if(suspendAfter!=null){Suspend(suspendAfter);suspendAfter=null;}
    }
    void FinishRestart(){
        restart.Dispose();restart=null;Time.timeScale=restartScale;
        game.selection.Transition(false);reportAt=0;
    }
    void TickTrial(){
        if(restart!=null){NextBatch();return;}
        if(game.selection.MenuOpen){
            trial=false;testPlayer=null;
#if UNITY_WEBGL && !UNITY_EDITOR
            if(!game.selection.Loading)pendingTrial=false;
#endif
            return;
        }
        if(!game.RoundActive || game.Paused)return;
        if(pendingTrial){
            pendingTrial=false;
            if(game.Heroes.Count!=10)return;
            trial=true;trialStart=regroupAt=Time.time;
            completedHits=completedGames=blueWins=completedCS=completedCasts=completedGroups=totalFocus=totalControl=totalPeels=totalPlans=0;frame.openingMs=frame.openingAt=0;
            if(natural)Pilot();
            else foreach(var u in game.structures.Units)if(u.kind==Kind.Crystal)u.health=u.maxHealth=100000000;
        }
        if(trial && natural){
            if(game.structures.StartedAt!=matchStart){trial=false;testPlayer=null;return;}
            if(game.structures.MatchEnded){
                completedHits+=game.HitsDelivered;completedGames++;
                completedCS+=game.Legion.playerCS;completedCasts+=game.skills.Casts;completedGroups+=testPlayer.groups;
                totalFocus+=game.Legion.assistsOnFocus;totalControl+=game.Legion.controlDelays;totalPeels+=game.Legion.peelTicks;totalPlans+=game.Legion.zonePlans;
                if(game.structures.Winner==0)blueWins++;
                game.demo.Stop();
                restartScale=Time.timeScale;Time.timeScale=0;
                game.selection.Transition(true);
                restart=game.PrepareArena().GetEnumerator();
                NextBatch();return;
            }
            if(Ready)testPlayer.Tick();
            return;
        }
        if(trial && game.structures.StartedAt>trialStart+.1f)trial=false;
        if(!trial || Time.time<regroupAt)return;
        regroupAt=Time.time+12;
        int i=0;
        foreach(var hero in game.Heroes)
            if(hero.Unit.Alive && hero.Agent && hero.Agent.isOnNavMesh)
                hero.Agent.Warp(new Vector3(hero.Unit.team==0?-2.5f:2.5f,0,(i++%5)-2));
    }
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
        public string why,loading,pauseReason;
        public int sample,collections,rounds,wins,cs,casts,groupTicks,focusTicks,ccDeferrals,peels,zonePlans;
        public int prepareMs,prepareWorst,openingMs,openingAt;
        public int workMs,logicMs,brainMs,visionMs,gcOnPeak,peakMs,meanWork10,meanLogic10;
        public string prepareStage;
        public bool natural;
        public bool paused,checking,legion;
        public int selected,reviewed,failed,elapsed,trialSeconds,hits,frames;
        public int targetHP;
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
        // Level 3 reduces rendering work while preserving uncapped desktop pacing.
        Economy=level!=0;low=level==1 || level==2;
        QualitySettings.vSyncCount=0;
        SetRate();
        QualitySettings.shadows=ShadowQuality.Disable;
        QualitySettings.antiAliasing=0;
        QualitySettings.pixelLightCount=Economy ? 1 : 2;
        if(game && game.demo && game.demo.view){
            View=game.demo.view;
            game.demo.view.allowMSAA=false;
            game.demo.view.allowHDR=!Economy;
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
        if(trial || pendingTrial)TickTrial();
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
    CombatUnit Pick(float range,Vector3 dir,bool basic,bool heroesOnly,float reach=0,Kind? only=null){
        var src=game.Player;var origin=src.transform.position;
        CombatUnit best=null;float score=float.MaxValue;
        foreach(var u in game.World.Units) {
            if(!u.Alive || u.team==src.team || heroesOnly && u.kind!=Kind.Hero)continue;
            if(only.HasValue && u.kind!=only.Value && !(only==Kind.Tower && (u.kind==Kind.Barracks || u.kind==Kind.Crystal)))continue;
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
            if(only==Kind.Minion)cost=8*u.health/Mathf.Max(1,u.maxHealth)+distance*.1f;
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
        if(!showing && targeted && aiming && slotHeld==slot && (aim-this.aim).sqrMagnitude<.0064f &&
            (!confirmed || !preview.Resolved.Alive || !game.Seen(game.Player.team,preview.Resolved))){
            Cancel();Hint("目标丢失，请重新瞄准");return;
        }
        var target=confirmed ? preview.Resolved : manual && !targeted ? null :
            Pick(Mathf.Min(20,s.range),dir,false,s.mode=="wind",distance);
        if(!manual)dir=target ? (target.transform.position-game.Player.transform.position).normalized :
            (stick.sqrMagnitude>.01f ? Direction(stick) : game.Player.transform.forward);
        var point=(!manual || targeted) && target ? target.transform.position : game.Player.transform.position+dir*distance;
        if(showing){
            locked=target;
            frame.targetHP=target ? Mathf.CeilToInt(100*target.health/Mathf.Max(1,target.maxHealth)) : -1;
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
            string cause=fields.Length>1 && (fields[1]=="freeze" || fields[1]=="pagehide") ? fields[1] : "hidden";
            Suspend(cause);reportAt=0;return;
        }
        if(fields[0]=="foreground"){DiscardTimings();reportAt=0;return;}
        if(fields[0]=="resume"){if(game && game.Paused)game.Pause(false);DiscardTimings();reportAt=0;return;}
#if UNITY_WEBGL && !UNITY_EDITOR
        if(game && game.selection && game.selection.MenuOpen && !game.selection.Loading){
            if(fields[0]=="look" && fields.Length==2 && int.TryParse(fields[1],out int index)){
                game.selection.Select(index);reportAt=0;return;
            }
            if(fields[0]=="review"){game.selection.ReviewAll();reportAt=0;return;}
            if(fields[0]=="trial" && game.Legion.Enabled){
                natural=fields.Length==2 && fields[1]=="match";
                trialLength=natural || fields.Length==2 && fields[1]=="30" ? 1800 : 900;
                pendingTrial=true;game.selection.EnterMap();reportAt=0;return;
            }
        }
#endif
        if(fields[0]=="reset"){StopStick();Cancel();return;}
        if(fields[0]=="cancel"){Cancel();reportAt=0;return;}
        if(!Ready || !Touch || !game.Player.Alive)return;
        int slot;
        switch(fields[0]){
            case "stop": StopStick(); game.CancelAttack(); break;
            case "minion":case "tower":case "attack":
                var target=Pick(Mathf.Max(9,game.Player.range+2),Vector3.zero,true,false,0,fields[0]=="minion" ? Kind.Minion : fields[0]=="tower" ? Kind.Tower : (Kind?)null);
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
        bool playing=Ready || restart!=null;
        float now=Time.unscaledTime;
        if(!playing || now<ignoreUntil){
            if(samples!=0)Array.Clear(frameTimes,0,frameTimes.Length);
            workSum=logicSum=0;samples=stalls=0;slowest=0;statAt=now;frame.fps=frame.slow=frame.p95=frame.stalls=frame.frames=0;
        }
        else {
            if(trial && Time.time-trialStart<60){
                int delta=Mathf.RoundToInt(Time.unscaledDeltaTime*1000);
                if(delta>frame.openingMs){frame.openingMs=delta;frame.openingAt=Mathf.RoundToInt((Time.time-trialStart)*1000);}
            }
            double work=0;
#if UNITY_WEBGL && !UNITY_EDITOR
            if(trial || Time.unscaledDeltaTime>slowest)work=LegionPriorWork();
#endif
            workSum+=work;logicSum+=lastTick;
            if(Time.unscaledDeltaTime>slowest){
                peakWork=(int)Math.Round(work);
                peakLogic=(int)Math.Round(lastTick);
                peakBrain=(int)Math.Round(lastBrain);
                peakVision=(int)Math.Round(lastVision);
                peakAt=trial ? Mathf.RoundToInt((Time.time-trialStart)*1000) : 0;
                peakGC=lastGC<0 ? 0 : Math.Max(0,GC.CollectionCount(0)-lastGC);
            }
            samples++;slowest=Mathf.Max(slowest,Time.unscaledDeltaTime);
            frameTimes[Mathf.Clamp(Mathf.RoundToInt(Time.unscaledDeltaTime*1000),0,1000)]++;
            if(Time.unscaledDeltaTime>=.1f)stalls++;
            if(now-statAt>=1.5f){
                int rank=Mathf.CeilToInt(samples*.95f);
                for(int i=0;i<frameTimes.Length;i++)if((rank-=frameTimes[i])<=0){frame.p95=i;break;}
                Array.Clear(frameTimes,0,frameTimes.Length);
                frame.meanWork10=(int)Math.Round(workSum*10/samples);
                frame.meanLogic10=(int)Math.Round(logicSum*10/samples);
                workSum=logicSum=0;
                frame.sample++;frame.collections=GC.CollectionCount(0);
                frame.workMs=peakWork;frame.logicMs=peakLogic;frame.brainMs=peakBrain;
                frame.visionMs=peakVision;frame.gcOnPeak=peakGC;frame.peakMs=peakAt;
                frame.frames=samples;frame.stalls=stalls;stalls=0;
                frame.units=game.World.Count;frame.shots=game.ProjectileCount;
                frame.fx=game.effects ? game.effects.ActiveCount : 0;
                frame.managed=(int)(GC.GetTotalMemory(false)/1048576);
                frame.fps=Mathf.RoundToInt(samples/(now-statAt));
                frame.slow=Mathf.RoundToInt(slowest*1000);samples=0;slowest=0;statAt=now;
            }
        }
        if(trial && playing){
            lastTick=game.updateMs;lastBrain=game.decisionMs;lastVision=game.visionMs;
            lastGC=GC.CollectionCount(0);
        }else lastGC=-1;
        // Keep collecting frames during setup, publish counters only once the
        // new player exists. Do not count old match totals twice.
        if(restart!=null)return;
        bool battle=playing && Touch;
        bool menu=game.selection.MenuOpen;
        bool changed=frame.menu!=menu || frame.paused!=game.Paused || frame.playing!=playing || frame.battle!=battle;
        if(!changed && now<reportAt)return;
        reportAt=now+(battle ? (aiming ? .075f : .145f) : menu ? .2f : .55f);
#if UNITY_WEBGL && !UNITY_EDITOR
        if(menu){
            var m=game.selection;
            string status=m.LoadingText;
            changed|=frame.legion!=(game.Legion!=null && game.Legion.Enabled) || frame.selected!=m.SelectedIndex || frame.loading!=status || frame.checking!=m.Loading;
            frame.legion=game.Legion!=null && game.Legion.Enabled;frame.selected=m.SelectedIndex;frame.loading=status;frame.checking=m.Loading;
            frame.reviewed=m.Reviewed;frame.failed=m.ReviewErrors;
        }
#endif
        if(!changed && !playing)return;
        frame.paused=game.Paused;frame.pauseReason=game.PauseReason;
        frame.trialSeconds=trial && !menu ? trialLength : 0;
        frame.elapsed=trial ? (int)(Time.time-trialStart) : 0;frame.hits=game.HitsDelivered+(trial ? completedHits : 0);
        frame.natural=trial && natural;
        if(frame.natural){
            frame.rounds=completedGames;frame.wins=blueWins;
            frame.cs=completedCS+game.Legion.playerCS;frame.casts=completedCasts+game.skills.Casts;
            frame.groupTicks=completedGroups+testPlayer.groups;
            frame.focusTicks=totalFocus+game.Legion.assistsOnFocus;
            frame.ccDeferrals=totalControl+game.Legion.controlDelays;
            frame.peels=totalPeels+game.Legion.peelTicks;frame.zonePlans=totalPlans+game.Legion.zonePlans;
#if UNITY_WEBGL && !UNITY_EDITOR
            frame.prepareMs=game.selection.prepareMs;frame.prepareWorst=game.selection.prepareWorst;
            frame.prepareStage=game.selection.prepareStage;
#endif
        }
        if(trial && frame.elapsed>=trialLength && !game.Paused){trial=false;testPlayer=null;game.Pause(true,"complete");}
        frame.playing=playing;frame.menu=menu;frame.battle=battle;frame.alive=battle && game.Player.Alive;
        frame.slot=slotHeld;frame.aiming=aiming;frame.valid=aiming && preview && preview.PreviewValid;
        frame.why=aiming && preview && !frame.valid ? preview.Reason : "";
        frame.meters=aiming && preview ? Mathf.RoundToInt(preview.Distance*10) : 0;
        if(!aiming){frame.target="";frame.targetHP=-1;}
        else if(preview && preview.Resolved && frame.valid){
            frame.target=preview.Resolved.label;
            frame.targetHP=Mathf.CeilToInt(100*preview.Resolved.health/Mathf.Max(1,preview.Resolved.maxHealth));
        }
        if(battle){
            var p=game.Player.actor.Progression;frame.points=p.SkillPoints;
            for(int i=0;i<3;i++){
                var s=game.skills.CurrentSkill(i);
                frame.blocked[i]=game.skills.BlockReason(i);frame.skill[i]=s.name;frame.rank[i]=p.Rank(i);
                frame.charges[i]=s.charges>0 ? game.skills.Charges(i) : -1;
                frame.cost[i]=game.skills.Mana<s.cost ? 1 : 0;
                frame.cooldown[i]=game.skills.LevelLocked(s) ? -s.required :
                    Mathf.CeilToInt(game.skills.Remaining(i)*10);
                frame.plus[i]=p.CanUpgrade(i);
            }
            frame.note=Time.unscaledTime<clearAt ? note : "";frame.castCount=game.skills.Casts;
        }
        LegionFrame(JsonUtility.ToJson(frame));
    }
}
