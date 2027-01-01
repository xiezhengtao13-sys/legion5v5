using System;
using System.IO;
using System.Linq;
using UnityEngine;

public sealed class MapLoadoutSelection : MonoBehaviour
{
    [Serializable] public class Loadout {
        public string heroId, skinId, weaponId;
        public string heroName;
        public GameObject prefab;
#if UNITY_WEBGL
        public uint webCrc;
        public string skinBundle;
        public string BundleId=>string.IsNullOrEmpty(skinBundle) ? heroId : skinBundle;
#if UNITY_EDITOR
        public Loadout WithSkin(string id,GameObject model) {
            var copy=(Loadout)MemberwiseClone();
            copy.skinId=id;copy.prefab=model;copy.skinBundle=id;
            return copy;
        }
#endif
#endif
        public float previewYaw;
        public float health,damage,range,projectileSpeed,respawn;
        public DemoEffects.Spec projectile,muzzle,muzzle2,impact,cast;
        public float mana,manaRegen,ap,armor,magicResist;
        public HeroSkills.Definition[] skills;
    }
    [Serializable] public class SavedSelection {
        public string heroId, skinId, weaponId;
        public float zoom=12, pitch=55;
    }
    public Loadout[] loadouts;
    public MapWalkDemo demo;
    public MapCameraRig rig;
    public Camera previewCamera;
    public Transform previewRoot;
    public int previewLayer=27;
    public CombatDemo combat;
    public string heroLabel="潘多拉 · 202";
    public bool MenuOpen { get; private set; }
    internal bool BetweenRounds {get; private set;}
    internal void Transition(bool active){
        MenuOpen=BetweenRounds=active;
#if UNITY_WEBGL && !UNITY_EDITOR
        preparing=waiting=active;
#endif
    }
    public int SelectedIndex { get; private set; }
    public GameObject PreviewVisual { get; private set; }
    public GameObject PlayerVisual { get; private set; }
    public Loadout Selected { get { return loadouts[SelectedIndex]; } }
    public string LastError { get; private set; }
    RenderTexture previewTexture;
    Font font;
    bool chinese;
    float previewYaw;
    bool automated;
    bool hideGui;
    public RenderTexture InterfaceCapture { get; private set; }
    string SavePath { get { return Path.Combine(Path.GetDirectoryName(Application.dataPath),"selection.json"); } }

    void Start()
    {
        var args=Environment.GetCommandLineArgs();
        hideGui=Array.IndexOf(args,"-selectionSmoke")>=0 || Array.IndexOf(args,"-combatSmoke")>=0 || Array.IndexOf(args,"-structuresSmoke")>=0 || Array.IndexOf(args,"-expansionSmoke")>=0 || Array.IndexOf(args,"-skillsSmoke")>=0 || Array.IndexOf(args,"-frameworkSmoke")>=0 || Array.IndexOf(args,"-polishSmoke")>=0 || Array.IndexOf(args,"-heroesSmoke")>=0 || Array.IndexOf(args,"-progressionSmoke")>=0;
        automated=hideGui || Array.IndexOf(args,"-selectionUiCapture")>=0 || Array.IndexOf(args,"-combatUiCapture")>=0 || Array.IndexOf(args,"-structuresUiCapture")>=0 || Array.IndexOf(args,"-expansionUiCapture")>=0 || Array.IndexOf(args,"-skillsUiCapture")>=0 || Array.IndexOf(args,"-frameworkUiCapture")>=0 || Array.IndexOf(args,"-polishUiCapture")>=0 || Array.IndexOf(args,"-heroesUiCapture")>=0 || Array.IndexOf(args,"-progressionUiCapture")>=0;
        hideGui|=args.Contains("-legionSight") || args.Contains("-legionFive") || args.Contains("-legionPool") || args.Contains("-legionSmoke") || args.Contains("-legionMatch") || args.Contains("-mechanicsSmoke") || args.Contains("-waveSmoke") || args.Contains("-rosterSmoke");
        automated|=args.Contains("-legionUiCapture") || args.Contains("-mechanicsUiCapture") || args.Contains("-rosterUiCapture") || hideGui || args.Contains("-waveUiCapture");
        if(automated && !hideGui) InterfaceCapture=new RenderTexture(Screen.width,Screen.height,24);
        previewTexture=new RenderTexture(384,448,24); previewCamera.targetTexture=previewTexture;
        previewCamera.enabled=false;
        font=Font.CreateDynamicFontFromOSFont("Microsoft YaHei",20);
        font.RequestCharactersInTexture("选择英雄皮肤武器开始返回地图预览镜头缩放",20);
        chinese=font.HasCharacter('选');
        if(!automated && File.Exists(SavePath)) {
            try { RestoreJson(File.ReadAllText(SavePath)); } catch(Exception e) { LastError=e.Message; }
        }
        Select(SelectedIndex); OpenMenu();
    }

