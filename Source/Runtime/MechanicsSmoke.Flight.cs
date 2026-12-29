using System;
using System.Collections;
using System.Linq;
using UnityEngine;
using UnityEngine.AI;

public sealed partial class MechanicsSmoke {
    CombatUnit Dummy(Vector3 position) {
        var unit=game.AddPracticeHero(a.Loadout.prefab,position,"弹道测试");
        unit.retaliates=false;unit.GetComponent<NavMeshAgent>().enabled=false;
        unit.health=unit.maxHealth=100000;unit.armor=unit.magicResist=0;
        return unit;
    }
    IEnumerator Portrait(string key) {
        if(!capture) yield break;
        yield return new WaitForEndOfFrame();
        var obj=new GameObject("Form inspection");
        var cam=obj.AddComponent<Camera>();cam.CopyFrom(game.demo.view);
        cam.enabled=false;cam.orthographic=true;cam.orthographicSize=1.95f;cam.nearClipPlane=.05f;
        var tr=a.Unit.transform;
        var focus=tr.position+Vector3.up*1.34f;
        cam.transform.position=focus+tr.forward*4+tr.right*3+Vector3.up*2.15f;
        cam.transform.LookAt(focus);
        var prev=RenderTexture.active;
        var surface=RenderTexture.GetTemporary(1280,720,24);
        cam.targetTexture=surface;cam.Render();RenderTexture.active=surface;
        var readback=new Texture2D(1280,720,TextureFormat.RGB24,false);
        readback.ReadPixels(new Rect(0,0,1280,720),0,0);readback.Apply();
        System.IO.File.WriteAllBytes(System.IO.Path.Combine(System.IO.Path.GetDirectoryName(output),key+".png"),readback.EncodeToPNG());
        report.images.Add(key+".png");
        RenderTexture.active=prev;cam.targetTexture=null;RenderTexture.ReleaseTemporary(surface);Destroy(readback);Destroy(obj);
    }
    void CheckPods(string phase) {
        var rig=a.Unit.visual.GetComponentsInChildren<SkinnedMeshRenderer>(true).Single(r=>r.bones.Length==33);
        var nodes=rig.bones;
        for(int j=0;j<2;j++) {
            int i=Array.FindIndex(nodes,n=>n.name==(j==0 ? "Bone006" : "Bone008"));
            var socket=nodes[i].Find("Dummy_shoot_"+(1+j));
            var light=socket ? socket.Find("Effect_430_4_3") : null;
            Check(light && light.gameObject.activeInHierarchy && light.GetComponentsInChildren<ParticleSystem>().Length>0,"430 "+phase+" lights "+j);
            var matrix=nodes[i].localToWorldMatrix*rig.sharedMesh.bindposes[i];
            var expected=matrix.MultiplyPoint3x4(new Vector3(j==0 ? .353f : -.353f,0,2.048f));
            float error=Vector3.Distance(expected,light.position);
            report.podError=Mathf.Max(report.podError,error);
            Check(error<.005f && Vector3.Dot(matrix.MultiplyVector(Vector3.down).normalized,light.forward)>.995f,"430 "+phase+" socket error "+error);
        }
    }
    IEnumerator VerifyFlights(BattleCalibration data) {
        Check(data.projectiles.Length==139 && data.surfaces.Length>=1200,"Calibration data");
        var library=GetComponent<BattleArts>();
        foreach(var row in data.surfaces) {
            var node=library.Lookup(row.key).prefab.transform;
            foreach(int index in row.path) node=node.GetChild(index);
            Check(node.name==row.name && node.GetComponent<Renderer>() && row.material && row.material.shader.isSupported && row.material.GetTexture("_MainTex"),"Surface "+row.key+"/"+row.name);
        }
        foreach(var id in new[]{"410","215","205","419","506","430","415","483","422","418","504","304","448","507","450","443","466","411","509","501","468"}) {
            menu.OpenMenu();yield return null;yield return null;
            Check(menu.Select(Array.FindIndex(menu.loadouts,l=>l.heroId==id)) && menu.EnterMap(),id+" flight map");
            game.progression.PauseTicks=true;Time.captureFramerate=30;Time.timeScale=1;yield return null;
            a.Progression.Earn(100000,500);Arena();Check(a.Agent.Warp(center),id+" shot warp");
            menu.rig.SetZoom(10);menu.rig.Snap();
            var far=center+dir*7;var side=Vector3.Cross(dir,Vector3.up);
            // Register the rear target first to exercise contact ordering.
            victim=Dummy(far);
            if(id=="410") {
                var front=Dummy(center+dir*3);var dodge=Dummy(center+dir*5);
                float started=Time.time;
                Cast(0,far);yield return new WaitForSeconds(.27f);
                Check(victim.hitsReceived==0 && powers.Flights==1,"410 premature impact");
                dodge.transform.position+=side*4;
                yield return new WaitForSeconds(.15f);
                Check(front.hitsReceived==1 && victim.hitsReceived==0,"410 front before rear");
                yield return Shot("flight410");
                yield return new WaitForSeconds(.6f);
                Check(victim.hitsReceived==1 && dodge.hitsReceived==0 && powers.ProjectileContacts==2,"410 dodge/dedup");
                report.knifeDamage=victim.maxHealth-victim.health;
                Check(Mathf.Abs(report.knifeDamage-(60+.5f*a.Unit.damage))<.1f,"410 effect 4100211 "+report.knifeDamage);
                Check(Mathf.Abs(victim.MoveMultiplier-.8f)<.01f,"410 native slow "+victim.MoveMultiplier);
                while(a.Progression.CanUpgrade(0)) a.Progression.Upgrade(0);
                report.knifeMax=powers.CurrentSkill(0).baseDamage;
                Check(report.knifeMax==240 && powers.CurrentSkill(0).slow==.3f,"410 max rank");
                float expected=(3-data.Get("41002").radius-front.HitRadius)/13;
                Check(Mathf.Abs(powers.FirstContact-powers.FirstLaunch-expected)<.05f,"410 travel time");
                report.firstRelease=powers.FirstLaunch-started;
                report.firstTravel=powers.FirstContact-powers.FirstLaunch;
                report.expectedTravel=expected;
                Check(Mathf.Abs(report.firstRelease-.175f)<.075f,"410 release time");
                yield return new WaitForSeconds(powers.Remaining(0)+.1f);
                Time.captureFramerate=60;
                victim.armor=100;
                float hp=victim.health,when=Time.time;
                Cast(0,far);
                while(victim.health==hp && Time.time-when<1.5f) yield return null;
                report.knifeHit60=powers.LastContact-when;
                float travel60=.175f+(7-data.Get("41002").radius-victim.HitRadius)/13;
                report.expected60=travel60;
                Check(Mathf.Abs(report.knifeHit60-travel60)<.018f,"410 60 fps hit "+report.knifeHit60+" vs "+travel60);
                float predicted=game.ResolveDamage(a.Unit,victim,240+.5f*a.Unit.damage,0);
                Check(Mathf.Abs(hp-victim.health-predicted)<.1f && predicted<240+.5f*a.Unit.damage,"410 physical armor");
                Time.captureFramerate=30;
                if(data.nativeMode) {
                    yield return new WaitForSeconds(.9f);
                    Check(powers.LiveMissiles==0,"410 knife still active");
                    var fresh=Dummy(center+dir*6+side*2);
                    var beyond=Dummy(center+dir*6+side*4.5f);
                    hp=victim.health;
                    Check(powers.CurrentSkill(1).range==6,"410 jump reach");
                    Cast(1,far);yield return new WaitForSeconds(.37f);
                    Check(powers.Dashing && victim.health==hp && fresh.hitsReceived==0,"410 in flight "+powers.Dashing+" "+(hp-victim.health)+" "+fresh.hitsReceived);
                    yield return new WaitForSeconds(.46f);
                    Check(Mathf.Abs(Vector3.Distance(center,a.Unit.transform.position)-6)<.2f && fresh.hitsReceived==1 && beyond.hitsReceived==0,"410 landing area");
                    Check(Mathf.Abs(hp-victim.health-game.ResolveDamage(a.Unit,victim,75+.5f*a.Unit.damage,0))<.15f && fresh.MoveMultiplier<.81f,"410 landing damage and slow");
                    Check(powers.KnifeLayers(victim)==2 && powers.KnifeLayers(fresh)==1,"410 Q+W layers "+powers.KnifeLayers(victim));
                    var sign=victim.visual.GetComponentsInChildren<Transform>().FirstOrDefault(x=>x.name=="Effect_410_2_3");
                    Check(sign && sign.parent.name=="Dummy_HeadM_0" && sign.GetComponentsInChildren<ParticleSystem>().Length==2,"410 head mark "+(sign ? sign.parent.name : "missing"));
                    yield return new WaitForSeconds(.65f);
                    yield return Shot("mark410");
                    hp=victim.health;
                    float ultimateAt=Time.time;
                    Cast(2,far);
                    while(victim.health==hp && Time.time-ultimateAt<.7f) yield return null;
                    report.release410=Time.time-ultimateAt;
                    report.stun1=fresh.stunUntil-Time.time;report.stun2=victim.stunUntil-Time.time;
                    report.markUlt=hp-victim.health;
                    Check(Mathf.Abs(report.release410-.2041667f)<.04f,"410 ultimate action "+report.release410);
                    Check(Mathf.Abs(report.stun1-1)<.04f && Mathf.Abs(report.stun2-1.5f)<.04f,"410 duration "+report.stun1+" "+report.stun2);
                    Check(powers.KnifeLayers(victim)==0 && powers.KnifeLayers(fresh)==0 && (!sign || !sign.gameObject.activeSelf),"410 trigger clears signs");
                    Check(Mathf.Abs(report.markUlt-game.ResolveDamage(a.Unit,victim,200+.4f*a.Unit.damage,0))<.15f,"410 no invented mark damage "+report.markUlt);
                    Check(victim.stunUntil>Time.time && fresh.stunUntil>Time.time && beyond.stunUntil<=Time.time,"410 mark only stun");
                    Check(Mathf.Abs(beyond.maxHealth-beyond.health-(200+.4f*a.Unit.damage))<.15f,"410 unmarked ultimate "+(beyond.maxHealth-beyond.health));
                    for(int n=0;n<4;n++) powers.MarkKnife(beyond);
                    Check(powers.KnifeLayers(beyond)==3,"410 cap");
                    float energy=powers.Mana;
                    hp=beyond.health;powers.OnAutoHit(beyond,100);
                    report.markPassive=hp-beyond.health;report.stun3=beyond.stunUntil-Time.time;
                    Check(Mathf.Abs(report.stun3-2)<.01f && powers.KnifeLayers(beyond)==0,"410 three layers auto");
                    Check(Mathf.Abs(report.markPassive-(20+.2f*a.Unit.damage))<.15f,"410 passive only "+report.markPassive);
                    Check(Mathf.Abs(powers.Mana-Mathf.Min(energy+10,a.MaxMana))<.01f,"410 energy");
                    powers.MarkKnife(fresh);
                    yield return new WaitForSeconds(3.15f);
                    Check(powers.KnifeLayers(fresh)==0 && !fresh.visual.GetComponentsInChildren<Transform>().Any(t=>t.name=="Effect_410_2_3"),"410 expire mark");
                }
            } else if(id=="215" || id=="507") {
                var front=Dummy(center+dir*3);
                Cast(0,far);yield return new WaitForSeconds(1.2f);
                Check(front.hitsReceived>0 && victim.hitsReceived==0 && powers.LiveMissiles==0,id+" first contact");
            } else if(id=="205" || id=="448") {
                victim.transform.position=center+dir*4;
                Cast(id=="205" ? 1 : 0,far);
                yield return new WaitForSeconds(.94f);
                Check(powers.ProjectileContacts==1,id+" outbound only "+powers.ProjectileContacts);
                if(id=="448" && data.nativeMode) {
                    Check(victim.MoveMultiplier>.99f,"448 outbound has no slow");
                    Check(a.Agent.Warp(far),"448 caster moved before turn");
                }
                yield return new WaitForSeconds(1);
                Check(powers.ProjectileContacts==2 && powers.ReturnedShots==1 && powers.LiveMissiles==0,id+" return");
                if(id=="448" && data.nativeMode) {
                    Check(Mathf.Abs(victim.MoveMultiplier-.65f)<.01f,"448 return slow "+victim.MoveMultiplier);
                    float hp=victim.health;
                    yield return new WaitForSeconds(1.7f);
                    Check(victim.hitsReceived==4 && Mathf.Abs(hp-victim.health-2*(10+15*(int)a.Unit.damage/100))<.15f,"448 bleed "+victim.hitsReceived+" "+(hp-victim.health));
                    for(int rank=2;rank<=4;rank++) {
                        Check(a.Progression.CanUpgrade(0),"448 rank "+rank);
                        a.Progression.Upgrade(0);
                        var hammer=powers.CurrentSkill(0);
                        Check(hammer.count==rank+1 && hammer.gap==1 && hammer.debuffDuration==rank+1,"448 bleed duration "+rank);
                    }
                    Time.captureFramerate=10;
                    yield return new WaitForSeconds(powers.Remaining(0)+.2f);
                    Time.captureFramerate=30;
                    Check(a.Agent.Warp(center),"448 reset origin");
                    Cast(0,far);yield return new WaitForSeconds(1.9f);
                    Check(victim.hitsReceived==6 && Mathf.Abs(victim.MoveMultiplier-.5f)<.01f,"448 max return "+victim.hitsReceived);
                    hp=victim.health;
                    yield return new WaitForSeconds(5.1f);
                    Check(victim.hitsReceived==11 && Mathf.Abs(hp-victim.health-5*(25+15*(int)a.Unit.damage/100))<.15f,"448 max bleed "+victim.hitsReceived+" "+(hp-victim.health));
                }
                if(id=="205") {
                    int before=powers.Flights;
                    Cast(0,far);yield return new WaitForSeconds(1.6f);
                    Check(powers.Flights==before+3 && powers.ProjectileContacts==5,"205 three homing spirits");
                }
            } else if(id=="419") {
                victim.transform.position=center+dir*4;Cast(0,far);
                yield return new WaitForSeconds(.45f);
                victim.transform.position=far;
                Check(victim.health==victim.maxHealth,"419 damage before fireball");
                yield return new WaitForSeconds(.28f);
                Check(victim.health==victim.maxHealth,"419 tracking speed");
                yield return new WaitForSeconds(.55f);
                Check(victim.hitsReceived==1,"419 tracking impact");
                yield return new WaitForSeconds(3.3f);
                Check(victim.hitsReceived==4,"419 3 burn ticks "+victim.hitsReceived);
            } else if(id=="506") {
                victim.transform.position=center+dir*5+side*3;
                Cast(0,far);yield return new WaitForSeconds(.55f);
                Check(powers.LiveMissiles==1 && victim.hitsReceived==0,"506 slow orb");
                yield return Shot("orb506");Cast(1,victim.transform.position);
                yield return new WaitForSeconds(1.25f);
                Check(powers.Redirects==1 && victim.hitsReceived==2 && powers.LiveMissiles==0,"506 redirect "+powers.Redirects+" "+victim.hitsReceived);
            } else if(id=="430") {
                var front=Dummy(center+dir*3);
                float volleyAt=Time.time;Cast(0,far);
                yield return new WaitForSeconds(1.6f);
                report.pointBlank430=powers.FirstContact-volleyAt;
                float contactAt=.143333f+(3-1-front.HitRadius)/25;
                Check(Mathf.Abs(report.pointBlank430-contactAt)<.035f,"430 first shot "+report.pointBlank430);
                Check(powers.Flights==5 && front.hitsReceived==5 && victim.hitsReceived==0,"430 ordinary volley");
                report.volley=powers.LastLaunch-powers.FirstLaunch;
                Check(Mathf.Abs(report.volley-.86f)<.045f,"430 volley spacing "+report.volley);
                report.volleyDamage=front.maxHealth-front.health;
                Check(Mathf.Abs(report.volleyDamage-5*(20+.3f*a.Unit.damage))<.15f,"430 per shot formula "+report.volleyDamage);
                a.Unit.Pose("stand",true,true);yield return new WaitForSeconds(.15f);
                var body=a.Unit.visual;
                var joints=body.GetComponentsInChildren<Transform>(true);
                var panels=joints.Where(t=>t.name=="Bone006" || t.name=="Bone008" || t.name=="Dummy001").ToArray();
                if(data.nativeMode) Check(panels.Length==3 && panels.All(t=>t.localScale.magnitude<.05f),"430 stowed "+string.Join(",",panels.Select(t=>t.name+t.localScale)));
                yield return Portrait("normal430");
                float entry=Time.time;
                Cast(2,far);
                while(powers.Form!="43004" && Time.time-entry<1.2f) yield return null;
                report.coreEntry=Time.time-entry;
                Check(powers.Form=="43004" && Mathf.Abs(report.coreEntry-.4f)<.045f,"430 transform action "+report.coreEntry);
                yield return new WaitForSeconds(1.05f);
                yield return Portrait("core430");
                var weapons=a.Unit.visual.GetComponentsInChildren<Transform>(true).Where(x=>x.name.StartsWith("CoreCannon_")).ToArray();
                if(data.nativeMode) {
                    CheckPods("stand");
                    Check(a.Unit.visual==body && body.activeSelf && weapons.Length==0,"430 continuous native mesh");
                    Check(panels.All(t=>t.localScale.magnitude>1),"430 deployed "+string.Join(",",panels.Select(t=>t.name+t.localScale)));
                    Check(a.Agent.speed>a.BaseSpeed*1.2f,"430 speed boost "+a.Agent.speed);
                    Check(joints.Any(t=>t.name=="Dummy_shoot" && Vector3.Distance(powers.BasicOrigin(),t.position)<.005f),"430 native muzzle");
                } else if(data.surfaces[0].material.HasProperty("_SpawnTime")) {
                    Check(weapons.Length==2 && weapons.All(x=>x.GetComponentsInChildren<MeshRenderer>().Any(r=>r.enabled)),"430 armed form");
                    Check(weapons.All(x=>x.parent.parent.parent.parent.name.EndsWith("Forearm")),"430 articulated forearms");
                    Check(weapons.All(x=>Vector3.Dot(x.TransformDirection(Vector3.down),a.Unit.transform.forward)>.98f),"430 mechanical aim");
                    Check(weapons.All(x=>Vector3.Distance(x.TransformPoint(-.051f,-1.538f,-.077f),x.parent.position)<.015f),"430 projectile emitter");
                    Check(a.Agent.speed>a.BaseSpeed*1.2f,"430 speed boost "+a.Agent.speed);
                    Check(Vector3.Distance(powers.BasicOrigin(),weapons[0].parent.position)<.005f,"430 basic muzzle");
                }
                if(!data.nativeMode) Check(a.Unit.visual.GetComponentsInChildren<Transform>(true).Count(t=>t.name.StartsWith("Dummy_shoot_"))==2,"430 two sockets");
                float launch=Time.time;
                Cast(1,far);yield return new WaitForSeconds(.58f);
                if(data.nativeMode) { CheckPods("bomb");yield return Portrait("pods430"); }
                Check(victim.hitsReceived==0,"430 premature bombing");yield return Shot("bomb430");
                while(victim.hitsReceived==0 && Time.time-launch<1.35f) yield return null;
                report.blastTime=Time.time-launch;
                Check(Mathf.Abs(report.blastTime-(.3f+7f/14+.1f))<.05f,"430 detonation deadline "+report.blastTime);
                Check(Mathf.Abs(victim.maxHealth-victim.health-(150+.5f*a.SpellPower))<.15f,"430 blast formula");
                Check(victim.hitsReceived==1 && victim.stunUntil>Time.time,"430 bombing control");
                int hits=front.hitsReceived;
                game.TryWindup(a.Unit,front);
                Check(a.Unit.WindingUp && a.Unit.animationPlayer.IsPlaying(data.nativeMode ? "s2_attack5" : "attack5"),"430 burst animation");
                report.burstExpected=.3f/powers.AttackSpeedScale;
                float until=Time.time+1.6f,first=0;
                while(front.hitsReceived<hits+3 && Time.time<until) {
                    yield return null;
                    if(front.hitsReceived==hits+1 && first==0) first=Time.time;
                }
                report.burstSpan=Time.time-first;
                Check(powers.BurstShots==3 && front.hitsReceived==hits+3 && first>0,"430 three auto impacts "+powers.BurstShots+" "+front.hitsReceived);
                Check(Mathf.Abs(report.burstSpan-report.burstExpected)<.05f,"430 burst spacing "+report.burstSpan);
                if(data.nativeMode) {
                    yield return new WaitForSeconds(Mathf.Max(0,Mathf.Max(a.Unit.motionUntil,a.Unit.nextAttackAt)-Time.time)+.1f);
                    float hp=front.health,at=Time.time;hits=front.hitsReceived;
                    int attackCount=a.Unit.shots;
                    game.TryWindup(a.Unit,front);
                    Check(a.Unit.WindingUp && Mathf.Abs(a.Unit.strikeAt-at-.35f/powers.AttackSpeedScale)<.005f,"430 core normal release");
                    while(front.hitsReceived<hits+2 && Time.time-at<1.3f) yield return null;
                    report.pairHitTime=Time.time-at;
                    report.pairDamage=hp-front.health;report.pairExpected=1.2f*a.Unit.damage;
                    Check(front.hitsReceived==hits+2 && a.Unit.shots==attackCount+1,"430 double hit single attack "+(front.hitsReceived-hits));
                    Check(Mathf.Abs(report.pairDamage-report.pairExpected)<.15f,"430 2 x 60% AD "+report.pairDamage+" vs "+report.pairExpected);
                }
            } else if(id=="415") {
                Cast(1,far);yield return new WaitForSeconds(1.6f);
                Check(powers.WaterDrops==4 && victim.hitsReceived==1,"415 four pools");yield return Shot("water415");
            } else if(id=="483" || id=="422") {
                var front=Dummy(center+dir*3);var beside=Dummy(center+dir*2+side*2);
                if(id=="483") a.Progression.Stats.crit=1;
                Cast(0,far);yield return new WaitForSeconds(.9f);
                Check(front.hitsReceived==1 && beside.hitsReceived==1 && victim.hitsReceived==0,id+" blast");
                if(id=="483") Check(a.Progression.CritHits>=2,"483 spell criticals");
            } else if(id=="418") {
                victim.transform.position=center+dir*4;a.Unit.health*=.5f;
                float hp=a.Unit.health;Cast(0,victim.transform.position);
                yield return new WaitForSeconds(.83f);
                Check(victim.hitsReceived==1 && powers.ReturnedShots==0,"418 outbound");
                hp=a.Unit.health;
                yield return new WaitForSeconds(.85f);
                report.heal418=a.Unit.health-hp;
                Check(powers.ReturnedShots==1 && a.Unit.health>hp,"418 return heal");
                Check(Mathf.Abs(report.heal418-30-.5f*a.SpellPower)<2,"418 return scaling "+report.heal418);
                powers.Begin();a.Stop();
                var rear=Dummy(center+dir*6);
                float before=victim.health;
                Cast(0,victim.transform.position);
                yield return new WaitForSeconds(1.6f);
                report.bounce418=rear.maxHealth-rear.health;
                Check(Mathf.Abs((before-victim.health)*1.08f-report.bounce418)<.15f && rear.hitsReceived==1,"418 second jump scaling "+report.bounce418);
            } else if(id=="468") {
                victim.transform.position=center+dir*3;victim.magicResist=100;
                var other=Dummy(center+side*2);
                Check(a.Cast(2,other.transform.position,other),"468 tether cast");
                yield return new WaitForSeconds(.75f);
                Check(powers.CurrentSkill(0).damageType==2,"468 dagger switch");
                Cast(0,victim.transform.position);yield return new WaitForSeconds(.95f);
                report.shadowDagger=victim.maxHealth-victim.health;
                Check(Mathf.Abs(report.shadowDagger-(120+.6f*a.SpellPower))<.15f,"468 true damage "+report.shadowDagger);
                Check(victim.MoveMultiplier<.31f,"468 empowered slow");
            } else if(id=="304") {
                Cast(1,far);yield return new WaitForSeconds(1.35f);
                Check(victim.hitsReceived==1 && powers.Flights==3,"304 fan");
                if(data.nativeMode) {
                    victim.transform.position=center+dir*5;
                    var left=Dummy(center+side*2);var right=Dummy(center-side*2);
                    var beyond=Dummy(center+dir*9);
                    left.magicResist=right.magicResist=victim.magicResist=100;
                    float hp=victim.health,primary=game.ResolveDamage(a.Unit,left,100+.5f*a.SpellPower,1);
                    Cast(0,far);yield return new WaitForSeconds(.4f);
                    Check(beyond.hitsReceived==0 && Mathf.Abs(hp-victim.health-primary)<.15f,"304 outer wave");
                    Check(left.hitsReceived+right.hitsReceived==3 && left.hitsReceived>0 && right.hitsReceived>0,"304 random one");
                    float losses=(left.maxHealth-left.health)+(right.maxHealth-right.health);
                    Check(Mathf.Abs(losses-2*primary-50-.5f*a.SpellPower)<.15f,"304 magic plus true "+losses);
                    var sparks=FindObjectsOfType<ParticleSystem>().Where(p=>p.name=="spark 08").ToArray();
                    Check(sparks.Any(p=>p.particleCount>=15 && p.particleCount<=20 && p.GetComponent<ParticleSystemRenderer>().enabled),"304 sparks "+string.Join(",",sparks.Select(p=>p.particleCount)));
                    yield return Shot("spark304");
                }
            } else if(id=="466") {
                for(int i=0;i<3;i++) {
                    victim.transform.position=i==0 ? far : center+dir*3;
                    Cast(0,far);yield return new WaitForSeconds(.75f);
                    Check(victim.hitsReceived==i && powers.Flights==0,"466 pressure only on hit "+i);
                    yield return new WaitForSeconds(powers.Remaining(0)+.1f);
                }
                victim.transform.position=far;
                Cast(0,far);yield return new WaitForSeconds(.49f);
                Check(powers.Flights==1 && victim.hitsReceived==2,"466 pressure release");
                yield return new WaitForSeconds(.6f);
                Check(victim.hitsReceived==3 && victim.stunUntil>Time.time,"466 third strike");
            } else if(id=="411") {
                var near=Dummy(center+dir*4);
                Cast(2,far);
                float until=Time.time+1.25f;
                while(near.hitsReceived==0 && Time.time<until) yield return null;
                Check(near.stunUntil>Time.time && victim.hitsReceived==0,"411 impact before wave "+near.hitsReceived+"/"+victim.hitsReceived);
                yield return new WaitForSeconds(.9f);
                Check(victim.hitsReceived==1 && near.hitsReceived==2 && Vector3.Dot(a.Unit.transform.position-center,dir)<0,"411 wave and recoil");
            } else if(id=="509") {
                victim.transform.position=center+dir*3;Cast(1,victim.transform.position);
                yield return new WaitForSeconds(.9f);
                Check(victim.hitsReceived==1 && victim.rootUntil>Time.time,"509 leap");
                victim.transform.position=far;Cast(1,far);yield return new WaitForSeconds(1);
                Check(victim.hitsReceived==2 && powers.Flights==1 && victim.rootUntil<Time.time,"509 second blade");
            } else if(id=="501") {
                victim.transform.position=center+dir*3;
                a.Unit.health=a.Unit.maxHealth*.5f;float hp=a.Unit.health;
                Cast(0,far);yield return new WaitForSeconds(6.5f);
                Check(powers.Flights==17 && victim.hitsReceived==17 && a.Unit.health>hp,"501 periodic homing "+powers.Flights);
            } else if(id=="450") {
                var left=Dummy(center+(Quaternion.Euler(0,-30,0)*dir)*7);
                var right=Dummy(center+(Quaternion.Euler(0,30,0)*dir)*7);
                Cast(1,far);yield return new WaitForSeconds(.6f);yield return Shot("fan450");
                yield return new WaitForSeconds(.85f);
                Check(victim.hitsReceived==1 && powers.Flights==5 && left.hitsReceived==1 && right.hitsReceived==1,"450 five rays + outer targets");
                powers.OnAutoHit(victim,1);powers.OnAutoHit(victim,1);
                Check(victim.hitsReceived==2,"450 one mark proc "+victim.hitsReceived);
            } else if(id=="443") {
                victim.transform.position=center+dir*3;Cast(0,far);yield return new WaitForSeconds(.58f);
                float loss=victim.maxHealth-victim.health;
                Check(powers.Flights==3 && victim.hitsReceived==1,"443 outward");
                yield return new WaitForSeconds(.68f);
                Check(victim.hitsReceived==2 && powers.ReturnedShots==3,"443 return");
                Check(Mathf.Abs(victim.maxHealth-victim.health-1.5f*loss)<.1f,"443 return damage");
                victim.transform.position=center+dir*5;
                Cast(2,far);yield return new WaitForSeconds(.72f);
                Check(powers.Flights==12 && victim.hitsReceived==3 && powers.LiveMissiles==9,"443 nine blades outward");
                yield return Shot("blades443");
                yield return new WaitForSeconds(2.6f);
                Check(victim.hitsReceived==4 && powers.ReturnedShots==12 && powers.LiveMissiles==0,"443 nine returns");
            } else if(id=="504") {
                Cast(0,far);yield return new WaitForSeconds(.55f);
                Check(victim.hitsReceived==0,"504 early wave");yield return Shot("wave504");
                yield return new WaitForSeconds(.67f);
                Check(victim.hitsReceived==1 && victim.MoveMultiplier<.2f,"504 slow");
                float before=victim.health;
                powers.OnAutoHit(victim,1);
                Check(Mathf.Abs(before-victim.health-before*(1+a.Progression.Rank(0))*.01f)<.1f,"504 corrosion");
                yield return new WaitForSeconds(5.5f);
                before=victim.health;powers.OnAutoHit(victim,1);
                Check(victim.hitsReceived==7 && victim.health==before,"504 five ticks and expiry "+victim.hitsReceived);
                Cast(1,far);yield return new WaitForSeconds(.85f);
                float blast=before-victim.health;
                Check(victim.hitsReceived==8 && blast>50,"504 initial explosion "+blast);
                yield return new WaitForSeconds(3.2f);
                Check(victim.hitsReceived==11 && victim.health<before-blast,"504 vortex ticks");
            }
            report.flightCases.Add(id);
            menu.OpenMenu();yield return null;
            Check(game.World.Count==0 && game.effects.ActiveCount==0,id+" shot cleanup");
            Debug.Log("Flight checked "+id);
        }
        yield return VerifyEquipment();
        yield return VerifyDrain();
        yield return VerifyArmory();
        yield return VerifyWards();
        if(GetComponent<BattleArts>().Lookup("900_52")!=null) yield return VerifyRelay();
        if(GetComponent<BattleArts>().Lookup("900_54")!=null) yield return VerifyAegis();
        report.materialUses=data.Applications;
        Check(report.materialUses>0,"No runtime material bindings");
        Time.captureFramerate=0;
    }
}
