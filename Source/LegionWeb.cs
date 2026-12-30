using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEditor.SceneManagement;
using UnityEditor.Build;
using UnityEngine.SceneManagement;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;
public static class LegionWeb {
    const string ScenePath="Assets/Game/Scenes/Legion5v5.unity";
    static MapLoadoutSelection Menu(Scene scene) => scene.GetRootGameObjects()
        .SelectMany(root=>root.GetComponentsInChildren<MapLoadoutSelection>(true)).Single();
    static readonly Dictionary<string,uint> crc=new Dictionary<string,uint>();
    public static void Bundles() {
        var scene=EditorSceneManager.OpenScene(ScenePath);
        var looks=Menu(scene).loadouts;
        var plans=looks.Select((item,i)=>new {item,i}).Where(x=>x.item.heroId!=looks[0].heroId)
            .GroupBy(x=>x.item.heroId).Select(g=>new AssetBundleBuild {
                assetBundleName="hero"+g.Key,
                assetNames=g.Select(x=>AssetDatabase.GetAssetPath(x.item.prefab)).ToArray(),
                addressableNames=g.Select(x=>"p"+x.i).ToArray()
            }).ToArray();
        if(plans.Length!=65)throw new BuildFailedException("Roster changed");
        Directory.CreateDirectory("Heroes");
        var index=BuildPipeline.BuildAssetBundles("Heroes",plans,BuildAssetBundleOptions.ChunkBasedCompression |
            BuildAssetBundleOptions.StrictMode,BuildTarget.WebGL);
        if(!index)throw new BuildFailedException("Hero bundles failed");
        crc.Clear();
        foreach(var plan in plans) {
            string name=plan.assetBundleName;
            if(index.GetAllDependencies(name).Length!=0 || !BuildPipeline.GetCRCForAssetBundle("Heroes/"+name,out var sum))
                throw new BuildFailedException("Expected standalone hero "+name);
            crc.Add(name,sum);
        }
        File.WriteAllLines("Heroes/roster.txt",crc.Select(k=>k.Key+" "+k.Value));
        Debug.Log("Independent hero bundles: "+crc.Count);
    }
    public static void Build() {
        Bundles();
        PlayerSettings.companyName="Legion";
        PlayerSettings.productName="Legion5v5";
        PlayerSettings.WebGL.compressionFormat=WebGLCompressionFormat.Disabled;
        PlayerSettings.WebGL.dataCaching=false;
        PlayerSettings.WebGL.initialMemorySize=192;
        PlayerSettings.WebGL.maximumMemorySize=2048;
        PlayerSettings.WebGL.exceptionSupport=WebGLExceptionSupport.ExplicitlyThrownExceptionsOnly;
        PlayerSettings.SetManagedStrippingLevel(BuildTargetGroup.WebGL,ManagedStrippingLevel.Low);
        var result=BuildPipeline.BuildPlayer(new BuildPlayerOptions{
            scenes=new[]{"Assets/Game/Scenes/Legion5v5.unity"},locationPathName="Web",target=BuildTarget.WebGL,options=BuildOptions.None});
        if(result.summary.result!=BuildResult.Succeeded)throw new System.Exception("WebGL build failed");
        Debug.Log("Legion build size "+result.summary.totalSize);
    }

    // Process only the in-memory copy used by BuildPlayer. The editable scene keeps every prefab.
    public sealed class Split : IProcessSceneWithReport {
        public int callbackOrder=>0;
        public void OnProcessScene(Scene scene,BuildReport report) {
            if(report==null || scene.path!=ScenePath || report.summary.platform!=BuildTarget.WebGL)return;
            var looks=Menu(scene).loadouts;
            if(crc.Count==0)foreach(var line in File.ReadAllLines("Heroes/roster.txt")){
                var entry=line.Split(' ');crc.Add(entry[0],uint.Parse(entry[1]));
            }
            Debug.Log("Streaming hero variants: "+looks.Count(item=>item.heroId!=looks[0].heroId));
            foreach(var look in looks){
                if(look.heroId==looks[0].heroId)continue;
                look.webCrc=crc["hero"+look.heroId];
                look.prefab=null;
            }
        }
    }
}
