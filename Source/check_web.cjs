// Offline release smoke tests. Run with Node 22+ from the repository root.
const fs=require("node:fs"),vm=require("node:vm"),assert=require("node:assert/strict");
const zlib=require("node:zlib"),crypto=require("node:crypto");
const doc=__dirname+"/../docs/";
const read=name=>fs.readFileSync(doc+name);
const build=JSON.parse(read("build.json"));
let total=0;
for(const name of ["code","data","framework"]){
  const meta=build[name];
  const parts=meta.parts.map(part=>{
    const data=read("Build/"+part.name);
    assert.equal(data.length,part.bytes);
    assert.equal(crypto.createHash("sha256").update(data).digest("hex"),part.hash);
    total+=data.length;return data;
  });
  const raw=zlib.gunzipSync(Buffer.concat(parts));
  assert.equal(raw.length,meta.size);
  if(name==="code")assert(WebAssembly.validate(raw));
  if(name==="framework")assert(raw.includes("LegionReceive")&&raw.includes("skipLegionFrame")&&raw.includes("scheduleLegionFrame"));
}
assert.equal(total,build.bytes);
assert.equal(build.format,4);
const heroes=JSON.parse(read("Heroes/index.json"));
assert.equal(Object.keys(heroes).length,146);
const looks=JSON.parse(read("Heroes/looks.json"));
assert.equal(looks.length,299);
assert.equal(new Set(looks.map(x=>x.skin)).size,169);
assert.equal(new Set(looks.map(x=>x.hero)).size,66);
looks.forEach((item,i)=>{assert.equal(item.index,i);assert(item.hero==="202"||heroes[item.key])});
for(const [id,entry] of Object.entries(heroes)){
  assert(entry.name.startsWith("hero"+id+"-"));
  const data=read("Heroes/"+entry.name);
  assert(data.subarray(0,7).equals(Buffer.from("UnityFS")));
  assert.equal(data.length,entry.bytes);
  assert.equal(crypto.createHash("sha256").update(data).digest("hex"),entry.hash);
}
assert(read("Build/"+build.loader).includes("takeVerifiedData"));
console.log("Verified all chunks, WebAssembly and input bridge:",total,"bytes");
class UI {
  constructor(){this.style={setProperty(){}};this.classList={add(){},remove(){},toggle(){}};
    this.events={};this.children=[];this.hidden=false}
  addEventListener(name,fn){this.events[name]=fn}
  setAttribute(){}
  append(item){this.children.push(item)}
  set innerHTML(_){this.children=[new UI(),new UI()];this.children[0].children=[new UI(),new UI(),new UI()]}
  get firstElementChild(){return this.children[0]}
  get lastElementChild(){return this.children.at(-1)}
  setPointerCapture(id){this.captured=id}
  hasPointerCapture(id){return id===this.captured}
  getBoundingClientRect(){return {width:600,left:0,top:0,height:600}}
  act(name,id,x=300,y=300){
    this.events[name==="lostpointercapture"?name:"pointer"+name]({pointerId:id,button:0,clientX:x,clientY:y,preventDefault(){},stopPropagation(){}});
  }
}
const document=new UI(),window=new UI(),events=[];
document.body=new UI();document.createElement=()=>new UI();
const nodes={};const el=id=>nodes[id]??=new UI();
for(const id of ["stick","aim"])el(id).append(new UI());
el("cancelTarget").getBoundingClientRect=()=>({left:20,top:20,width:50,height:50});
const sandbox={el,document,window,handheld:true,sampleQuality(){},storage:{read:(_k,v)=>v,put(){}},
  requestAnimationFrame:fn=>{fn();return 0},cancelAnimationFrame(){},queueMicrotask:fn=>fn(),
  send:event=>events.push(event),setInterval,clearInterval,applyQuality(){}};
