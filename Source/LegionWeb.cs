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
    [System.Serializable] class Look {public string hero,skin,name,weapon,key; public int index; }
    [System.Serializable] class Library {public List<Look> looks=new List<Look>();}
    static MapLoadoutSelection.Loadout[] IncludeSkins(Scene scene) {
        var menu=Menu(scene);
        var list=menu.loadouts.ToList();
        const string directory="Assets/Game/SkinLibrary/Prefabs";
        foreach(var file in Directory.GetFiles(directory,"unit_*.prefab").OrderBy(x=>x,System.StringComparer.Ordinal)){
            string id=Path.GetFileNameWithoutExtension(file).Substring(5);
            if(list.Any(x=>x.skinId==id))continue;
            var src=list.First(x=>x.heroId==id.Substring(0,3));
            var model=AssetDatabase.LoadAssetAtPath<GameObject>(file.Replace('\\','/'));
            if(!model)throw new BuildFailedException(id);
            list.Add(src.WithSkin(id,model));
        }
        if(list.Select(x=>x.skinId).Distinct().Count()!=169)throw new BuildFailedException("Skin library incomplete");
        menu.loadouts=list.ToArray();return menu.loadouts;
    }
    static void WriteGallery(MapLoadoutSelection.Loadout[] items){
        var lib=new Library();
        for(int i=0;i<items.Length;i++){
            var item=items[i];
            lib.looks.Add(new Look{index=i,hero=item.heroId,skin=item.skinId,weapon=item.weaponId,name=item.heroName,key=item.BundleId});
        }
        File.WriteAllText("Heroes/looks.json",JsonUtility.ToJson(lib));
        // Original portraits are packed in skin order and requested only by the gallery.
        string path="../skin-icons";
        var atlas=new Texture2D(13*96,13*96,TextureFormat.RGB24,false);
        int slot=0;
        foreach(var skin in items.Select(x=>x.skinId).Distinct()){
            var tex=new Texture2D(2,2);
            var file=Path.Combine(path,skin+".png");
            if(File.Exists(file) && tex.LoadImage(File.ReadAllBytes(file))){
                var pixels=new Color[96*96];
                for(int y=0;y<96;y++)for(int x=0;x<96;x++)
                    pixels[y*96+x]=tex.GetPixelBilinear((x+.5f)/96,(y+.5f)/96);
                atlas.SetPixels(slot%13*96,(12-slot/13)*96,96,96,pixels);
            }else if(skin!="44902")throw new BuildFailedException("Portrait missing "+skin);
            Object.DestroyImmediate(tex);slot++;
        }
        atlas.Apply();
        File.WriteAllBytes("Heroes/gallery.jpg",atlas.EncodeToJPG(89));
        Object.DestroyImmediate(atlas);
    }
    public static void Bundles() {
        var scene=EditorSceneManager.OpenScene(ScenePath);
        var looks=IncludeSkins(scene);
        var plans=looks.Select((item,i)=>new {item,i}).Where(x=>x.item.heroId!=looks[0].heroId)
            .GroupBy(x=>x.item.BundleId).Select(g=>new AssetBundleBuild {
                assetBundleName="hero"+g.Key,
                assetNames=g.Select(x=>AssetDatabase.GetAssetPath(x.item.prefab)).ToArray(),
                addressableNames=g.Select(x=>"p"+x.i).ToArray()
            }).ToArray();
        if(plans.Length!=146)throw new BuildFailedException("Roster changed");
        Directory.CreateDirectory("Heroes");
        WriteGallery(looks);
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
    public static void BuildWithNewSkins(){
        WebClips.OptimizeSkins();
        Build();
    }
    public static void Build() {
        Bundles();
        PlayerSettings.companyName="Legion";
        PlayerSettings.productName="Legion5v5";
        PlayerSettings.WebGL.compressionFormat=WebGLCompressionFormat.Disabled;
        PlayerSettings.WebGL.dataCaching=false;
        // Grow in small, predictable increments rather than reserving 20% of the whole heap.
        PlayerSettings.WebGL.initialMemorySize=176;
        PlayerSettings.WebGL.memoryGrowthMode=WebGLMemoryGrowthMode.Linear;
        PlayerSettings.WebGL.linearMemoryGrowthStep=16;
        PlayerSettings.WebGL.maximumMemorySize=2048;
        PlayerSettings.WebGL.exceptionSupport=WebGLExceptionSupport.ExplicitlyThrownExceptionsOnly;
        PlayerSettings.SetManagedStrippingLevel(BuildTargetGroup.WebGL,ManagedStrippingLevel.Low);
        // Include the bundle checksums in the scene input. An incremental player
        // build may reuse a previous scene without invoking IProcessSceneWithReport.
        var scene=SceneManager.GetActiveScene();
        var looks=Menu(scene).loadouts;
        if(looks.Length!=299)throw new BuildFailedException("Missing runtime loadouts");
        foreach(var look in looks){
            if(look.heroId==looks[0].heroId)continue;
            look.webCrc=crc["hero"+look.BundleId];
            look.prefab=null;
        }
        const string generated="Assets/LegionWebScene";
        if(!AssetDatabase.IsValidFolder(generated))AssetDatabase.CreateFolder("Assets","LegionWebScene");
        const string webScene=generated+"/Legion5v5.unity";
        if(!EditorSceneManager.SaveScene(scene,webScene,true))throw new BuildFailedException(webScene);
        Debug.Log("Streaming hero variants: "+looks.Count(item=>item.heroId!=looks[0].heroId));
        var result=BuildPipeline.BuildPlayer(new BuildPlayerOptions{
            scenes=new[]{webScene},locationPathName="Web",target=BuildTarget.WebGL,options=BuildOptions.None});
        if(result.summary.result!=BuildResult.Succeeded)throw new System.Exception("WebGL build failed");
        Debug.Log("Legion build size "+result.summary.totalSize);
    }

}
