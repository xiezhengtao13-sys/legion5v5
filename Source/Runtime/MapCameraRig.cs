using UnityEngine;

public sealed class MapCameraRig : MonoBehaviour
{
    public Camera view;
    public Transform target;
    public Vector3[] overviewPoints;
    public bool controlsEnabled=true;
    internal BattleProgression shop;
    public float yaw=45, pitch=55, followZoom=12;
    public bool Overview { get; private set; }
    Vector3 focus, focusVelocity;
    bool initialized,inspecting;
    Vector3 inspectPoint;
    public bool Inspecting { get { return inspecting; } }
    public void Inspect(Vector3 point) { Overview=false;inspecting=true;inspectPoint=point;Snap(); }

    public void SetZoom(float value) { followZoom=Mathf.Clamp(value,8,24); }
    public void SetPitch(float value) { pitch=Mathf.Clamp(value,45,70); }
    public void ToggleOverview() { SetOverview(!Overview); }
    public void SetOverview(bool value) { Overview=value; inspecting=false;Snap(); }
    public void Snap() { initialized=false; Apply(true); }

    void LateUpdate()
    {
        if(Time.timeScale==0) return;
        if(controlsEnabled && (!shop || !shop.ShopOpen)) {
            if(Input.GetKeyDown(KeyCode.M)) ToggleOverview();
            if(Input.GetKeyDown(KeyCode.Space)) SetOverview(false);
            if(!Overview && Input.mouseScrollDelta.y!=0) SetZoom(followZoom-Input.mouseScrollDelta.y);
        }
        Apply(false);
    }

    public void Apply(bool immediate)
    {
        if(view==null || target==null) return;
        view.orthographic=true;
        if(Overview) {
            var rotation=Quaternion.Euler(90,yaw,0);
            Vector3 center=new Vector3(3,0,0), min=new Vector3(float.MaxValue,float.MaxValue,0), max=-min;
            var inverse=Quaternion.Inverse(rotation);
            foreach(var point in overviewPoints??new Vector3[0]) {
                var local=inverse*(point-center);
                min.x=Mathf.Min(min.x,local.x); min.y=Mathf.Min(min.y,local.y);
                max.x=Mathf.Max(max.x,local.x); max.y=Mathf.Max(max.y,local.y);
            }
            if(overviewPoints==null || overviewPoints.Length==0) { min=new Vector3(-100,-100,0); max=-min; }
            center+=rotation*new Vector3((min.x+max.x)*.5f,(min.y+max.y)*.5f,0);
            view.transform.SetPositionAndRotation(center-rotation*Vector3.forward*220,rotation);
            view.orthographicSize=Mathf.Max((max.y-min.y)*.5f,(max.x-min.x)*.5f/Mathf.Max(.1f,view.aspect))*1.06f;
        } else {
            var rotation=Quaternion.Euler(pitch,yaw,0);
            var desired=inspecting ? inspectPoint : target.position+Quaternion.Euler(0,yaw,0)*Vector3.forward*1.5f;
            if(immediate || !initialized) { focus=desired; focusVelocity=Vector3.zero; initialized=true; }
            else focus=Vector3.SmoothDamp(focus,desired,ref focusVelocity,.12f);
            view.transform.SetPositionAndRotation(focus-rotation*Vector3.forward*45,rotation);
            view.orthographicSize=followZoom;
        }
    }

    public bool ProjectGround(Vector2 screenPoint,float groundY,out Vector3 point)
    {
        var ray=view.ScreenPointToRay(screenPoint); float distance;
        if(new Plane(Vector3.up,new Vector3(0,groundY,0)).Raycast(ray,out distance)) {
            point=ray.GetPoint(distance); return true;
        }
        point=Vector3.zero; return false;
    }
}
