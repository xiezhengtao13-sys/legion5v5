using System;
using UnityEngine;
using System.Collections.Generic;

public sealed class BattleCalibration : MonoBehaviour {
    [Serializable] public class Shot {
        public string id,oid,model,bone,anim;
        public float speed,length,radius,life,loop,angle;
        public int limit,move;
        public float[] frames;
    }
    [Serializable] public class Data { public Shot[] rows; }
    [Serializable] public class Surface {
        public string key,name;
        public int[] path;
        public Material material;
    }
    public bool nativeMode;
    public Shot[] projectiles;
    public Surface[] surfaces;
    readonly Dictionary<string,Shot> shots=new Dictionary<string,Shot>();
    readonly Dictionary<string,List<Surface>> overlay=new Dictionary<string,List<Surface>>();
    MaterialPropertyBlock spawnBlock;
    public int Applications {get;private set;}
    void Awake() {
        spawnBlock=new MaterialPropertyBlock();
        foreach(var x in projectiles) {
            if(!shots.ContainsKey(x.id)) shots.Add(x.id,x);
            shots[x.oid]=x;
        }
        foreach(var x in surfaces) {
            // Both raven alpha-only materials serialize a null color slot.
            // Bind the shader's white default explicitly for runtime inspection.
            if(x.key=="483_1_3" && x.material && !x.material.GetTexture("_MainTex") &&
               x.material.GetFloat("_SeparateAlpha")>0 && x.material.GetTexture("_AlphaTex"))
                x.material.SetTexture("_MainTex",Texture2D.whiteTexture);
            if(!overlay.TryGetValue(x.key,out var rows)) overlay[x.key]=rows=new List<Surface>();
            rows.Add(x);
        }
    }
    public Shot Get(string id) => shots.TryGetValue(id,out var x) ? x : null;
    public void Apply(string key,Transform visual) {
        if(string.IsNullOrEmpty(key) || !overlay.TryGetValue(key,out var layer)) return;
        foreach(var item in layer) {
            var node=visual;
            foreach(int index in item.path) node=node.GetChild(index);
            var renderer=node.GetComponent<Renderer>();
            if(renderer && item.material) { renderer.sharedMaterial=item.material;
                if(item.material.HasProperty("_SpawnTime")) {
                    renderer.GetPropertyBlock(spawnBlock);spawnBlock.SetFloat("_SpawnTime",Time.time);renderer.SetPropertyBlock(spawnBlock);
                }
                Applications++; }
        }
    }
}
