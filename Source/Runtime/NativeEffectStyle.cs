using System;
using UnityEngine;

// Replays exported visual parameters and their animation curves using new local code.
[ExecuteAlways] public sealed class NativeEffectStyle : MonoBehaviour
{
    [Serializable] public class Input {
        public string path;public bool hasColor,hasMcolor,hasBrightness,hasUv,hasMask;
        public Color color=Color.white,mcolor=Color.white;
        public float brightness=1,uoffset,voffset,uscale=1,vscale=1,uvrotate,uspeed,vspeed;
        public float maskuoffset,maskvoffset,maskuscale=1,maskvscale=1,maskuvrotate;
    }
    public bool hasColor,hasMcolor,hasBrightness,hasUv,hasMask;
    public bool ignoreVertexColor;
    public Color color=Color.white,mcolor=Color.white;
    public float brightness=1,uoffset,voffset,uscale=1,vscale=1,uvrotate,uspeed,vspeed;
    public float maskuoffset,maskvoffset,maskuscale=1,maskvscale=1,maskuvrotate;
    MaterialPropertyBlock block;Renderer target;float started;
    public void Configure(Input r) {
        hasColor=r.hasColor;hasMcolor=r.hasMcolor;hasBrightness=r.hasBrightness;hasUv=r.hasUv;hasMask=r.hasMask;
        color=r.color;mcolor=r.mcolor;brightness=r.brightness;uoffset=r.uoffset;voffset=r.voffset;uscale=r.uscale;vscale=r.vscale;uvrotate=r.uvrotate;uspeed=r.uspeed;vspeed=r.vspeed;
        maskuoffset=r.maskuoffset;maskvoffset=r.maskvoffset;maskuscale=r.maskuscale;maskvscale=r.maskvscale;maskuvrotate=r.maskuvrotate;
    }
    void OnEnable() { target=GetComponent<Renderer>();block=new MaterialPropertyBlock();started=Time.time;Apply(); }
    void LateUpdate() { Apply(); }
    public void Apply() {
        if(target==null) return;target.GetPropertyBlock(block);
        block.SetFloat("_UseVertexColor",ignoreVertexColor ? 0 : 1);
        if(hasColor || hasMcolor) block.SetColor("_Color",(hasColor ? color : Color.white)*(hasMcolor ? mcolor : Color.white));
        if(hasBrightness) block.SetFloat("_Brightness",brightness);
        if(hasUv) { block.SetVector("_UVParam",new Vector4(uoffset+uspeed*(Time.time-started),voffset+vspeed*(Time.time-started),uscale,vscale));block.SetFloat("_Rotate",uvrotate); }
        if(hasMask) { block.SetVector("_MaskUVParam",new Vector4(maskuoffset,maskvoffset,maskuscale,maskvscale));block.SetFloat("_MaskRotate",maskuvrotate); }
        target.SetPropertyBlock(block);
    }
}
