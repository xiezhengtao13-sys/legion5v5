using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

// Each time slot holds one template per side and lane, in team * 3 + lane order.
[Serializable] public sealed class WaveSchedule
{
    [Serializable] public class Batch { public int at,repeat; public string[] ids; }
    [Serializable] public class Model { public string path,animations,model; }
    [Serializable] public class Profile {
        public string id,label;
        public int modelIndex;
        public float range,radius,speed,strike,scale;
        public BattleStats stats;
    }
    public Batch[] batches;
    public Model[] models;
    public Profile[] profiles;
    Dictionary<string,Profile> byId;
    const int SlotsPerWave=4;

    public void Validate() {
        byId=profiles.ToDictionary(p=>p.id);
        if(batches.Length!=144 || models.Length!=6 || byId.Count!=58) throw new Exception("Incomplete Map 7 data");
        foreach(var p in profiles)
            if(p.modelIndex<0 || p.modelIndex>=models.Length || p.stats.health<=0 || p.stats.attackSpeed<=0 || p.strike<=0 || p.strike>1)
                throw new Exception("Invalid soldier "+p.id);
        for(int i=0;i<batches.Length;i++) {
            var b=batches[i];
            if(b.ids.Length!=6 || b.ids.Any(id=>!byId.ContainsKey(id)) || b.at<=0 || i>0 && b.at<=batches[i-1].at ||
               b.repeat!=(i<batches.Length-SlotsPerWave ? 0 : 30)) throw new Exception("Invalid birth batch "+i);
        }
    }
    int Index(int slot) { return slot<batches.Length ? slot : batches.Length-SlotsPerWave+slot%SlotsPerWave; }
    public int At(int slot) {
        int i=Index(slot);
        return batches[i].at+(slot-i)/SlotsPerWave*batches[i].repeat;
    }
    public Profile Get(int slot,int team,int lane) { return byId[batches[Index(slot)].ids[team*3+lane]]; }
    public bool StartsWave(int slot) { return slot%SlotsPerWave==0; }
    public int NextStart(int slot) { return At((slot/SlotsPerWave+1)*SlotsPerWave); }
}
