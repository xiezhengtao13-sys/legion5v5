#if UNITY_EDITOR
using System;
using System.Collections;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Optional batch test for an isolated scene copy. Pass -batchmode -nographics
// -executeMethod EditorBattleCheck.Run -battleCheck without -quit.
public sealed class EditorBattleCheck : MonoBehaviour {
    public static void Run(){
        EditorSceneManager.OpenScene("Assets/Game/Scenes/Legion5v5.unity");
        EditorApplication.EnterPlaymode();
    }
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Setup(){
        if(Environment.GetCommandLineArgs().Contains("-battleCheck"))
            new GameObject("Battle QA").AddComponent<EditorBattleCheck>();
    }
    static void Require(bool value,string test){
        if(!value)throw new Exception(test);
        Debug.Log("Battle QA pass: "+test);
    }
    IEnumerator Start(){
        var iterator=Check();
        while(true){
            bool next;
            try {next=iterator.MoveNext();}
            catch(Exception error){Debug.LogException(error);EditorApplication.Exit(1);yield break;}
            if(!next)break;
            yield return iterator.Current;
        }
        Debug.Log("Battle QA complete");
        EditorApplication.Exit(0);
    }
    // Fixed game clock for repeatable play-mode load. This bypasses GPU work.
    IEnumerator Stress(CombatDemo game){
        Time.captureDeltaTime=1f/30;
        var timer=System.Diagnostics.Stopwatch.StartNew();
        int collections=GC.CollectionCount(0);
        bool extended=Environment.GetCommandLineArgs().Contains("-longFight");
        int limit=extended ? 30*60*30 : 10800;
        // Only the test fixture protects cores. Siege continues down all three lanes.
        if(extended)foreach(var u in game.structures.Units)
            if(u.kind==CombatUnit.Kind.Crystal)u.health=u.maxHealth=100000000;
        for(int i=0;i<=limit;i++){
            if(game.structures.MatchEnded)throw new Exception("Premature end at "+i);
            if(i%900==0){
                Debug.Log($"Soak t={i/30} ms={timer.ElapsedMilliseconds} units={game.World.Count} enemies={game.Enemies.Count} hits={game.HitsDelivered} fx={game.effects.ActiveCount}/{game.effects.Spawned} shots={game.ProjectileCount} gc={GC.CollectionCount(0)-collections} managedKB={GC.GetTotalMemory(false)/1024} objects={FindObjectsOfType<Transform>().Length} end={game.structures.MatchEnded}");
                collections=GC.CollectionCount(0);timer.Restart();
            }
            if(i%360==0){
                int idx=0;
                foreach(var h in game.Heroes){
                    if(h.Unit.Alive && h.Agent && h.Agent.isOnNavMesh)
                        h.Agent.Warp(new Vector3(h.Unit.team==0 ? -2.5f : 2.5f,0,(idx++%5)-2));
                }
            }
            yield return null;
        }
        Time.captureDeltaTime=0;
        Require(game.effects.Spawned>100 && !game.structures.MatchEnded,"sustained combat load");
    }
    IEnumerator Check(){
#if UNITY_WEBGL
        var pilot=FindObjectOfType<WebPilot>();if(pilot)pilot.enabled=false;
#endif
        yield return null;
        var game=FindObjectOfType<CombatDemo>();
        var menu=game.selection;
        Require(menu.Select(0) && menu.EnterMap() && game.Heroes.Count==10,"full lineup");
        if(Environment.GetCommandLineArgs().Contains("-stressFight") || Environment.GetCommandLineArgs().Contains("-longFight")){
            var load=Stress(game);
            while(load.MoveNext())yield return load.Current;
            menu.OpenMenu();
            yield return null;
            Require(game.World.Count==0 && game.effects.ActiveCount==0 && game.ProjectileCount==0,"no combat objects after exiting battle");
            Require(menu.Select(0) && menu.EnterMap() && game.Heroes.Count==10,"second full lineup");
        }
        game.enabled=false; // Explicitly step this match to prevent bots moving the test subjects.
        var a=game.Player.actor;
        var b=game.Legion.bots.First(x=>x.actor.Unit.team==1).actor;
        var p=a.Progression;
        p.Earn(0,10000);
        var data=game.progression.Data;
        var end=data.items.First(i=>i.ingredients.Any(k=>data.FindItem(k).ingredients.Length>0));
        var part=data.FindItem(end.ingredients.First(k=>data.FindItem(k).ingredients.Length>0));
        var leaf=data.FindItem(part.ingredients.First());
        var repeat=new BattleData.Item {cost=leaf.cost*2+10,ingredients=new[]{leaf.id,leaf.id}};
        Require(p.Buy(leaf.id) && p.Price(repeat,out int mask)==leaf.cost+10 && mask==1,"single component cannot pay twice");
        Require(p.Buy(leaf.id) && p.Price(repeat,out mask)==10 && mask==3 && p.Sell(1),"two identical components use separate slots");
        Require(p.Quote(end.id,out var price,out var slots,out _) &&
            price==end.cost-leaf.cost && slots.Length==1 && p.Buy(end.id) && p.Inventory.Single()==end.id,"nested component credit");
        bool quotes=true;
        foreach(var item in data.items){
            int due=p.Price(item,out mask);
            p.Quote(item.id,out int quoted,out var used,out _);
            if(quoted!=due || due<0 || due>item.cost || used.Length!=used.Distinct().Count() ||
               used.Any(slot=>slot<0 || slot>=p.Inventory.Count || (mask&(1<<slot))==0))quotes=false;
        }
        Require(quotes,"catalog price and consumed slots");
        var v=game.Sight;
        var origin=new Vector3(3.5f,0,.5f);
        Require(v.Buy(b) && b.Agent.Warp(origin) && v.Place(b,origin,true),"enemy ward deployed");
        var eye=v.eyes.Single();
        Require(v.Known(0,eye) && v.Known(1,eye) && !v.Lit(0,eye.point),"visible in fog without sharing sight");
        Require(b.Agent.Warp(b.Unit.spawn) && a.Agent.Warp(eye.point),"approach ward");
        a.Stop();v.Update(true);var bag=v.Bag(a);
        Require(bag.removing==eye && Mathf.Abs(bag.finish-Time.time-2)<.01f,"two second removal starts");
        a.Unit.hitsReceived++;v.Update(true);
        Require(bag.removing==null && v.eyes.Contains(eye),"damage interrupts removal");
        v.Update(true);int balance=p.Gold;
        yield return new WaitForSeconds(2.15f);
        v.Update(true);
        Require(!v.eyes.Contains(eye) && p.Gold>=balance+25 && bag.cleared==1,"clear and reward");
        Require(a.Recall() && a.Travelling && LegionMatch.Dist(a.transform.position,a.Unit.spawn)>10,"no instant recall");
        a.Unit.hitsReceived++;a.Tick();Require(!a.Travelling,"damaged recall");
        Require(a.Recall(),"restart recall");
        yield return new WaitForSeconds(6.15f);a.Tick();
        Require(!a.Travelling && LegionMatch.Dist(a.transform.position,a.Unit.spawn)<1,"recall finished");
        Require(a.Agent.Warp(origin) && a.Flash(origin+Vector3.forward*3) && a.FlashCD>89 && !a.Flash(origin),"flash and cooldown");
        var tower=game.structures.Units.First(u=>u.team==0 && u.kind==CombatUnit.Kind.Tower && u.Alive);
        a.AimTravel(2);
        Require(a.TravelTo(tower.transform.position) && a.Travelling,"tower teleport started");
        tower.health=0;a.Tick();
        Require(!a.Travelling && a.TeleportCD==0,"lost target interrupts teleport");
    }
}
#endif
