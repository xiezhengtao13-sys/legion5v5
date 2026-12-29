"use strict";
const el = id => document.getElementById(id);
const canvas = el("game"), play = el("play"), bar = el("load"), statusLine = el("status");
const MB = n => (n/1048576).toFixed(1);
let build, running = false;
function fail(error) {
  console.error(error);
  el("cover").hidden=false;
  bar.hidden=true;
  play.hidden=false;
  play.disabled=false;
  play.textContent="重新加载";
  play.onclick=()=>location.reload();
  statusLine.textContent=error.message+"。可刷新重试或下载 Windows 版。";
}
el("help").onclick=()=>el("guide").showModal();
el("guide").onclose=()=>{if(running) canvas.focus()};
el("full").onclick=async()=>{
  if(document.fullscreenElement) await document.exitFullscreen();
  else if(el("stage").requestFullscreen) await el("stage").requestFullscreen();
  if(running) canvas.focus();
};
canvas.addEventListener("contextmenu",e=>e.preventDefault());
canvas.addEventListener("wheel",e=>e.preventDefault(),{passive:false});
canvas.addEventListener("pointerdown",()=>canvas.focus());
canvas.addEventListener("keydown",e=>{
  if(["Tab","Space","F9","F10"].includes(e.code)||e.ctrlKey&&["KeyQ","KeyW","KeyE"].includes(e.code)) e.preventDefault();
});
async function init(){
  const info=await fetch("build.json",{cache:"no-cache"});
  if(!info.ok)throw Error("无法获取游戏版本");
  build=await info.json();
  statusLine.textContent="首次加载约 "+MB(build.bytes)+" MB　·　推荐电脑键鼠操作";
  play.disabled=false;
  play.onclick=()=>start().catch(fail);
}
async function start(){
  if(!window.DecompressionStream||!document.createElement("canvas").getContext("webgl2"))
    throw Error("需要支持 WebGL 2 和解压缩的新版桌面浏览器");
  play.disabled=true;
  play.hidden=true;
  bar.hidden=false;
  const urls=[], progress=new Map();
  function update(){
    let bytes=0;
    for(const value of progress.values()) bytes+=value;
    bar.value=.8*bytes/build.bytes;
    statusLine.textContent="加载战场　"+MB(bytes)+" / "+MB(build.bytes)+" MB";
  }
  async function chunk(part){
    for(let attempt=0;attempt<3;attempt++){
      try{
        const response=await fetch("Build/"+part.name,{cache:attempt?"reload":"default"});
        if(!response.ok)throw Error("加载失败 "+response.status);
        const reader=response.body.getReader(), bytes=new Uint8Array(part.bytes);
        let n=0;
        for(;;){
          const {value,done}=await reader.read();
          if(done)break;
          bytes.set(value,n); n+=value.length;
          progress.set(part.name,n); update();
        }
        if(n!==part.bytes) throw Error("文件不完整");
        const digest=await crypto.subtle.digest("SHA-256",bytes);
        if(Array.from(new Uint8Array(digest),x=>x.toString(16).padStart(2,"0")).join("")!==part.hash)
          throw Error("文件校验失败");
        return bytes;
      }catch(error){
        if(attempt===2)throw error;
        await new Promise(resolve=>setTimeout(resolve,1000*(attempt+1)));
      }
    }
  }
  async function resource(file){
    const pieces=[];
    for(let i=0;i<file.parts.length;i+=3)
      pieces.push(...await Promise.all(file.parts.slice(i,i+3).map(chunk)));
    const stream=new Blob(pieces).stream().pipeThrough(new DecompressionStream("gzip"));
    const blob=await new Response(stream,{headers:{"Content-Type":file.type}}).blob();
    if(blob.size!==file.size)throw Error("解压缩失败");
    const url=URL.createObjectURL(blob);
    urls.push(url);
    return url;
  }
  try{
    update();
    await new Promise((resolve,reject)=>{
      const script=document.createElement("script");
      script.src="Build/"+build.loader;
      script.onload=resolve;
      script.onerror=()=>reject(Error("无法载入游戏程序"));
      document.head.append(script);
    });
    const [codeUrl,frameworkUrl,dataUrl]=await Promise.all([build.code,build.framework,build.data].map(resource));
    const instance=await createUnityInstance(canvas,{
      dataUrl,frameworkUrl,codeUrl,streamingAssetsUrl:"StreamingAssets",
      productName:"Legion5v5",companyName:"Legion",productVersion:"0.1.0",
      matchWebGLToCanvasSize:false,devicePixelRatio:1,
      showBanner:(text,kind)=>{if(kind==="error")fail(Error("游戏启动异常")); console.warn(text)}
    },p=>{
      bar.value=.8+.2*p;
      statusLine.textContent="正在初始化英雄和地图　"+Math.round(p*100)+"%";
    });
    window.legion=instance;
    running=true;
    el("cover").hidden=true;
    canvas.focus({preventScroll:true});
  } finally {for(const url of urls) URL.revokeObjectURL(url)}
}
init().catch(fail);