    float nextPreview;
    Loadout[] menuHeroes;
    void Update()
    {
#if UNITY_WEBGL && !UNITY_EDITOR
        if(checking || preparing)return;
#endif
        if(MenuOpen && Time.unscaledTime>=nextPreview) {
            previewCamera.Render();
#if UNITY_WEBGL
            nextPreview=Time.unscaledTime+(WebPilot.Economy ? .062f : .04f);
#else
            nextPreview=Time.unscaledTime+.04f;
#endif
        }
        // Tab is a held scoreboard. Leaving a running match requires confirmation.
        if(!automated && MenuOpen && Input.GetKeyDown(KeyCode.Escape)) Application.Quit();
    }

#if UNITY_WEBGL && !UNITY_EDITOR
    readonly System.Collections.Generic.Dictionary<string,AssetBundle> loaded=new System.Collections.Generic.Dictionary<string,AssetBundle>();
    bool waiting,checking,preparing;
    internal int prepareMs,prepareWorst;
    internal string prepareStage;
    // Include the cost of rendering each batch. No round logic or match clocks
    // advance until all ten heroes, buildings and team vision are ready.
    System.Collections.IEnumerator PrepareMatch(){
        waiting=preparing=true;loading="准备战场";failure="";
        prepareWorst=0;prepareStage="";
        yield return null;
        float start=Time.realtimeSinceStartup,scale=Time.timeScale;
        Time.timeScale=0;
        bool complete=false;
        try {
            using(var steps=combat.PrepareArena().GetEnumerator()){
                while(true){
                    bool more;
                    try { more=steps.MoveNext(); }
                    catch(Exception ex){Debug.LogException(ex);failure="战场初始化失败，请重试";break;}
                    if(!more){complete=true;break;}
                    loading=steps.Current;
                    yield return null;
                    int ms=Mathf.RoundToInt(Time.unscaledDeltaTime*1000);
                    if(ms>prepareWorst){prepareWorst=ms;prepareStage=loading;}
                }
            }
        } finally {
            Time.timeScale=scale;
            waiting=preparing=false;
            prepareMs=Mathf.RoundToInt((Time.realtimeSinceStartup-start)*1000);
        }
        if(complete)FinishEntry();else OpenMenu();
    }
    public bool Loading=>waiting || checking;
    public int Reviewed {get;private set;}
    public int ReviewErrors {get;private set;}
    public string LoadingText=>checking ? "正在装载 "+Reviewed+" / "+loadouts.Length : waiting ? loading : failure;
    public void ReviewAll(){
        if(MenuOpen && !Loading)StartCoroutine(Review());
    }
    // Exercise the same network path and model instantiation as a real selection.
    // Keep one hero group resident and release it before fetching the next one.
    System.Collections.IEnumerator Review(){
        int original=SelectedIndex;
        checking=true;failure="";Reviewed=ReviewErrors=0;
        for(int i=0;i<loadouts.Length;i++){
            var look=loadouts[i];
            if(!look.prefab)yield return FetchHero(i);
            bool valid=look.prefab && look.prefab.GetComponent<Animation>() is Animation anim &&
                anim.GetClip("stand") && anim.GetClip("run") && anim.GetClip("death") &&
                anim.GetClip("skill_q") && anim.GetClip("skill_w") && anim.GetClip("skill_e");
            if(valid && Select(i)){
                yield return null;
                valid=PreviewVisual && PreviewVisual.GetComponentsInChildren<SkinnedMeshRenderer>(true)
                    .Any(x=>x.enabled && x.sharedMesh && x.sharedMesh.vertexCount>0 && x.sharedMaterial);
                TrimHeroes();
            }else valid=false;
            if(!valid){ReviewErrors++;Debug.LogWarning("Model check failed "+look.heroId+"/"+look.skinId+"/"+look.weaponId);}
            Reviewed++;
            if(!valid || i%12==0)yield return null;
        }
        if(!loadouts[original].prefab)yield return FetchHero(original);
        Select(loadouts[original].prefab ? original : 0);
        yield return null;
        TrimHeroes();failure="";checking=false;
    }
    string loading="",failure="";
    int done;
    void TrimHeroes() {
        foreach(string id in loaded.Keys.Where(id=>id!=Selected.BundleId).ToArray()) {
            foreach(var item in loadouts)if(item.BundleId==id)item.prefab=null;
            loaded[id].Unload(true);
            loaded.Remove(id);
        }
    }
    System.Collections.IEnumerator ReleaseAfterRound() {
        // Wait for Destroy(arena) and all actor shutdown callbacks to finish.
        yield return null;
        while(waiting && MenuOpen)yield return null;
        if(MenuOpen && !checking)TrimHeroes();
    }
    System.Collections.IEnumerator FetchHero(int index) {
        var item=loadouts[index];
        string id=item.BundleId;
        if(!loaded.TryGetValue(id,out var bundle)) {
            var path=new Uri(new Uri(Application.absoluteURL),"Heroes/hero"+id+"-"+item.webCrc+".bin").AbsoluteUri;
            for(int attempt=0;attempt<2 && !bundle;attempt++) {
                using(var req=UnityEngine.Networking.UnityWebRequestAssetBundle.GetAssetBundle(
                    attempt==0 ? path : path+"?retry=1",item.webCrc)) {
                    req.timeout=25;
                    yield return req.SendWebRequest();
                    if(req.result==UnityEngine.Networking.UnityWebRequest.Result.Success)
                        bundle=UnityEngine.Networking.DownloadHandlerAssetBundle.GetContent(req);
                }
            }
            if(bundle)loaded.Add(id,bundle);
        }
        if(bundle) {
            var asset=bundle.LoadAssetAsync<GameObject>("p"+index);
            yield return asset;
            item.prefab=asset.asset as GameObject;
        }
        if(!item.prefab)failure=item.heroName+" 加载失败，请重试";
        done++;
    }
    System.Collections.IEnumerator LoadHeroes(int index) {
        waiting=true;done=0;failure="";
        bool launch=index<0;
        var queue=launch ? combat.Legion.Roster(Selected.heroId).Where(item=>!item.prefab)
            .Select(item=>Array.IndexOf(loadouts,item)).ToArray() : new[]{index};
        // Limit simultaneous downloads and decompression on mobile devices.
        int sent=0;
        while(done<queue.Length) {
            loading=(launch ? "正在准备阵容" : "正在加载 "+loadouts[index].heroName)+"   "+done+" / "+queue.Length;
            while(sent<queue.Length && sent-done<(WebPilot.Economy ? 2 : 3) && failure=="")StartCoroutine(FetchHero(queue[sent++]));
            if(failure!="" && done==sent)break;
            yield return null;
        }
        waiting=false;
        if(failure!=""){
            // A saved remote skin can fail on first login. Always restore a usable preview.
            if(!PreviewVisual){var reason=failure;Select(0);failure=reason;}
            TrimHeroes();yield break;
        }
        if(launch)EnterMap();
        else Select(index);
    }
#endif

