using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.AI;

// New demo movement implementation. Extracted game scripts are not used.
public sealed class MapWalkDemo : MonoBehaviour
{
    public NavMeshData navigation;
    public Transform pawn;
    public NavMeshAgent agent;
    public Animation animationPlayer;
    public Camera view;
    public MapCameraRig cameraRig;
    public bool controlsEnabled=true;
    public bool externalControl;
    public Vector3 spawn;
    public Vector3[] landmarks;
    public string[] landmarkNames;
    public int[] smokeRoute={2,4,0,1,4,0,3,4,5,6,0};
    NavMeshDataInstance navigationInstance;
    string status="Right-click to move", currentAnimation;
    bool smoke;
    int smokeIndex;
    float smokeStarted, travelled;
    Vector3 lastPosition;
    Transform[] bones;
    Quaternion[] initialRotations;
    SmokeResult smokeResult;
    string smokeOutput;
    bool checkingStop;
    float stoppedAt;
    Vector3 stoppedPosition;
    bool stoppedOnce, finalStop;

    [Serializable] public class SmokeResult {
        public bool passed, outsideClickRejected, stopPassed;
        public int reachedLandmarks, overlapFrames, offNavMeshFrames, animatedTransforms;
        public float travelled, elapsed;
        public int stopChecks;
        public float stopDrift, stoppedSpeed;
        public int badVisualFrames;
        public float maxVisualRootOffset;
        public bool bodyInCamera;
        public Vector3 bodyBoundsCenter, bodyBoundsSize;
        public string error, screenshot;
        public List<string> reached=new List<string>();
    }

    void OnEnable() { if(navigation!=null) navigationInstance=NavMesh.AddNavMeshData(navigation); }
    void OnDisable() { if(navigationInstance.valid) navigationInstance.Remove(); }

    void Start()
    {
        agent.enabled=true;
        if(!agent.Warp(spawn)) { status="Spawn is outside the walkable area"; return; }
        lastPosition=pawn.position;
        Play("stand");
        string[] args=Environment.GetCommandLineArgs();
        smoke=Array.IndexOf(args,"-mapSmoke")>=0;
        if(smoke) {
            int key=Array.IndexOf(args,"-smokeOutput");
            smokeOutput=key>=0 && key+1<args.Length ? args[key+1] : Path.Combine(Application.persistentDataPath,"map_smoke.json");
            smokeResult=new SmokeResult(); smokeStarted=Time.realtimeSinceStartup;
            bones=pawn.GetComponentsInChildren<Transform>();
            initialRotations=Array.ConvertAll(bones,t=>t.localRotation);
            agent.speed=40; agent.acceleration=180;
            smokeResult.outsideClickRejected=!MoveTo(new Vector3(300,0,300));
            if(!MoveTo(landmarks[smokeRoute[0]])) FinishSmoke("First landmark is unreachable");
        }
    }

    public bool MoveTo(Vector3 requested)
    {
        NavMeshHit hit;
        if(!agent.isOnNavMesh || !NavMesh.SamplePosition(requested,out hit,2,NavMesh.AllAreas)) {
            status="That position is outside the walkable area"; return false;
        }
        var path=new NavMeshPath();
        if(!NavMesh.CalculatePath(pawn.position,hit.position,NavMesh.AllAreas,path) || path.status!=NavMeshPathStatus.PathComplete) {
            status="No complete route to that position"; return false;
        }
        agent.isStopped=false;
        if(!agent.SetPath(path)) return false;
        status="Moving"; return true;
    }

    public void Stop()
    {
        if(!agent.enabled || !agent.isOnNavMesh) return;
        agent.ResetPath(); agent.isStopped=true; agent.velocity=Vector3.zero; status="Stopped";
    }

    public void BindVisual(GameObject visual)
    {
        animationPlayer=visual.GetComponent<Animation>(); currentAnimation=null; Play("stand");
    }

