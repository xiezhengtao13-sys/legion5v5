using System.Collections.Generic;
using System.Linq;
using UnityEngine;

public sealed partial class HeroSkills {
    struct CoreCue {
        public GameObject fx;
        public Transform anchor;
        public Quaternion rotation;
    }
    readonly List<CoreCue> coreCues=new List<CoreCue>();
    void CoreEmit(string key,Vector3 direction,float duration,bool muzzle=false) {
        string bone=muzzle ? "Dummy_shoot" : "Dummy_ground";
        var anchor=player.visual.GetComponentsInChildren<Transform>(true).FirstOrDefault(t=>t.name==bone);
        if(!anchor) anchor=player.transform;
        var rotation=direction.sqrMagnitude>.0001f ? Quaternion.LookRotation(direction) : player.transform.rotation;
        var fx=Emit(arts.Lookup(key),anchor.position,rotation,null,duration);
        if(!fx) return;
        coreCues.Add(new CoreCue {fx=fx,anchor=anchor,rotation=rotation});
        formFx.Add(fx);
    }
    // Follow the animated bone in world space. The weapon's local scale and
    // roll change when the pods deploy and should not distort a flash.
    void FollowCoreCues() {
        for(int i=coreCues.Count-1;i>=0;i--) {
            var cue=coreCues[i];
            if(!cue.fx || !cue.anchor || !cue.fx.activeInHierarchy) coreCues.RemoveAt(i);
            else cue.fx.transform.SetPositionAndRotation(cue.anchor.position,cue.rotation);
        }
    }
    // The default rig has two moving lids. Use their parent housings for the
    // persistent effect. Both sockets are reconstructed in bind-pose space.
    void AttachCoreLights(float duration) {
        var rig=player.visual.GetComponentsInChildren<SkinnedMeshRenderer>(true).Single(r=>r.bones.Length==33);
        var joints=rig.bones;
        var light=arts.Lookup("430_4_3");
        for(int i=0;i<2;i++) {
            var housing=joints.Single(t=>t.name==PodBones[i]);
            var socket=new GameObject("Dummy_shoot_"+(i+1)).transform;
            socket.SetParent(housing,false);
            socket.localPosition=PodOffset[i];
            socket.localRotation=Quaternion.LookRotation(PodForward[i],PodUp[i]);
            formFx.Add(Emit(light,socket.position,socket.rotation,socket,duration,true));
            formFx.Add(socket.gameObject);
        }
    }

    readonly Dictionary<CombatUnit,GameObject> knifeSigns=new Dictionary<CombatUnit,GameObject>();
    internal void MarkKnife(CombatUnit u) {
        if(!Enemy(u)) return;
        Stack(u,3,3);
        var fx=arts ? arts.Lookup("410_2_3") : null;
        if(fx==null) return;
        if(knifeSigns.TryGetValue(u,out var old)) Retire(old);
        knifeSigns[u]=EmitOn(fx,u,3,true);
    }
    void TriggerKnife(CombatUnit u) {
        int count=Marks(u);
        if(count==0) return;
        // Both trigger families apply the indexed stun and purge 4100231.
        // No damage action is attached to 4100351.
        if(u.Alive) u.stunUntil=Mathf.Max(u.stunUntil,Time.time+MarkStuns[count]);
        marks.Remove(u);
        if(knifeSigns.TryGetValue(u,out var sign)) {Retire(sign);knifeSigns.Remove(u);}
    }
    void CleanupKnives() {
        foreach(var entry in knifeSigns.ToArray()) {
            var u=entry.Key;
            if(u && u.Alive && Marks(u)>0) continue;
            Retire(entry.Value);knifeSigns.Remove(u);marks.Remove(u);
        }
    }
    public int KnifeLayers(CombatUnit u) => hero=="410" ? Marks(u) : 0;
}
