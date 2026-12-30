// Run once in a disposable WebGL copy. Retain original key times, slopes and events.
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using UnityEditor;

public static class WebClips {
    static int before, after;
    // Compare cubic Hermite segments at all source keys and at the intervening midpoints.
    static float Sample(Keyframe a,Keyframe b,float t) {
        float h=b.time-a.time, x=(t-a.time)/h, y=1-x;
        return a.value*y*y*(1+2*x)+b.value*x*x*(1+2*y)+h*x*y*(y*a.outTangent-x*b.inTangent);
    }
    static void Reduce(Keyframe[][] axes,bool[] keep,int l,int r,float eps) {
        if(r<=l+1)return;
        float worst=eps;int split=-1;
        foreach(var k in axes) {
            var a=k[l];var b=k[r];
            for(int i=l+1;i<=r;i++){
                float m=(k[i-1].time+k[i].time)*.5f;
                float error=Mathf.Max(Mathf.Abs(Sample(a,b,k[i].time)-k[i].value),
                    Mathf.Abs(Sample(a,b,m)-Sample(k[i-1],k[i],m)));
                if(error>worst){ worst=error; split=Math.Min(i,r-1); }
            }
        }
        if(split<0)return;
        keep[split]=true;Reduce(axes,keep,l,split,eps);Reduce(axes,keep,split,r,eps);
    }
    static bool Trim(AnimationClip clip) {
        var bindings=AnimationUtility.GetCurveBindings(clip);
        var edits=new List<EditorCurveBinding>();var curves=new List<AnimationCurve>();
        foreach(var group in bindings.Where(b=>b.type==typeof(Transform) && b.propertyName.Contains(".")).GroupBy(b=>(b.path,b.propertyName.Split('.')[0]))) {
            var keys=group.ToArray();
            var lines=keys.Select(b=>AnimationUtility.GetEditorCurve(clip,b)).ToArray();
            var axes=lines.Select(c=>c.keys).ToArray();
            int n=axes[0].Length;
            if(n<3 || axes.Any(k=>k.Length!=n || k.Any(x=>x.weightedMode!=WeightedMode.None || float.IsInfinity(x.inTangent) || float.IsInfinity(x.outTangent)))) continue;
            if(axes.Any(k=>!k.Select(x=>x.time).SequenceEqual(axes[0].Select(x=>x.time))))continue;
            var keep=new bool[n];keep[0]=keep[n-1]=true;
            Reduce(axes,keep,0,n-1,keys[0].propertyName.StartsWith("m_LocalRotation")?.0025f:.0015f);
            before+=n;after+=keep.Count(x=>x);
            if(keep.All(x=>x))continue;
            for(int i=0;i<keys.Length;i++) {
                lines[i].keys=axes[i].Where((x,j)=>keep[j]).ToArray();
                edits.Add(keys[i]);curves.Add(lines[i]);
            }
        }
        if(edits.Count==0)return false;
        float duration=clip.length;var events=clip.events.Length;
        AnimationUtility.SetEditorCurves(clip,edits.ToArray(),curves.ToArray());
        if(Mathf.Abs(duration-clip.length)>.0001f || events!=clip.events.Length)
            throw new Exception("Clip timing changed "+clip.name);
        EditorUtility.SetDirty(clip);
        return true;
    }
    public static void Optimize() => OptimizeFolder("Assets/Game");
    // Run on newly imported skins only, once in a disposable WebGL copy.
    public static void OptimizeSkins() {
        if(!File.Exists("web-copy.flag"))throw new Exception("Web copy required");
        const string root="Assets/Game/SkinLibrary";
        int removed=0;
        foreach(var path in Directory.GetFiles(root+"/Prefabs","unit_*.prefab")){
            var model=AssetDatabase.LoadAssetAtPath<GameObject>(path.Replace('\\','/'));
            if(!model || !model.GetComponent<Animation>())throw new Exception(path);
            foreach(var animator in model.GetComponentsInChildren<Animator>(true)){
                if(animator.enabled || (!animator.runtimeAnimatorController && !animator.avatar))continue;
                animator.runtimeAnimatorController=null;
                animator.avatar=null;
                EditorUtility.SetDirty(animator);
                removed++;
            }
        }
        AssetDatabase.SaveAssets();
        Debug.Log("Inactive rig links cleared "+removed);
        OptimizeFolder(root);
    }
    static void OptimizeFolder(string root) {
        if(!File.Exists("web-copy.flag")) throw new Exception("Only run in a WebGL project copy");
        int changed=0, count=0;
        foreach(var file in Directory.GetFiles(root,"*.anim",SearchOption.AllDirectories)) {
            var clip=AssetDatabase.LoadAssetAtPath<AnimationClip>(file.Replace('\\','/'));
            if(clip && clip.legacy && Trim(clip))changed++;
            if(++count%200==0){AssetDatabase.SaveAssets();Debug.Log("WebClips "+count+" trimmed "+changed+" keys "+before+" -> "+after);EditorUtility.UnloadUnusedAssetsImmediate();}
        }
        AssetDatabase.SaveAssets();
        Debug.Log("WebClips finished "+count+" trimmed "+changed+" keys "+before+" -> "+after);
    }
}
