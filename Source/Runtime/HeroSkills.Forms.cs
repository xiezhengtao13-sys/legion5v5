using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

public sealed partial class HeroSkills {
    readonly Dictionary<CombatUnit,float> bladeMarks=new Dictionary<CombatUnit,float>();
    readonly Dictionary<CombatUnit,float> corrosion=new Dictionary<CombatUnit,float>();
    readonly List<KeyValuePair<Transform,Transform>> spiritBones=new List<KeyValuePair<Transform,Transform>>();
    public int SpiritBoneCount=>spiritBones.Count;
    public int BurstShots {get;private set;}
    public float AttackSpeedScale {get;private set;}
    float spiritPoseAt;
    bool BurstReady=>calibration && empoweredAuto && Time.time<stanceUntil && loadout!=null && hero=="430";
    void ResetFormAttacks() {
        coreCues.Clear();bladeMarks.Clear();corrosion.Clear();spiritBones.Clear();BurstShots=0;AttackSpeedScale=1;
    }
    bool ConsumeBlade(CombatUnit u) {
        if(!bladeMarks.TryGetValue(u,out float end)) return false;
        bladeMarks.Remove(u);return Time.time<end;
    }
    void ApplyCorrosion(CombatUnit victim) {
        foreach(var caster in combat.Heroes) {
            if(!caster || !caster.Unit.Alive || caster.Unit.team!=player.team || !caster.Skills || caster.Loadout.heroId!="504") continue;
            var skill=caster.Skills;
            if(!skill.corrosion.TryGetValue(victim,out var end)) continue;
            if(Time.time>=end) { skill.corrosion.Remove(victim);continue; }
            var rank=Mathf.Clamp(caster.Progression.Rank(0)-1,0,3);
            victim.ReceiveDamage(caster.Unit,victim.health*CorrosionRatio[rank],1);
            break;
        }
    }
    // The spirit has a short entrance clip. Its individual bones are not in skinning order.
    void BindSpirit(GameObject effect) {
        if(!effect) return;
        var spirit=effect.GetComponentsInChildren<SkinnedMeshRenderer>(true).FirstOrDefault(r=>r.bones.Length==43);
        var body=player.visual.GetComponentsInChildren<SkinnedMeshRenderer>(true).FirstOrDefault(r=>r.bones.Length==54);
        if(!body || !spirit) return;
        var joints=body.bones.Where(b=>b).GroupBy(b=>b.name).ToDictionary(g=>g.Key,g=>g.First());
        foreach(var b in spirit.bones.Where(x=>x).OrderBy(x=>x.GetComponentsInParent<Transform>(true).Length)) {
            if(joints.TryGetValue(b.name,out var source)) spiritBones.Add(new KeyValuePair<Transform,Transform>(b,source));
        }
        spiritPoseAt=Time.time+1;
    }
    Transform[] cannons;
    Transform[] grips,gunBodies;
    void FitArmWeapons() {
        if(!avatar || form!="43004") return;
        if(cannons==null || !cannons[0] || !cannons[0].IsChildOf(avatar.transform)) {
            var joints=avatar.GetComponentsInChildren<Transform>(true);
            cannons=new[]{ "Dummy_shoot_1","Dummy_shoot_2" }.Select(name=>joints.FirstOrDefault(t=>t.name==name)).ToArray();
            gunBodies=cannons.Select((c,i)=>c ? c.Find("CoreCannon_"+(i+1)) : null).ToArray();
            grips=new[]{ "Bip001 L Hand","Bip001 R Hand" }.Select(name=>joints.FirstOrDefault(t=>t.name==name)).ToArray();
        }
        // The modern s2 clips animate the hands, but have no curves for the older mechanical forearms.
        // Anchor the grip to the animated wrist, then place the emitter at the end of the actual barrel.
        for(int i=0;i<2;i++) {
            var muzzle=cannons[i];var grip=grips[i];
            var gun=gunBodies[i];
            if(!muzzle || !grip || !gun) continue;
            var axis=player.transform;
            // The weapon geometry extends along local -Y, with its firing particle at (-.051,-1.538,-.077).
            // The original prefab root conversion was removed when it was socketed for the single-gun pose.
            gun.localRotation=Quaternion.Euler(-90,0,0);
            var emitter=gun.localRotation*Vector3.Scale(new Vector3(-.051f,-1.538f,-.077f),gun.localScale);
            gun.localPosition=-emitter;
            var wrist=Vector3.Lerp(grip.parent.position,grip.position,.92f);
            var breech=wrist-axis.forward*.12f;
            muzzle.SetPositionAndRotation(breech+axis.rotation*emitter,axis.rotation);
        }
    }
    void LateUpdate() {
        FollowCoreCues();
        if(avatar) FitArmWeapons();
        if(spiritBones.Count==0 || Time.time<spiritPoseAt) return;
        float t=Mathf.SmoothStep(0,1,(Time.time-spiritPoseAt)/.18f);
        foreach(var pair in spiritBones) {
            var dst=pair.Key;var src=pair.Value;
            if(!dst || !src) continue;
            dst.SetPositionAndRotation(Vector3.Lerp(dst.position,src.position,t),Quaternion.Slerp(dst.rotation,src.rotation,t));
        }
    }
    public Vector3 BasicOrigin() {
        if((!avatar && !NativeCore) || !calibration || form!="43004") return player.ShotOrigin;
        return Muzzle(calibration.Get("43012"),player.transform.position,player.shots);
    }
    public bool TimeAttack(string clip) {
        if(calibration && hero=="410") {
            player.strikeAt=Time.time+KnifeAuto/Mathf.Max(.01f,player.animationPlayer[clip].speed);
            return false;
        }
        if(!calibration || (hero!="430" && hero!="504")) return false;
        AttackSpeedScale=Mathf.Max(.01f,player.animationPlayer[clip].speed);
        if(hero=="430") {
            float key=BurstReady ? AttackBurst[0] : (avatar || NativeCore) ? Frame430_s2_attack1_1 : Frame430_attack1_1;
            player.strikeAt=Time.time+key/AttackSpeedScale;
            StartCoroutine(GunnerFlash(player.pendingTarget,player.strikeAt,BurstReady,NativeCore,epoch));
            return true;
        }
        if(form=="50404") {
            player.strikeAt=Time.time+Frame504_s2_attack1_1/AttackSpeedScale;
            StartCoroutine(HandFx(player.shots%2==0,player.pendingTarget,epoch));
            return true;
        }
        if(clip=="attack1_1") player.strikeAt=Time.time+Frame504_s1_attack1_1/AttackSpeedScale;
        return false;
    }
    IEnumerator GunnerFlash(CombatUnit target,float strike,bool burst,bool core,int token) {
        float at=Time.time+(burst ? ImpactRules.BurstCues[0] : ImpactRules.AutoCues[0])/AttackSpeedScale;
        while(Valid(token) && Time.time+.00001f<at) yield return null;
        if(!Valid(token) || !player.WindingUp || target!=player.pendingTarget || player.strikeAt!=strike || player.AttackLocked) yield break;
        if(core) CoreEmit("430_1_2_1",player.transform.forward,1);
        else combat.effects.OnUnit(player.shots%2==1 && Actor.Loadout.muzzle2!=null ? Actor.Loadout.muzzle2 : Actor.Loadout.muzzle,player);
    }
    IEnumerator HandFx(bool first,CombatUnit target,int token) {
        yield return new WaitForSeconds(.05f/AttackSpeedScale);
        if(Valid(token) && form=="50404" && player.pendingTarget==target) EmitOn(arts.Lookup(first ? "504_4_5" : "504_4_6"),player);
    }
    public bool LaunchBurst(CombatUnit target,float primary) {
        if(!BurstReady) {
            if(!NativeCore) return false;
            // The two 43010 objects have the same muzzle, speed and damage.
            // Only the first one advances the ordinary attack counter.
            var muzzle=BasicOrigin();
            for(int n=0;n<2;n++)
                combat.FireProjectile(player,target,primary*CoreRound,muzzle,BurstSpeed,null,arts.Lookup("430_1_4"),n>0,player.strikeAt,true,rollAtImpact:true);
            return true;
        }
        empoweredAuto=false;
        StartCoroutine(Burst(target,primary,player.damage*BurstDamage,AttackSpeedScale,epoch));
        return true;
    }
    IEnumerator Burst(CombatUnit target,float primary,float additional,float scale,int token) {
        float start=player.strikeAt;int volley=CombatUnit.NewCast();
        bool secondForm=avatar || NativeCore;
        for(int i=0;i<AttackBurst.Length;i++) {
            while(Valid(token) && Time.time-start+.00001f<(AttackBurst[i]-AttackBurst[0])/scale) yield return null;
            if(!Valid(token) || !target || !target.Alive || player.AttackLocked || !combat.Seen(player.team,target)) yield break;
            var source=secondForm && (avatar || NativeCore) ? Muzzle(calibration.Get("43012"),player.transform.position,i) : player.ShotOrigin;
            combat.FireProjectile(player,target,i==0 ? primary : additional,source,BurstSpeed,arts.Lookup("430_1_3"),arts.Lookup("430_1_4"),i!=0,start+(AttackBurst[i]-AttackBurst[0])/scale,skillRound:true,cast:volley);
            BurstShots++;
        }
    }
}
