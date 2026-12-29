using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.AI;

public sealed class SelectionSmoke : MonoBehaviour
{
    public MapLoadoutSelection selection;
    [Serializable] public class Row {
        public string skinId, weaponId, preview, mapImage;
        public bool passed, attachment, persistence, previewRotation;
        public int bodyVertices, bones, activeVisuals, animatedTransforms, overlapFrames, offNavigationFrames, badVisualFrames;
        public float travelled, bodyProjectedHeight;
    }
    [Serializable] public class Report {
        public bool passed, zoomRestored, diagonalOrientation, groundProjection, invalidSelectionRejected;
        public int cameraAspectChecks, checks; public string error;
        public List<Row> results=new List<Row>();
        public List<string> cameraImages=new List<string>();
    }
    Report report;
    string output, imageFolder;
    bool finished;

    void Start()
    {
        var args=Environment.GetCommandLineArgs();
        bool capture=Array.IndexOf(args,"-selectionUiCapture")>=0;
        if(!capture && Array.IndexOf(args,"-selectionSmoke")<0) { enabled=false; return; }
        int key=Array.IndexOf(args,"-smokeOutput");
        output=key>=0 && key+1<args.Length ? args[key+1] : Path.Combine(Application.persistentDataPath,"selection_smoke.json");
        imageFolder=Path.Combine(Path.GetDirectoryName(output),"selection_renders"); Directory.CreateDirectory(imageFolder);
        report=new Report();
        if(capture) StartCoroutine(CaptureInterface()); else StartCoroutine(Run());
    }

    [Serializable] public class InterfaceResult { public bool captured; public int width,height; public string skinId,weaponId,image; }
    IEnumerator CaptureInterface()
    {
        yield return null; selection.Select(4);
        yield return new WaitForSeconds(.5f);
        yield return new WaitForEndOfFrame();
        var rt=selection.InterfaceCapture;
        RenderTexture.active=rt;
        var image=new Texture2D(rt.width,rt.height,TextureFormat.RGB24,false);
        image.ReadPixels(new Rect(0,0,rt.width,rt.height),0,0); image.Apply(); RenderTexture.active=null;
        var result=new InterfaceResult { captured=image!=null,width=image.width,height=image.height,
            skinId=selection.Selected.skinId,weaponId=selection.Selected.weaponId,image=Path.ChangeExtension(output,".png") };
        File.WriteAllBytes(result.image,image.EncodeToPNG()); Destroy(image);
        File.WriteAllText(output,JsonUtility.ToJson(result,true)); Application.Quit(result.captured ? 0 : 2);
    }

    bool Check(bool value,string message)
    {
        report.checks++;
        if(!value) { report.error=message; Finish(); }
        return value;
    }

