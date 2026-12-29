"use strict";
(()=>{
  const pad=el("pad"),stick=el("stick"),aim=el("aim"),hint=el("hint");
  let enabled=storage.read("touch",handheld?"1":"0")==="1",active=false;
  const padButtons=Array.from("QWE",(letter,i)=>{
    const box=document.createElement("div");box.className="power p"+i;
    box.innerHTML='<button class="spell"><b>'+letter+'</b><span></span><small></small></button><button class="plus" hidden>+</button>';
    el("skills").append(box);
    const btn=box.firstElementChild,plus=box.lastElementChild;
    plus.setAttribute("aria-label","升级 "+letter);
    plus.onclick=()=>send("plus,"+i);
    return {btn,plus,box,letter};
  });
  let walk,spell,repeat,attackId,walkFrame=0;
  function stopWalk(){
    cancelAnimationFrame(walkFrame);walkFrame=0;walk=null;
    stick.firstElementChild.style.transform="";
    send("reset");
  }
  function stopAttack(){clearInterval(repeat);attackId=null;el("attack").classList.remove("pressed")}
  function stopAim(){
    if(spell)spell.btn.classList.remove("pressed");
    spell=null;aim.hidden=true;hint.hidden=true;
  }
  function reset(){stopWalk();stopAttack();stopAim()}
  function sync(){
    document.body.classList.toggle("touchMode",enabled);
    el("touch").setAttribute("aria-pressed",enabled);
    el("touch").textContent=enabled?"触控 ✓":"触控";
    el("touchTip").hidden=!enabled;
    if(window.sceneReady){send("touch,"+Number(enabled));applyQuality()}
    if(!enabled){active=false;pad.hidden=true;reset()}
  }
  window.syncControls=sync;
  el("touch").onclick=()=>{enabled=!enabled;storage.put("touch",Number(enabled));sync()};
  sync();
  window.LegionReceive=raw=>{
    const state=JSON.parse(raw);
    if(!window.sceneReady){window.sceneReady=true;queueMicrotask(sync)}
    const visible=state.battle&&enabled;
    if(!visible||!state.alive){if(active)reset()}
    active=visible&&state.alive;pad.hidden=!visible;
    if(!visible)return;
    pad.classList.toggle("down",!active);
    if(!spell){hint.hidden=!state.note;hint.textContent=(state.note||"").replace("请将鼠标指向敌方英雄、小兵或野怪。","请靠近可见敌人，或拖动技能瞄准")}
    padButtons.forEach(({btn,plus,box,letter},i)=>{
      const cd=state.cooldown[i];
      const name=state.skill[i]||letter;
      const line=cd>0?(cd/10).toFixed(1):cd<0?(-cd)+"级":name.slice(0,4);
      if(btn.children[1].textContent!==line)btn.children[1].textContent=line;
      const level="Lv."+state.rank[i];
      if(btn.children[2].textContent!==level)btn.children[2].textContent=level;
      btn.setAttribute("aria-label",letter+" "+name);
      box.classList.toggle("cool",cd!==0);
      plus.hidden=!state.plus[i];
    });
  };
  function bind(node,start,move,end){
    node.addEventListener("pointerdown",e=>{
      if(!active||e.button!==0)return;
      e.preventDefault();e.stopPropagation();
      node.setPointerCapture(e.pointerId);start(e);
    });
    node.addEventListener("pointermove",e=>{
      if(node.hasPointerCapture(e.pointerId))move(e);
    });
    node.addEventListener("pointerup",e=>end(e,false));
    for(const type of ["pointercancel","lostpointercapture"])
      node.addEventListener(type,e=>end(e,true));
  }
  const clamp=(x,y,r)=>Math.min(1,r/(Math.hypot(x,y)||1));
  const command=(action,i,x,y)=>send([action,i,Math.round(x*1000),Math.round(-y*1000)].join(","));
  function steer(e){
    if(walk?.id!==e.pointerId)return;
    const {x,y,r}=walk,dx=e.clientX-x,dy=e.clientY-y,k=clamp(dx,dy,r);
    walk.dx=dx*k/r;walk.dy=dy*k/r;
    stick.firstElementChild.style.transform="translate("+dx*k+"px,"+dy*k+"px)";
    if(!walkFrame)walkFrame=requestAnimationFrame(()=>{
      walkFrame=0;
      if(walk)command("walk",0,walk.dx,walk.dy);
    });
  }
  bind(stick,e=>{
    if(walk)return;
    const b=stick.getBoundingClientRect();
    walk={id:e.pointerId,x:b.left+b.width/2,y:b.top+b.height/2,r:b.width*.36};
    steer(e);
  },steer,e=>{if(walk?.id===e.pointerId)stopWalk()});
  el("halt").onclick=()=>{reset();send("stop")};
  bind(el("attack"),e=>{
    if(attackId!=null)return;
    attackId=e.pointerId;el("attack").classList.add("pressed");
    send("attack");repeat=setInterval(()=>{if(active&&!spell)send("attack")},470);
  },()=>{},e=>{if(e.pointerId===attackId)stopAttack()});
  function point(e){
    if(spell?.id!==e.pointerId)return;
    const {x,y,r}=spell,dx=e.clientX-x,dy=e.clientY-y,d=Math.hypot(dx,dy);
    const scale=clamp(dx,dy,r);
    spell.dx=d<r*.14?0:dx*scale/r;spell.dy=d<r*.14?0:dy*scale/r;
    spell.cancel=d>r*1.62;
    aim.classList.toggle("cancel",spell.cancel);
    aim.firstElementChild.style.transform="translate("+dx*scale+"px,"+dy*scale+"px)";
    hint.textContent=spell.cancel?"松开取消":d<r*.14?"松开自动施放":"松开施放 · 拖出红圈取消";
  }
  padButtons.forEach(({btn},i)=>bind(btn,e=>{
    if(spell)return;
    const rect=pad.getBoundingClientRect(),r=Math.min(94,rect.width*.10);
    spell={btn,id:e.pointerId,x:e.clientX,y:e.clientY,r};
    Object.assign(aim.style,{width:r*2+"px",height:r*2+"px",left:(e.clientX-rect.left-r)+"px",top:(e.clientY-rect.top-r)+"px"});
    aim.style.setProperty("--radius",r+"px");
    btn.classList.add("pressed");aim.hidden=hint.hidden=false;point(e);
  },point,(e,cancel)=>{
    if(spell?.id!==e.pointerId)return;
    point(e);
    if(active&&!cancel&&!spell.cancel)command("skill",i,spell.dx,spell.dy);
    stopAim();
  }));
  pad.addEventListener("contextmenu",e=>e.preventDefault());
  window.addEventListener("blur",reset);
  document.addEventListener("visibilitychange",()=>{if(document.hidden)reset()});
  window.addEventListener("orientationchange",reset);
})();
