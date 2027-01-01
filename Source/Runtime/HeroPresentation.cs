using UnityEngine;

// A shared feathered disc keeps the feet readable without a shadow map.
public sealed partial class HeroActor {
    static Material groundInk;
    static Mesh disc;
    MeshRenderer contact;
    void DressHero(){
#if UNITY_WEBGL
        // Hit timing runs on simulation clocks, independently of skeletal sampling.
        if(!Unit.player && Unit.animationPlayer)
            Unit.animationPlayer.cullingType=AnimationCullingType.BasedOnRenderers;
#endif
        if(!groundInk){
            var shader=Shader.Find("PC Demo/Transparent Effect");
            if(!shader)return;
            groundInk=new Material(shader){renderQueue=2980};
            const int sides=24;
            var points=new Vector3[1+2*sides];var colors=new Color[points.Length];
            var triangles=new int[9*sides];
            colors[0]=new Color(.015f,.026f,.035f,.56f);
            for(int i=0;i<sides;i++){
                float angle=i*2*Mathf.PI/sides;
                var edge=new Vector3(Mathf.Cos(angle),0,Mathf.Sin(angle));
                int a=i+1,b=(i+1)%sides+1,c=a+sides,d=b+sides,k=i*9;
                points[a]=edge*.52f;points[c]=edge;
                colors[a]=new Color(.015f,.026f,.035f,.32f);colors[c]=Color.clear;
                triangles[k]=0;triangles[k+1]=b;triangles[k+2]=a;
                triangles[k+3]=a;triangles[k+4]=b;triangles[k+5]=d;
                triangles[k+6]=a;triangles[k+7]=d;triangles[k+8]=c;
            }
            disc=new Mesh {name="Hero contact",vertices=points,colors=colors,triangles=triangles};
        }
        if(!contact){
            var obj=new GameObject("Hero contact",typeof(MeshFilter),typeof(MeshRenderer));
            obj.transform.SetParent(transform,false);
            obj.transform.localPosition=Vector3.up*.045f;
            obj.GetComponent<MeshFilter>().sharedMesh=disc;
            contact=obj.GetComponent<MeshRenderer>();contact.sharedMaterial=groundInk;
            contact.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
            contact.receiveShadows=false;Unit.DirtyRenderers();
        }
        float radius=Mathf.Clamp(Unit.HitRadius*1.45f,.69f,1.13f);
        contact.transform.localScale=new Vector3(radius,1,radius);
        contact.enabled=true;
        // Adjust only opaque character skins, never mutate a shared bundle material.
        if(!Unit.visual)return;
        var block=new MaterialPropertyBlock();
        foreach(var skin in Unit.visual.GetComponentsInChildren<SkinnedMeshRenderer>(true)){
            var material=skin.sharedMaterial;
            if(!material || material.renderQueue>2500 || !material.HasProperty("_Color"))continue;
            var tint=material.color;
            skin.GetPropertyBlock(block);
            block.SetColor("_Color",new Color(tint.r*1.07f,tint.g*1.055f,tint.b*1.04f,tint.a));
            skin.SetPropertyBlock(block);
        }
    }
}