    IEnumerator Run()
    {
        yield return null;
        if(!Check(selection.loadouts.Length==8 && selection.PreviewVisual!=null,"Menu initialization failed")) yield break;
        var demo=selection.demo; var rig=selection.rig;
        // The overview keeps the same yaw, and fits the full map at different window proportions.
        rig.SetZoom(11.3f);
        int[,] sizes={{1280,720},{960,720},{1680,720}};
        for(int index=0;index<3;index++) {
            var rt=new RenderTexture(sizes[index,0],sizes[index,1],24); rig.view.targetTexture=rt;
            rig.view.aspect=(float)sizes[index,0]/sizes[index,1]; rig.SetOverview(true);
            foreach(var point in rig.overviewPoints) {
                var projected=rig.view.WorldToViewportPoint(point);
                if(!Check(projected.x>=.02f && projected.x<=.98f && projected.y>=.02f && projected.y<=.98f,"Overview crops map points")) yield break;
            }
            var blue=rig.view.WorldToViewportPoint(demo.landmarks[0]); var red=rig.view.WorldToViewportPoint(demo.landmarks[4]);
            report.diagonalOrientation=blue.x<red.x && blue.y<red.y;
            if(!Check(report.diagonalOrientation,"Base orientation is not lower-left to upper-right")) yield break;
            string path=Path.Combine(imageFolder,"overview_"+sizes[index,0]+"x"+sizes[index,1]+".png");
            Capture(rig.view,path,rt.width,rt.height); report.cameraImages.Add(path); report.cameraAspectChecks++;
            rig.view.targetTexture=null; rt.Release(); Destroy(rt);
        }
        rig.view.ResetAspect(); rig.SetOverview(false);
        report.zoomRestored=Mathf.Abs(rig.view.orthographicSize-11.3f)<.001f;
        if(!Check(report.zoomRestored,"Overview changed the follow zoom")) yield break;
        Vector3 projectedGround; Vector3 desired=demo.spawn+new Vector3(4,0,2);
        report.groundProjection=rig.ProjectGround(rig.view.WorldToScreenPoint(desired),demo.spawn.y,out projectedGround) && Vector3.Distance(projectedGround,desired)<.01f;
        if(!Check(report.groundProjection,"Rotated camera ground picking failed")) yield break;
        rig.SetZoom(12); rig.SetPitch(55); rig.Snap();
        int previousIndex=selection.SelectedIndex;
        report.invalidSelectionRejected=!selection.RestoreJson("{\"heroId\":\"202\",\"skinId\":\"missing\",\"weaponId\":\"missing\",\"zoom\":12,\"pitch\":55}") && selection.SelectedIndex==previousIndex;
        if(!Check(report.invalidSelectionRejected,"Invalid saved loadout was accepted")) yield break;

        for(int index=0;index<selection.loadouts.Length;index++) {
            selection.OpenMenu();
            if(!Check(selection.Select(index),"Loadout selection failed")) yield break;
            yield return null;
            var data=selection.Selected;
            var row=new Row { skinId=data.skinId,weaponId=data.weaponId };
            report.results.Add(row);
            selection.RotatePreview(45); var turned=selection.previewRoot.localRotation;
            yield return new WaitForSeconds(.1f);
            row.previewRotation=Quaternion.Angle(turned,selection.previewRoot.localRotation)<.01f;
            selection.RotatePreview(-45);
            if(!Check(row.previewRotation,"Idle animation undid preview rotation")) yield break;
            string json=selection.SelectionJson(); selection.Select((index+1)%selection.loadouts.Length);
            row.persistence=selection.RestoreJson(json) && selection.SelectedIndex==index;
            if(!Check(row.persistence,"Saved selection did not restore the same IDs")) yield break;
            yield return null;
            if(!Check(selection.previewRoot.Cast<Transform>().Count(t=>t.gameObject.activeInHierarchy)==1,"Duplicate active preview models")) yield break;
            row.preview=Path.Combine(imageFolder,"preview_skin"+data.skinId+"_weapon"+data.weaponId+".png");
            selection.RenderPreview(row.preview);
            if(!Check(selection.EnterMap(),"Selected loadout could not enter map")) yield break;
            yield return null;
            row.activeVisuals=demo.pawn.Cast<Transform>().Count(t=>t.gameObject.activeInHierarchy);
            var body=selection.PlayerVisual.GetComponentInChildren<SkinnedMeshRenderer>();
            row.bodyVertices=body.sharedMesh.vertexCount; row.bones=body.bones.Length;
            var weapons=selection.PlayerVisual.GetComponentsInChildren<Transform>().Where(t=>t.name.StartsWith("SelectedWeapon_")).ToArray();
            row.attachment=weapons.Length==1 && weapons[0].name=="SelectedWeapon_"+data.weaponId && weapons[0].parent.name=="Dummy_WuQi";
            if(!Check(row.activeVisuals==1 && row.attachment && !selection.PreviewVisual.activeInHierarchy,"Selection-to-map mismatch or duplicate attachments")) yield break;
            if(!Check(row.bodyVertices==(data.skinId=="20200" ? 991 : 1202),"Wrong skin mesh entered the map")) yield break;
            if(!Check(selection.PlayerVisual.GetComponentsInChildren<Rigidbody>().All(b=>b.isKinematic && !b.useGravity),"Visual has active gravity")) yield break;
            var transforms=selection.PlayerVisual.GetComponentsInChildren<Transform>();
            var rotations=transforms.Select(t=>t.localRotation).ToArray();
            demo.agent.speed=30; demo.agent.acceleration=100;
            Vector3 last=demo.pawn.position;
            foreach(int target in new[]{1,0}) {
                if(!Check(demo.MoveTo(demo.landmarks[target]),"Selected loadout has no route")) yield break;
                float deadline=Time.realtimeSinceStartup+18;
                while(demo.agent.pathPending || demo.agent.remainingDistance>=.65f || Vector3.Distance(demo.pawn.position,demo.landmarks[target])>=1) {
                    yield return null;
                    row.travelled+=Vector3.Distance(last,demo.pawn.position); last=demo.pawn.position;
                    NavMeshHit hit;
                    if(!NavMesh.SamplePosition(demo.pawn.position,out hit,.5f,NavMesh.AllAreas)) row.offNavigationFrames++;
                    if(Physics.CheckCapsule(demo.pawn.position+Vector3.up*.8f,demo.pawn.position+Vector3.up*1.8f,.35f,~0,QueryTriggerInteraction.Ignore)) row.overlapFrames++;
                    if(selection.PlayerVisual.transform.localPosition.magnitude>.5f) row.badVisualFrames++;
                    int changed=0; for(int j=0;j<transforms.Length;j++) if(Quaternion.Angle(rotations[j],transforms[j].localRotation)>.2f) changed++;
                    row.animatedTransforms=Mathf.Max(row.animatedTransforms,changed);
                    if(!Check(Time.realtimeSinceStartup<deadline,"Movement timed out for "+data.skinId+"/"+data.weaponId)) yield break;
                }
                demo.Stop(); yield return null;
                if(target==1 && (index==0 || index==7)) {
                    rig.Snap(); row.mapImage=Path.Combine(imageFolder,"map_skin"+data.skinId+"_weapon"+data.weaponId+".png");
                    Capture(demo.view,row.mapImage,1280,720);
                }
            }
            rig.Snap();
            float low=float.MaxValue, high=float.MinValue;
            var bounds=body.bounds;
            foreach(float x in new[]{bounds.min.x,bounds.max.x}) foreach(float y in new[]{bounds.min.y,bounds.max.y}) foreach(float z in new[]{bounds.min.z,bounds.max.z}) {
                float screenY=demo.view.WorldToViewportPoint(new Vector3(x,y,z)).y;
                low=Mathf.Min(low,screenY); high=Mathf.Max(high,screenY);
            }
            row.bodyProjectedHeight=(high-low)*720;
            row.passed=row.activeVisuals==1 && row.attachment && row.persistence && row.previewRotation && row.travelled>100 && row.animatedTransforms>5 &&
                row.overlapFrames==0 && row.offNavigationFrames==0 && row.badVisualFrames==0 && row.bodyProjectedHeight>30 &&
                GeometryUtility.TestPlanesAABB(GeometryUtility.CalculateFrustumPlanes(demo.view),body.bounds);
            if(!Check(row.passed,"Loadout failed movement, visibility or assembly checks")) yield break;
            selection.OpenMenu(); yield return null;
        }
        report.passed=report.results.Count==8 && report.results.All(r=>r.passed) && report.cameraAspectChecks==3 &&
            report.zoomRestored && report.groundProjection && report.diagonalOrientation && report.invalidSelectionRejected;
        Finish();
    }

    static void Capture(Camera camera,string path,int width,int height)
    {
        var previousTarget=camera.targetTexture; var previousActive=RenderTexture.active;
        var rt=new RenderTexture(width,height,24); camera.targetTexture=rt; camera.Render(); RenderTexture.active=rt;
        var image=new Texture2D(width,height,TextureFormat.RGB24,false); image.ReadPixels(new Rect(0,0,width,height),0,0); image.Apply();
        File.WriteAllBytes(path,image.EncodeToPNG()); camera.targetTexture=previousTarget; RenderTexture.active=previousActive;
        rt.Release(); Destroy(rt); Destroy(image);
    }

    void Finish()
    {
        if(finished) return; finished=true;
        File.WriteAllText(output,JsonUtility.ToJson(report,true)); Application.Quit(report.passed ? 0 : 2);
    }
}