vm.runInNewContext(read("touch.js").toString(),sandbox);
const frame={battle:true,alive:true,skill:["火球","冲刺","风暴"],rank:[1,1,0],cooldown:[0,0,-4],plus:[true,false,false]};
window.LegionReceive(JSON.stringify({...frame,cooldown:[139,0,-4]}));
assert.equal(el("skills").firstElementChild.firstElementChild.children[1].textContent,"13.9");
assert.equal(el("skills").lastElementChild.firstElementChild.children[1].textContent,"4级");
window.LegionReceive(JSON.stringify(frame));
assert.equal(el("skills").firstElementChild.firstElementChild.children[2].textContent,"可用 · 1级");
window.LegionReceive(JSON.stringify({...frame,points:1,blocked:["沉默","",""]}));
assert(!el("skillPoints").hidden);
const muted=el("skills").firstElementChild.firstElementChild;
const before=events.length;muted.act("down",9);muted.act("up",9);
assert.equal(before,events.length);
window.LegionReceive(JSON.stringify(frame));
const stick=el("stick"),skill=el("skills").firstElementChild.firstElementChild;
stick.act("down",11,520,300);
skill.act("down",22);
assert(events.includes("aim,0,0,0"));
skill.act("move",22,330,300);
assert(events.includes("aim,0,500,0"));
window.LegionReceive(JSON.stringify({...frame,aiming:true,slot:0,valid:true,target:"敌方英雄",targetHP:36,meters:46}));
assert.match(el("hint").textContent,/敌方英雄 36% · 4[.]6 米/);
window.LegionReceive(JSON.stringify({...frame,aiming:true,slot:0,valid:false,why:"落点不可通行。"}));
assert.equal(el("hint").textContent,"落点不可通行。");
skill.act("move",22,353,300);assert(!el("hint").textContent.includes("落点"));
skill.act("move",22,330,300);
skill.act("up",22,330,300);
assert(events.includes("walk,0,1000,0"));assert(events.includes("skill,0,500,0"));
const casts=()=>events.filter(e=>e.startsWith("skill")).length;
skill.act("down",23);skill.act("up",23,420,300);assert.equal(casts(),1);
skill.act("down",24);skill.act("cancel",24);assert.equal(casts(),1);
skill.act("down",26);skill.act("lostpointercapture",26);
assert.equal(casts(),1);
window.innerWidth=630;
skill.act("down",28,600,300);
skill.act("move",28,624,300);
assert(events.includes("aim,0,1000,0"));
skill.act("cancel",28);window.innerWidth=undefined;
skill.act("down",25);skill.act("up",25);assert.equal(events.at(-1),"skill,0,0,0");
stick.act("up",11);assert.equal(events.at(-1),"walk,0,0,0");
for(const [cmd,id] of [["minion",13],["tower",14]]){
  el(cmd).act("down",id);el(cmd).act("up",id);assert.equal(events.at(-1),cmd);
}
el("attack").act("down",12);el("attack").act("up",12);assert.equal(events.at(-1),"attack");
el("skills").firstElementChild.lastElementChild.onclick();assert.equal(events.at(-1),"plus,0");
stick.act("down",54,400,300);skill.act("down",60);
window.events.blur();
assert.equal(events.at(-1),"reset");
skill.act("up",60,330,300);assert.equal(casts(),2);
// Releasing the movement thumb must preserve an independently held spell.
stick.act("down",71,490,300);skill.act("down",72);
stick.act("up",71);assert.equal(events.at(-1),"walk,0,0,0");
skill.act("move",72,399,300);
assert.equal(events.at(-1),"cancel");
skill.act("up",72,394,300);assert.equal(casts(),2);
skill.act("down",73);skill.act("move",73,400,300);
skill.act("move",73,345,300);skill.act("up",73,345,300);
assert.equal(events.at(-1),"skill,0,750,0");
el("attack").act("down",80);skill.act("down",81);
skill.act("cancel",81);el("attack").act("up",80);
window.LegionReceive(JSON.stringify({...frame,battle:false}));
assert(el("pad").hidden);assert.equal(events.at(-1),"reset");
window.LegionReceive(JSON.stringify({...frame,charges:[2,-1,-1]}));
assert.match(skill.children[2].textContent,/×2/);
skill.act("down",98);stick.act("down",99,530,300);
document.hidden=true;document.events.visibilitychange();
assert.deepEqual(events.slice(-4),["cancel","walk,0,0,0","reset","background"]);
const beforeHidden=casts();skill.act("up",98);assert.equal(casts(),beforeHidden);
console.log("Passed: visibility pause, target and range, charges, frame warnings, simultaneous move and aim, drag distance, cancel, tap, stop, attack, upgrade and HUD exit");

