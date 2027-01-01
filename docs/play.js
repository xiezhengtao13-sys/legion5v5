"use strict";
const el=id=>document.getElementById(id);
const canvas=el("game"),play=el("play"),bar=el("load"),statusLine=el("status"),stage=el("stage");
const MB=n=>(n/1048576).toFixed(1);
let build,running=false,cache,preloaded=0;
const storage={
  read(k,fallback){try{return localStorage.getItem("legion/"+k)??fallback}catch{return fallback}},
  put(k,v){try{localStorage.setItem("legion/"+k,v)}catch{}}
};
const handheld=matchMedia("(pointer:coarse)").matches || (navigator.maxTouchPoints>1 && !matchMedia("(hover:hover) and (pointer:fine)").matches);
// Preserve the two original settings and add an explicit power-saving mode.
let quality=Number(storage.read("quality",storage.read("smooth",handheld?"1":"0")));
if(![0,1,2].includes(quality))quality=handheld?1:0;
const modes=[
  ["高清",1280,"最高 1280 × 720，持续掉帧时自动调整，点击切换流畅"],
  ["流畅",960,"动态分辨率 · 30 帧上限，点击切换省电"],
  ["省电",768,"768 × 432 · 20 帧上限，点击切换高清"]
];
const send=msg=>window.legion?.SendMessage("LegionWebInput","InputEvent",msg);
// The cover samples the browser before Unity starts, only when diagnostics are open.
let baseline=0,probeFrame=0;
function measureDisplay(){
  cancelAnimationFrame(probeFrame);
  if(running||play.disabled||el("meter").getAttribute("aria-pressed")!=="true")return;
  const start=performance.now();let frames=0;
  el("stats").hidden=false;
  el("stats").textContent="正在测量页面刷新率…";
  const step=now=>{
    if(play.disabled||running||document.hidden||el("meter").getAttribute("aria-pressed")!=="true"){
      el("stats").hidden=true;return;
    }
    frames++;
    if(now-start<1800){probeFrame=requestAnimationFrame(step);return}
    baseline=Math.round(1000*frames/(now-start));
    el("stats").textContent="启动前页面刷新率约 "+baseline+" FPS";
  };
  probeFrame=requestAnimationFrame(step);
}
let small=false,autoSaver=false,slowSamples=0,fastSamples=0,lastSample=0;
let saverTrips=0,hdStep=0,retryPenalty=0,recoveryAt=-Infinity;
// 864 remains uncapped. Reserve 30 Hz pacing for sustained heavy pressure.
const hdWidths=[1280,1120,960,864,800,704];
const fpsFloor=[54,49,47,26,26,26],p95Limit=[29,34,36,62,62,62];
function desktopPressure(state){
  // One window is about 1.5 seconds. Short dips and duplicate bridge messages
  // never resize the WebGL buffer. Keep simulation, FOV and pointer units intact.
  const severe=state.fps<20 || state.p95>=85 || state.stalls>=3;
  // Target desktop cadence before a repeat of the 44 FPS / 31 ms window.
  const low=state.fps<fpsFloor[hdStep] || state.p95>=p95Limit[hdStep];
  const stable=hdStep>=4 ? state.fps>=29 && state.p95<=38 : state.fps>=58 && state.p95<=21;
  slowSamples=low||severe ? slowSamples+1 : 0;
  fastSamples=stable && !state.stalls && !timerPacing ? fastSamples+1 : 0;
  const before=hdStep;
  const now=performance.now();
  // A stall by itself is not evidence of sustained render pressure.
  if(slowSamples>=2 && hdStep<4)hdStep=Math.min(4,hdStep+(severe?2:1));
  else if(hdStep===4 && severe && slowSamples>=2)hdStep=5;
  else if(hdStep && fastSamples>=10+retryPenalty*5){
    hdStep--;recoveryAt=now;
    if(!hdStep)retryPenalty=Math.max(0,retryPenalty-1);
  }
  if(hdStep>before && now-recoveryAt<10000){
    retryPenalty=Math.min(4,retryPenalty+1);recoveryAt=-Infinity;
  }
  if(hdStep===before)return;
  slowSamples=fastSamples=0;
  resizeGame();
  const mode=step=>step>=4?1:step>=2?3:0;
  if(mode(hdStep)!==mode(before))send("quality,"+mode(hdStep));
  el("quality").textContent=hdStep?"高清 · 自适应":"高清";
}
function setAutoSaver(active){
  if(active)saverTrips=Math.min(3,saverTrips+1);
  autoSaver=active;
  slowSamples=fastSamples=0;
  document.body?.classList.toggle("saver",active);
  el("quickQuality").textContent=active?"自动省电":modes[1][0];
  resizeGame();send(active?"quality,2":"quality,1");
}
// Match elapsed time on 60/90/120/144 Hz screens, with at most one frame of debt.
let nextFrame=0,previousRate=0,sceneRate=0,pacedFrames=0,paceStart=0,measured=0;
// A visible WebGL canvas can get one RAF per second even with an idle main
// thread. One pending Unity callback is shared by RAF and a foreground timer.
let timerPacing=false,timerStarts=0,dispatchedFrame=false;
window.scheduleLegionFrame=(()=>{
  let pending=null,raf=0,timer=0,since=0,lastRAF=0,stableFrom=0;
  // A focused desktop tab can be throttled to 5–15 RAF callbacks/s.
  // Keep exactly one pending callback and let the timer take over until
  // consecutive healthy RAFs prove that the browser has recovered.
  const desktop=()=>!handheld && quality===0 && !sceneRate;
  const timeout=()=>desktop()?(hdStep?54:85):400;
  function dispatch(){
    const fn=pending;
    pending=null;
    if(!fn)return;
    dispatchedFrame=true;
    const enter=performance.now();
    fn();
    // Keep the last rendered callback when Unity skips a RAF for pacing.
    if(dispatchedFrame){
      window.legionPriorWork=Math.round(performance.now()-enter);
    }
  }
  function animate(){
    raf=0;
    const now=performance.now();
    if(timerPacing){
      // A single short burst does not mean regular RAF delivery has resumed.
      if(!stableFrom || now-lastRAF>=(desktop()?42:80))stableFrom=now;
      lastRAF=now;
      if(now-stableFrom<500){
        raf=requestAnimationFrame(animate);
        return;
      }
      timerPacing=false;
      clearTimeout(timer);timer=0;
    }
    dispatch();
  }
  function watch(){
    timer=0;
    if(!pending)return;
    if(document.hidden||!document.hasFocus()){
      timerPacing=false;
      return;
    }
    const now=performance.now(),left=timeout()-(now-since);
    if(!timerPacing && left>0){
      timer=setTimeout(watch,Math.ceil(left));return;
    }
    if(!timerPacing){stableFrom=0;timerStarts++}
    timerPacing=true;
    window.flushLegionInput?.();
    dispatch();
  }
  function arm(){
    if(!pending||timer||document.hidden)return;
    timer=setTimeout(watch,timerPacing?Math.max(4,Math.ceil(nextFrame-performance.now())):timeout());
  }
  document.addEventListener("visibilitychange",()=>{
    clearTimeout(timer);timer=0;timerPacing=false;lastRAF=0;
    since=performance.now();arm();
  });
  window.addEventListener?.("focus",arm);
  return fn=>{
    pending=fn;since=performance.now();
    if(!raf)raf=requestAnimationFrame(animate);
    arm();
  };
})();
function shouldSkipFrame(now){
  const rate=sceneRate || (autoSaver||quality===2 ? 20 : quality===1||hdStep>=4||timerPacing ? 30 : 0);
  if(rate!==previousRate){nextFrame=paceStart=measured=0;previousRate=rate}
  if(!rate){paceStart=0;measured=0;return false}
  if(now+.8<nextFrame)return true;
  if(!paceStart){paceStart=now;pacedFrames=0}
  if(now-paceStart>=3000){
    measured=Math.round(1000*pacedFrames/(now-paceStart));paceStart=now;pacedFrames=0;
  }
  pacedFrames++;
  const step=1000/rate;
  nextFrame=(nextFrame && now-nextFrame<step ? nextFrame : now)+step;
  return false;
}
window.skipLegionFrame=now=>{
  const skip=shouldSkipFrame(now);
  dispatchedFrame=!skip;
  return skip;
};
let qualityWindow=-1;
window.resetPacing=()=>{
  nextFrame=paceStart=measured=slowSamples=fastSamples=lastSample=0;
};
function sampleQuality(state,heap){
  sceneRate=state.paused?10:state.menu?(quality===0?30:15):0;
  const belowOne=state.fps===0 && state.slow>1000;
  if(!state.playing || (!state.fps && !belowOne)){
    if(el("meter").textContent!=="5v5 峡谷")el("meter").textContent="5v5 峡谷";
    if(!el("stats").hidden)el("stats").hidden=true;
    slowSamples=fastSamples=0;return;
  }
  if(document.hidden)return;
  if(state.sample!=null){
    if(state.sample===qualityWindow)return;
    qualityWindow=state.sample;
  }else if(performance.now()-lastSample<1400)return;
  lastSample=performance.now();
  const rate=(belowOne?"<1":state.fps)+" FPS"+(autoSaver?" · 自动省电":"");
  el("meter").textContent=rate;
  el("stats").hidden=el("meter").getAttribute("aria-pressed")!=="true";
  if(!el("stats").hidden){
    const info=rate+(measured?" · 调度 "+measured+"/"+previousRate:"")+" · "+canvas.width+"×"+canvas.height+" · WASM "+Math.round(heap/1048576)+" MiB"+
      (state.managed>0?" · 托管 "+state.managed+" MiB":"");
    const times=state.p95!=null?(timerPacing?" · 备用调度":"")+"\nP95 "+state.p95+" ms · 最慢 "+state.slow+" ms · 慢帧 "+state.stalls:"";
    const work=state.units!=null?" · 单位 "+state.units+" · 特效 "+state.fx+" · 弹道 "+state.shots:"";
    const start=state.natural&&state.openingMs ? "\n计时后最慢（首分钟）"+state.openingMs+" ms @ "+(state.openingAt/1000).toFixed(2)+" s · 准备 "+state.prepareMs+" ms · "+state.prepareStage+" "+state.prepareWorst+" ms":"";
    const detail=state.natural&&state.workMs!=null?"\n最慢帧回调 "+state.workMs+" ms · 战斗 "+state.logicMs+" ms · AI "+state.brainMs+" ms · 视野 "+state.visionMs+" ms · GC "+state.gcOnPeak:"";
    el("stats").textContent=info+times+work+start+detail;
    el("stats").classList.toggle("hot",state.p95>=80||state.stalls>=2);
  }
  if(baseline>0)el("stats").title="启动前页面刷新率约 "+baseline+" FPS";
  if(!handheld && quality===0){desktopPressure(state);return;}
  if(quality!==1)return;
  // Wait for sustained pressure at the lower resolution before limiting particles
  // and frame rate. A steady 20 FPS is the best the saver can report.
  if(handheld&&!autoSaver&&state.slow>=500&&state.stalls>=2){
    small=true;setAutoSaver(true);return;
  }
  if(autoSaver){
    fastSamples=state.fps>=19 && state.slow<85 ? fastSamples+1 : 0;
    if(fastSamples>=12*saverTrips && (!handheld||heap<256*1048576))setAutoSaver(false);
    return;
  }
  // Average FPS can conceal clusters of stalls in a long fight.
  const pressure=state.fps<(small?16:24) || state.p95>=(small?100:68) || state.stalls>=3;
  slowSamples=pressure ? slowSamples+1 : 0;
  fastSamples=!pressure && state.fps>=29 && state.slow<70 ? fastSamples+1 : 0;
  if(small && slowSamples>=3){setAutoSaver(true);return}
  if((!small && slowSamples>=2) || (small && fastSamples>=8)){
    small=!small;slowSamples=fastSamples=0;resizeGame();
  }
}
el("meter").onclick=()=>{
  const next=el("meter").getAttribute("aria-pressed")!=="true";
  el("meter").setAttribute("aria-pressed",String(next));lastSample=0;
  if(!next)el("stats").hidden=true;
  else if(!running)measureDisplay();
};
function resizeGame(){
  const width=!handheld && quality===0?hdWidths[hdStep]:handheld&&(autoSaver||quality===2)?640:small?768:modes[quality][1];
  if(canvas.width!==width){canvas.width=width;canvas.height=width*9/16}
}
function applyQuality(){
  if(handheld)modes[2][2]="640 × 360 · 20 帧上限，点击切换高清";
  el("quality").textContent=modes[quality][0];
  el("quality").title=modes[quality][2];
  el("quickQuality").textContent=modes[quality][0];
  el("quickQuality").title=modes[quality][2];
  document.body?.classList.toggle("saver",quality===2);
  saverTrips=hdStep=retryPenalty=0;recoveryAt=-Infinity;small=autoSaver=false;slowSamples=fastSamples=0;resizeGame();
  send("quality,"+quality);
}
applyQuality();
el("quickQuality").onclick=el("quality").onclick=()=>{quality=(quality+1)%modes.length;storage.put("quality",quality);applyQuality()};
function fail(error) {
  console.error(error);
  el("cover").hidden=false;bar.hidden=true;play.hidden=false;play.disabled=false;
  play.textContent="重新加载";play.onclick=()=>location.reload();
  statusLine.textContent=error.message+"。可刷新重试或下载 Windows 版。";
}
el("help").onclick=()=>el("guide").showModal();
function refocusGame(){
  if(running && !el("guide").open && !el("roster").open && !el("reportDialog").open)
    canvas.focus({preventScroll:true});
}
// Toolbar clicks otherwise strand keyboard focus on a button. Space would then
// toggle quality or touch controls instead of returning to the hero.
for(const id of ["meter","quality","touch","quickQuality"])
  el(id).addEventListener("click",()=>queueMicrotask(refocusGame));