    void Update()
    {
        if(!agent.enabled || !agent.isOnNavMesh) return;
        if(externalControl && !smoke) return;
        if(!controlsEnabled && !smoke) return;
        Play(agent.velocity.sqrMagnitude>.03f ? "run" : "stand");
        if(smoke) { TickSmoke(); return; }
        if(!controlsEnabled) return;
        if(Input.GetMouseButtonDown(1)) {
            Vector3 point;
            if(cameraRig!=null && cameraRig.ProjectGround(Input.mousePosition,spawn.y,out point)) MoveTo(point);
            else if(cameraRig==null) {
                var ray=view.ScreenPointToRay(Input.mousePosition); float distance;
                if(new Plane(Vector3.up,new Vector3(0,spawn.y,0)).Raycast(ray,out distance)) MoveTo(ray.GetPoint(distance));
            }
        }
        if(Input.GetKeyDown(KeyCode.S)) Stop();
        if(Input.GetKeyDown(KeyCode.R)) { Stop(); agent.Warp(spawn); status="Returned to spawn"; }
        if(Input.GetKeyDown(KeyCode.Escape)) Application.Quit();
    }

    void LateUpdate()
    {
        if(cameraRig==null) {
            view.transform.position=pawn.position+new Vector3(0,32,-24);
            view.transform.rotation=Quaternion.Euler(53.13f,0,0);
        }
    }

    void Play(string name)
    {
        if(animationPlayer==null || currentAnimation==name || animationPlayer[name]==null) return;
        animationPlayer[name].wrapMode=WrapMode.Loop;
        animationPlayer.CrossFade(name,.12f); currentAnimation=name;
    }

    void OnGUI()
    {
        if(smoke || !controlsEnabled || externalControl) return;
        GUILayout.BeginArea(new Rect(14,14,340,185),GUI.skin.box);
        GUILayout.Label("5v5 Map Walk Demo | Hero 202");
        GUILayout.Label("Right-click: move   S: stop   R: respawn");
        GUILayout.Label("Wheel: zoom   F: overview   Esc: exit");
        GUILayout.Label(status);
        GUILayout.BeginHorizontal();
        for(int i=0;i<3 && i<landmarks.Length;i++) if(GUILayout.Button(landmarkNames[i])) MoveTo(landmarks[i]);
        GUILayout.EndHorizontal(); GUILayout.BeginHorizontal();
        for(int i=3;i<5 && i<landmarks.Length;i++) if(GUILayout.Button(landmarkNames[i])) MoveTo(landmarks[i]);
        if(GUILayout.Button("Stop")) Stop();
        GUILayout.EndHorizontal(); GUILayout.EndArea();
    }