window.events.pagehide();document.events.freeze();assert.equal(events.at(-1),"background");
document.hidden=false;window.events.pageshow();document.events.resume();
assert.deepEqual(events.slice(-2),["reset","foreground"]);

// A background transition can fire several overlapping lifecycle events.
// Preserve manual pause and only offer a resume action for an interrupted match.
Object.assign(sandbox,{canvas:{focus(){}},measured:0,previousRate:0});
vm.runInNewContext(read("gallery.js").toString(),sandbox);
const lanes=JSON.parse(read("gallery.js").toString().match(/const lanes=(.+);/)[1]);
const heroesByLane=Object.values(lanes).flat();
assert.equal(heroesByLane.length,66);
assert.deepEqual(new Set(heroesByLane),new Set(looks.map(x=>x.hero)));
assert.equal(el("roles").children.length,6);
const orders=JSON.parse(JSON.parse(fs.readFileSync(__dirname+"/Runtime/LegionProfiles.cs","utf8").split("Data = ")[1].split(";")[0])).rows;
const items=JSON.parse(fs.readFileSync(__dirname+"/Runtime/ArmoryRules.cs","utf8").split('@"')[1].split('}")')[0].replaceAll('""','"')+"}").items;
assert.deepEqual(new Set(orders.map(x=>x.id)),new Set(heroesByLane));
const matchSource=fs.readFileSync(__dirname+"/Runtime/LegionMatch.cs","utf8");
const routes=new Map();
for(const [,args] of matchSource.matchAll(/Route\((".*?")\);/g)){
  const [id,...plan]=JSON.parse("["+args+"]");
  assert(!routes.has(id)&&heroesByLane.includes(id));
  routes.set(id,plan);
}
const shopItems=new Map(items.map(item=>[item.id,item]));
function verifyRecipe(id,owned,visiting=new Set()){
  assert(shopItems.has(id)&&!visiting.has(id),"Broken recipe at "+id);
  assert(!owned.has(id),"Recommended item would consume an earlier goal "+id);
  visiting.add(id);
  for(const child of shopItems.get(id).ingredients)verifyRecipe(child,owned,visiting);
  visiting.delete(id);
}
for(const hero of orders){
  const plan=routes.get(hero.id)??hero.plan;
  assert.equal(plan.length,6);
  assert.equal(new Set(plan).size,6);
  const owned=new Set();
  for(const id of plan){verifyRecipe(id,owned);owned.add(id);}
  assert.equal(plan.filter(id=>id.startsWith("42")).length,1,hero.id);
  if(hero.id==="430")assert.equal(plan[0],"133002");
  assert(hero.levels.every(i=>Number.isInteger(i)&&i>=0&&i<3));
}
console.log("Passed: lane filters and build/level recommendations for all 66 heroes");
const update=st=>window.updateLobby(st,230*1048576);
update({menu:false,playing:true,paused:false});
window.recordPause();update({menu:false,playing:false,paused:true});
assert(!el("wake").hidden);
el("wake").onclick();assert(el("wake").hidden);assert.equal(events.at(-1),"resume");
update({menu:false,playing:false,paused:true});
window.recordPause();update({menu:false,playing:false,paused:true});assert(el("wake").hidden);
update({trialSeconds:900,elapsed:420,hits:3160,fps:0,p95:54,managed:11,paused:true});
assert.match(el("trialStrip").textContent,/已暂停/);
update({trialSeconds:900,playing:true,elapsed:899,hits:7000,fps:19,p95:62,managed:13});
update({trialSeconds:900,playing:true,elapsed:900,hits:7010,fps:20,p95:53,managed:11});
update({paused:true});
assert.match(el("trialStrip").textContent,/完成 15:00.*7010.*19 FPS.*62 ms.*13 MiB/);
update({menu:true});assert(el("trialStrip").hidden);
console.log("Passed: repeated lifecycle events, manual pause, 15-minute results");

