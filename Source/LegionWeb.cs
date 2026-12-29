using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;
public static class LegionWeb {
    public static void Build() {
        PlayerSettings.companyName="Legion";
        PlayerSettings.productName="Legion5v5";
        PlayerSettings.WebGL.compressionFormat=WebGLCompressionFormat.Disabled;
        PlayerSettings.WebGL.dataCaching=false;
        PlayerSettings.WebGL.initialMemorySize=256;
        PlayerSettings.WebGL.maximumMemorySize=2048;
        PlayerSettings.WebGL.exceptionSupport=WebGLExceptionSupport.ExplicitlyThrownExceptionsOnly;
        PlayerSettings.SetManagedStrippingLevel(BuildTargetGroup.WebGL,ManagedStrippingLevel.Low);
        var result=BuildPipeline.BuildPlayer(new BuildPlayerOptions{
            scenes=new[]{"Assets/Game/Scenes/Legion5v5.unity"},locationPathName="Web",target=BuildTarget.WebGL,options=BuildOptions.None});
        if(result.summary.result!=BuildResult.Succeeded)throw new System.Exception("WebGL build failed");
        Debug.Log("Legion build size "+result.summary.totalSize);
    }
}