el("guide").onclose=()=>{if(running)canvas.focus({preventScroll:true})};
async function fullscreen(){
  if(document.fullscreenElement){await document.exitFullscreen();return}
  if(stage.classList.contains("expanded")){stage.classList.remove("expanded");return}
  try{
    await stage.requestFullscreen();
    if(handheld)try{await screen.orientation.lock("landscape")}catch{}
  }catch{stage.classList.add("expanded")}
  if(running)canvas.focus({preventScroll:true});
}
el("full").onclick=el("exit").onclick=fullscreen;
document.addEventListener("fullscreenchange",()=>{if(!document.fullscreenElement)stage.classList.remove("expanded")});
canvas.addEventListener("contextmenu",e=>e.preventDefault());
canvas.addEventListener("wheel",e=>e.preventDefault(),{passive:false});
canvas.addEventListener("pointerdown",()=>canvas.focus({preventScroll:true}));
canvas.addEventListener("keydown",e=>{
  if(["Tab","Space","F9","F10","KeyA","KeyX","KeyC","KeyS","KeyP","KeyY","KeyU"].includes(e.code) && !e.metaKey && !e.ctrlKey && !e.altKey||e.ctrlKey&&["KeyQ","KeyW","KeyE"].includes(e.code))e.preventDefault();
});
async function init(){
  const info=await fetch("build.json?v=14",{cache:"no-cache"});
  if(!info.ok)throw Error("无法获取游戏版本");
  build=await info.json();
  if(build.format!==4)throw Error("版本正在更新");
  const loader=document.createElement("link");
  loader.rel="preload";loader.as="script";loader.href="Build/"+build.loader;
  document.head.append(loader);
  play.disabled=false;
  play.onclick=()=>start().catch(fail);
  const caption=()=>{if(play.disabled)return;
    statusLine.textContent=(preloaded>=build.bytes?"资源已缓存":(preloaded?"还需加载 ":"启动资源约 ")+MB(build.bytes-preloaded)+" MiB")+
      "　·　英雄按需加载"};
  caption();
  try{
    cache=await caches.open("legion-5v5-chunks-v2");
    const keys=await cache.keys();
    const files=new Map([build.code,build.framework,build.data].flatMap(f=>f.parts)
      .map(p=>[new URL("Build/"+p.name,location.href).href,p.bytes]));
    for(const k of keys){
      if(files.has(k.url))preloaded+=files.get(k.url);
      else if(k.url.startsWith(new URL("Build/",location.href).href))cache.delete(k).catch(()=>{});
    }
    caption();
  }catch{} // Private browsing and storage quota failures must not prevent play.
}
async function start(){
  const probe=document.createElement("canvas").getContext("webgl2");
  probe?.getExtension("WEBGL_lose_context")?.loseContext();
  if(!window.DecompressionStream||!probe)
    throw Error("需要支持 WebGL 2 和解压缩的新版浏览器");
  el("stats").hidden=true;play.disabled=true;play.hidden=true;bar.hidden=false;
  const urls=[],progress=new Map();
  let dataBytes;
  let last=0,initializing=false;
  function update(){
    if(initializing||performance.now()-last<85)return;
    last=performance.now();
    let bytes=0;for(const value of progress.values())bytes+=value;
    bar.value=.82*bytes/build.bytes;
    statusLine.textContent="读取战场　"+MB(bytes)+" / "+MB(build.bytes)+" MiB";
  }
  async function chunk(part){
    const url="Build/"+part.name;
    for(let attempt=0;attempt<4;attempt++){
      const ctrl=new AbortController();
      let timer;
      const reset=()=>{clearTimeout(timer);timer=setTimeout(()=>ctrl.abort(),22000)};
      try{
        let saved;
        if(!attempt&&cache)try{saved=await cache.match(url)}catch{}
        reset();
        const response=saved||await fetch(url,{signal:ctrl.signal,cache:attempt?"reload":"default"});
        if(!response.ok)throw Error("加载失败 "+response.status);
        const reader=response.body.getReader(),bytes=new Uint8Array(part.bytes);
        let n=0;
        for(;;){
          const {value,done}=await reader.read();if(done)break;reset();
          bytes.set(value,n);n+=value.length;progress.set(part.name,n);update();
        }
        if(n!==part.bytes)throw Error("文件不完整");
        const digest=await crypto.subtle.digest("SHA-256",bytes);
        if(Array.from(new Uint8Array(digest),x=>x.toString(16).padStart(2,"0")).join("")!==part.hash)
          throw Error("文件校验失败");
        if(!saved&&cache)await cache.put(url,new Response(bytes)).catch(()=>{});
        return bytes;
      }catch(error){
        ctrl.abort();progress.delete(part.name);
        if(attempt===3)throw error;
        await new Promise(resolve=>setTimeout(resolve,500*(attempt+1)));
      }finally{clearTimeout(timer)}
    }
  }
  // Keep only a moving window of compressed parts, in order, even on slow connections.
  async function resource(file){
    let next=0;
    const jobs=[];
    const fill=()=>{
      while(next<file.parts.length&&jobs.length<(quality===2||handheld&&file===build.data?1:handheld?2:4))
        jobs.push(chunk(file.parts[next++]).then(data=>({data}),error=>({error})));
    };
    fill();
    const stream=new ReadableStream({
      async pull(controller){
        if(!jobs.length){controller.close();return}
        const result=await jobs.shift();
        if(result.error){controller.error(result.error);return}
        controller.enqueue(result.data);fill();
      }
    }).pipeThrough(new DecompressionStream("gzip"));
    if(file===build.data){
      dataBytes=new Uint8Array(file.size);
      const reader=stream.getReader();
      let offset=0;
      for(;;){
        const {done,value}=await reader.read();if(done)break;
        dataBytes.set(value,offset);offset+=value.length;
      }
      if(offset!==file.size)throw Error("场景数据不完整");
      return "memory.data";
    }
    const blob=await new Response(stream,{headers:{"Content-Type":file.type}}).blob();
    if(blob.size!==file.size)throw Error("解压缩失败");
    const url=URL.createObjectURL(blob);urls.push(url);return url;
  }
  try{
    statusLine.textContent="准备游戏资源…";
    const loader=new Promise((resolve,reject)=>{
      const script=document.createElement("script");
      script.src="Build/"+build.loader;
      script.onload=resolve;script.onerror=()=>reject(Error("无法载入游戏程序"));
      document.head.append(script);
    });
    // In saver mode finish code decompression before allocating the scene buffer.
    // Each stream keeps at most one queued compressed part in this mode.
    const [codeUrl,frameworkUrl,scene]=await Promise.all([resource(build.code),resource(build.framework),
      quality===2||handheld?null:resource(build.data),loader]);
    const dataUrl=scene??await resource(build.data);
    initializing=true;
    window.legion=await createUnityInstance(canvas,{
      dataUrl,frameworkUrl,codeUrl,
      takeVerifiedData:async(_url,options)=>{
        if(!dataBytes)throw Error("场景重复加载");
        const parsedBody=dataBytes;
        dataBytes=null;
        options.onProgress({type:"load",lengthComputable:true,total:parsedBody.length,loaded:parsedBody.length});
        return {parsedBody};
      },
      streamingAssetsUrl:"StreamingAssets",
      productName:"Legion5v5",companyName:"Legion",productVersion:"0.14.0",
      matchWebGLToCanvasSize:false,devicePixelRatio:1,
      showBanner:(text,kind)=>{if(kind==="error")fail(Error("游戏启动异常")); console.warn(text)}
    },p=>{
      bar.value=.82+.18*p;
      statusLine.textContent="正在初始化英雄和地图　"+Math.round(p*100)+"%";
    });
    running=true;el("cover").hidden=true;stage.classList.add("playing");
    if(!handheld)window.scrollTo?.(0,0);
    canvas.focus({preventScroll:true});
    // Unity's runtime may resolve before the match scene has finished its splash screen.
    if(window.sceneReady)window.syncControls();
  }finally{dataBytes=null;for(const url of urls)URL.revokeObjectURL(url)}
}
init().catch(fail);