    public bool Select(int index)
    {
        if(index<0 || index>=loadouts.Length)return false;
#if UNITY_WEBGL && !UNITY_EDITOR
        if(waiting)return false;
        if(!loadouts[index].prefab){StartCoroutine(LoadHeroes(index));return true;}
        failure="";
        if(!checking && Selected.BundleId!=loadouts[index].BundleId)StartCoroutine(ReleaseAfterRound());
#endif
        if(loadouts[index].prefab==null)return false;
        SelectedIndex=index; previewYaw=Selected.previewYaw;
        if(previewTexture==null) return true;
        Retire(PreviewVisual);
        PreviewVisual=Instantiate(Selected.prefab,previewRoot,false);
        PreviewVisual.name="Preview_"+Selected.skinId+"_"+Selected.weaponId;
        SetLayer(PreviewVisual,previewLayer);
        var animation=PreviewVisual.GetComponent<Animation>();
        animation["stand"].wrapMode=WrapMode.Loop; animation.Play("stand");
        animation.GetClip("stand").SampleAnimation(PreviewVisual,0);
        // The animation owns the model root. Rotate its parent so idle curves cannot undo a user's turn.
        previewRoot.localRotation=Quaternion.Euler(0,previewYaw,0);
        foreach(var renderer in PreviewVisual.GetComponentsInChildren<Renderer>()) renderer.lightProbeUsage=UnityEngine.Rendering.LightProbeUsage.Off;
        FramePreview(); return true;
    }

