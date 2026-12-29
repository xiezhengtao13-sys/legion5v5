using System;
using System.Collections;
using UnityEngine;

public sealed partial class MechanicsSmoke {
    IEnumerator VerifyDrain() {
        for(int test=0;test<3;test++) {
            menu.OpenMenu();yield return null;yield return null;
            Check(menu.Select(Array.FindIndex(menu.loadouts,l=>l.heroId=="430")) && menu.EnterMap(),"axe map");
            game.progression.PauseTicks=true;Time.captureFramerate=60;Time.timeScale=1;yield return null;
            var g=a.Progression;g.Earn(100000,30000);
            var shop=a.Unit.transform.position;
            Check(!g.TryDrain(a.Unit) && g.Buy("131004") && g.DrainCooldown==0,"axe purchase");
            g.Stats.healthRegen=0;
            Arena();Check(a.Agent.Warp(center),"axe warp");menu.rig.SetZoom(10);menu.rig.Snap();
            victim=Dummy(center+dir*7);
            Check(!g.TryDrain(victim) && !g.TryDrain(a.Unit) && !g.TryDrain(null),"axe target rejection");
            victim.transform.position=center+dir*3;
            victim.invisibleUntil=Time.time+1;
            Check(!g.TryDrain(victim),"axe invisible");
            victim.invisibleUntil=0;victim.kind=CombatUnit.Kind.Minion;
            Check(!g.TryDrain(victim),"axe minion");
            victim.kind=CombatUnit.Kind.Hero;a.Unit.stunUntil=Time.time+1;
            Check(!g.TryDrain(victim) && g.DrainCooldown==0,"axe stun");
            a.Unit.stunUntil=0;
            float hp=a.Unit.health=a.Unit.maxHealth*.4f;
            victim.maxHealth=test==0 ? 3000 : 600;
            victim.health=test==0 ? 800 : test==1 ? 500 : 34;
            victim.armor=test==0 ? 100 : 0;
            float prev=victim.health,expected=test==0 ? 150 : test==1 ? 100 : 34;
            if(test==1) victim.transform.position=center+Vector3.right*6;
            float baseSpeed=a.BaseSpeed;
            Check(g.TryDrain(victim),"axe cast "+test+" "+g.Message);
            float loss=prev-victim.health,healed=a.Unit.health-hp;
            Check(Mathf.Abs(loss-expected)<.1f && Mathf.Abs(healed-loss)<.1f,"axe damage/heal "+loss+"/"+healed);
            Check(g.AxeProcs==0 && g.CritChecks==0 && g.SiphonHits==0 && victim.hitsReceived==1,"axe recursion");
            Check(!g.TryDrain(victim) && Mathf.Abs(g.DrainCooldown-75)<.01f,"axe cooldown");
            if(test==0) {
                report.axeDamage=loss;report.axeHealing=healed;report.axeCooldown=g.DrainCooldown;
                Check(Mathf.Abs(a.BaseSpeed/baseSpeed-1.25f)<.001f && victim.MoveMultiplier==.75f,"axe speed transfer");
                yield return new WaitForSeconds(.16f);
                foreach(var key in new[]{"900_30","217_5","217_4_3"}) {
                    var fx=GameObject.Find("Effect_"+key);
                    Check(fx && fx.GetComponentsInChildren<ParticleSystem>(true).Length>0,"axe effect "+key);
                }
                yield return Shot("drain430");
                yield return new WaitForSeconds(2.95f);
                Check(a.BaseSpeed==baseSpeed && victim.MoveMultiplier==1 && !GameObject.Find("Effect_217_5"),"axe expires");
                g.OnDeath();Check(g.DrainCooldown>71,"death cooldown");
                Check(a.Agent.Warp(shop) && g.Sell(0) && !g.OwnsAxes && g.Buy("131004") && g.DrainCooldown>71,"resale cooldown");
            } else if(test==1) report.axeMinimum=loss;
            else report.axeLethalHeal=healed;
            menu.OpenMenu();yield return null;
            Check(game.effects.ActiveCount==0,"axe cleanup");
        }
    }
    IEnumerator VerifyEquipment() {
        menu.OpenMenu();yield return null;yield return null;
        Check(menu.Select(Array.FindIndex(menu.loadouts,l=>l.heroId=="430")) && menu.EnterMap(),"430 gear map");
        game.progression.PauseTicks=true;Time.captureFramerate=60;Time.timeScale=1;yield return null;
        var g=a.Progression;g.Earn(100000,30000);
        foreach(string id in new[]{"132001","132002","132003","131005","331003","121002"})
            Check(g.Buy(id),"430 buy "+id+" "+g.Message);
        Check(g.Stats.crit>=.3f && g.Stats.lifesteal>0,"430 gear stats");
        g.Stats.crit=1;g.Stats.healthRegen=0;
        Arena();Check(a.Agent.Warp(center),"430 gear warp");menu.rig.SetZoom(10);menu.rig.Snap();
        victim=Dummy(center+dir*3);
        var nearby=Dummy(center+dir*3+Vector3.Cross(dir,Vector3.up)*2);
        Cast(2,center+dir*7);yield return new WaitForSeconds(1.3f);
        a.Unit.health=a.Unit.maxHealth*.5f;
        float ad=a.Unit.damage,ap=a.SpellPower,hp=a.Unit.health,at=Time.time;
        game.TryWindup(a.Unit,victim);
        while(victim.hitsReceived<3 && Time.time-at<1.8f) yield return null;
        report.gearBurst=victim.maxHealth-victim.health;
        Check(victim.hitsReceived==3 && Mathf.Abs(report.gearBurst-1.8f*ad)<.12f,"430 burst "+report.gearBurst+" AD "+ad);
        Check(g.SiphonHits==3 && g.CritChecks==0 && victim.ArmorCuts==3,"430 burst cuts "+victim.ArmorCuts+" leech "+g.SiphonHits);
        Check(g.SwordProcs==0 && g.BladeProcs==0 && g.FlameStacks==0 && nearby.hitsReceived==0,"430 burst ordinary procs");
        Check(Mathf.Abs(a.Unit.health-hp-report.gearBurst*g.Stats.lifesteal)<.12f,"430 burst leech");
        yield return new WaitForSeconds(Mathf.Max(0,Mathf.Max(a.Unit.motionUntil,a.Unit.nextAttackAt)-Time.time)+.1f);
        float before=victim.health;hp=a.Unit.health;at=Time.time;
        game.TryWindup(a.Unit,victim);
        Check(a.Unit.WindingUp && Mathf.Abs(a.Unit.strikeAt-at-.35f/powers.AttackSpeedScale)<.005f,"430 gear windup");
        g.Stats.crit=0;
        while(a.Unit.WindingUp && Time.time-at<1.2f) yield return null;
        Check(g.CritChecks==0 && g.SiphonHits==3,"430 no rolls before contact");
        g.Stats.crit=1;
        while(g.SiphonHits<5 && Time.time-at<1.8f) yield return null;
        float physical=1.2f*ad*g.Stats.critDamage;
        float expected=physical+2*(15+.15f*ap)+50+.75f*ap;
        report.gearPair=before-victim.health;report.gearLeech=a.Unit.health-hp;report.gearSplash=nearby.maxHealth-nearby.health;
        report.gearCrits=g.CritHits;report.gearSiphons=g.SiphonHits;report.gearSword=g.SwordProcs;
        report.gearBlade=g.BladeProcs;report.gearCuts=victim.ArmorCuts;report.gearFlames=g.FlameStacks;
        Check(Mathf.Abs(report.gearPair-expected)<.12f,"430 pair "+report.gearPair+" expected "+expected);
        Check(g.CritChecks==2 && g.CritHits==2 && g.SiphonHits==5,"430 crit count "+g.CritChecks);
        Check(g.SwordProcs==2 && g.BladeProcs==1 && victim.ArmorCuts==5 && g.FlameStacks==2,"430 gear once vs each");
        Check(Mathf.Abs(report.gearLeech-physical*g.Stats.lifesteal)<.12f,"430 pair leech "+report.gearLeech);
        Check(nearby.hitsReceived==2 && Mathf.Abs(report.gearSplash-.2f*ad)<.12f,"430 splash "+report.gearSplash);
        yield return new WaitForSeconds(.09f);
        var fx=GameObject.Find("Effect_900_53");
        Check(fx && fx.GetComponentsInChildren<Renderer>(true).Length>=3,"430 splash renderers");
        yield return Shot("equipment430");
        yield return new WaitForSeconds(5.15f);
        Check(g.FlameStacks==0 && victim.ArmorCuts==0,"430 gear expiry");
        menu.OpenMenu();yield return null;
        Check(game.World.Count==0 && game.effects.ActiveCount==0,"430 gear cleanup");
        yield return null;
        Check(menu.Select(Array.FindIndex(menu.loadouts,l=>l.heroId=="430")) && menu.EnterMap(),"430 gear alternate");
        game.progression.PauseTicks=true;yield return null;
        g=a.Progression;g.Earn(100000,30000);
        foreach(string id in new[]{"131004","131003","231003","132001","132001"})
            Check(g.Buy(id),"buy alternate "+id);
        Check(Mathf.Abs(g.Stats.crit-g.Native.crit-.45f)<.001f,"duplicate unique crit "+g.Stats.crit);
        g.Stats.crit=0;
        Arena();Check(a.Agent.Warp(center),"alternate warp");
        victim=Dummy(center+dir*3);
        Cast(2,center+dir*7);yield return new WaitForSeconds(1.3f);
        ad=a.Unit.damage;
        game.TryWindup(a.Unit,victim);
        yield return new WaitForSeconds(1.3f);
        Check(victim.hitsReceived==3 && g.AxeProcs==0 && victim.MoveMultiplier==1,"skill shot axe/frost");
        before=victim.health;at=Time.time;
        game.TryWindup(a.Unit,victim);
        while(g.AxeProcs<2 && Time.time-at<1.6f) yield return null;
        float left=(before-.6f*ad)*.92f-1-ad;
        left=(left-.6f*ad)*.92f;
        Check(g.CritChecks==2 && g.CritHits==0 && g.BladeProcs==1 && g.AxeProcs==2,"430 alternate pair "+g.AxeProcs);
        Check(Mathf.Abs(left-victim.health)<.12f && Mathf.Abs(victim.MoveMultiplier-.6f)<.01f && g.BonusMove>.19f,"current HP axe and frost "+left+" vs "+victim.health);
        g.SkillUsed("43002");
        g.ApplyGear(victim);
        Check(g.BladeProcs==1,"blade lockout");
        yield return new WaitForSeconds(2.1f);
        Check(victim.MoveMultiplier==1 && g.BonusMove==0,"frost and rage expiry");
        foreach(string excluded in new[]{"21402","1030000","48604","48614","48624","48605","48615","48625"}) g.SkillUsed(excluded);
        g.ApplyGear(victim);
        Check(g.BladeProcs==1,"excluded skill must not arm either blade");
        g.SkillUsed("43002");g.ApplyGear(victim);
        Check(g.BladeProcs==2,"blade rearmed");
        var state=UnityEngine.Random.state;
        UnityEngine.Random.InitState(43010);
        g.Stats.crit=.5f;
        for(int trial=0;trial<14 && report.mixedPairCrits==0;trial++) {
            int attempts=g.CritChecks,successes=g.CritHits;
            a.Unit.strikeAt=Time.time;
            Check(powers.LaunchBurst(victim,ad),"core trial "+trial);
            yield return new WaitForSeconds(.17f);
            Check(g.CritChecks==attempts+2,"paired hit rolls");
            if(g.CritHits==successes+1) report.mixedPairCrits=1;
        }
        UnityEngine.Random.state=state;
        Check(report.mixedPairCrits==1,"430 mixed volley");
        menu.OpenMenu();yield return null;
    }
}
