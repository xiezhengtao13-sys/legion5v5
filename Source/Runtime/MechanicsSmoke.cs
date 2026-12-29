using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.AI;

public sealed partial class MechanicsSmoke : MonoBehaviour {
    [Serializable] class Report {
        public float reflectCritical,reflectShielded,stackDamage;
        public int passiveTicks,tetherTicks;
        public bool magicOnly;
        public float mawPhysical,mawTrue,mawMagic,bladeOffset,pulseFirst,pulseSecond;
        public int pulseHits,edgeHits,finishHits,anchors,missingAnchors;
        public float aegisKept,aegisRebought,aegisRegen;public int aegisBlocked;
        public float relayHit,relayNext,relayLast;public int relayStacks;
        public float swordFirst,axeFirst,orderDelta,layerTotal,pillarOnly;
        public int recipes,gearGroups,staticTargets;public float reflected,rescueShield,manaAp,healthAd;
        public float axeDamage,axeHealing,axeCooldown,axeMinimum,axeLethalHeal;
        public int mixedPairCrits;
        public float gearBurst,gearPair,gearLeech,gearSplash,muzzleError;
        public int gearCrits,gearSword,gearBlade,gearCuts,gearFlames,gearSiphons;
        public float pairDamage,pairExpected,pairHitTime,stun1,stun2,stun3,markUlt,markPassive,podError,release410,pointBlank430;
        public int materialUses;public float firstRelease,firstTravel,expectedTravel,volley,burstSpan,burstExpected;public int spiritBones;public float coreEntry,blastTime,volleyDamage,knifeDamage,knifeMax,heal418,knifeHit60,expected60,bounce418,shadowDagger;
        public List<string> flightCases=new List<string>();
        public int checks,effects,skills,keyframes,objects;public bool passed;public string error;
        public List<string> cases=new List<string>(),images=new List<string>();
    }
    readonly Report report=new Report();
    CombatDemo game;MapLoadoutSelection menu;string output;bool capture,done;
    HeroActor a=>game.Player.actor;
    HeroSkills powers=>a.Skills;
    CombatUnit victim;
    Vector3 center,dir;
    void Start() {
        var args=Environment.GetCommandLineArgs();capture=args.Contains("-mechanicsUiCapture");
        if(!capture && !args.Contains("-mechanicsSmoke")) { enabled=false;return; }
        output=args[Array.IndexOf(args,"-smokeOutput")+1];
        game=GetComponent<CombatDemo>();menu=game.selection;
        Application.logMessageReceived+=Log;
        StartCoroutine(Run());
    }
    void Log(string message,string trace,LogType type) {
        if(!done && (type==LogType.Error || type==LogType.Exception || type==LogType.Assert)) Finish(message+" "+trace);
    }
    void Check(bool value,string label) { report.checks++;if(!value) { Finish(label);throw new Exception(label); } }
    void Finish(string error) {
        if(done) return;done=true;Application.logMessageReceived-=Log;
        report.passed=error==null;report.error=error;
        File.WriteAllText(output,JsonUtility.ToJson(report,true));Application.Quit(report.passed ? 0 : 1);
    }
    void Cast(int slot,Vector3 dest) {
        Check(a.Cast(slot,dest,victim),a.Loadout.heroId+" cast "+slot+" "+powers.Message);
    }
    IEnumerator Shot(string name) {
        if(!capture) yield break;
        menu.rig.Snap();yield return null;yield return new WaitForEndOfFrame();
        var rt=menu.InterfaceCapture;var prev=RenderTexture.active;
        // In a batch player IMGUI never repaints. Render the live gameplay camera explicitly.
        if(Application.isBatchMode) {
            var camera=game.demo.view;var original=camera.targetTexture;
            try {camera.targetTexture=rt;camera.Render();}
            finally {camera.targetTexture=original;}
        }
        RenderTexture.active=rt;
        var t=new Texture2D(rt.width,rt.height,TextureFormat.RGB24,false);
        t.ReadPixels(new Rect(0,0,rt.width,rt.height),0,0);t.Apply();RenderTexture.active=prev;
        File.WriteAllBytes(Path.Combine(Path.GetDirectoryName(output),name+".png"),t.EncodeToPNG());Destroy(t);
        report.images.Add(name+".png");
    }
    static bool Clear(Vector3 p,Vector3 q) => !NavMesh.Raycast(p,q,out var hit,NavMesh.AllAreas);
    void Arena() {
        var near=game.GetComponent<ExpansionSmoke>().crossings[0].from;
        for(int r=0;r<=12;r+=2) for(int n=0;n<16;n++) {
            var candidate=near+Quaternion.Euler(0,n*22.5f,0)*Vector3.forward*r;
            if(!NavMesh.SamplePosition(candidate,out var hit,2,NavMesh.AllAreas)) continue;
            center=hit.position;
            for(int k=0;k<8;k++) {
                dir=Quaternion.Euler(0,k*45,0)*Vector3.forward;
                var side=Vector3.Cross(dir,Vector3.up);
                if(Clear(center,center+dir*7) && Clear(center,center-dir*5) && Clear(center,center+side*4) && Clear(center,center-side*4)) return;
            }
        }
        Check(false,"No open navigation fixture");
    }
    IEnumerator Run() {
        yield return null;
        if(Environment.GetCommandLineArgs().Contains("-aegisHud")) {
            yield return VerifyArmory();yield return VerifyRelay();yield return VerifyAegis();
            Time.captureFramerate=0;Finish(null);yield break;
        }
        var arts=GetComponent<BattleArts>();report.effects=arts.effects.Length;
        foreach(var row in arts.timeline) {
            foreach(var e in row.events) {
                Check(arts.Lookup(e.key)!=null && e.time>=0,"Timeline "+row.id);report.keyframes++;
            }
            foreach(var b in row.objects) {
                Check(arts.Lookup(b.key)!=null && b.Velocity>=0 && b.Life>0,"Object "+row.id);report.objects++;
            }
        }
        Check(arts.timeline.Length==168 && report.keyframes>100 && report.objects>100,"Animation and object tables");
        foreach(var spec in arts.effects) {
            Check(spec.prefab && spec.scale>0 && spec.duration>0,"Effect metadata "+spec.id);
            Check(spec.prefab.GetComponentsInChildren<Renderer>(true).All(r=>!r.enabled || r.sharedMaterials.All(m=>!m || m.shader && m.shader.isSupported)),"Shader "+spec.id);
        }
        foreach(var l in menu.loadouts.Where(r=>r.skills[0].restored)) foreach(var s in l.skills) {
            Check(s.releaseFx.prefab && s.releaseFx.id.StartsWith(l.heroId),"Release "+s.id);report.skills++;
        }
        Check(report.skills==168,"All release bindings");
        var calibration=game.effects.GetComponent<BattleCalibration>();
        if(calibration) yield return VerifyFlights(calibration);
        if(!capture) Time.captureFramerate=20;
        else if(Application.isBatchMode) Time.captureFramerate=30;
        foreach(string id in new[]{"429","419","430","504","422","502","438","210","412","217","445","418","483","415","448"}) {
            menu.OpenMenu();yield return null;yield return null;
            Check(menu.Select(Array.FindIndex(menu.loadouts,l=>l.heroId==id)) && menu.EnterMap(),id+" enter");
            game.progression.PauseTicks=true;Time.timeScale=capture ? 1 : 2;
            yield return null;
            a.Progression.Earn(100000,500);Arena();
            var initial=a.Unit.visual;
            bool linear=id=="502" || id=="438";
            var from=linear ? center-dir*4 : center;
            Check(a.Agent.Warp(from),id+" warp");
            menu.rig.SetZoom(9);menu.rig.Snap();
            var aim=linear ? center : center+dir*2;
            victim=game.AddPracticeHero(initial,aim,"受测目标");
            victim.retaliates=false;victim.GetComponent<NavMeshAgent>().enabled=false;
            victim.health=victim.maxHealth=100000;victim.armor=victim.magicResist=0;
            float hp=victim.health;int emitted=game.effects.Spawned;
            if(id=="429") {
                var spot=center+Vector3.Cross(dir,Vector3.up)*2;
                Cast(2,spot);yield return new WaitForSeconds(.58f);
                Check(powers.CueCount>0,"429 animation event");yield return Shot("clone");
                Check(powers.Shadow && game.World.Contains(powers.Shadow) && victim.health==hp,"429 shadow initial");
                Cast(0,aim);yield return new WaitForSeconds(.85f);
                Check(powers.Mirrored==1 && victim.stunUntil>Time.time && hp-victim.health>=136,"429 horse double "+(hp-victim.health));
                Cast(1,aim);yield return new WaitForSeconds(.95f);
                Check(powers.Mirrored==2,"429 cannon");yield return Shot("shadow");
                Cast(2,aim);yield return new WaitForSeconds(.4f);
                Check(powers.Shadow && Vector3.Distance(a.Unit.transform.position,spot)<.9f,"429 second cast moved");
                yield return new WaitForSeconds(4);
                Check(!powers.Shadow && powers.Bursts==1 && powers.Decoys.Count==0,"429 expiry");
            } else if(id=="419") {
                Cast(2,aim);yield return new WaitForSeconds(1.15f);
                Check(powers.Bear && victim.health<hp && victim.silenceUntil>Time.time,"419 aura");
                var start=powers.Bear.transform.position;
                victim.transform.position=center+dir*6;Check(a.Attack(victim),"419 lock");
                yield return new WaitForSeconds(1.3f);
                Check(Vector3.Distance(start,powers.Bear.transform.position)>.5f && powers.Bear.shots==0,"419 follow without autos");
                yield return Shot("bear");
                yield return new WaitForSeconds(5);
                Check(!powers.Bear && powers.Bursts==1,"419 expiry");
            } else if(id=="412") {
                var far=center+dir*6;
                Check(Clear(center,far),"412 clear before");
                Cast(0,aim);yield return new WaitForSeconds(.8f);
                Check(powers.Flights==1 && powers.SeedBursts==0 && victim.health<hp,"412 seed");
                Cast(2,center);yield return new WaitForSeconds(.52f);
                Check(powers.Walls==11 && !Clear(center,far),"412 cage");
                Check(powers.SeedBursts==1 && victim.stunUntil>Time.time && powers.DomeFactor(a.Unit)<1 && powers.DomeFactor(victim)==1,"412 seed and protection");
                float startHp=victim.health;
                yield return new WaitForSeconds(1.5f);yield return Shot("wall412");
                yield return new WaitForSeconds(1.45f);
                Check(powers.DomeFactor(a.Unit)==1 && powers.Walls==11 && victim.health<startHp,"412 different clocks");
                yield return new WaitForSeconds(1);
                Check(Clear(center,far) && powers.Walls==0,"412 clear after");
            } else if(linear || id=="210") {
                if(id=="210") aim=center;
                Vector3 side=id=="438" ? Vector3.Cross(dir,Vector3.up) : dir;
                Vector3 x=id=="210" ? center : center-side*3,y=center+side*(id=="210" ? 6 : 3);
                Check(Clear(x,y),id+" path before");
                Cast(linear ? 0 : 2,aim);yield return new WaitForSeconds(1.05f);
                Check(powers.Walls==(linear ? 1 : 10),id+" count "+powers.Walls);
                Check(!Clear(x,y),id+" geometry not blocking");
                Check(victim.health<hp,id+" wall damage");
                yield return Shot("wall"+id);
                if(id=="210") Cast(2,aim);
                yield return new WaitForSeconds(linear ? 4 : .5f);
                Check(Clear(x,y) && powers.Walls==0,id+" navigation restore");
                if(id=="210") {
                    Cast(1,center+dir*3);yield return new WaitForSeconds(.6f);
                    Cast(1,center);yield return new WaitForSeconds(.35f);
                    Check(Vector3.Distance(a.Unit.transform.position,center+dir*3)<1,"210 flag");
                }else if(id=="502") {
                    Cast(2,center);yield return new WaitForSeconds(.5f);Check(powers.Form=="50204","502 buff");
                    a.Unit.ReceiveDamage(victim,999999,2);
                    yield return null;Check(!a.Unit.Alive && powers.Form=="","502 death cleanup");
                }
            } else if(id=="445") {
                Cast(2,aim);yield return new WaitForSeconds(.6f);
                Check(powers.HasBeacon && hp==victim.health,"445 beacon delayed");yield return Shot("beacon");
                Cast(2,aim);yield return new WaitForSeconds(.25f);
                Check(victim.health<hp && victim.rootUntil>Time.time && !powers.HasBeacon,"445 arrival");
            } else if(id=="483") {
                Cast(1,aim);yield return new WaitForSeconds(1);
                Check(powers.HasBird && victim.health<hp,"483 bird");
                Cast(1,aim);yield return new WaitForSeconds(.5f);
                Check(!powers.HasBird && Vector3.Distance(center,a.Unit.transform.position)>2,"483 follow");
            } else if(id=="415" || id=="448") {
                Cast(2,aim);yield return new WaitForSeconds(1);
                var first=victim.health;Check(first<hp,id+" initial hit");yield return Shot("zone"+id);
                yield return new WaitForSeconds(3);Check(victim.health<first,id+" late hit");
            } else {
                if(id=="217" || id=="422") {
                    victim.transform.position=center+dir*6;
                    Cast(1,aim);yield return new WaitForSeconds(.85f);
                    Check(powers.Traps==1 && powers.Flights==1 && hp==victim.health,id+" arm trap");
                    yield return Shot("trap"+id);
                    victim.transform.position=aim;yield return new WaitForSeconds(.3f);
                    Check(powers.Traps==0 && hp>victim.health,id+" trigger trap");
                    if(id=="217") {
                        menu.OpenMenu();yield return null;
                        Check(game.World.Count==0 && game.effects.ActiveCount==0,"217 cleanup");
                        report.cases.Add(id);continue;
                    }
                }
                Cast(2,aim);yield return new WaitForSeconds(.7f);
                Check(powers.Form==id+"04",id+" transform");
                if(id=="430") {
                    var table=game.effects.GetComponent<BattleCalibration>();
                    if(table && table.nativeMode)
                        Check(initial.activeSelf && a.Unit.visual==initial && powers.PoseAlias("skill_q")=="s2_attack2","430 continuous form");
                    else Check(!initial.activeSelf && a.Unit.visual!=initial && a.Unit.animationPlayer["attack2"]!=null,"430 native second rig");
                    var back=game.AddPracticeHero(initial,center+dir*4,"后排目标");
                    back.retaliates=false;back.GetComponent<NavMeshAgent>().enabled=false;
                    Cast(0,aim);yield return new WaitForSeconds(.46f);
                    if(table && table.nativeMode) {
                        if(capture) yield return new WaitForEndOfFrame();
                        CheckPods("sweep");
                        var barrel=initial.GetComponentsInChildren<Transform>(true).Single(t=>t.name=="Dummy_shoot");
                        var fx=GameObject.Find("Effect_430_2_1_1");
                        Check(fx,"430 sweep muzzle");
                        report.muzzleError=Vector3.Distance(fx.transform.position,barrel.position);
                        if(capture) Check(report.muzzleError<.005f,"430 muzzle drift "+report.muzzleError);
                    }
                    Check(powers.Flights>=2 && back.health<back.maxHealth && victim.health<hp,"430 enhanced penetration");
                }
                if(id=="504") Check(powers.PoseAlias("stand")=="s2_stand" && !a.Recall() && !a.Cast(1,aim),"504 action lock and rig");
                if(id=="418") Check(!a.MoveTo(aim) && !powers.AutoAllowed && powers.DomeFactor(a.Unit)<1,"418 dome lock");
                if(id=="504") {
                    yield return new WaitForSeconds(.6f);
                    var god=GameObject.Find("Effect_504_4_1");
                    if(GetComponent<CombatDemo>().effects.GetComponent<BattleCalibration>()) {
                        report.spiritBones=powers.SpiritBoneCount;
                        Check(report.spiritBones==43,"504 spirit binding "+report.spiritBones);
                    }
                    Check(god && god.GetComponentsInChildren<SkinnedMeshRenderer>().Any(r=>r.enabled && r.sharedMesh),"504 visible native spirit");
                }
                yield return Shot("form"+id);
                if(id=="422") for(int n=0;n<8;n++) powers.OnAutoHit(victim,1);
                yield return new WaitForSeconds(id=="422" ? .35f : id=="418" ? 3 : 10);
                Check(powers.Form=="" && a.Unit.visual==initial && initial.activeSelf,id+" form restored");
                if(id=="430" && game.effects.GetComponent<BattleCalibration>() && game.effects.GetComponent<BattleCalibration>().nativeMode) {
                    yield return new WaitForSeconds(.25f);
                    Check(!initial.GetComponentsInChildren<Transform>(true).Any(t=>t.name.StartsWith("Dummy_shoot_")),"430 remove sockets on exit");
                    Check(initial.GetComponentsInChildren<Transform>(true).Where(t=>t.name=="Bone006" || t.name=="Bone008" || t.name=="Dummy001").Count(t=>t.localScale.magnitude<.05f)==3,"430 panels stowed on exit");
                }
            }
            Check(game.effects.Spawned>emitted,id+" native effects");
            menu.OpenMenu();yield return null;
            Check(game.World.Count==0 && game.effects.ActiveCount==0,id+" cleanup");
            report.cases.Add(id);Debug.Log("Mechanics checked "+id);
        }
        Finish(null);
    }
}
