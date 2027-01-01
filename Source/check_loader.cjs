// Exercise the actual loader in Node with local assets and an in-memory cache, without a browser.
const assert=require("node:assert/strict"),vm=require("node:vm"),fs=require("node:fs");
const {createHash}=require("node:crypto");
const root=__dirname+"/../docs/";
const build=JSON.parse(fs.readFileSync(root+"build.json"));
const cache=new Map();
const base="https://example.test/game/";
const key=name=>new URL(name,base).href;
const memory={
  async match(url){const bytes=cache.get(key(url));return bytes&&new Response(bytes)},
  async put(url,r){cache.set(key(url),await r.arrayBuffer())},
  async keys(){return [...cache.keys()].map(url=>({url}))}
};
const hash=b=>createHash("sha256").update(b).digest("hex");
const read=name=>fs.readFileSync(root+name);
// Model an otherwise responsive browser that delivers WebGL RAF at 1 Hz.
// The real Unity runner schedules its next frame before returning.
function testScheduler(context,events,desktop=false){
  let now=0,focused=true,uid=0,draws=0,inputs=0;
  const pending=new Map(),timers=new Map();
  const {window,document}=context;
  Object.assign(context,{
    performance:{now:()=>now},
    requestAnimationFrame:fn=>{pending.set(++uid,fn);return uid},
    setTimeout:(fn,ms)=>{timers.set(++uid,{fn,at:now+ms});return uid},
    clearTimeout:id=>timers.delete(id)
  });
  document.hasFocus=()=>focused;
  window.flushLegionInput=()=>inputs++;
  function runner(){
    if(!window.skipLegionFrame(now)){
      draws++;
      if(draws===1)now+=5;
    }
    window.scheduleLegionFrame(runner);
  }
  function step(to,raf=false){
    while(timers.size){
      assert.equal(timers.size,1);
      const [id,{fn,at}]=timers.entries().next().value;
      if(at>to)break;
      assert(at>now);
      now=at;timers.delete(id);fn();
    }
    now=to;
    if(raf){
      assert.equal(pending.size,1);
      const [id,fn]=pending.entries().next().value;
      pending.delete(id);fn();
    }
  }
  window.resetPacing();window.scheduleLegionFrame(runner);
  step(1000/60,true);
  assert.equal(window.legionPriorWork,5);
  step(2000/60,true);
  assert.equal(window.legionPriorWork,desktop?0:5);
  for(let i=3;i<=60;i++)step(i*1000/60,true);
  if(desktop){
    assert.equal(draws,60);
    for(let i=1;i<=12;i++)step(1000+i*150,true);
    assert(draws>=109 && draws<=115,"Desktop RAF fallback: "+draws);
    assert.equal(vm.runInNewContext("timerStarts",context),1);
    const before=draws;
    document.hidden=true;events.visibilitychange();step(3300);
    assert.equal(draws,before);
    assert.equal(timers.size,0);
    document.hidden=false;events.visibilitychange();
    for(let i=1;i<=60;i++)step(3300+i*1000/60,true);
    assert.equal(draws-before,60);assert.equal(pending.size,1);
    console.log("Passed: desktop 150ms RAF gaps, background suspension and recovery");
    return;
  }
  assert.equal(draws,30);assert.equal(inputs,0);
  step(1399);assert.equal(draws,30);
  step(2000,true);step(3000,true);
  assert(draws>=77&&draws<=79);assert(inputs>45);
  // Brief RAF bursts (e.g. while inspecting the canvas) must not cause a
  // second 400 ms gap when the browser immediately throttles again.
  const burst=draws;
  for(let i=1;i<=5;i++)step(3000+i*1000/60,true);
  step(3500);
  assert(Math.abs(draws-burst-15)<=1,"Frames during 500ms RAF burst + silence: "+(draws-burst));
  assert.equal(vm.runInNewContext("timerStarts",context),1);
  for(let i=1;i<=36;i++)step(3500+i*1000/60,true);
  const restored=inputs,normal=draws;
  for(let i=1;i<=60;i++)step(4100+i*1000/60,true);
  assert.equal(inputs,restored);assert(Math.abs(draws-normal-30)<=1);
  step(5600);assert(inputs>restored);
  const before=draws;
  document.hidden=true;events.visibilitychange();step(7000);
  assert.equal(draws,before);assert.equal(timers.size,0);
  focused=false;document.hidden=false;events.visibilitychange();step(8000);
  assert.equal(draws,before);
  focused=true;events.focus();step(9000);
  assert(draws>before&&draws<=before+19);
  assert.equal(pending.size,1);
  for(let i=1;i<=36;i++)step(9000+i*1000/60,true);
  assert.equal(vm.runInNewContext("timerPacing",context),false);
  assert.equal(vm.runInNewContext("timerStarts",context),3);
  window.resetPacing();
}
async function run(saver=false,desktop=false){
  let fetched=0;const sent=[];
  const events={};
  const elements={};let focused="";
  const document={
    getElementById(id){return elements[id]??={
      classList:{add(){},remove(){},toggle(){}},setAttribute(){},focus(){focused=id},events:{},addEventListener(name,fn){this.events[name]=fn}
    }},
    head:{append(n){if(n.onload)n.onload()}},
    createElement(){return {getContext:()=>({getExtension:()=>null})}},
    addEventListener(name,fn){events[name]=fn}
  };
  let sum;
  const context={
    document,navigator:{maxTouchPoints:desktop?0:2},location:{href:base},matchMedia:()=>({matches:!desktop}),queueMicrotask,
    addEventListener:document.addEventListener,caches:{open:async()=>memory},console,crypto:globalThis.crypto,
    TextDecoder,URL,Response,Uint8Array,ReadableStream,AbortController,performance,DecompressionStream,
    clearTimeout,setTimeout,Blob,
    fetch:async path=>{
      const file=path.split("?")[0];
      if(file.startsWith("Build/"))fetched++;
      return new Response(read(file));
    },
    createUnityInstance:async(canvas,config)=>{
      const data=await config.takeVerifiedData(null,{onProgress:()=>{}});
      assert.equal(data.parsedBody.length,build.data.size);
      assert.equal(new TextDecoder().decode(data.parsedBody.subarray(0,15)),"UnityWebData1.0");
      sum=hash(data.parsedBody);
      await assert.rejects(()=>config.takeVerifiedData(null,{}));
      assert.equal(canvas.width,desktop?1280:saver?640:960);
      return {SendMessage(_,method,msg){sent.push(msg)}};
    }
  };
  context.window=context; // Classic browser scripts share globals with window.
  vm.runInNewContext(read("play.js").toString(),context);
  await new Promise(resolve=>setImmediate(resolve));
  assert.equal(elements.play.disabled,false);
  if(saver)elements.quickQuality.onclick();
  await elements.play.onclick();
  assert(sum);
  if(desktop){
    assert.equal(focused,"game");
    for(const code of ["Tab","Space","KeyA","KeyX","KeyC","KeyS","KeyU","KeyY","F9","F10"]){
      let captured=false;
      elements.game.events.keydown({code,preventDefault:()=>captured=true});
      assert(captured,code);
    }
    elements.meter.getAttribute=()=>"true";
    let sample=0;
    context.performance={now:()=>sample*1500};
    function step(fps,count,p95=1000/fps){
      for(let i=0;i<count;i++){
        const data={playing:true,sample:++sample,fps,p95,stalls:0,slow:p95};
        context.sampleQuality(data,224*1048576);
        context.sampleQuality(data,224*1048576);
      }
      return elements.game.width;
    }
    assert.equal(step(35,1),1280);
    assert.equal(step(60,1),1280);
    assert.equal(step(44,1,31),1280);
    assert.equal(step(44,1,31),1120);
    assert.equal(step(60,10),1280);
    assert.equal(step(60,8),1280);
    assert.equal(step(32,2),1120);
    assert.equal(step(25,2),960);
    assert.equal(sent.at(-1),"quality,3");
    assert.equal(step(44,1,36),960);
    assert.equal(step(44,1,36),864);
    assert.equal(step(49,4,33),864);
    assert.equal(sent.at(-1),"quality,3");
    assert.equal(step(14,2),800);
    assert.equal(sent.at(-1),"quality,1");
    assert.equal(step(30,9),800);
    assert.equal(step(30,1),864);
    assert.equal(sent.at(-1),"quality,3");
    assert.equal(step(60,10),960);
    assert.equal(step(60,20),1280);
    assert.equal(sent.at(-1),"quality,0");
    assert.equal(step(60,8),1280);
    assert.equal(step(13,4),800);
    assert.equal(step(13,2),704);
    assert.equal(step(30,10),800);
    assert.equal(step(12,2),704);
    assert.equal(step(30,10),704);
    assert.equal(step(30,5),800);
    assert.equal(step(60,60),1280);
    console.log("Passed: desktop pressure, callback work, emergency scaling and recovery backoff");
    for(const id of ["meter","quality","touch"]){
      focused=id;elements[id].events.click();await Promise.resolve();
      assert.equal(focused,"game");
    }
    elements.guide.open=true;focused="guide";elements.quality.events.click();
    await Promise.resolve();assert.equal(focused,"guide");
    console.log("Passed: desktop HD, hotkeys and toolbar focus restoration");
    testScheduler(context,events,true);
    return {fetched,sum};
  }
  if(saver)return {fetched,sum};
  testScheduler(context,events);
  const width=()=>elements.game.width;
  elements.quickQuality.onclick();assert.equal(width(),640);
  elements.quality.onclick();assert.equal(width(),1280);
  elements.quality.onclick();assert.equal(width(),960);
  elements.meter.getAttribute=()=>"true";
  let clock=0;
  context.performance={now:()=>clock+=1501};
  const frames=(n,fps)=>{while(n--)context.sampleQuality({playing:true,fps,slow:40},192*1048576)};
  let offset=1;
  const timing=target=>{
    for(const hz of [60,90,120,144]){
      const actual=Array.from({length:hz*10},(_,i)=>!context.window.skipLegionFrame(offset+i*1000/hz)).filter(Boolean).length;
      assert(Math.abs(actual-target*10)<=1,"Pacing at "+hz+" Hz: "+actual+" vs "+target*10);
      offset+=15000; // no backlog after tab suspension
    }
  };
  timing(30);
  context.sampleQuality({playing:false,paused:true},192*1048576);timing(10);
  context.sampleQuality({playing:false,menu:true},192*1048576);timing(15);
  frames(2,21);assert.equal(width(),768);
  frames(7,30);assert.equal(width(),768);
  frames(1,30);assert.equal(width(),960);
  frames(2,15);frames(2,15);assert.equal(sent.at(-1),"quality,1");
  frames(1,15);assert.equal(sent.at(-1),"quality,2");
  timing(20);
  const stalled={playing:true,fps:0,slow:2200};
  context.sampleQuality(stalled,192*1048576);
  assert.equal(stalled.fps,0);assert.match(elements.meter.textContent,/^<1 FPS/);
  frames(11,20);assert.equal(sent.at(-1),"quality,2");
  frames(1,20);assert.equal(sent.at(-1),"quality,1");assert.equal(width(),768);
  frames(8,30);assert.equal(width(),960);
  const spikes={playing:true,fps:26,p95:102,slow:149,stalls:3,units:100,fx:12,shots:3,managed:18};
  for(let i=0;i<5;i++)context.sampleQuality(spikes,230*1048576);
  assert.equal(width(),640);assert.equal(sent.at(-1),"quality,2");
  assert.match(elements.stats.textContent,/P95 102 ms/);assert.match(elements.stats.textContent,/特效 12/);
  frames(23,20);assert.equal(sent.at(-1),"quality,2");frames(1,20);frames(8,30);assert.equal(width(),960);
  frames(5,12);elements.quality.onclick();frames(20,20);
  assert.equal(sent.at(-1),"quality,2");assert.equal(width(),640);
  elements.quality.onclick();elements.quality.onclick();
  const repeated={sample:5,playing:true,fps:17,slow:100};
  for(let i=0;i<12;i++)context.sampleQuality(repeated,208*1048576);
  assert.equal(width(),960);
  context.sampleQuality({...repeated,sample:6,slow:550,stalls:3},208*1048576);
  assert.equal(width(),640);assert.equal(sent.at(-1),"quality,2");
  context.window.resetPacing();
  return {fetched,sum};
}
(async()=>{
  const cold=await run();
  assert.equal(cold.fetched,build.data.parts.length+build.framework.parts.length+build.code.parts.length);
  const warm=await run();assert.equal(warm.fetched,0);assert.equal(warm.sum,cold.sum);
  const saver=await run(true);assert.equal(saver.fetched,0);assert.equal(saver.sum,cold.sum);
  const pc=await run(false,true);assert.equal(pc.fetched,0);assert.equal(pc.sum,cold.sum);
  const corrupt=key("Build/"+build.data.parts[1].name);
  new Uint8Array(cache.get(corrupt))[100]^=1;
  const repaired=await run();assert.equal(repaired.fetched,1);assert.equal(repaired.sum,cold.sum);
  console.log("Cold, warm and damaged-cache downloads",cold.fetched,warm.fetched,repaired.fetched);
})().catch(e=>{console.error(e);process.exitCode=1});
