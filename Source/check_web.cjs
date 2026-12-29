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
  if(name==="framework")assert(raw.includes("LegionReceive"));
}
assert.equal(total,build.bytes);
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
const stick=el("stick"),skill=el("skills").firstElementChild.firstElementChild;
stick.act("down",11,520,300);
skill.act("down",22);
assert(events.includes("aim,0,0,0"));
skill.act("move",22,330,300);
assert(events.includes("aim,0,500,0"));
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
stick.act("up",11);assert.equal(events.at(-1),"reset");
el("attack").act("down",12);el("attack").act("up",12);assert.equal(events.at(-1),"attack");
el("skills").firstElementChild.lastElementChild.onclick();assert.equal(events.at(-1),"plus,0");
stick.act("down",54,400,300);skill.act("down",60);
window.events.blur();
assert.equal(events.at(-1),"reset");
skill.act("up",60,330,300);assert.equal(casts(),2);
window.LegionReceive(JSON.stringify({...frame,battle:false}));
assert(el("pad").hidden);assert.equal(events.at(-1),"reset");
console.log("Passed: simultaneous move and aim, drag distance, cancel, tap, stop, attack, upgrade and HUD exit");
