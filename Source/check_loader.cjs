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
async function run(){
  let fetched=0;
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
      assert.equal(canvas.width,960);
      return {};
    }
  };
  vm.runInNewContext(read("play.js").toString(),context);
  await new Promise(resolve=>setImmediate(resolve));
  assert.equal(elements.play.disabled,false);
  await elements.play.onclick();
  assert(sum);return {fetched,sum};
}
(async()=>{
  const cold=await run();
  assert.equal(cold.fetched,build.data.parts.length+build.framework.parts.length+build.code.parts.length);
  const warm=await run();assert.equal(warm.fetched,0);assert.equal(warm.sum,cold.sum);
  const corrupt=key("Build/"+build.data.parts[1].name);
  new Uint8Array(cache.get(corrupt))[100]^=1;
  const repaired=await run();assert.equal(repaired.fetched,1);assert.equal(repaired.sum,cold.sum);
  console.log("Cold, warm and damaged-cache downloads",cold.fetched,warm.fetched,repaired.fetched);
})().catch(e=>{console.error(e);process.exitCode=1});
