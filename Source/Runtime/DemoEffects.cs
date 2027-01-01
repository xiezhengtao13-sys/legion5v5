using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

// Native art is driven by this new local lifetime controller, without game scripts.
public sealed class DemoEffects : MonoBehaviour
{
    [Serializable] public class Spec { public string id,bone; public GameObject prefab; public float scale=1,duration=1; }
    BattleCalibration calibration;
    void Awake() { calibration=GetComponent<BattleCalibration>(); }
    public Spec towerProjectile,towerImpact,buildingDestruction;
    public Spec[] towerProjectiles;
    public Spec TowerSpec(int team) { return towerProjectiles!=null && team>=0 && team<towerProjectiles.Length ? towerProjectiles[team] : towerProjectile; }
    // No mesh is serialized on these two nodes. Allow previewing the old
    // reconstruction independently from the APK-only presentation.
    internal static bool PreviewBladeMesh=Array.IndexOf(Environment.GetCommandLineArgs(),"-bladeTrailPreview")>=0;
    public int Spawned { get; private set; }
    public int TowerProjectiles { get; private set; }
    public int Impacts { get; private set; }
    public int ActiveCount {
        get { int n=0;foreach(var item in instances)if(item.root && item.root.activeSelf)n++;return n; }
    }
    internal TeamVision sight;
    class Instance { public int revision;public CombatUnit attached; public bool? hidden; public Renderer[] fogParts; public GameObject root,visual; public float expires; }
    readonly List<ParticleSystem> emitters=new List<ParticleSystem>(16);
    readonly List<TrailRenderer> trails=new List<TrailRenderer>(8);
    readonly List<Animation> animations=new List<Animation>(8);
    readonly List<Transform> anchors=new List<Transform>(128);
    readonly List<Instance> instances=new List<Instance>();
    public GameObject Play(Spec spec,Vector3 position,Quaternion rotation,Transform anchor=null,float duration=-1,bool sustain=false)
    {
        if(spec==null || spec.prefab==null) return null;
        // Imported bones can have a centimetre scale. Binding position/rotation must
        // not shrink metre-sized native effects by inheriting that skeleton scale.
        var root=new GameObject("Effect_"+spec.id);if(anchor!=null) root.transform.SetParent(anchor,true);
        // FX 2082 and 416009 explicitly bind at the foot, without the legacy lift.
        bool blade=anchor && (spec.id=="900_56" || spec.id=="416_3_2") && anchor.name=="Dummy_foot_0";
        if(!blade && !string.IsNullOrEmpty(spec.bone) && (spec.bone.Contains("ground") || spec.bone.Contains("foot"))) position+=Vector3.up*.2f;
        if(blade) root.transform.SetLocalPositionAndRotation(Vector3.zero,Quaternion.identity);
        else root.transform.SetPositionAndRotation(position,rotation);
        var visual=Instantiate(spec.prefab,root.transform,false);visual.transform.localScale*=spec.scale;
        var attached=anchor ? anchor.GetComponentInParent<CombatUnit>() : null;
        if(attached)attached.DirtyRenderers();
        // Some native effects were stored inactive until the original client spawned them.
        if(!visual.activeSelf) visual.SetActive(true);
        if(calibration) calibration.Apply(spec.id,visual.transform);
        if(spec.id=="900_56" && !PreviewBladeMesh) {
            foreach(var mesh in visual.GetComponentsInChildren<MeshFilter>(true))
                if(mesh.name=="m_trial01_0") mesh.sharedMesh=null;
        }
        visual.GetComponentsInChildren<ParticleSystem>(true,emitters);
        foreach(var system in emitters) {
            var main=system.main;main.stopAction=ParticleSystemStopAction.None;
#if UNITY_WEBGL
            bool personal=attached && attached.player;
            if(!personal && !sustain && !main.loop)main.cullingMode=ParticleSystemCullingMode.Pause;
            if(!WebPilot.Economy && !personal && !sustain && instances.Count>=14 && main.maxParticles>80){
                main.maxParticles=Mathf.Clamp(main.maxParticles*3/4,64,140);
                var emissionBudget=system.emission;
                emissionBudget.rateOverTimeMultiplier*=.78f;
            }
            if(WebPilot.Economy && main.maxParticles>24) {
                bool heavy=WebPilot.Saver || !personal && instances.Count>=12;
                main.maxParticles=heavy ? Mathf.Clamp(main.maxParticles/2,12,40) : Mathf.Clamp(main.maxParticles*2/3,24,80);
                var emissionBudget=system.emission;
                emissionBudget.rateOverTimeMultiplier*=heavy ? .44f : .72f;
            }
#endif
            if(spec.id=="900_56" && !PreviewBladeMesh && system.name=="p_flare03_6") {
                system.Stop(false,ParticleSystemStopBehavior.StopEmittingAndClear);
                var emission=system.emission;emission.enabled=false;
                continue;
            }
            if(sustain) main.loop=true;
            system.Play(false);
        }
        emitters.Clear();
        visual.GetComponentsInChildren<TrailRenderer>(true,trails);
        foreach(var trail in trails) { trail.autodestruct=false;trail.Clear();trail.emitting=true; }
        trails.Clear();
        visual.GetComponentsInChildren<Animation>(true,animations);
        foreach(var animation in animations)if(animation.clip!=null)animation.Play(animation.clip.name);
        animations.Clear();
        instances.Add(new Instance { attached=attached,fogParts=sight!=null && !Application.isBatchMode ? visual.GetComponentsInChildren<Renderer>(true) : null,root=root,visual=visual,expires=Time.time+(duration<0 ? spec.duration : duration) });Spawned++;return root;
    }
    public GameObject OnUnit(Spec spec,CombatUnit unit,float duration=-1,bool sustain=false)
    {
        if(spec==null || unit==null || !unit.Alive) return null;
        Transform anchor=unit.FindMount(spec.bone,anchors);
        return Play(spec,anchor.position,unit.transform.rotation,anchor,duration,sustain);
    }
    public GameObject Projectile(Spec spec,Vector3 position,Quaternion rotation,bool tower)
    {
        // The projectile controller owns retirement. Native one-shot emitters otherwise
        // disappear while a slower homing shot is still travelling.
        var root=Play(spec,position,rotation,null,float.PositiveInfinity,true);if(root!=null && tower) TowerProjectiles++;return root;
    }
    public void Muzzle(Spec spec,CombatUnit unit) {
        if(spec==null || !spec.prefab)return;
#if UNITY_WEBGL
        if(!unit.player && WebPilot.View){
            var v=WebPilot.View.WorldToViewportPoint(unit.transform.position);
            if(v.z<=0 || v.x<-.22f || v.y<-.26f || v.x>1.22f || v.y>1.26f)return;
        }
#endif
        OnUnit(spec,unit);
    }
    int impactFrame,impactsThisFrame;
    public void Impact(Spec spec,CombatUnit unit) {
#if UNITY_WEBGL
        if(!spec?.prefab || !unit)return;
        if(WebPilot.View) {
            if(impactFrame!=Time.frameCount){impactFrame=Time.frameCount;impactsThisFrame=0;}
            if(unit.kind!=CombatUnit.Kind.Hero && impactsThisFrame>=(WebPilot.Saver ? 2 : WebPilot.Economy ? 5 : 9))return;
            if(unit.team!=0 && sight!=null && !sight.Visible(0,unit))return;
            var v=WebPilot.View.WorldToViewportPoint(unit.transform.position);
            if(v.z<=0 || v.x<-.18f || v.y<-.22f || v.x>1.18f || v.y>1.22f)return;
            impactsThisFrame++;
        }
#endif
        var root=unit!=null && !unit.Alive ? Play(spec,unit.transform.position,unit.transform.rotation) : OnUnit(spec,unit);
        if(root!=null) Impacts++;
    }
    void LateUpdate()
    {
        for(int i=instances.Count-1;i>=0;i--) {
            var item=instances[i];
            if(item.root==null || Time.time>=item.expires) { if(item.root!=null) { item.root.SetActive(false);Destroy(item.root); }instances.RemoveAt(i); }
            else if(item.visual!=null) {
                item.visual.transform.localPosition=Vector3.zero;
                if(item.fogParts!=null && sight!=null) {
                    bool hide=!sight.Lit(0,item.root.transform.position) || (item.attached && !sight.Visible(0,item.attached));
                    int revision=item.attached ? item.attached.RenderRevision : 0;
                    if(item.hidden==hide && item.revision==revision)continue;
                    item.revision=revision;
                    item.hidden=hide;
                    foreach(var r in item.fogParts)if(r)r.forceRenderingOff=hide;
                }
            }
        }
    }
    public void Clear()
    {
        foreach(var item in instances) if(item.root!=null) { item.root.SetActive(false);Destroy(item.root); }
        instances.Clear();
    }
    void OnDestroy() { Clear(); }
}
