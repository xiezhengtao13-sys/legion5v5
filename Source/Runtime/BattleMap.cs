using UnityEngine;
using System.Linq;

// Cache the static terrain once. Markers and camera bounds use the same projection as clicks.
public sealed class BattleMap {
#if UNITY_WEBGL
    static Rect Panel=>WebPilot.Touch ? new Rect(1022,66,242,242) : DesktopPanel;
    static Rect Tiles=>WebPilot.Touch ? new Rect(1028,72,230,230) : DesktopTiles;
#else
    static Rect Panel=>DesktopPanel;
    static Rect Tiles=>DesktopTiles;
#endif
    static readonly Rect DesktopPanel=new Rect(990,397,275,309);
    static readonly Rect DesktopTiles=new Rect(996,403,263,263);
    static readonly Vector3 Center=new Vector3(3,.3f,0);
    const float Half=77;
    readonly CombatDemo combat;
    readonly Quaternion yaw;
    RenderTexture terrain;
    public BattleMap(CombatDemo game) {
        combat=game;
        yaw=Quaternion.Euler(0,game.selection.rig.yaw,0);
    }
    public void Capture() {
        redrawAt=0;
        if(terrain!=null && terrain.IsCreated()) return;
        int terrainSize=512;
#if UNITY_WEBGL
        if(WebPilot.Economy)terrainSize=288;
#endif
        if(terrain==null) terrain=new RenderTexture(terrainSize,terrainSize,24);
        var go=new GameObject("Terrain Snapshot");
        var cam=go.AddComponent<Camera>();
        cam.CopyFrom(combat.demo.view);cam.enabled=false;
        cam.orthographic=true;cam.orthographicSize=Half;cam.aspect=1;
        cam.nearClipPlane=.1f;cam.farClipPlane=350;
        cam.transform.SetPositionAndRotation(Center+Vector3.up*190,yaw*Quaternion.Euler(90,0,0));
        cam.clearFlags=CameraClearFlags.SolidColor;cam.backgroundColor=new Color(.035f,.07f,.105f);
        cam.targetTexture=terrain;
        try { cam.Render(); }
        finally { cam.targetTexture=null;Object.Destroy(go); }
    }
    // Batch minor markers in one transparent layer. Keep heroes, eyes and the
    // camera outline live, in the same coordinate system used for teleport.
    const int Edge=256;
    Texture2D markers;
    Color32[] dots;
    float redrawAt;
    void DrawMarkers(){
        if(!markers){
            markers=new Texture2D(Edge,Edge,TextureFormat.RGBA32,false){filterMode=FilterMode.Point,wrapMode=TextureWrapMode.Clamp};
            dots=new Color32[Edge*Edge];
        }
        var rect=Tiles;
        if(Time.time>=redrawAt){
            redrawAt=Time.time+.125f;
            System.Array.Clear(dots,0,dots.Length);
            foreach(var u in combat.World){
                if(!u.Alive || u.kind==CombatUnit.Kind.Hero || u.team!=0 && !combat.Seen(0,u))continue;
                var p=Project(u.transform.position);
                if(!rect.Contains(p))continue;
                int cx=(int)((p.x-rect.x)*Edge/rect.width),cy=Edge-1-(int)((p.y-rect.y)*Edge/rect.height);
                int r=u.kind==CombatUnit.Kind.Minion ? 1 : u.kind==CombatUnit.Kind.Monster ? 2 : u.kind==CombatUnit.Kind.Crystal ? 4 : 3;
                var tone=u.team==0 ? new Color32(51,204,255,255) : u.team==1 ? new Color32(255,71,64,255) : new Color32(255,184,38,255);
                for(int y=-r-1;y<=r+1;y++)for(int x=-r-1;x<=r+1;x++){
                    if((uint)(cx+x)>=Edge || (uint)(cy+y)>=Edge)continue;
                    dots[(cy+y)*Edge+cx+x]=Mathf.Abs(x)>r || Mathf.Abs(y)>r ? new Color32(0,0,0,255) : tone;
                }
            }
            markers.SetPixels32(dots);markers.Apply(false);
        }
        GUI.color=Color.white;GUI.DrawTexture(rect,markers);
    }
    public void Dispose() {
        if(markers)Object.Destroy(markers);
        dots=null;
        if(terrain!=null) { terrain.Release();Object.Destroy(terrain);terrain=null; }
    }
    public Vector2 Project(Vector3 point) {
        var p=Quaternion.Inverse(yaw)*(point-Center);
        return Tiles.center+new Vector2(p.x,-p.z)*(Tiles.width/(2*Half));
    }
    public Vector3 Unproject(Vector2 gui) {
        var p=(gui-Tiles.center)*(2*Half/Tiles.width);
        return Center+yaw*new Vector3(p.x,0,-p.y);
    }
    public bool HandleMouse() {
        float scale=Mathf.Min(Screen.width/1280f,Screen.height/720f);
        Vector2 gui=new Vector2(Input.mousePosition.x-Screen.width*.5f,Screen.height*.5f-Input.mousePosition.y)/scale+new Vector2(640,360);
        if(!Panel.Contains(gui)) return false;
        if(Tiles.Contains(gui) && !combat.structures.MatchEnded) {
            if(Input.GetMouseButtonDown(0)) {
                if(combat.Player.actor.TravelAim>0)combat.Player.actor.TravelTo(Unproject(gui),true);
                else combat.selection.rig.Inspect(Unproject(gui));
            }
            if(Input.GetMouseButtonDown(1)) {
                if(combat.Player.actor.TravelAim>0)combat.Player.actor.CancelTravel();
                else if(combat.Sight!=null && combat.Sight.armed)combat.Sight.CancelEye();
                  else if(combat.skills.ArmedSlot>=0) combat.skills.CancelAim();
                else combat.Move(Unproject(gui));
            }
        }
        return true;
    }
    static void Fill(Rect rect,Color color) {
        GUI.color=color;GUI.DrawTexture(rect,Texture2D.whiteTexture);
    }
    static void Dot(Vector2 p,int size,Color color) {
        var r=new Rect(p.x-size*.5f,p.y-size*.5f,size,size);
        Fill(new Rect(r.x-1,r.y-1,size+2,size+2),Color.black);Fill(r,color);
    }
    public void DrawStatus() {
        Color old=GUI.color;
        var dark=new Color(.025f,.06f,.09f,.88f);
        var blue=new Color(.39f,.84f,1);
        var mint=new Color(.39f,.93f,.72f);
        var gold=new Color(1,.83f,.47f);
        var s=combat.structures;var player=combat.Player;
        var text=new GUIStyle(GUI.skin.label) {fontSize=15,wordWrap=true};
        var title=new GUIStyle(text) {fontSize=19,fontStyle=FontStyle.Bold};
        int seconds=Mathf.FloorToInt(Time.time-s.StartedAt);
        Fill(new Rect(14,14,300,150),dark);
        Fill(new Rect(14,14,4,150),mint);
        Fill(new Rect(30,59,266,6),new Color(.18f,.26f,.31f));
        Fill(new Rect(30,59,266*player.health/player.maxHealth,6),mint);
        GUI.color=old;
        GUI.Label(new Rect(28,22,160,32),player.label,title);
        GUI.color=mint;
        GUI.Label(new Rect(165,23,132,28),player.health.ToString("0")+" / "+player.maxHealth.ToString("0"),new GUIStyle(text){alignment=TextAnchor.MiddleRight});
        GUI.color=old;
        GUI.Label(new Rect(28,73,272,26),"击倒  "+combat.Kills+"       死亡  "+combat.PlayerDeaths+"       B  回泉水",text);
        GUI.Label(new Rect(28,103,272,54),combat.Status,text);
        Fill(new Rect(14,176,300,137),dark);
        int Towers(int team) => s.Units.Count(u=>u.team==team && u.kind==CombatUnit.Kind.Tower && u.Alive);
        int Bases(int team) => s.Units.Count(u=>u.team==team && u.kind==CombatUnit.Kind.Barracks && u.Alive);
        GUI.color=gold;
        GUI.Label(new Rect(28,185,275,32),(seconds/60).ToString("00")+":"+(seconds%60).ToString("00")+"    第 "+s.Waves+" 波",title);
        GUI.color=old;
        GUI.Label(new Rect(28,220,275,26),s.MatchEnded ? "对局已结束" : "下一波  "+Mathf.CeilToInt(s.NextWaveAt-Time.time)+" 秒      在场  "+s.Units.Count(u=>u.kind==CombatUnit.Kind.Minion && u.Alive)+" 兵",text);
        GUI.color=blue;GUI.Label(new Rect(28,254,130,52),"我方防御塔  "+Towers(0)+"\n我方兵营      "+Bases(0),text);
        GUI.color=new Color(1,.6f,.52f);GUI.Label(new Rect(172,254,130,52),"敌方防御塔  "+Towers(1)+"\n敌方兵营      "+Bases(1),text);
        Fill(new Rect(14,325,300,84),dark);
        GUI.color=old;
        GUI.Label(new Rect(28,335,274,69),(combat.Legion?.Enabled ?? false) ? "右键移动或攻击   S 停止   T 重开\nF9 双方战况   Ctrl + Q/W/E 加点\nEsc 暂停   Tab 返回选人" : "右键移动或攻击   S 停止   T 重开\nF8 练习英雄   鼠标悬停查看技能\nEsc 暂停   Tab 返回选人",text);
        Fill(new Rect(335,14,640,86),dark);
        Fill(new Rect(990,14,275,117),dark);
        Fill(new Rect(990,153,275,130),dark);
        if(!combat.selection.rig.Overview) Fill(new Rect(335,567,610,139),dark);
        GUI.color=old;
        if(GUI.Button(new Rect(1001,24,253,40),"返回选择（Tab）",new GUIStyle(GUI.skin.button){fontSize=17})) {
            combat.selection.OpenMenu();GUIUtility.ExitGUI();
        }
        GUI.Label(new Rect(1003,74,250,51),"M  全图总览      空格  跟随英雄\n滚轮  缩放      Esc  暂停",text);
    }
    public void Draw() {
        if(Event.current.type!=EventType.Repaint) return;
        Color prev=GUI.color;
        Fill(Panel,new Color(.025f,.06f,.09f,.95f));
        GUI.color=new Color(.73f,.79f,.85f);
        if(terrain) GUI.DrawTexture(Tiles,terrain,ScaleMode.StretchToFill,false);
        combat.Sight?.Mini(Tiles);
        bool batched=false;
#if UNITY_WEBGL
        batched=WebPilot.Economy;
        if(batched)DrawMarkers();
#endif
        foreach(var u in combat.World) {
            if(batched && u.kind!=CombatUnit.Kind.Hero)continue;
            if(!u.Alive || u==combat.Player || (u.team!=0 && !combat.Seen(0,u))) continue;
            var p=Project(u.transform.position);
            if(!Tiles.Contains(p)) continue;
            int size=u.kind==CombatUnit.Kind.Minion ? 3 : u.kind==CombatUnit.Kind.Monster ? 4 : u.kind==CombatUnit.Kind.Hero || u.kind==CombatUnit.Kind.Crystal ? 9 : 6;
            Dot(p,size,u.team==0 ? new Color(.2f,.8f,1) : u.team==1 ? new Color(1,.28f,.25f) : new Color(1,.72f,.15f));
        }
        var rig=combat.selection.rig;
        if(!rig.Overview && rig.ProjectGround(new Vector2(Screen.width*.5f,Screen.height*.5f),Center.y,out var focus)) {
            var p=Project(focus);
            float v=rig.followZoom*Tiles.width/(2*Half);
            float w=v*rig.view.aspect,h=v/Mathf.Sin(rig.pitch*Mathf.Deg2Rad);
            float x=Mathf.Max(Tiles.x,p.x-w),y=Mathf.Max(Tiles.y,p.y-h);
            w=Mathf.Min(Tiles.xMax,p.x+w)-x;h=Mathf.Min(Tiles.yMax,p.y+h)-y;
            var edge=new Color(1,1,1,.85f);
            Fill(new Rect(x,y,w,1),edge); Fill(new Rect(x,y+h,w,1),edge);
            Fill(new Rect(x,y,1,h),edge); Fill(new Rect(x+w,y,1,h),edge);
        }
        if(combat.Sight!=null)foreach(var e in combat.Sight.eyes)if(combat.Sight.Known(0,e)) {
            var spot=Project(e.point);
            if(!Tiles.Contains(spot))continue;
            Dot(spot,7,e.team==0 ? new Color(.35f,1,.7f) : Color.red);
            Dot(spot,3,Color.black);
        }
        if(combat.Player.Alive) Dot(Project(combat.Player.transform.position),10,new Color(.55f,1,.38f));
        GUI.color=prev;
#if UNITY_WEBGL
        if(WebPilot.Touch)return;
#endif
        GUI.Label(new Rect(994,669,267,30),"左键查看   右键移动   空格跟随",new GUIStyle(GUI.skin.label) { fontSize=15,alignment=TextAnchor.MiddleCenter });
    }
}
