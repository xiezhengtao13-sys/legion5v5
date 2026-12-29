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
let smooth=storage.read("smooth",handheld?"1":"0")==="1";
const send=msg=>window.legion?.SendMessage("LegionWebInput","InputEvent",msg);
let small=false,slowSamples=0,fastSamples=0,lastSample=0;
function sampleQuality(state,heap){
  if(!state.playing || !state.fps){
    el("meter").textContent="5v5 峡谷";el("stats").hidden=true;
    slowSamples=fastSamples=0;return;
  }
  if(performance.now()-lastSample<1400)return;
  lastSample=performance.now();
  el("meter").textContent=state.fps+" FPS";
  el("stats").hidden=el("meter").getAttribute("aria-pressed")!=="true";
  el("stats").textContent=state.fps+" FPS  ·  "+canvas.width+"×"+canvas.height+"  ·  WASM 堆 "+Math.round(heap/1048576)+" MiB";
  if(!smooth)return;
  slowSamples=state.fps<24 ? slowSamples+1 : 0;
  fastSamples=state.fps>=29 && state.slow<70 ? fastSamples+1 : 0;
  if((!small && slowSamples>=2) || (small && fastSamples>=8)){
    small=!small;slowSamples=fastSamples=0;resizeGame();
  }
}
el("meter").onclick=()=>{
  const next=el("meter").getAttribute("aria-pressed")!=="true";
  el("meter").setAttribute("aria-pressed",String(next));lastSample=0;
  if(!next)el("stats").hidden=true;
};
function resizeGame(){
  const width=!smooth?1280:small?768:960;
  if(canvas.width!==width){canvas.width=width;canvas.height=width*9/16}
}
function applyQuality(){
  el("quality").textContent=smooth?"流畅":"高清";
  el("quality").title=smooth?"自适应分辨率 · 30 帧上限，点击切换高清":"1280 × 720，点击切换流畅";
  small=false;slowSamples=fastSamples=0;resizeGame();
  send("quality,"+Number(smooth));
}
applyQuality();
el("quality").onclick=()=>{smooth=!smooth;storage.put("smooth",Number(smooth));applyQuality()};
function fail(error) {
  console.error(error);
  el("cover").hidden=false;bar.hidden=true;play.hidden=false;play.disabled=false;
  play.textContent="重新加载";play.onclick=()=>location.reload();
  statusLine.textContent=error.message+"。可刷新重试或下载 Windows 版。";
}
el("help").onclick=()=>el("guide").showModal();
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
  if(["Tab","Space","F9","F10"].includes(e.code)||e.ctrlKey&&["KeyQ","KeyW","KeyE"].includes(e.code))e.preventDefault();
});
async function init(){
  const info=await fetch("build.json?v=3",{cache:"no-cache"});
  if(!info.ok)throw Error("无法获取游戏版本");
  build=await info.json();
  if(build.format!==3)throw Error("版本正在更新");
  const loader=document.createElement("link");
  loader.rel="preload";loader.as="script";loader.href="Build/"+build.loader;
  document.head.append(loader);
  play.disabled=false;
  play.onclick=()=>start().catch(fail);
  const caption=()=>{if(play.disabled)return;
    statusLine.textContent=(preloaded>=build.bytes?"资源已缓存":(preloaded?"还需加载 ":"首次加载约 ")+MB(build.bytes-preloaded)+" MiB")+
      (handheld?"　·　建议横屏":"　·　支持键鼠和触屏")};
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
  play.disabled=true;play.hidden=true;bar.hidden=false;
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
      while(next<file.parts.length&&jobs.length<(handheld?3:4))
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
    const [codeUrl,frameworkUrl,dataUrl]=await Promise.all([resource(build.code),resource(build.framework),resource(build.data),loader]);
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
      productName:"Legion5v5",companyName:"Legion",productVersion:"0.3.0",
      matchWebGLToCanvasSize:false,devicePixelRatio:1,
      showBanner:(text,kind)=>{if(kind==="error")fail(Error("游戏启动异常")); console.warn(text)}
    },p=>{
      bar.value=.82+.18*p;
      statusLine.textContent="正在初始化英雄和地图　"+Math.round(p*100)+"%";
    });
    running=true;el("cover").hidden=true;stage.classList.add("playing");
    canvas.focus({preventScroll:true});
    // Unity's runtime may resolve before the match scene has finished its splash screen.
    if(window.sceneReady)window.syncControls();
  }finally{dataBytes=null;for(const url of urls)URL.revokeObjectURL(url)}
}
init().catch(fail);