    public void OpenMenu()
    {
        if(combat!=null) combat.EndRound();
        demo.Stop(); demo.controlsEnabled=false; rig.controlsEnabled=false;
        MenuOpen=true;
#if UNITY_WEBGL && !UNITY_EDITOR
        StartCoroutine(ReleaseAfterRound());
#endif
        if(PlayerVisual!=null) PlayerVisual.SetActive(false);
        if(PreviewVisual!=null) PreviewVisual.SetActive(true);
        if(previewTexture && !previewTexture.IsCreated())previewTexture.Create();
    }

    public bool EnterMap()
    {
#if UNITY_WEBGL && !UNITY_EDITOR
        if(Loading)return false;
        if(combat && combat.Legion!=null && combat.Legion.Roster(Selected.heroId).Any(l=>!l.prefab)){
            StartCoroutine(LoadHeroes(-1));return false;
        }
#endif
        if(Selected.prefab==null) return false;
        demo.Stop();
        foreach(Transform child in demo.pawn) Retire(child.gameObject);
        PlayerVisual=Instantiate(Selected.prefab,demo.pawn,false);
        PlayerVisual.name="SelectedVisual_"+Selected.skinId+"_"+Selected.weaponId;
        PlayerVisual.transform.localPosition=Vector3.zero; PlayerVisual.transform.localRotation=Quaternion.identity;
        SetLayer(PlayerVisual,0); demo.BindVisual(PlayerVisual);
        if(!demo.agent.Warp(demo.spawn)) { LastError="Spawn is not on navigation"; return false; }
#if UNITY_WEBGL && !UNITY_EDITOR
        if(combat && !automated){StartCoroutine(PrepareMatch());return false;}
#endif
        FinishEntry();
        if(combat!=null)combat.BeginRound();
        return true;
    }
    void FinishEntry(){
        demo.controlsEnabled=true; rig.controlsEnabled=!automated;
        rig.SetOverview(false); MenuOpen=false;
        if(PreviewVisual!=null) PreviewVisual.SetActive(false);
        if(previewTexture && previewTexture.IsCreated())previewTexture.Release();

        if(!automated) {
            try { File.WriteAllText(SavePath,SelectionJson()); LastError=null; }
            catch(Exception e) { LastError=e.Message; }
        }
    }

    public string SelectionJson()
    {
        return JsonUtility.ToJson(new SavedSelection { heroId=Selected.heroId, skinId=Selected.skinId,
            weaponId=Selected.weaponId, zoom=rig.followZoom, pitch=rig.pitch },true);
    }

