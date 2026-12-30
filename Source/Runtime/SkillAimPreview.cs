using UnityEngine;

// Native indicator art; preview and casting share the same target/navigation decision.
public sealed class SkillAimPreview : MonoBehaviour
{
    public CombatDemo combat;
    public GameObject circlePrefab,linePrefab,conePrefab;
    public bool PreviewValid { get; private set; }
    public Vector3 Destination { get; private set; }
    public CombatUnit Resolved {get; private set;}
    public float Distance {get; private set;}
    public string Reason { get; private set; }
    public int VisibleCount { get { return (range!=null && range.activeSelf ? 1 : 0)+(shape!=null && shape.activeSelf ? 1 : 0); } }
    GameObject range,shape;GameObject currentShape;
    int touchSlot=-1;
    readonly System.Collections.Generic.List<Renderer> rangeParts=new System.Collections.Generic.List<Renderer>();
    MaterialPropertyBlock block;
    readonly System.Collections.Generic.List<Renderer> parts=new System.Collections.Generic.List<Renderer>();
    public void TouchPoint(int slot,Vector3 point,CombatUnit target) {
        touchSlot=slot;SetPoint(point,target);
    }
    public void EndTouch() {if(touchSlot<0)return;touchSlot=-1;manual=false;testTarget=null;Hide();}
    bool manual;Vector3 testPoint;CombatUnit testTarget;
    static readonly Color ready=new Color(.5f,.95f,1,.75f),blocked=new Color(1,.32f,.22f,.75f);
    public void SetPoint(Vector3 point,CombatUnit target=null) { manual=true;testPoint=point;testTarget=target; }
    void LateUpdate() {
        if(combat==null || combat.skills==null || !combat.RoundActive || combat.selection.MenuOpen || !combat.Player.Alive || combat.structures.MatchEnded || combat.Paused) { Clear();return; }
        if(touchSlot<0 && combat.skills.ArmedSlot<0){if(manual)Clear();else Hide();return;}
        Vector3 point;CombatUnit target;
        if(manual) { point=testPoint;target=testTarget; }
        else { if(!combat.selection.rig.ProjectGround(Input.mousePosition,combat.demo.spawn.y,out point)) { Hide();return; }target=combat.Pick(Input.mousePosition); }
        Render(touchSlot>=0 ? touchSlot : combat.skills.ArmedSlot,point,target);
    }
    public void Render(int slot,Vector3 point,CombatUnit selected=null) {
        var actor=combat.Player.actor;var s=actor.Skills.CurrentSkill(slot);var origin=actor.Unit.transform.position;
        Vector3 direction,destination;CombatUnit target;string reason;
        bool geometry=actor.Skills.TryAim(slot,point,selected,out direction,out destination,out target,out reason);
        Destination=destination;
        Resolved=target;
        string blocked=actor.Skills.BlockReason(slot);
        if(actor.Skills.Remaining(slot)>0)blocked="冷却中";
        PreviewValid=geometry && blocked.Length==0;
        Reason=blocked.Length>0 ? blocked : reason;
        Color tint=PreviewValid ? ready : SkillAimPreview.blocked;
        if(s.range>0) { if(range==null) range=Instantiate(circlePrefab);Place(range,origin,Quaternion.identity,new Vector3(2*s.range,1,2*s.range),new Color(tint.r,tint.g,tint.b,.45f),0); }
        else if(range!=null) range.SetActive(false);
        bool targeted=s.mode=="target" || s.mode=="strike" || s.mode=="bounce" || s.mode=="drain" || s.mode=="chain" || s.mode=="thunder" || s.mode=="wind";
        bool line=s.mode=="line" || s.mode=="dash" || s.mode=="axe" || s.mode=="double" || s.mode=="bolt" || s.mode=="cannon" || s.mode=="triple" || s.mode=="bind" || s.mode=="pierce" || s.mode=="charge";
        bool cone=s.mode=="cone" || s.mode=="cleave" || s.mode=="net";
        Distance=targeted && target ? LegionMatch.Dist(origin,target.transform.position) :
            line && s.mode!="charge" && s.mode!="dash" || cone ? s.range : LegionMatch.Dist(origin,destination);
        var prefab=line ? linePrefab : cone ? conePrefab : circlePrefab;
        if(currentShape!=prefab) { Retire(shape);parts.Clear();shape=null;currentShape=prefab; }
        if(shape==null) shape=Instantiate(prefab);
        var rotation=Quaternion.LookRotation(direction.sqrMagnitude>.0001f ? direction : actor.Unit.transform.forward);
        if(line) Place(shape,origin,rotation,new Vector3(s.width,1,s.mode=="charge" || s.mode=="dash" ? Vector3.Distance(origin,destination) : s.range),tint,0);
        else if(cone) Place(shape,origin,rotation,new Vector3(s.range,1,s.range),tint,s.angle);
        else {
            Vector3 center=targeted ? (target!=null ? target.transform.position : point) : destination;
            float radius=targeted ? (target!=null ? target.HitRadius+.3f : .8f) : s.radius>0 ? s.radius : 1;
            Place(shape,center,Quaternion.identity,new Vector3(2*radius,1,2*radius),tint,0);
        }
        if(s.mode=="global" || s.mode=="map") { shape.SetActive(false);Reason="全图敌方英雄"; }
    }
    void Place(GameObject root,Vector3 point,Quaternion rotation,Vector3 scale,Color tint,float angle) {
        root.SetActive(true);root.transform.SetPositionAndRotation(point+Vector3.up*.2f,rotation);root.transform.localScale=scale;
        if(block==null)block=new MaterialPropertyBlock();block.SetColor("_Color",tint);block.SetFloat("_Angle",angle);
        var list=root==range ? rangeParts : parts;
        if(list.Count==0)root.GetComponentsInChildren<Renderer>(false,list);
        foreach(var r in list)if(r)r.SetPropertyBlock(block);
    }
    void Hide() { Resolved=null;PreviewValid=false;Reason="";Distance=0;if(range!=null) range.SetActive(false);if(shape!=null) shape.SetActive(false); }
    public void Clear() { Hide();touchSlot=-1;testTarget=null;Retire(range);Retire(shape);range=shape=currentShape=null;parts.Clear();rangeParts.Clear();manual=false;PreviewValid=false; }
    static void Retire(GameObject root) { if(root!=null) { root.SetActive(false);Destroy(root); } }
    void OnDisable() { Clear(); }
    void OnDestroy() { Clear(); }
}
