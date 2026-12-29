using System;
using System.IO;
using System.IO.Compression;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.AI;
using static LegionMatch;
using Kind=CombatUnit.Kind;

public sealed partial class TeamVision {
    // Visible5v5 is row-major, one 25x25 occlusion bitmap per world cell.
    static byte[] Inflate(string[] src) {
        using(var source=new MemoryStream(Convert.FromBase64String(string.Concat(src))))
        using(var zip=new GZipStream(source,CompressionMode.Decompress))
        using(var output=new MemoryStream()) {zip.CopyTo(output);return output.ToArray();}
    }
    static readonly byte[] blocked=Inflate(EyeData.Visibility),walls=Inflate(EyeData.Walls);
    readonly int[] cell=new int[Size*Size];
    readonly Vector3[] world=new Vector3[Size*Size];
    internal static int Cell(Vector3 p) {
        int x=Mathf.FloorToInt(p.x)+100,z=Mathf.FloorToInt(p.z)+80;
        return x<0 || x>=200 || z<0 || z>=160 ? -1 : z*200+x;
    }
    static bool Bit(byte[] a,int bit)=>(a[bit>>3]&(1<<(bit&7)))!=0;
    internal static bool Blocked(int from,int to) {
        if(from<0 || to<0)return true;
        int x=12+to%200-from%200,y=12+to/200-from/200;
        return x<0 || y<0 || x>24 || y>24 || Bit(blocked,from*625+y*25+x);
    }
    // Wall-only ray for detection. Grass is encoded separately in the source image.
    internal static bool ClearWall(Vector3 a,Vector3 b) {
        int n=Math.Max(1,Mathf.CeilToInt(Dist(a,b)*3));
        for(int i=1;i<=n;i++) {
            int k=Cell(Vector3.Lerp(a,b,(float)i/n));
            if(k<0 || Bit(walls,k))return false;
        }
        return true;
    }
    [Serializable] class Area { public int id,start,count; public Vector3 low,high; }
    [Serializable] class Art { public Area[] areas; public Vector3[] points,vertices;public Vector2[] uv;public int[] triangles; }
    static readonly Art art=JsonUtility.FromJson<Art>(System.Text.Encoding.UTF8.GetString(Inflate(EyeData.Model)));
    internal sealed class Eye {
        internal HeroActor owner;
        internal int team;
        internal Vector3 point;
        internal float expires,hideAt;
        internal GameObject obj;
    }
    internal sealed class Pouch {
        internal int count,placed,cleared,scans,hits,shots,begins,interrupts,approaches,checks,discoveries;
        internal string reason="待命";
        internal float reasonAt;
        internal float active,ready,finish;
        internal Vector3 start,claim;
        internal int casts;
        internal float claimUntil;
        internal Eye removing,pursuit;
        internal LineRenderer ring;
    }
    internal readonly List<Eye> eyes=new List<Eye>();
    internal readonly List<Vector3> sites=new List<Vector3>();
    readonly Dictionary<HeroActor,Pouch> bags=new Dictionary<HeroActor,Pouch>();
    readonly List<CombatUnit> towers=new List<CombatUnit>();
    internal Pouch Bag(HeroActor a)=>bags[a];
    internal const float Duration=6,SweepCooldown=60,RemoveTime=2,RemoveRange=2.1f,ScanRange=5;
    internal int AreaCount=>art.areas.Length;
    internal int snap;
    internal float aimDistance;
    internal bool aimValid;
    internal bool armed;
    internal string notice;
    internal float noticeUntil;
    LineRenderer preview,reach;
    Mesh eyeMesh;Texture2D eyeTexture;Material eyeMaterial;
    void InitEyes() {
        for(int i=0;i<cell.Length;i++) {
            world[i]=origin+yaw*new Vector3(i%Size+.5f-Half,0,i/Size+.5f-Half)*.5f;
            cell[i]=Cell(world[i]);
        }
        foreach(var x in game.structures.Units)if(x.kind==Kind.Tower || x.kind==Kind.Fountain)towers.Add(x);
        foreach(var a in game.Heroes)bags.Add(a,new Pouch());
        foreach(var p in art.points)if(NavMesh.SamplePosition(p,out var h,2,NavMesh.AllAreas))sites.Add(h.position);
        if(Application.isBatchMode)return;
        eyeMesh=new Mesh {vertices=art.vertices,uv=art.uv,triangles=art.triangles};
        eyeMesh.RecalculateBounds();
        eyeTexture=new Texture2D(128,256,TextureFormat.RGBA32,false);
        eyeTexture.LoadRawTextureData(Inflate(EyeData.Pixels));eyeTexture.Apply();
        eyeMaterial=new Material(Shader.Find("PC Demo/Transparent Effect")){mainTexture=eyeTexture};
        eyeMaterial.SetFloat("_UseVertexColor",0);
    }
    static void RetireEye(Eye e) {
        if(e.obj){e.obj.SetActive(false);UnityEngine.Object.Destroy(e.obj);}
    }
    void DisposeEyes() {
        foreach(var e in eyes)RetireEye(e);
        foreach(var b in bags.Values)if(b.ring)UnityEngine.Object.Destroy(b.ring.gameObject);
        if(preview)UnityEngine.Object.Destroy(preview.gameObject);
        if(reach)UnityEngine.Object.Destroy(reach.gameObject);
        if(eyeMaterial)UnityEngine.Object.Destroy(eyeMaterial);
        if(eyeTexture)UnityEngine.Object.Destroy(eyeTexture);
        if(eyeMesh)UnityEngine.Object.Destroy(eyeMesh);
    }
    internal bool Detected(int team,Vector3 p) {
        if(team<0 || team>1)return false;
        foreach(var pair in bags) {
            var u=pair.Key.Unit;
            if(u.team==team && pair.Value.active>Time.time && u.Alive && Dist(p,u.transform.position)<=ScanRange && ClearWall(u.transform.position,p))return true;
        }
        foreach(var t in towers)if(t && t.team==team && t.Alive && Dist(p,t.transform.position)<=t.range && ClearWall(t.transform.position,p))return true;
        return false;
    }
    internal bool Known(int side,Eye e)=>side==e.team || Time.time<e.hideAt && Lit(side,e.point) || Detected(side,e.point);
    bool Message(HeroActor a,string s,bool ok=false) {
        if(a.Unit==game.Player){notice=s;noticeUntil=Time.time+2.2f;}
        return ok;
    }
    internal bool Buy(HeroActor a) {
        var b=bags[a];
        if(b.count>=EyeData.Limit)return Message(a,"侦查眼已达上限");
        if(!a.Progression.PayForEye())return Message(a,"在己方泉水花 50 金购买侦查眼");
        b.count++;return Message(a,"已购买侦查眼  "+b.count+" / "+EyeData.Limit,true);
    }
    bool CanUse(HeroActor a)=>a.Unit.Alive && !game.Paused && !game.structures.MatchEnded &&
        !a.Unit.AttackLocked && Time.time>=a.Unit.silenceUntil && !a.Skills.Channeling && !a.Skills.Dashing;
    internal bool Sweep(HeroActor a) {
        var b=bags[a];
        if(!CanUse(a) || b.ready>Time.time)return Message(a,"扫描暂不可用");
        b.ready=Time.time+SweepCooldown;b.active=Time.time+Duration;b.scans++;
        if(eyeMesh && a.Unit.team==0) {
            if(!b.ring)b.ring=game.CreateRing("Detection",ScanRange,null);
            b.ring.startColor=b.ring.endColor=new Color(1,.7f,.21f,.75f);
        }
        return Message(a,"扫描中   靠近敌眼并停留 2 秒排眼",true);
    }
    internal bool Site(HeroActor a,Vector3 p,out Vector3 q) {
        q=p;
        if(Dist(a.transform.position,p)>EyeData.Reach+.001f)return false;
        if(!NavMesh.SamplePosition(p,out var h,1,NavMesh.AllAreas))return false;
        q=h.position;
        int id=Cell(q);
        return id>=0 && !Bit(walls,id) && Dist(a.transform.position,q)<=EyeData.Reach &&
            ClearWall(a.transform.position,q) && !NearWard(a.Unit.team,q,1.5f);
    }
    internal bool ResolveSite(HeroActor a,Vector3 p,out Vector3 q,out int area,bool manual=false) {
        q=p;area=0;
        if(Dist(a.transform.position,p)>EyeData.Reach+.001f)return false;
        if(!manual) {
            float best=float.PositiveInfinity;
            foreach(var zone in art.areas) {
                if(p.x<zone.low.x || p.z<zone.low.z || p.x>zone.high.x || p.z>zone.high.z)continue;
                for(int j=zone.start;j<zone.start+zone.count;j++) {
                    if(!Site(a,art.points[j],out var hit))continue;
                    float d=Dist(hit,p);
                    if(d<best) {best=d;q=hit;area=zone.id;}
                }
            }
        }
        return area!=0 || Site(a,p,out q);
    }
    internal bool NearWard(int team,Vector3 p,float range) {
        foreach(var e in eyes)if(e.team==team && Dist(e.point,p)<range)return true;
        return false;
    }
    internal bool Place(HeroActor a,Vector3 p,bool manual=false) {
        var b=bags[a];
        if(b.count==0)return Message(a,"请先在泉水购买侦查眼");
        if(!CanUse(a))return Message(a,"现在无法插眼");
        if(!ResolveSite(a,p,out var q,out var area,manual))return Message(a,"请选择 8 米内无阻挡的空地");
        b.count--;b.placed++;
        var e=new Eye {owner=a,team=a.Unit.team,point=q,hideAt=Time.time+1.5f,expires=Time.time+EyeData.Duration};
        eyes.Add(e);
        if(eyeMesh) {
            e.obj=new GameObject("侦查眼 61004",typeof(MeshFilter),typeof(MeshRenderer));
            e.obj.transform.position=q;e.obj.transform.rotation=yaw;
            e.obj.GetComponent<MeshFilter>().sharedMesh=eyeMesh;
            e.obj.GetComponent<MeshRenderer>().sharedMaterial=eyeMaterial;
            var ring=game.CreateRing("Eye",.82f,e.obj.transform);
            ring.transform.localPosition=Vector3.up*.12f;
            ring.startColor=ring.endColor=e.team==0 ? Color.cyan : Color.red;
            e.obj.SetActive(e.team==0);
        }
        refresh=0;
        return Message(a,"侦查眼已部署   90 秒",true);
    }
    internal Eye Threat(HeroActor a,float range) {
        Eye best=null;
        foreach(var e in eyes) {
            if(e.team==a.Unit.team)continue;
            float d=Dist(a.transform.position,e.point);
            if(d<=range && Known(a.Unit.team,e)){range=d;best=e;}
        }
        return best;
    }
    // Only record an enemy eye while someone on this side can actually see it.
    internal sealed class Sighting {internal Vector3 point;internal float seen;}
    readonly List<Sighting>[] reports={new List<Sighting>(),new List<Sighting>()};
    internal int IntelCount(int side)=>reports[side].Count;
    internal bool Scanning(int side,Vector3 p) {
        foreach(var kv in bags)if(kv.Key.Unit.team==side && kv.Key.Unit.Alive && kv.Value.active>Time.time &&
            Dist(kv.Key.transform.position,p)<=ScanRange && ClearWall(kv.Key.transform.position,p))return true;
        return false;
    }
    internal Sighting Lead(int team,Vector3 p,float range) {
        Sighting best=null;
        foreach(var s in reports[team]) {
            float d=Dist(p,s.point);
            if(d<=range){range=d;best=s;}
        }
        return best;
    }
    void RememberEyes() {
        for(int team=0;team<2;team++) {
            var list=reports[team];
            foreach(var e in eyes) {
                if(e.team==team || !Known(team,e))continue;
                var memory=Lead(team,e.point,.4f);
                if(memory==null) {
                    memory=new Sighting{point=e.point};list.Add(memory);
                    foreach(var pair in bags)if(pair.Key.Unit.team==team && pair.Value.active>Time.time && Dist(pair.Key.transform.position,e.point)<=ScanRange)pair.Value.discoveries++;
                }
                memory.seen=Time.time;
            }
            float ttl=game.Legion.Tier(team)==0 ? 2 : game.Legion.Tier(team)==1 ? 15 : 30;
            for(int i=list.Count-1;i>=0;i--) {
                var s=list[i];
                if(Time.time-s.seen>ttl || s.seen<Time.time && Detected(team,s.point))list.RemoveAt(i);
            }
        }
    }
    internal bool Assigned(HeroActor a,Vector3 p) {
        foreach(var kv in bags)if(kv.Key!=a && kv.Key.Unit.team==a.Unit.team &&
            (kv.Value.removing!=null && Dist(kv.Value.removing.point,p)<1 ||
             kv.Value.claimUntil>Time.time && Dist(kv.Value.claim,p)<1.4f && kv.Key.Unit.Alive))return true;
        return false;
    }
    void CancelClear(HeroActor a,Pouch b,string reason) {
        if(b.removing==null)return;
        b.interrupts++;b.removing=null;b.finish=0;b.reason=reason;b.reasonAt=Time.time;
        if(a.Unit.Alive)Message(a,"排眼中断  "+reason);
    }
    void UpdateClear(HeroActor a,Pouch b) {
        var pos=a.transform.position;
        if(b.removing!=null) {
            if(!eyes.Contains(b.removing)){CancelClear(a,b,"眼位失效");return;}
            if(!Known(a.Unit.team,b.removing)){CancelClear(a,b,"丢失视野");return;}
            if(Dist(pos,b.start)>.25f || Dist(pos,b.removing.point)>RemoveRange){CancelClear(a,b,"离开范围");return;}
            if(b.hits!=a.Unit.hitsReceived){CancelClear(a,b,"受到伤害");return;}
            if(b.shots!=a.Unit.shots || a.Skills.Casts!=b.casts){CancelClear(a,b,"攻击或施法");return;}
        }
        if(!CanUse(a) || a.AttackTarget || a.Unit.WindingUp || a.Skills.Busy || !a.Navigable || a.Agent.velocity.sqrMagnitude>.1f) {
            CancelClear(a,b,"移动或战斗");return;
        }
        var target=b.removing ?? Threat(a,RemoveRange);
        if(target==null || !ClearWall(pos,target.point)){CancelClear(a,b,"地形遮挡");return;}
        if(b.removing==null) {
            if(a.Unit!=game.Player && (Assigned(a,target.point) || a.Agent.hasPath && !a.Agent.isStopped))return;
            b.removing=target;b.start=pos;b.hits=a.Unit.hitsReceived;b.shots=a.Unit.shots;b.casts=a.Skills.Casts;
            b.finish=Time.time+RemoveTime;b.begins++;b.reason="排眼中";b.reasonAt=Time.time;
            return;
        }
        if(Time.time<b.finish)return;
        RetireEye(target);eyes.Remove(target);b.cleared++;b.removing=null;b.claimUntil=0;
        reports[a.Unit.team].RemoveAll(s=>Dist(s.point,target.point)<.5f);
        b.reason="已排眼";b.reasonAt=Time.time;
        a.Progression.Earn(0,EyeData.Bounty);Message(a,"排眼完成   +25 金");
    }
    void UpdateEyes() {
        for(int i=eyes.Count-1;i>=0;i--)if(Time.time>=eyes[i].expires){RetireEye(eyes[i]);eyes.RemoveAt(i);}
        foreach(var kv in bags) {
            var a=kv.Key;var b=kv.Value;var pos=a.transform.position;
            if(!a.Unit.Alive)b.active=0;
            if(b.ring) {b.ring.enabled=b.active>Time.time;b.ring.transform.position=pos+Vector3.up*.15f;}
            UpdateClear(a,b);
        }
        foreach(var e in eyes)Stamp(light[e.team],e.point,EyeData.Radius,false);
        RememberEyes();
        foreach(var e in eyes)if(e.obj)e.obj.SetActive(Known(0,e));
        if(!game.Player.Alive || game.structures.MatchEnded)CancelEye();
    }
    internal void CancelEye(){armed=false;aimValid=false;snap=0;if(preview)preview.enabled=false;if(reach)reach.enabled=false;}
    internal void AimEye() {
        if(armed){CancelEye();return;}
        if(Bag(game.Player.actor).count==0){Message(game.Player.actor,"回泉水按 G 购买侦查眼");return;}
        game.skills.CancelAim();armed=true;
        if(eyeMesh && !preview) {
            preview=game.CreateRing("Ward preview",EyeData.Radius,null);
            reach=game.CreateRing("Cast range",EyeData.Reach,null);
            reach.startColor=reach.endColor=new Color(1,.86f,.45f,.9f);
        }
        if(reach){reach.enabled=true;reach.transform.position=game.Player.transform.position+Vector3.up*.13f;}
    }
    internal bool InputEyes(bool map) {
        if(game.structures.MatchEnded)return false;
        var a=game.Player.actor;
        if(Input.GetKeyDown(KeyCode.G))Buy(a);
        if(game.progression.ShopOpen){CancelEye();return false;}
        if(Input.GetKeyDown(KeyCode.X))Sweep(a);
        if(Input.GetKeyDown(KeyCode.Z))AimEye();
        if(!armed)return false;
        if(Input.GetMouseButtonDown(1) || Input.GetKeyDown(KeyCode.Q) || Input.GetKeyDown(KeyCode.W) || Input.GetKeyDown(KeyCode.E) || game.skills.ArmedSlot>=0) {CancelEye();return true;}
        bool valid=!map && !game.skills.PointerOverHud(Input.mousePosition);
        if(!game.selection.rig.ProjectGround(Input.mousePosition,game.demo.spawn.y,out var p))valid=false;
        bool manual=Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
        snap=0;aimDistance=0;var landing=p;
        aimValid=valid && ResolveSite(a,p,out landing,out snap,manual);
        if(valid)aimDistance=Dist(a.transform.position,aimValid ? landing : p);
        if(preview) {
            preview.enabled=valid;
            reach.transform.position=a.transform.position+Vector3.up*.13f;
            preview.transform.position=(aimValid ? landing : p)+Vector3.up*.17f;
            preview.startColor=preview.endColor=aimValid ? Color.cyan : Color.red;
        }
        if(valid && Input.GetMouseButtonDown(0) && Place(a,p,manual))CancelEye();
        return true;
    }
}