    public bool RestoreJson(string text)
    {
        SavedSelection value;
        try { value=JsonUtility.FromJson<SavedSelection>(text); } catch { return false; }
        if(value==null || float.IsNaN(value.zoom) || float.IsInfinity(value.zoom) ||
           float.IsNaN(value.pitch) || float.IsInfinity(value.pitch)) return false;
        int index=Array.FindIndex(loadouts,r=>r.heroId==value.heroId && r.skinId==value.skinId && r.weaponId==value.weaponId);
        if(index<0) return false;
        rig.SetZoom(value.zoom); rig.SetPitch(value.pitch); return Select(index);
    }

    public void RotatePreview(float amount)
    {
        previewYaw+=amount; previewRoot.localRotation=Quaternion.Euler(0,previewYaw,0); FramePreview();
    }

    public void RenderPreview(string path)
    {
        previewCamera.Render(); var before=RenderTexture.active; RenderTexture.active=previewTexture;
        var image=new Texture2D(previewTexture.width,previewTexture.height,TextureFormat.RGB24,false);
        image.ReadPixels(new Rect(0,0,image.width,image.height),0,0); image.Apply();
        File.WriteAllBytes(path,image.EncodeToPNG()); RenderTexture.active=before; Destroy(image);
    }

    void FramePreview()
    {
        bool found=false; Bounds bounds=new Bounds();
        foreach(var renderer in PreviewVisual.GetComponentsInChildren<Renderer>()) {
            if(renderer is ParticleSystemRenderer || !renderer.enabled) continue;
            if(!found) { bounds=renderer.bounds; found=true; } else bounds.Encapsulate(renderer.bounds);
        }
        previewCamera.orthographic=true;
        previewCamera.orthographicSize=Mathf.Max(bounds.extents.y,bounds.extents.x/previewCamera.aspect)*1.22f;
        previewCamera.transform.position=bounds.center+new Vector3(0,.5f,8);
        previewCamera.transform.LookAt(bounds.center);
    }

    static void Retire(GameObject value) { if(value!=null) { value.SetActive(false); Destroy(value); } }
    static void SetLayer(GameObject root,int layer) { foreach(var t in root.GetComponentsInChildren<Transform>(true)) t.gameObject.layer=layer; }
    string L(string zh,string en) { return chinese ? zh : en; }

