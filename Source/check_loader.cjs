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
async function run(saver=false){
  let fetched=0;const sent=[];
  const elements={};
  const document={
    getElementById(id){return elements[id]??={
      classList:{add(){},remove(){},toggle(){}},setAttribute(){},focus(){},addEventListener(){}
    }},
    head:{append(n){if(n.onload)n.onload()}},
    createElement(){return {getContext:()=>({getExtension:()=>null})}},
    addEventListener(){}
  };
  let sum;
  const context={
    document,navigator:{maxTouchPoints:2},location:{href:base},matchMedia:()=>({matches:true}),
    window:{DecompressionStream},caches:{open:async()=>memory},console,crypto:globalThis.crypto,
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
      assert.equal(canvas.width,saver?640:960);
      return {SendMessage(_,method,msg){sent.push(msg)}};
    }
  };
  vm.runInNewContext(read("play.js").toString(),context);
  await new Promise(resolve=>setImmediate(resolve));
  assert.equal(elements.play.disabled,false);
  if(saver)elements.quickQuality.onclick();
  await elements.play.onclick();
  assert(sum);
  if(saver)return {fetched,sum};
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
  const corrupt=key("Build/"+build.data.parts[1].name);
  new Uint8Array(cache.get(corrupt))[100]^=1;
  const repaired=await run();assert.equal(repaired.fetched,1);assert.equal(repaired.sum,cold.sum);
  console.log("Cold, warm and damaged-cache downloads",cold.fetched,warm.fetched,repaired.fetched);
})().catch(e=>{console.error(e);process.exitCode=1});
