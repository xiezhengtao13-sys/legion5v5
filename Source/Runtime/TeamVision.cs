using System;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using Kind=CombatUnit.Kind;

// Two independent masks. The camera only consumes team zero's mask.
// Coordinates are in the same rotated ground plane as BattleMap.Project.
public sealed partial class TeamVision {
    [Serializable] internal class Shape {
        public float x,z,a,b,yaw;public bool circle;public int patch;
        internal Vector3 Center=>new Vector3(x,.08f,z);
    }
    [Serializable] class Data { public float hero,minion,building;public Shape[] regions; }
    const int Size=464,Half=Size/2;
    internal const float Reveal=1.6f;
    static readonly Data data=JsonUtility.FromJson<Data>(SightData.Json);
    readonly CombatDemo game;
    readonly Quaternion yaw,inv;
    readonly Vector3 origin=new Vector3(3,0,0);
    // Immutable map geometry only. Vision masks, wards and reveals belong to the current match.
    static byte[] brushCache;
    static float brushYaw;
    readonly byte[] patches;
    readonly byte[][] light={new byte[Size*Size],new byte[Size*Size]};
    readonly Dictionary<BattleJungle.Camp,float>[] spawn={new Dictionary<BattleJungle.Camp,float>(),new Dictionary<BattleJungle.Camp,float>()};
    internal float Expected(int side,BattleJungle.Camp camp) {
        if(Lit(side,camp.center))return camp.spawned ? 0 : camp.readyAt;
        return spawn[side].TryGetValue(camp,out var time) ? time : 0;
    }
    readonly Dictionary<CombatUnit,float> exposed=new Dictionary<CombatUnit,float>();
    readonly List<CombatUnit> expired=new List<CombatUnit>();
    internal readonly List<Vector3> hides=new List<Vector3>();
    public int Volumes=>data.regions.Length;
    public int Patches=>data.regions.Select(x=>x.patch).Distinct().Count();
    public int visibleEnemies;
    float refresh;
    Color32[] pixels;
    GameObject overlay;
    Texture2D texture;
    Material mat;
    Mesh mesh;
    public TeamVision(CombatDemo game) {
        this.game=game;yaw=Quaternion.Euler(0,game.selection.rig.yaw,0);inv=Quaternion.Inverse(yaw);
        if(brushCache!=null && brushYaw==game.selection.rig.yaw)patches=brushCache;
        else{
            patches=new byte[Size*Size];
            foreach(var r in data.regions) {
                float c=Mathf.Cos(r.yaw),s=Mathf.Sin(r.yaw);
                var center=Local(r.Center);int radius=Mathf.CeilToInt(2*(r.a+r.b))+2;
                for(int y=Mathf.Max(0,(int)center.z-radius);y<=Mathf.Min(Size-1,(int)center.z+radius);y++)
                for(int x=Mathf.Max(0,(int)center.x-radius);x<=Mathf.Min(Size-1,(int)center.x+radius);x++) {
                    var d=yaw*new Vector3(x+.5f-center.x,0,y+.5f-center.z)*.5f;
                    if(r.circle ? d.sqrMagnitude<=r.a*r.a : Mathf.Abs(c*d.x-s*d.z)<=r.a && Mathf.Abs(s*d.x+c*d.z)<=r.b)
                        patches[y*Size+x]=(byte)r.patch;
                }
            }
            brushYaw=game.selection.rig.yaw;brushCache=patches;
        }
        foreach(var r in data.regions)
            if(NavMesh.SamplePosition(r.Center,out var h,2,NavMesh.AllAreas) && Brush(h.position)==r.patch)hides.Add(h.position);
        foreach(var table in spawn)foreach(var camp in game.jungle.Camps)table[camp]=camp.readyAt;
        InitEyes();
        if(!Application.isBatchMode)CreateOverlay();
        Update(true);
    }
    Vector3 Local(Vector3 p)=>inv*(p-origin)*2+new Vector3(Half,0,Half);
    int Index(Vector3 p) {
        var v=Local(p);int x=Mathf.FloorToInt(v.x),y=Mathf.FloorToInt(v.z);
        return x<0 || y<0 || x>=Size || y>=Size ? -1 : y*Size+x;
    }
    public int Brush(Vector3 p) {int i=Index(p);return i<0 ? 0 : patches[i];}
    public bool Lit(int team,Vector3 p) {
        if(team<0 || team>1)return true;
        int i=Index(p);return i>=0 && light[team][i]>=128;
    }
    public bool Revealed(CombatUnit u)=>exposed.TryGetValue(u,out float until) && until>Time.time;
    public bool Visible(int team,CombatUnit u) {
        if(!u)return false;
        if(u.team==team)return true;
        if(team>1)return !u.Invisible;
        if(u.Stasis)return false;
        if(u.Invisible)return Detected(team,u.transform.position);
        if(u.kind!=Kind.Hero && u.kind!=Kind.Monster && u.kind!=Kind.Minion)return true;
        return Lit(team,u.transform.position) || u.team<2 && (Revealed(u) || u.kind==Kind.Hero && Detected(team,u.transform.position));
    }
    public void Expose(CombatUnit u,bool force=false) {
        if(!force && u && !Lit(1-u.team,u.transform.position) && !game.Heroes.Any(a=>a.Unit.team!=u.team && a.Unit.Alive && LegionMatch.Dist(a.transform.position,u.transform.position)<=data.hero && ClearWall(a.transform.position,u.transform.position)))return;
        if(u && u.team<2 && u.kind==Kind.Hero && u.Alive)exposed[u]=Time.time+Reveal;
    }
    void Stamp(byte[] mask,Vector3 p,float range,bool trueSight) {
        int patch=Brush(p),source=Cell(p);
        Vector3 center=Local(p);float r=range*2;
        int x0=Mathf.Max(0,(int)(center.x-r-2)),y0=Mathf.Max(0,(int)(center.z-r-2));
        int x1=Mathf.Min(Size-1,(int)(center.x+r+2)),y1=Mathf.Min(Size-1,(int)(center.z+r+2));
        for(int y=y0;y<=y1;y++) {
            float dz=y+.5f-center.z;
            // Only visit columns which can contribute a positive falloff.
            float extent=r*r+4*r-dz*dz;
            if(extent<0)continue;
            float half=Mathf.Sqrt(extent);
            int last=Mathf.Min(x1,Mathf.FloorToInt(center.x+half));
            for(int x=Mathf.Max(x0,(int)(center.x-half-.5f));x<=last;x++) {
                int i=y*Size+x;
                if(mask[i]==255 || !trueSight && patches[i]!=0 && patches[i]!=patch)continue;
                float dx=x+.5f-center.x;
                float delta=(r*r-dx*dx-dz*dz)/r;
                int l=(int)(128+delta*36);
                if(l<=mask[i])continue;
                if(Blocked(source,cell[i]) && !(patches[i]!=0 && (trueSight || patches[i]==patch) && ClearWall(p,GroundCell(i))))continue;
                mask[i]=(byte)Math.Min(l,255);
            }
        }
    }
    // Structure footprints remain fixed until death, revival or a position change.
    readonly byte[][] fixedLight={new byte[Size*Size],new byte[Size*Size]};
    readonly Dictionary<CombatUnit,Vector3> emitters=new Dictionary<CombatUnit,Vector3>();
    void RestoreStructures() {
        bool rebuild=false;int live=0;
        foreach(var u in game.structures.Units) {
            if(!u || !u.Alive || u.team<0 || u.team>1 || u.kind==Kind.Minion || u.kind==Kind.Hero || u.IsProjection)continue;
            live++;
            if(!emitters.TryGetValue(u,out var saved) || saved!=u.transform.position)rebuild=true;
        }
        if(rebuild || live!=emitters.Count){
            emitters.Clear();
            foreach(var m in fixedLight)Array.Clear(m,0,m.Length);
            foreach(var u in game.structures.Units) {
                if(!u || !u.Alive || u.team<0 || u.team>1 || u.kind==Kind.Minion || u.kind==Kind.Hero || u.IsProjection)continue;
                var pos=u.transform.position;
                emitters[u]=pos;Stamp(fixedLight[u.team],pos,data.building,true);
            }
        }
        for(int k=0;k<2;k++)Buffer.BlockCopy(fixedLight[k],0,light[k],0,light[k].Length);
    }
    static readonly Color32[] fogPalette=FogPalette();
    static Color32[] FogPalette(){
        var palette=new Color32[512];
        for(int i=0;i<256;i++){
            palette[i]=new Color32(17,19,17,(byte)((255-i)*140/255));
            palette[i+256]=new Color32(4,29,37,(byte)((255-i)*165/255));
        }
        return palette;
    }
    float uploadAt;
    bool pendingOverlay;
    public void Update(bool force=false) {
        if(!force && Time.time<refresh){
            if(pendingOverlay && texture)DrawOverlay(false);
            return;
        }
        refresh=Time.time+.1f;
        expired.Clear();
        foreach(var kv in exposed)if(!kv.Key || !kv.Key.Alive || kv.Value<=Time.time)expired.Add(kv.Key);
        foreach(var u in expired)exposed.Remove(u);
        RestoreStructures();
        foreach(var u in game.World) {
            if(!u.Alive || u.team<0 || u.team>1 || u.IsProjection)continue;
            bool building=u.kind!=Kind.Hero && u.kind!=Kind.Minion;
            if(building && emitters.ContainsKey(u))continue;
            Stamp(light[u.team],u.transform.position,building ? data.building : u.kind==Kind.Hero ? data.hero : data.minion,building);
        }
        UpdateEyes();
        for(int side=0;side<2;side++)foreach(var camp in game.jungle.Camps)
            if(Lit(side,camp.center))spawn[side][camp]=camp.spawned ? 0 : camp.readyAt;
        visibleEnemies=game.Heroes.Count(a=>a.Unit.team==1 && a.Unit.Alive && Visible(0,a.Unit));
        if(!texture)return;
        bool trace=game.Legion.developer && game.Legion.trace;
#if UNITY_WEBGL
        // Sight, detection and AI stay at 10 Hz. Only defer the cosmetic GPU copy.
        if(!force && !trace && !pendingOverlay){
            if(Time.time>=uploadAt)pendingOverlay=true;
            return;
        }
#endif
        DrawOverlay(trace);
    }
    // Draw on the following frame so a full mask refresh and the texture upload
    // do not compete for the same frame budget. At <=10 FPS never starve uploads.
    void DrawOverlay(bool trace){
        pendingOverlay=false;
#if UNITY_WEBGL
        bool busy=game.effects && game.effects.ActiveCount>=18;
        uploadAt=Time.time+(WebPilot.Saver ? .24f : WebPilot.Economy ? .15f : busy ? .12f : 0);
        int edge=WebPilot.Economy && !trace ? Size/2 : Size;
        if(texture.width!=edge && texture.Reinitialize(edge,edge))pixels=new Color32[edge*edge];
#endif
        int source=Cell(game.Player.transform.position);
        int width=texture.width,stride=Size/width;
        if(!trace && stride==1){
            var mask=light[0];
            for(int j=0;j<pixels.Length;j++)pixels[j]=fogPalette[mask[j]+(patches[j]!=0 ? 256 : 0)];
        }else if(!trace){
            var mask=light[0];
            for(int y=0,j=0;y<Size;y+=stride)
                for(int i=y*Size,last=i+Size;i<last;i+=stride)
                    pixels[j++]=fogPalette[mask[i]+(patches[i]!=0 ? 256 : 0)];
        }else for(int j=0;j<pixels.Length;j++) {
            int i=stride==1 ? j : ((j/width)*Size+j%width)*stride;
            byte alpha=(byte)((255-light[0][i])*(patches[i]>0 ? 165 : 140)/255);
            if(trace && cell[i]>=0 && source>=0 && Mathf.Abs(cell[i]%200-source%200)<=12 && Mathf.Abs(cell[i]/200-source/200)<=12) {
                pixels[j]=Blocked(source,cell[i]) ? new Color32(234,84,47,145) : new Color32(27,211,188,42);continue;
            }
            pixels[j]=patches[i]>0 ? new Color32(4,29,37,alpha) : new Color32(17,19,17,alpha);
        }
        texture.SetPixels32(pixels);texture.Apply(false);
    }
    void CreateOverlay() {
        int edge=Size;
#if UNITY_WEBGL
        if(WebPilot.Economy)edge=Size/2;
#endif
        texture=new Texture2D(edge,edge,TextureFormat.RGBA32,false){filterMode=FilterMode.Bilinear,wrapMode=TextureWrapMode.Clamp};
        pixels=new Color32[edge*edge];
        overlay=new GameObject("Shared vision · blue",typeof(MeshFilter),typeof(MeshRenderer));
        overlay.transform.SetPositionAndRotation(origin,yaw);
        float r=Size*.5f;
        mesh=new Mesh {vertices=new[]{new Vector3(-r,0,-r),new Vector3(r,0,-r),new Vector3(r,0,r),new Vector3(-r,0,r)},
            uv=new[]{new Vector2(-.5f,-.5f),new Vector2(1.5f,-.5f),new Vector2(1.5f,1.5f),new Vector2(-.5f,1.5f)},triangles=new[]{0,2,1,0,3,2}};
        overlay.GetComponent<MeshFilter>().sharedMesh=mesh;
        mat=new Material(Shader.Find("PC Demo/Transparent Effect")){mainTexture=texture,renderQueue=3980};
        mat.SetFloat("_ZTest",8);mat.SetFloat("_UseVertexColor",0);
        overlay.GetComponent<MeshRenderer>().sharedMaterial=mat;
    }
    public void Mini(Rect rect) {
        if(!texture)return;
        float side=308f/Size,start=(1-side)*.5f;
        GUI.color=Color.white;GUI.DrawTextureWithTexCoords(rect,texture,new Rect(start,start,side,side),true);
    }
    public void Dispose() {
        DisposeEyes();
        if(overlay) {overlay.SetActive(false);UnityEngine.Object.Destroy(overlay);}
        if(texture)UnityEngine.Object.Destroy(texture);
        if(mesh)UnityEngine.Object.Destroy(mesh);
        if(mat)UnityEngine.Object.Destroy(mat);
    }
}