    void OnGUI()
    {
        if(previewTexture==null || hideGui) return;
        if(BetweenRounds){
            GUI.Box(new Rect(Screen.width/2-110,Screen.height/2-20,220,40),"正在部署下一局");
            return;
        }
        // Fixed-position IMGUI. Layout does not need a second HUD/recipe pass.
        if(Event.current.type==EventType.Layout && !MenuOpen && combat && combat.Compact)return;
        if(InterfaceCapture!=null && Event.current.type==EventType.Repaint) {
            var target=demo.view.targetTexture; demo.view.targetTexture=InterfaceCapture;
            demo.view.Render(); demo.view.targetTexture=target;
            RenderTexture.active=InterfaceCapture;
        }
        var matrix=GUI.matrix; var previousFont=GUI.skin.font;
        float scale=Mathf.Min(Screen.width/1280f,Screen.height/720f);
        GUI.matrix=Matrix4x4.TRS(new Vector3((Screen.width-1280*scale)*.5f,(Screen.height-720*scale)*.5f,0),Quaternion.identity,Vector3.one*scale);
        GUI.skin.font=font;
        if(!MenuOpen && combat && combat.Map!=null) {
            combat.DrawHud();GUI.skin.font=previousFont;GUI.matrix=matrix;return;
        }
        var title=new GUIStyle(GUI.skin.label) { fontSize=24 };
        var label=new GUIStyle(GUI.skin.label) { fontSize=18, wordWrap=true };
        var button=new GUIStyle(GUI.skin.button) { fontSize=17 };
        if(MenuOpen) {
#if UNITY_WEBGL && !UNITY_EDITOR
            bool interact=GUI.enabled;
            GUI.enabled=interact && !Loading;
#endif
            if(combat && combat.Legion!=null && !combat.Legion.developer){
                if(Event.current.type!=EventType.Layout)
                    combat.Legion.Draft(this,previewTexture,menuHeroes ??= loadouts.GroupBy(row=>row.heroId).Select(group=>group.First()).ToArray());
            }else{
            GUI.Box(new Rect(150,40,980,640),"");
            GUI.Label(new Rect(185,65,860,45),L("选择英雄 · 皮肤 · 武器","Choose hero / skin / weapon"),title);
            if(combat && combat.Legion!=null) combat.Legion.Menu(button);
            var first=Selected.skills?.FirstOrDefault();
            bool expanded=first!=null && first.restored;
            GUI.DrawTexture(new Rect(185,120,390,expanded ? 355 : 450),previewTexture,ScaleMode.ScaleToFit,false);
            if(expanded) {
                GUI.DrawTexture(new Rect(185,486,42,42),first.passiveIcon);
                var small=new GUIStyle(label){fontSize=15};
                GUI.Label(new Rect(238,482,337,101),Selected.heroName+"  ·  被动  "+first.passiveName+"\n"+first.passiveText,small);
            }
            if(GUI.Button(new Rect(200,590,165,40),L("向左转","Rotate left"),button)) RotatePreview(-45);
            if(GUI.Button(new Rect(380,590,165,40),L("向右转","Rotate right"),button)) RotatePreview(45);
            GUILayout.BeginArea(new Rect(620,120,470,combat && combat.Legion!=null ? 415 : 465));
            var heroes=menuHeroes ??= loadouts.GroupBy(r=>r.heroId).Select(g=>g.First()).ToArray();
            int pages=(heroes.Length+9)/10,page=Array.FindIndex(heroes,x=>x.heroId==Selected.heroId)/10;
            GUILayout.BeginHorizontal();
            GUILayout.Label("英雄   "+(page+1)+" / "+pages,label);
            if(pages>1) for(int delta=-1;delta<=1;delta+=2) {
                if(GUILayout.Button(delta<0 ? "上一页" : "下一页",button,GUILayout.Width(90))) {
                    var id=heroes[((page+delta+pages)%pages)*10].heroId;
                    Select(Array.FindIndex(loadouts,l=>l.heroId==id));
                    GUIUtility.ExitGUI();
                }
            }
            GUILayout.EndHorizontal();
            heroes=heroes.Skip(page*10).Take(10).ToArray();
            int columns=heroes.Length>8 ? 5 : 4;
            for(int row=0;row<(heroes.Length+columns-1)/columns;row++) {
                GUILayout.BeginHorizontal();
                foreach(var hero in heroes.Skip(row*columns).Take(columns)) {
                    string name=string.IsNullOrEmpty(hero.heroName) ? heroLabel : hero.heroName;
                    if(GUILayout.Toggle(Selected.heroId==hero.heroId,name,button,GUILayout.Height(36)) && Selected.heroId!=hero.heroId)
                        Select(Array.FindIndex(loadouts,r=>r.heroId==hero.heroId));
                }
                GUILayout.EndHorizontal();
            }
            GUILayout.Space(8);GUILayout.Label(L("皮肤","Skin"),label);
            var skins=loadouts.Where(r=>r.heroId==Selected.heroId).Select(r=>r.skinId).Distinct().ToArray();
            GUILayout.BeginHorizontal();
            for(int i=0;i<skins.Length;i++) {
                string id=skins[i];
                if(GUILayout.Toggle(Selected.skinId==id,(i==0 ? L("默认","Default") : L("皮肤","Skin")+id.Substring(3).TrimStart('0'))+"\n"+id,button,GUILayout.Height(44)) && Selected.skinId!=id) {
                    int index=Array.FindIndex(loadouts,r=>r.heroId==Selected.heroId && r.skinId==id && r.weaponId==Selected.weaponId);
                    Select(index>=0 ? index : Array.FindIndex(loadouts,r=>r.heroId==Selected.heroId && r.skinId==id));
                }
            }
            GUILayout.EndHorizontal();GUILayout.Space(8);GUILayout.Label(L("武器","Weapon"),label);
            var weapons=loadouts.Where(r=>r.heroId==Selected.heroId && r.skinId==Selected.skinId).Select(r=>r.weaponId).Distinct().ToArray();
            for(int row=0;row<(weapons.Length+2)/3;row++) {
                GUILayout.BeginHorizontal();
                foreach(string id in weapons.Skip(row*3).Take(3))
                    if(GUILayout.Toggle(Selected.weaponId==id,id,button,GUILayout.Height(34)) && Selected.weaponId!=id)
                        Select(Array.FindIndex(loadouts,r=>r.heroId==Selected.heroId && r.skinId==Selected.skinId && r.weaponId==id));
                GUILayout.EndHorizontal();
            }
            GUILayout.Space(8);
            GUILayout.Label(L("镜头缩放","Camera zoom")+"  "+rig.followZoom.ToString("0.0"),label);
            rig.SetZoom(GUILayout.HorizontalSlider(rig.followZoom,8,24));
            GUILayout.Label(L("镜头俯角","Camera tilt")+"  "+rig.pitch.ToString("0")+"°",label);
            rig.SetPitch(GUILayout.HorizontalSlider(rig.pitch,45,70));
            GUILayout.Space(6);
            if(!combat || combat.Legion==null)GUILayout.Label(combat!=null && combat.structures!=null ? L("从己方泉水出发，跟随三路小兵推塔，摧毁敌方主水晶获胜。","Follow lane soldiers, destroy towers, then destroy the enemy crystal.") : combat==null ? L("左下出发，朝右上推进。当前支持换装与移动，战斗随后接入。","Advance from lower left to upper right. Loadout and movement prototype.") :
                L("进入中路练习区，右键敌人进行普攻。支持受伤、死亡与复活；技能随后接入。","Practice ranged attacks in mid lane. Damage, death and revival are available."),label);
            if(!string.IsNullOrEmpty(LastError)) GUILayout.Label(LastError,label);
            GUILayout.EndArea();
            if(combat!=null && combat.skills!=null) GUI.Label(new Rect(620,583,470,26),"Q / W / E："+string.Join(" · ",Selected.skills.Select(s=>s.name)),label);
            else if(Selected.cast!=null && Selected.cast.prefab!=null) GUI.Label(new Rect(620,583,470,26),L("Q：特效展示","Q: effect showcase"),label);
            if(GUI.Button(new Rect(620,620,470,46),combat && combat.Legion!=null ? (combat.Legion.Enabled ? "开始 5v5 人机对战  ·  "+combat.Legion.Role : "进入自由练习") : L("进入 5v5 地图","Enter 5v5 map"),button)) EnterMap();
            }
#if UNITY_WEBGL && !UNITY_EDITOR
            GUI.enabled=interact;
            if(Loading || failure!="") {
                var color=GUI.color;
                GUI.color=new Color(.04f,.10f,.15f,.97f);
                var notice=new Rect(335,306,610,82);
                GUI.DrawTexture(notice,Texture2D.whiteTexture);
                GUI.color=color;
                GUI.Label(notice,LoadingText,new GUIStyle(title){alignment=TextAnchor.MiddleCenter});
            }
#endif
        } else if(combat==null || !combat.Paused && combat.Map==null) {
            GUI.Label(new Rect(14,210,420,32),Selected.heroId+" / "+Selected.skinId+" / "+Selected.weaponId,label);
            if(GUI.Button(new Rect(990,14,275,40),L("返回选择","Choose loadout"),button)) OpenMenu();
            GUI.Label(new Rect(990,60,275,70),L("F：总览  空格：跟随\n滚轮：缩放  Esc：暂停","F: overview  Space: follow\nWheel: zoom  Esc: pause"),label);
        }
        if(combat!=null) combat.DrawHud();
        GUI.skin.font=previousFont; GUI.matrix=matrix;
    }

    void OnDestroy()
    {
        if(previewTexture!=null) { if(previewCamera!=null) previewCamera.targetTexture=null; previewTexture.Release(); Destroy(previewTexture); }
        if(InterfaceCapture!=null) { InterfaceCapture.Release(); Destroy(InterfaceCapture); }
#if UNITY_WEBGL && !UNITY_EDITOR
        foreach(var bundle in loaded.Values)bundle.Unload(true);
#endif
        if(font!=null) Destroy(font);
    }
}
