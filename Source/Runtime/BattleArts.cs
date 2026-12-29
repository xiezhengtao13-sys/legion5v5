using System.Collections.Generic;
using UnityEngine;

// Assets are shared. Each cast owns its scene objects and remaining time.
public sealed class BattleArts : MonoBehaviour {
    [System.Serializable] public class Cue { public string key,bone; public float time; public bool bind; }
    [System.Serializable] public class Body {
        public string key,ID,ObjectDummy,MoveType;
        public bool direct;
        public string Speed,LifeTime,Radius,Distance;
        public float Velocity => float.Parse(Speed,System.Globalization.CultureInfo.InvariantCulture);
        public float Life => float.Parse(LifeTime,System.Globalization.CultureInfo.InvariantCulture)/1000;
    }
    [System.Serializable] public class Row { public string id; public Cue[] events; public Body[] objects; }
    [System.Serializable] public class Table { public Row[] skills; }
    public Row[] timeline;
    readonly Dictionary<string,Row> byId=new Dictionary<string,Row>();
    public Row Skill(string id) => byId.TryGetValue(id,out var r) ? r : null;
    public GameObject bear,clone,core;
    public DemoEffects.Spec[] effects;
    public string[] ground;
    readonly Dictionary<string,DemoEffects.Spec> fx=new Dictionary<string,DemoEffects.Spec>();
    void Awake() { if(timeline!=null) foreach(var row in timeline) byId[row.id]=row; if(effects!=null) foreach(var item in effects) fx[item.id]=item; }
    public DemoEffects.Spec Lookup(string key) { fx.TryGetValue(key,out var item);return item; }
    public bool Ground(string skill) => System.Array.IndexOf(ground,skill)>=0;
}