    void TickSmoke()
    {
        float elapsed=Time.realtimeSinceStartup-smokeStarted;
        if(checkingStop) {
            if(Time.realtimeSinceStartup-stoppedAt>.4f) {
                float drift=Vector3.Distance(stoppedPosition,pawn.position), speed=agent.velocity.magnitude;
                smokeResult.stopDrift=Mathf.Max(smokeResult.stopDrift,drift);
                smokeResult.stoppedSpeed=Mathf.Max(smokeResult.stoppedSpeed,speed);
                bool passed=agent.isStopped && !agent.hasPath && drift<.05f && speed<.1f;
                smokeResult.stopPassed=smokeResult.stopChecks==0 ? passed : smokeResult.stopPassed && passed;
                smokeResult.stopChecks++;
                if(!passed) FinishSmoke("Stop command did not halt the pawn");
                else if(finalStop) FinishSmoke(null);
                else { checkingStop=false; MoveTo(landmarks[smokeRoute[smokeIndex]]); }
            }
            return;
        }
        travelled+=Vector3.Distance(pawn.position,lastPosition); lastPosition=pawn.position;
        float visualOffset=animationPlayer.transform.localPosition.magnitude;
        smokeResult.maxVisualRootOffset=Mathf.Max(smokeResult.maxVisualRootOffset,visualOffset);
        if(visualOffset>.5f) smokeResult.badVisualFrames++;
        NavMeshHit hit;
        if(!NavMesh.SamplePosition(pawn.position,out hit,.5f,NavMesh.AllAreas)) smokeResult.offNavMeshFrames++;
        if(Physics.CheckCapsule(pawn.position+Vector3.up*.8f,pawn.position+Vector3.up*1.8f,.35f,
                               ~0,QueryTriggerInteraction.Ignore)) smokeResult.overlapFrames++;
        int changed=0;
        for(int i=1;i<bones.Length;i++) if(Quaternion.Angle(initialRotations[i],bones[i].localRotation)>.2f) changed++;
        smokeResult.animatedTransforms=Mathf.Max(smokeResult.animatedTransforms,changed);
        if(!stoppedOnce && travelled>20) {
            stoppedOnce=true; Stop(); checkingStop=true; stoppedAt=Time.realtimeSinceStartup; stoppedPosition=pawn.position;
            return;
        }
        int target=smokeRoute[smokeIndex];
        if(elapsed>110) { FinishSmoke("Movement timed out at "+landmarkNames[target]); return; }
        if(!agent.pathPending && agent.remainingDistance<.65f && Vector3.Distance(pawn.position,landmarks[target])<1) {
            smokeResult.reached.Add(landmarkNames[target]); smokeResult.reachedLandmarks++;
            smokeIndex++;
            if(smokeIndex==smokeRoute.Length) {
                Stop(); checkingStop=true; finalStop=true; stoppedAt=Time.realtimeSinceStartup; stoppedPosition=pawn.position;
            } else if(!MoveTo(landmarks[smokeRoute[smokeIndex]])) FinishSmoke("Landmark is unreachable: "+landmarkNames[smokeRoute[smokeIndex]]);
        }
    }

    void FinishSmoke(string error)
    {
        smoke=false; enabled=false;
        smokeResult.error=error;
        smokeResult.travelled=travelled; smokeResult.elapsed=Time.realtimeSinceStartup-smokeStarted;
        var body=pawn.GetComponentInChildren<SkinnedMeshRenderer>();
        if(body!=null) {
            smokeResult.bodyBoundsCenter=body.bounds.center; smokeResult.bodyBoundsSize=body.bounds.size;
            smokeResult.bodyInCamera=body.enabled && body.gameObject.activeInHierarchy &&
                GeometryUtility.TestPlanesAABB(GeometryUtility.CalculateFrustumPlanes(view),body.bounds) &&
                Vector3.Distance(body.bounds.center,pawn.position)<4;
        }
        smokeResult.passed=error==null && smokeResult.reachedLandmarks==smokeRoute.Length &&
            smokeResult.overlapFrames==0 && smokeResult.offNavMeshFrames==0 && smokeResult.animatedTransforms>5 &&
            smokeResult.outsideClickRejected && smokeResult.stopPassed && smokeResult.stopChecks==2 && travelled>100 &&
            smokeResult.badVisualFrames==0 && smokeResult.bodyInCamera;
        // Capture the same scene and follow camera used by the player.
        if(cameraRig!=null) cameraRig.Snap(); else view.transform.position=pawn.position+new Vector3(0,32,-24);
        var rt=new RenderTexture(1280,720,24); view.targetTexture=rt; view.Render();
        var before=RenderTexture.active; RenderTexture.active=rt;
        var texture=new Texture2D(1280,720,TextureFormat.RGB24,false);
        texture.ReadPixels(new Rect(0,0,1280,720),0,0); texture.Apply();
        smokeResult.screenshot=Path.ChangeExtension(smokeOutput,".png");
        File.WriteAllBytes(smokeResult.screenshot,texture.EncodeToPNG());
        view.targetTexture=null; RenderTexture.active=before; Destroy(rt); Destroy(texture);
        File.WriteAllText(smokeOutput,JsonUtility.ToJson(smokeResult,true));
        Application.Quit(smokeResult.passed ? 0 : 2);
    }
}
