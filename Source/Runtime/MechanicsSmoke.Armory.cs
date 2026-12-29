using System;
using System.Collections;
using System.Linq;
using UnityEngine;

public sealed partial class MechanicsSmoke {
    void BladeAnchor(string id) {
        var fx=GameObject.Find("Effect_"+id).transform;
        var mount=fx.parent;
        Check(mount && mount.name=="Dummy_foot_0" && mount.IsChildOf(a.Unit.visual.transform),"rescue anchor "+id+" "+mount.name);
        report.bladeOffset=Mathf.Max(report.bladeOffset,Vector3.Distance(mount.position,fx.position));
        Check(report.bladeOffset<.001f && Quaternion.Angle(fx.localRotation,Quaternion.identity)<.05f,"blade pose "+id);
    }
    IEnumerator VerifyPulses() {
        foreach(var loadout in menu.loadouts) {
            var bones=loadout.prefab.GetComponentsInChildren<Transform>(true);
            if(bones.Any(x=>x.name=="Dummy_foot_0")) report.anchors++;
            else {report.missingAnchors++;report.cases.Add("missing foot "+loadout.heroId+" "+loadout.prefab.name);}
        }
        Check(report.anchors>0,"no original mount nodes");
        Check(menu.Select(Array.FindIndex(menu.loadouts,l=>l.heroId=="430")) && menu.EnterMap(),"periodic setup");
        game.progression.PauseTicks=true;Time.captureFramerate=30;Time.timeScale=1;yield return null;
        var g=a.Progression;
        g.Earn(100000,30000);
        Check(g.Buy("322001"),"periodic listeners");
        Arena();Check(a.Agent.Warp(center),"periodic warp");
        victim=Dummy(center+dir*2);
        var edge=Dummy(center+dir*4);
        var finish=Dummy(center+dir*6);
        yield return null;
        g.Stats.ap=100;
        var first=new HeroSkills.Definition{id="41902",castId=CombatUnit.NewCast()};
        powers.ApplyPulse(victim,first);
        powers.ApplyPulse(edge,new HeroSkills.Definition{id="46303",castId=CombatUnit.NewCast()});
        powers.ApplyPulse(finish,new HeroSkills.Definition{id="41202",castId=CombatUnit.NewCast(),secondDamage=100});
        yield return new WaitForSeconds(.53f);
        Check(victim.hitsReceived==0 && edge.hitsReceived==0,"tick before CD");
        powers.ApplyPulse(victim,new HeroSkills.Definition{id="41902",castId=CombatUnit.NewCast()});
        yield return new WaitForSeconds(.55f);
        report.pulseFirst=victim.maxHealth-victim.health;
        Check(victim.hitsReceived==1 && report.pulseFirst==25 && g.AxeStacks==3,"refresh keeps phase "+report.pulseFirst+" stacks "+g.AxeStacks);
        g.Stats.ap=200;
        yield return new WaitForSeconds(1);
        report.pulseSecond=victim.maxHealth-victim.health-report.pulseFirst;
        Check(victim.hitsReceived==2 && report.pulseSecond==30,"attribute reread "+report.pulseSecond);
        yield return new WaitForSeconds(3.25f);
        report.pulseHits=victim.hitsReceived;report.edgeHits=edge.hitsReceived;report.finishHits=finish.hitsReceived;
        Check(report.pulseHits==3 && report.edgeHits==4 && report.finishHits==5,"pulse counts "+report.pulseHits+"/"+report.edgeHits+"/"+report.finishHits);
        Check(g.AxeStacks==8,"periodic skill listeners");
        menu.OpenMenu();yield return null;
        Check(game.World.Count==0 && game.effects.ActiveCount==0,"periodic cleanup");
    }
    IEnumerator VerifyCascade() {
        Check(menu.Select(Array.FindIndex(menu.loadouts,l=>l.heroId=="430")) && menu.EnterMap(),"cascade setup");
        game.progression.PauseTicks=true;Time.captureFramerate=30;Time.timeScale=1;yield return null;
        var u=a.Unit;var g=a.Progression;g.Earn(100000,30000);
        Arena();Check(a.Agent.Warp(center),"cascade warp");menu.rig.SetZoom(10);menu.rig.Snap();
        var side=Vector3.Cross(dir,Vector3.up);
        var burn=Dummy(center+dir*3-side*3);
        var bleed=Dummy(center+dir*3);
        var birds=Dummy(center+dir*3+side*3);
        var cuts=Dummy(center+dir*5);
        yield return null;
        u.damage=100;g.Stats.ap=100;
        powers.PassivePulse(burn,"41901",1);
        powers.PassivePulse(birds,"48305",1);
        for(int i=0;i<6;i++) powers.PassivePulse(bleed,"46902",1);
        for(int i=0;i<4;i++) powers.PassivePulse(cuts,"44301",2);
        yield return new WaitForSeconds(.57f);
        report.stackDamage=bleed.maxHealth-bleed.health;
        Check(report.stackDamage==25 && bleed.hitsReceived==1,"five stack tick "+report.stackDamage);
        Check(game.HasGearCue(burn,63017) && game.HasGearCue(bleed,63006) && game.HasGearCue(birds,63006),"periodic cue bindings");
        Check(artsPresent("419_1_7") && artsPresent("469_2_1") && artsPresent("483_1_3"),"burn bleed and raven effects");
        if(Environment.GetCommandLineArgs().Contains("-aegisHud")) yield return Shot("cascade");
        yield return new WaitForSeconds(.55f);
        Check(burn.health==burn.maxHealth-9 && birds.health==birds.maxHealth-30 && cuts.health==cuts.maxHealth-45,"passive ratios and stack cap");
        powers.ApplyPulse(burn,new HeroSkills.Definition{id="41902",castId=CombatUnit.NewCast()});
        var chain=Dummy(center+dir*2);
        powers.ApplyPulse(chain,new HeroSkills.Definition{id="46804",castId=CombatUnit.NewCast()});
        yield return new WaitForSeconds(.62f);
        report.tetherTicks=chain.hitsReceived;
        Check(report.tetherTicks==1,"first tether tick");
        chain.transform.position=center+dir*7;
        yield return new WaitForSeconds(.1f);
        Check(chain.stunUntil>Time.time+2,"break tether");
        yield return new WaitForSeconds(3.7f);
        report.passiveTicks=bleed.hitsReceived;
        Check(report.passiveTicks==10 && cuts.hitsReceived==2 && burn.hitsReceived==6 && birds.hitsReceived==3 && chain.hitsReceived==1,"pulse cleanup "+report.passiveTicks+"/"+cuts.hitsReceived+"/"+burn.hitsReceived+"/"+birds.hitsReceived);
        Check(!artsPresent("419_1_7") && !artsPresent("469_2_1") && !artsPresent("483_1_3"),"retire periodic effects");
        menu.OpenMenu();yield return null;
    }
    static bool artsPresent(string key)=>GameObject.Find("Effect_"+key)!=null;
    IEnumerator VerifyAegis() {
        if(GetComponent<BattleArts>().Lookup("419_1_7")!=null) yield return VerifyCascade();
        if(!Environment.GetCommandLineArgs().Contains("-aegisHud")) yield return VerifyPulses();
        report.magicOnly=HeroProgression.MawMagicOnly;
        string[] sets={"132002 131004 132002","132002 131004 132002","232001",
                       "233003 233004 121003","233005 131007","232003"};
        for(int i=0;i<sets.Length;i++) {
            menu.OpenMenu();yield return null;yield return null;
            Check(menu.Select(Array.FindIndex(menu.loadouts,l=>l.heroId=="430")) && menu.EnterMap(),"aegis "+i);
            game.progression.PauseTicks=true;Time.captureFramerate=30;Time.timeScale=1;yield return null;
            var g=a.Progression;var u=a.Unit;g.Earn(100000,30000);
            foreach(string id in sets[i].Split(' ')) Check(g.Buy(id),"aegis buy "+id);
            if(i<2) {
                Check(g.Sell(0),"sell first sword");
                if(i==1) Check(g.Sell(1) && g.Buy("132002"),"remove last and register");
                Check(g.Inventory.SequenceEqual(new[]{"131004","132002"}),"identical final slots");
            }
            Arena();Check(a.Agent.Warp(center),"aegis warp");menu.rig.SetZoom(10);menu.rig.Snap();
            victim=Dummy(center+dir*3);yield return null;
            g.Stats.crit=0;g.Stats.healthRegen=0;
            if(i<2) {
                victim.health=2000;float sword=15+.15f*a.SpellPower;
                g.ApplyGear(victim);
                float loss=2000-victim.health;
                Check(g.SwordProcs==1 && g.AxeProcs==1,"one listener per passive");
                if(i==0) {
                    report.aegisKept=loss;
                    Check(Mathf.Abs(loss-(sword+(2000-sword)*.08f))<.01f,"preserve registration "+loss);
                } else {
                    report.aegisRebought=loss;
                    Check(Mathf.Abs(loss-report.aegisKept-sword*.08f)<.01f,"rebuy order "+loss);
                }
            } else if(i==2) {
                g.GearTick();float hp=u.health;
                int cast=CombatUnit.NewCast();
                Check(g.SpellReady && u.ReceiveDamage(victim,10,0,true) && g.SpellReady,"basic bypass");
                hp=u.health;
                for(int k=0;k<3;k++) {
                    game.FireProjectile(victim,u,100,victim.ShotOrigin,60,invisible:true,skillRound:true,cast:cast);
                    yield return new WaitForSeconds(.15f);
                    Check(hp==u.health && !g.SpellReady,"same volley interception "+k);
                    report.aegisBlocked++;
                }
                Check(g.GearRegen==12 && GameObject.Find("Effect_002_zhiliao"),"healing end effect");
                report.aegisRegen=g.GearRegen;
                yield return Shot("aegis");
                Check(!u.ReceiveDamage(victim,100,1,skill:true,cast:cast),"same cast second type");
                Check(u.ReceiveDamage(victim,10,1,skill:true,cast:CombatUnit.NewCast()),"another cast passes");
                u.Slow(.25f,.2f);Check(u.MoveMultiplier==.75f,"independent control same frame");
                var other=Dummy(center+dir*5);
                Check(u.ReceiveDamage(other,10,1,skill:true,cast:cast),"other source same number");
                yield return new WaitForSeconds(.85f);
                Check(u.ReceiveDamage(victim,10,1,skill:true,cast:cast),"interception window expired");
                yield return new WaitForSeconds(9.1f);g.GearTick();yield return null;
                Check(g.GearRegen==3 && !GameObject.Find("Effect_002_zhiliao"),"heal timers independent");
            } else if(i==3) {
                g.ApplyGear(victim);g.GearTick();yield return new WaitForSeconds(.38f);
                foreach(string key in new[]{"900_1","900_11","900_54"}) Check(GameObject.Find("Effect_"+key),"aura "+key);
                yield return Shot("auras");
                yield return new WaitForSeconds(2);g.GearTick();yield return null;
                Check(!GameObject.Find("Effect_900_1") && GameObject.Find("Effect_900_11"),"rage expiry and aura");
            } else if(i==4) {
                g.GearTick();yield return new WaitForSeconds(.25f);
                Check(GameObject.Find("Effect_201_1_1") && GameObject.Find("Effect_416_3_2"),"persistent passive pair");
                BladeAnchor("416_3_2");
                yield return Shot("rangegear");
            } else {
                u.health=.25f*u.maxHealth;
                u.ReceiveDamage(victim,1,1);float amount=g.Layer(1401);
                Check(amount==250 && game.HasGearCue(u,63020),"maw capacity and cue");
                float physical=Mathf.Floor(game.ResolveDamage(victim,u,20,0));
                Check(u.ReceiveDamage(victim,20,0)==report.magicOnly,"maw physical routing");
                report.mawPhysical=amount-g.Layer(1401);
                Check(u.ReceiveDamage(victim,20,2)==report.magicOnly,"maw true routing");
                report.mawTrue=amount-g.Layer(1401)-report.mawPhysical;
                Check(report.mawPhysical==(report.magicOnly ? 0 : physical) && report.mawTrue==(report.magicOnly ? 0 : 20),"maw type capacities");
                float hp=u.health,cap=g.Layer(1401);
                Check(!u.ReceiveDamage(victim,60,1) && g.Layer(1401)<cap && u.health==hp,"maw magic absorb");
                report.mawMagic=cap-g.Layer(1401);
                Check(report.mawMagic==Mathf.Floor(game.ResolveDamage(victim,u,60,1)),"magic amount");
                if(capture && Environment.GetCommandLineArgs().Contains("-aegisHud")) {
                    yield return new WaitForSeconds(.15f);
                    yield return Shot("absorb");
                }
                float remaining=g.Layer(1401);
                float expected=Mathf.Floor(game.ResolveDamage(victim,u,600,1))-remaining;
                Check(u.ReceiveDamage(victim,600,1) && Mathf.Abs(hp-u.health-expected)<.01f && g.Layer(1401)==0,"maw overflow");
            }
            menu.OpenMenu();yield return null;
            Check(game.World.Count==0 && game.effects.ActiveCount==0,"aegis cleanup "+i);
        }
    }
    IEnumerator VerifyRelay() {
        for(int i=0;i<3;i++) {
            menu.OpenMenu();yield return null;yield return null;
            Check(menu.Select(Array.FindIndex(menu.loadouts,l=>l.heroId=="208")) && menu.EnterMap(),"208 relay");
            game.progression.PauseTicks=true;Time.captureFramerate=30;Time.timeScale=1;yield return null;
            var g=a.Progression;var u=a.Unit;g.Earn(100000,30000);
            string set=i==0 ? "131003 331003 131004 321003 131006 333001" : i==1 ? "333001 333003" : "322001";
            foreach(string id in set.Split(' ')) Check(g.Buy(id),"relay buy "+id);
            Arena();Check(a.Agent.Warp(center),"relay warp");menu.rig.SetZoom(10);menu.rig.Snap();
            victim=Dummy(center+dir*2.5f);yield return null;g.Stats.crit=0;g.Stats.healthRegen=0;
            if(i==0) {
                var next=Dummy(center+dir*5);var far=Dummy(center+dir*8);
                Cast(1,center+dir*9);
                float ad=u.damage,ap=a.SpellPower,baseHit=50+ad+ap;
                yield return new WaitForSeconds(.65f);
                report.relayHit=victim.maxHealth-victim.health;
                report.relayNext=next.maxHealth-next.health;
                Check(Mathf.Abs(report.relayHit-baseHit-1-ad)<.1f && Mathf.Abs(report.relayNext-baseHit)<.1f,
                    "208 two components "+report.relayHit+" / "+report.relayNext+" base "+baseHit+" AD "+ad);
                Check(game.HasDamageTotal(victim,3,report.relayHit) && game.HasDamageTotal(next,2,report.relayNext),"per-target damage caption");
                Check(far.hitsReceived==0 && g.BladeProcs==1 && g.AxeProcs==0 && powers.RelayStacks==2,"208 W exception "+g.BladeProcs);
                Check(victim.Recovery==.5f && game.HasGearCue(victim,63050) && Mathf.Abs(next.GearAttackRate-.95f)<.001f,"wound and 208 passive");
                foreach(string key in new[]{"208_1_3","900_52","900_8"}) Check(GameObject.Find("Effect_"+key),"relay effect "+key);
                yield return Shot("relay208");
                g.ApplyGear(victim);
                Check(g.BladeProcs==3 && g.AxeProcs==1,"remaining blades on next basic");
                yield return new WaitForSeconds(5.2f);
                Check(powers.RelayStacks==0 && next.GearAttackRate==1 && !GameObject.Find("Effect_900_52"),"relay decay");
            } else if(i==1) {
                var line=Enumerable.Range(0,7).Select(j=>j==0 ? victim : Dummy(center+dir*(2.5f+2*j))).ToArray();
                Cast(2,center+dir*8);
                float raw=350+u.damage+a.SpellPower;
                yield return new WaitForSeconds(2);
                for(int j=0;j<line.Length;j++) {
                    float loss=line[j].maxHealth-line[j].health;
                    Check(Mathf.Abs(loss-raw*(1-.1f*Mathf.Min(5,j)))<.1f,"cannon "+j+" actual "+loss+" base "+raw);
                }
                report.relayLast=line[6].maxHealth-line[6].health;
                Check(powers.RelayStacks==5 && line[6].RelayPenalty==.05f,"five stack cap");
            } else {
                g.SkillUsed("20802");
                victim.ReceiveDamage(u,50,1,skill:true);
                Check(g.AxeStacks==2,"cast and damage events");
                victim.ReceiveDamage(u,50,1);
                Check(g.AxeStacks==2,"equipment damage exclusion");
                for(int k=0;k<9;k++) victim.ReceiveDamage(u,10,1,skill:true);
                report.relayStacks=g.AxeStacks;
                Check(g.AxeStacks==8 && g.ExtraAP==32,"axe stack cap");
                u.health=.45f*u.maxHealth;u.ReceiveDamage(victim,1,2);
                Check(g.ExtraVamp==.1f,"berserk enter");
                u.health=.7f*u.maxHealth;u.ReceiveDamage(victim,1,2);
                Check(g.ExtraVamp==0,"berserk remove");
                u.health=.4f*u.maxHealth;u.ReceiveDamage(victim,1,2);
                Check(g.ExtraVamp==0,"berserk lockout");
            }
            menu.OpenMenu();yield return null;
            Check(game.World.Count==0 && game.effects.ActiveCount==0,"relay cleanup "+i);
        }
    }
    IEnumerator VerifyWards() {
        string[] sets={"132002 131004 132002","131004 132002 132002",
                       "232003 333001 132005 232003","131003 331003 331001","333001 232003","333001 232003 233005","232003 333001"};
        for(int i=0;i<sets.Length;i++) {
            menu.OpenMenu();yield return null;yield return null;
            Check(menu.Select(Array.FindIndex(menu.loadouts,l=>l.heroId=="430")) && menu.EnterMap(),"ward group "+i);
            game.progression.PauseTicks=true;Time.captureFramerate=30;Time.timeScale=1;yield return null;
            var g=a.Progression;var u=a.Unit;g.Earn(100000,30000);
            foreach(string id in sets[i].Split(' ')) Check(g.Buy(id),"ward buy "+id);
            Arena();Check(a.Agent.Warp(center),"ward warp");menu.rig.SetZoom(10);menu.rig.Snap();
            victim=Dummy(center+dir*2);yield return null;g.Stats.healthRegen=0;
            if(i<2) {
                victim.health=2000;
                float sword=15+.15f*a.SpellPower;
                g.ApplyGear(victim);
                Check(g.AxeProcs==1 && g.SwordProcs==1,"one listener each");
                if(i==0) {
                    report.swordFirst=2000-victim.health;
                    Check(Mathf.Abs(victim.health-(2000-sword)*.92f)<.01f,"sword then axe");
                } else {
                    report.axeFirst=2000-victim.health;report.orderDelta=report.axeFirst-report.swordFirst;
                    Check(Mathf.Abs(report.orderDelta-.08f*sword)<.01f,"axe then sword "+report.orderDelta);
                }
            } else if(i==2) {
                u.maxHealth=5000;u.health=1501;Check(u.ReceiveDamage(victim,1,2),"boundary hit");
                Check(g.Layer(1401)==0 && g.Layer(1464)==0,"strict 30 percent");
                u.ReceiveDamage(victim,510,2);
                float hp=u.health;report.pillarOnly=Mathf.Floor(.2f*g.Stats.mana);
                report.layerTotal=g.ShieldLeft;
                Check(g.Layer(1464)==report.pillarOnly && g.ShieldLeft==250+report.pillarOnly,"overlap");
                yield return new WaitForSeconds(.25f);
                Check(GameObject.Find("Effect_424_1_6") && GameObject.Find("Effect_900_10"),"both shield visuals");
                yield return Shot("layered");
                u.ReceiveDamage(victim,10,1);
                Check(g.Layer(1401)<250 && g.Layer(1464)==report.pillarOnly && hp==u.health,"magic before universal");
                u.ReceiveDamage(victim,20,2);
                Check(g.Layer(1464)==report.pillarOnly-(HeroProgression.MawMagicOnly ? 20 : 0) && hp==u.health,"pool routing");
                yield return new WaitForSeconds(3.1f);g.GearTick();yield return null;
                Check(g.Layer(1401)>0 && g.Layer(1464)==0 && !GameObject.Find("Effect_424_1_6"),"independent expiry");
                u.ReceiveDamage(victim,u.maxHealth*2,2);
                Check(u.health==1 && g.Layer(1683)>0 && (g.Layer(1401)>0)==HeroProgression.MawMagicOnly,"crown after capacity walk");
                float left=g.Layer(1683);u.ReceiveDamage(victim,15,2);
                Check(u.health==1 && g.Layer(1683)==left-15,"separate rescue");
            } else if(i==3) {
                g.SkillUsed("43002");victim.ReceiveDamage(u,10,1,skill:true);
                yield return new WaitForSeconds(.28f);
                foreach(string key in new[]{"900_4","900_7","900_6"})
                    Check(GameObject.Find("Effect_"+key),"ward effect "+key);
                yield return Shot("blades");
                g.ApplyGear(victim);yield return null;
                Check(g.BladeProcs==2 && !GameObject.Find("Effect_900_4") && !GameObject.Find("Effect_900_7"),"both blades spent");
                victim.kind=CombatUnit.Kind.Minion;victim.armor=victim.magicResist=100;
                float phys=game.ResolveDamage(u,victim,200,0);
                foreach(string id in new[]{"21103","42703","42713"})
                    Check(Mathf.Abs(game.ResolveDamage(u,victim,200,0,id)-phys*.5f)<.01f,"minion half "+id);
                Check(Mathf.Abs(game.ResolveDamage(u,victim,200,1,"21404")-.5f*game.ResolveDamage(u,victim,200,1))<.01f,"minion magic");
                Check(Mathf.Abs(game.ResolveDamage(u,victim,200,0,"21202")-phys-75)<.01f,"post mitigation bonus");
                victim.kind=CombatUnit.Kind.Hero;
                Check(Mathf.Abs(game.ResolveDamage(u,victim,200,0,"21103")-game.ResolveDamage(u,victim,200,0))<.01f,"hero unaffected");
            } else {
                if(i==4) {
                    u.health=100;u.ReceiveDamage(victim,1000,1);
                    Check(!u.Alive && g.ShieldLeft==0,"post hit shields cannot rescue lethal");
                } else {
                    u.health=.19f*u.maxHealth;u.ReceiveDamage(victim,10,2);
                    float hp=u.health,cap=g.Layer(1464);
                    Check(cap>0 && g.Layer(1401)==250,"co-trigger");
                    u.ReceiveDamage(victim,50,1);
                    Check(u.health==hp && (i==5 ? g.Layer(1401)==250 && g.Layer(1464)<cap :
                        g.Layer(1401)<250 && g.Layer(1464)==cap),"same event order "+i);
                    if(i==5) {
                        yield return new WaitForSeconds(.24f);
                        u.ReceiveDamage(victim,g.Layer(1464)+100+(HeroProgression.MawMagicOnly ? 0 : 250),2);
                        Check(g.Helmet && g.Layer(1464)==0 && g.Layer(1401)==(HeroProgression.MawMagicOnly ? 250 : 0) &&
                            Mathf.Abs(hp-u.health-70)<.01f,"spill into delayed helmet");
                    }
                }
            }
            menu.OpenMenu();yield return null;
            Check(game.World.Count==0 && game.effects.ActiveCount==0,"ward cleanup "+i);
        }
    }
    IEnumerator VerifyArmory() {
        var sets=new[]{
            "121004 131007 411001 332001 421003",
            "132005 232001 232003 233001 223001",
            "323001 322001 312001 333002 131002",
            "333003 333004 131006 331001 321003",
            "133002 112001 132004 121003",
            "231001 231002 233003 233004 233005",
            "233002 232002 411001 333001 332003 133001"
        };
        for(int group=0;group<sets.Length;group++) {
            menu.OpenMenu();yield return null;yield return null;
            Check(menu.Select(Array.FindIndex(menu.loadouts,l=>l.heroId=="430")) && menu.EnterMap(),"armory group "+group);
            game.progression.PauseTicks=true;Time.captureFramerate=30;Time.timeScale=1;yield return null;
            var g=a.Progression;var u=a.Unit;
            g.Earn(100000,30000);
            if(group==0) {
                var all=game.progression.Data.items;
                Check(all.Length==86 && all.Select(i=>i.id).Distinct().Count()==86,"all map items");
                foreach(var item in all.Where(i=>i.ingredients.Length>0)) {
                    int cost=item.cost;
                    foreach(var ingredient in item.ingredients) {
                        Check(g.Buy(ingredient),"component "+ingredient);
                        cost-=game.progression.Data.FindItem(ingredient).cost;
                    }
                    Check(g.Quote(item.id,out int price,out var slots,out _) && price==Math.Max(0,cost) && slots.Length==item.ingredients.Length,"recipe "+item.id);
                    Check(g.Buy(item.id) && g.Inventory.Count==1 && g.Inventory[0]==item.id && g.Sell(0),"combine "+item.id);
                    report.recipes++;
                }
                Check(report.recipes==55,"recipe count");
            }
            foreach(var id in sets[group].Split(' ')) Check(g.Buy(id),"armory buy "+id);
            Arena();Check(a.Agent.Warp(center),"armory warp");menu.rig.SetZoom(10);menu.rig.Snap();
            victim=Dummy(center+dir*2);
            yield return null;
            g.Stats.crit=0;g.Stats.healthRegen=0;
            if(group==0) {
                var second=Dummy(center+dir*3.6f);var far=Dummy(center+dir*5);
                Check(!g.UseItem("121004",far) && g.RemainingItem("121004")==0,"cut range");
                Check(g.UseItem("121004",victim) && victim.health==victim.maxHealth-100 && victim.MoveMultiplier==.75f,"cut damage");
                Check(g.UseItem("411001") && Mathf.Abs(second.MoveMultiplier-.65f)<.001f && far.MoveMultiplier==1,"royal radius");
                u.stunUntil=Time.time+2;u.rootUntil=Time.time+3;u.Slow(.4f,3);
                Check(u.AttackLocked && !g.UseItem("332001") && g.UseItem("131007") && !u.MovementLocked && u.MoveMultiplier==1,"cleanse");
                Check(g.Freedom==.5f && !g.UseItem("131007") && g.RemainingItem("411001")>59,"active cooldown");
                yield return new WaitForSeconds(.15f);
                Check(GameObject.Find("Effect_900_31") && GameObject.Find("Effect_900_56"),"item effects");
                var cleanse=GameObject.Find("Effect_900_56");
                if(GetComponent<BattleArts>().Lookup("900_54")!=null) {
                    BladeAnchor("900_56");
                    var model=cleanse.GetComponentsInChildren<MeshFilter>(true).Single(x=>x.name=="m_trial01_0");
                    var emitter=cleanse.GetComponentsInChildren<ParticleSystem>(true).Single(x=>x.name=="p_flare03_6");
                    if(DemoEffects.PreviewBladeMesh) Check(model.sharedMesh && model.sharedMesh.vertexCount==408 && emitter.shape.mesh==model.sharedMesh,"preview mesh");
                    else Check(!model.sharedMesh && !emitter.emission.enabled,"null mesh nodes omitted");
                }
                yield return Shot("royal");
                if(Environment.GetCommandLineArgs().Contains("-aegisHud")) {
                    bool prior=DemoEffects.PreviewBladeMesh;
                    DemoEffects.PreviewBladeMesh=true;
                    var preview=powers.ItemFx("900_56",u,.5f);
                    DemoEffects.PreviewBladeMesh=prior;
                    Check(preview.GetComponentsInChildren<MeshFilter>(true).Any(f=>f.sharedMesh && f.sharedMesh.vertexCount==408),"reconstructed trail preview");
                    cleanse.SetActive(false);yield return new WaitForSeconds(.15f);yield return Shot("trailPreview");
                }
                Check(g.UseItem("332001") && u.Invisible && u.AttackLocked && !u.ReceiveDamage(victim,100,2),"untargetable");
                yield return new WaitForSeconds(2.55f);
                Check(!u.Invisible && !u.MovementLocked && g.Freedom==0 && g.RemainingItem("332001")>87,"stasis expiry");
                u.stunUntil=Time.time+2;Check(Mathf.Abs(u.stunUntil-Time.time-1.3f)<.01f,"boot tenacity");
            } else if(group==1) {
                g.GearTick();
                Check(g.SpellReady && !u.ReceiveDamage(victim,80,1,skill:true) && !g.SpellReady,"spell barrier");
                float hp=u.health,enemy=victim.health;
                victim.damage=100;u.ReceiveDamage(victim,130,0,true);
                report.reflected=enemy-victim.health;
                Check(u.health<hp && Mathf.Abs(report.reflected-30)<.01f && victim.GearAttackRate<.86f,"reflect pre armor and chill");
                enemy=victim.health;victim.damage=107;
                u.ReceiveDamage(victim,12,0,true,critical:true);
                report.reflectCritical=enemy-victim.health;
                Check(report.reflectCritical==64,"rebound current AD and critical "+report.reflectCritical);
                u.health=.25f*u.maxHealth;hp=u.health;
                u.ReceiveDamage(victim,100,1);
                Check(u.health<hp && g.ShieldLeft==250,"post-hit magic shield");
                hp=u.health;u.ReceiveDamage(victim,100,1);
                Check(u.health==hp && g.ShieldLeft<250,"next magic hit");
                yield return new WaitForSeconds(5.1f);
                u.ReceiveDamage(victim,u.maxHealth*2,2);
                report.rescueShield=g.ShieldLeft;
                Check(u.health==1 && Mathf.Abs(g.ShieldLeft-1-Mathf.Floor(.15f*u.maxHealth))<.1f,"lethal rescue");
                yield return new WaitForSeconds(.12f);yield return Shot("lifeline");
                enemy=victim.health;
                Check(!u.ReceiveDamage(victim,20,0,true) && u.health==1 && g.ShieldLeft<report.rescueShield,"rescue absorption");
                report.reflectShielded=enemy-victim.health;
                Check(report.reflectShielded==32,"reflect before full absorption "+report.reflectShielded);
                enemy=victim.health;u.ReceiveDamage(victim,10,1,skill:true,cast:CombatUnit.NewCast());
                Check(victim.health==enemy,"no reflection from skills");
            } else if(group==2) {
                float mana=g.Stats.mana;
                a.Skills.SetGearMana(50);g.SkillUsed("43002");g.SkillUsed("43003");
                Check(g.ManaStacks==1 && g.Stats.mana==mana+8 && g.AxeStacks==2 && Mathf.Abs(a.Skills.Mana-50)<.05f,"mana gate and stacks");
                g.GearDeath(victim,u);
                Check(g.Reaped==1 && g.ExtraLife==0 && a.Skills.Mana>mana*.5f,"kill mana and harvest");
                g.GearDeath(victim,u);g.OnDeath();Check(g.Reaped==1,"half stacks on death");
            } else if(group==3) {
                victim.health=victim.maxHealth*.4f;
                victim.ReceiveDamage(u,100,1,skill:true);
                Check(victim.WoundDuration<=0 && victim.health<victim.maxHealth*.4f,"threshold crossing must not schedule wound "+victim.health+" / "+victim.WoundDuration);
                victim.health=victim.maxHealth*.3f;
                for(int i=0;i<5;i++) victim.ReceiveDamage(u,100,1,skill:true);
                Check(game.HasGearCue(victim,63002) && Mathf.Abs(victim.MoveMultiplier-.7f)<.001f && victim.MaskReduction==.05f,"ice cap and mask interval");
                yield return new WaitForSeconds(.25f);
                Check(victim.Recovery==.5f,"wounds");
                g.SkillUsed("43002");float hp=victim.health;g.ApplyGear(victim);
                Check(Mathf.Abs(hp-victim.health-1-.75f*u.damage)<.1f && g.BladeProcs==1,"charged sword");
                yield return new WaitForSeconds(2);
                Check(victim.MoveMultiplier==1 && victim.Recovery==.5f,"magic wounds persist");
            } else if(group==4) {
                u.health=u.maxHealth*.5f;float hp=u.health;
                var side=Vector3.Cross(dir,Vector3.up);
                var nearby=Enumerable.Range(1,4).Select(i=>Dummy(victim.transform.position+side*i)).ToArray();
                for(int j=0;j<10;j++) g.ApplyGear(victim);
                Check(g.Charge==100 && u.health==hp+50 && g.BonusMove>=.2f,"static and healing");
                g.Stats.crit=1;g.ApplyGear(victim);
                report.staticTargets=nearby.Count(x=>x.hitsReceived>0)+victim.hitsReceived;
                Check(g.Charge==0 && report.staticTargets==4 && Mathf.Abs(victim.maxHealth-victim.health-100*g.Stats.critDamage)<.1f,"chain limit");
                yield return new WaitForSeconds(.08f);yield return Shot("static");
                g.GearTick();float speed=g.BonusMove;u.ReceiveDamage(victim,10,2);
                Check(g.BonusMove<speed,"serpent reset");
            } else if(group==5) {
                u.health=u.maxHealth*.5f;float hp=u.health;g.Heal(100);
                Check(Mathf.Abs(u.health-hp-120)<.1f,"healing bonus");
                g.GearTick();
                Check(victim.health==victim.maxHealth-30 && u.health>hp+120 && u.HasAura("233004",true,5),"fire heart wing");
                u.health=.25f*u.maxHealth;u.ReceiveDamage(victim,1,2);
                yield return new WaitForSeconds(.24f);Check(!g.Helmet,"helmet checks HP before subtraction");
                u.health=.24f*u.maxHealth;u.ReceiveDamage(victim,1,2);hp=u.health;Check(!g.Helmet,"helm delay");yield return new WaitForSeconds(.24f);u.ReceiveDamage(victim,100,2);
                Check(g.Helmet && Mathf.Abs(hp-u.health-70)<.1f,"helm reduction");
                g.GearDeath(victim,u);Check(u.health>hp,"helm kill heal");
            } else {
                victim.magicResist=100;
                Check(Mathf.Abs(game.ResolveDamage(u,victim,180,1)-100)<.05f && victim.GearAttackRate<.86f,"resist and attack auras");
                u.ReceiveDamage(victim,10,0,true);
                Check(Mathf.Abs(victim.MoveMultiplier-.8f)<.01f && Mathf.Abs(victim.GearAttackRate-.6f)<.01f,"royal cold");
                float ap=g.Stats.ap;g.SkillUsed("43002");
                float expectedAd=g.Native.damage+.025f*g.Stats.health;
                Check(Mathf.Abs(g.Stats.ap-ap-.39f)<.01f && g.ManaStacks==1,"mana AP conversion "+ap+" to "+g.Stats.ap+" stacks "+g.ManaStacks);
                Check(Mathf.Abs(g.Stats.damage-expectedAd)<.01f,"health AD "+g.Stats.damage+" vs "+expectedAd);
                report.manaAp=g.Stats.ap-ap;report.healthAd=g.Stats.damage-g.Native.damage;
                u.health=u.maxHealth*.19f;u.ReceiveDamage(victim,10,2);Check(g.ShieldLeft>0,"pillar rescue");
            }
            report.gearGroups++;
            menu.OpenMenu();yield return null;
            Check(game.World.Count==0 && game.effects.ActiveCount==0,"armory cleanup "+group);
        }
    }
}