// Check per-window deduplication and pause causes without conflating a paused
// frame with a performance sample. This fixture is separate from the browser run.
Object.assign(sandbox,{previousRate:30,timerPacing:false,timerStarts:0,performance:{now:()=>Date.now()}});
for(const id of ["reportBody","reportDialog"])el(id).replaceChildren=function(){this.children=[]};
el("reportDialog").showModal=()=>{el("reportDialog").open=true};
vm.runInNewContext(read("report.js").toString(),sandbox);
const record=(elapsed,sample,extra={})=>window.recordMatch({trialSeconds:1800,elapsed,playing:true,
  paused:false,frames:44,fps:29,p95:45,slow:67,stalls:0,managed:12,hits:elapsed,sample,...extra},208*1048576);
record(590,1,{stalls:1});record(591,1,{stalls:1});
record(592,1,{playing:false,paused:true,pauseReason:"hidden",frames:0,fps:0});
record(593,1,{playing:false,paused:true,pauseReason:"hidden",frames:0,fps:0});
record(600,2,{meanWork10:146,meanLogic10:14,slow:118,peakMs:599864,workMs:37,logicMs:12,brainMs:7,visionMs:1,gcOnPeak:2,units:112,fx:8});record(1800,3);
assert(!el("reportOpen").hidden);el("reportOpen").onclick();
assert.match(el("reportSummary").textContent,/暂停 1 次.*3 个采样窗口/);
assert.match(el("reportEvents").textContent,/9:52 切到后台.*10:00 恢复/);
assert.equal(el("reportBody").children[0].children[4].textContent,1);
assert.equal(el("reportBody").children[1].children[3].textContent,118);
assert.deepEqual(Array.from(el("reportBody").children[1].children,c=>c.textContent).slice(8,17),[599864,37,81,12,7,1,2,112,8]);
assert.deepEqual(Array.from(el("reportBody").children[1].children,c=>c.textContent).slice(18,22),[600,45,14.6,1.4]);
console.log("Passed: match report deduplication, pause causes and minute boundaries");

el("reportDialog").close=()=>{el("reportDialog").open=false};
window.recordMatch({paused:true,menu:false});assert(!el("reportOpen").hidden);
window.recordMatch({menu:true});assert(el("reportOpen").hidden);assert(!el("reportDialog").open);

record(0,1,{natural:true,rounds:0,wins:0,cs:0,casts:0,groupTicks:0});
record(600,2,{natural:true,rounds:1,wins:1,cs:15,casts:43,groupTicks:90});
record(1200,3,{natural:true,rounds:2,wins:1,cs:39,casts:81,groupTicks:170});
record(1800,4,{natural:true,rounds:2,wins:1,cs:60,casts:97,groupTicks:250,focusTicks:34,ccDeferrals:19,fx:22,peels:9,
  prepareMs:509,prepareWorst:70,prepareStage:"绘制小地图",openingMs:32,openingAt:2350});
el("reportOpen").onclick();
assert.match(el("reportSummary").textContent,/已结束 2 局.*蓝方胜 1.*补兵 60.*施法 97.*团战决策 250/);
assert.match(el("reportSummary").textContent,/集火决策 34.*控制延后 19.*采样帧 176.*活动特效采样峰值 22.*高负载窗口 1/);
assert.match(el("reportSummary").textContent,/保护后排 9.*准备 509 ms.*绘制小地图 70 ms.*首分钟最慢帧 32 ms.*2\.35 秒/);
assert.match(el("reportEvents").textContent,/第 1 局结束，蓝方胜.*第 2 局结束，红方胜/);
console.log("Passed: consecutive natural 5v5 matches report both winners and cumulative activity");
