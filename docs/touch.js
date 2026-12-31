"use strict";
(()=>{
  const pad=el("pad"),stick=el("stick"),aim=el("aim"),hint=el("hint"),cancel=el("cancelTarget");
  let enabled=storage.read("touch",handheld?"1":"0")==="1",active=false;
  const powers=Array.from("QWE",(letter,i)=>{
    const box=document.createElement("div");box.className="power p"+i;
    box.innerHTML='<button class="spell"><b>'+letter+'</b><span></span><small></small></button><button class="plus" hidden>升级</button>';
    el("skills").append(box);
    const btn=box.firstElementChild,plus=box.lastElementChild;
    plus.setAttribute("aria-label","升级 "+letter);
    plus.onclick=()=>{if(active)send("plus,"+i)};
    return {btn,plus,box,letter,full:0,name:""};
  });
  let walk=null,spell=null,repeat=0,attackId=null,queued=0,warnUntil=0,banked=0,bankedUntil=0;
  function stopWalk(){
    if(walk)send("walk,0,0,0");
    walk=null;stick.firstElementChild.style.transform="";
    stick.classList.remove("moving");
  }
  function stopAttack(){
    clearInterval(repeat);attackId=null;
    for(const cmd of ["attack","minion","tower"])el(cmd).classList.remove("pressed");
  }
  function stopAim(abort=true){
    if(spell){
      spell.btn.classList.remove("pressed");
      if(abort)send("cancel");
    }
    pad.classList.remove("aiming");
    spell=null;aim.hidden=hint.hidden=cancel.hidden=true;warnUntil=0;
  }
  function reset(){
    cancelAnimationFrame(queued);queued=0;
    stopAttack();stopAim();stopWalk();send("reset");
  }
  function sync(){
    document.body.classList.toggle("touchMode",enabled);
    el("touch").setAttribute("aria-pressed",enabled);
    el("touch").textContent=enabled?"触控 ✓":"触控";el("touchTip").hidden=!enabled;
    if(window.sceneReady){send("touch,"+Number(enabled));applyQuality()}
    if(!enabled){active=false;pad.hidden=true;reset()}
  }
  window.syncControls=sync;
  el("touch").onclick=()=>{enabled=!enabled;storage.put("touch",Number(enabled));sync()};
  sync();
  function guidance(){
    if(!spell)return;
    const {dx,dy,target,valid,meters,why}=spell;
    const distance=Math.min(100,Math.round(100*Math.hypot(dx,dy)));
    const reach=meters>0?(meters/10).toFixed(1)+" 米":"";
    const text=target?"锁定 "+target+(spell.hp>=0?" "+spell.hp+"%":"")+(reach?" · "+reach:""):
      !dx&&!dy?"松开自动施放":(reach||"瞄准 "+distance+"%")+" · 松手施放";
    const message=spell.cancel?"松手取消":valid===false?
      (why==="请将鼠标指向敌方英雄、小兵或野怪。"?"拖向范围内的敌人":why||"当前无法施放"):text;
    if(hint.textContent!==message)hint.textContent=message;
    hint.classList.toggle("warn",spell.cancel||valid===false);
    aim.classList.toggle("invalid",valid===false);
  }
  window.LegionReceive=(raw,heap)=>{
    const state=JSON.parse(raw);
    if(!window.sceneReady){window.sceneReady=true;queueMicrotask(sync)}
    window.recordMatch?.(state,heap);
    sampleQuality(state,heap);
    window.updateLobby?.(state,heap);
    const visible=state.battle&&enabled;
    if(active&&(!visible||!state.alive))reset();
    active=visible&&state.alive;
    if(pad.hidden===visible)pad.hidden=!visible;
    if(!visible)return;
    pad.classList.toggle("down",!active);
    const points=el("skillPoints");
    const available=state.plus.some(Boolean);
    const saved=available?0:state.points||0;
    if(saved!==banked){banked=saved;bankedUntil=Date.now()+2600}
    points.hidden=!active||!state.points||!!spell||(!available&&Date.now()>=bankedUntil);
    if(!points.hidden){
      const caption="技能点 "+state.points+(available?" · 点金色「升级」":" · 已保留，等待等级解锁");
      if(points.textContent!==caption)points.textContent=caption;
    }
    if(spell&&!spell.cancel&&state.aiming&&state.slot===spell.slot){
      spell.target=state.target;spell.hp=state.targetHP;spell.valid=state.valid;spell.why=state.why;spell.meters=state.meters;guidance();
    }else if(!spell&&Date.now()>=warnUntil){
      hint.hidden=!state.note;
      if(state.note){
        hint.classList.remove("warn");
        hint.textContent=state.note.replace("请将鼠标指向敌方英雄、小兵或野怪。","请靠近可见敌人，或拖动技能瞄准");
      }
    }
    powers.forEach((power,i)=>{
      const {btn,plus,box,letter}=power;
      const cd=state.cooldown[i],noMana=!!state.cost?.[i];
      const full=state.skill[i]||letter,slash=full.indexOf("/");
      const name=slash<0?full:full.slice(0,slash);
      const reason=state.blocked?.[i]??(noMana?"资源不足":"");
      const ready=cd===0&&!reason&&active;
      const line=cd>0?(cd/10).toFixed(1):cd<0?(-cd)+"级":reason||name.slice(0,4);
      if(btn.children[1].textContent!==line)btn.children[1].textContent=line;
      const charges=state.charges?.[i];
      const level=cd>0?"冷却中":cd<0?"解锁":ready?(charges>=0?"可用 ×"+charges:"可用")+" · "+state.rank[i]+"级":"Lv."+state.rank[i];
      power.block=cd>0?"冷却中":cd<0?-cd+" 级解锁":reason;
      if(btn.children[2].textContent!==level)btn.children[2].textContent=level;
      if(name!==power.name){btn.setAttribute("aria-label",letter+" "+name);power.name=name;power.full=0;power.last=power.status=undefined}
      power.full=cd>0?Math.max(cd,power.full):0;
      if(cd!==power.last){
        power.last=cd;
        btn.style.setProperty("--cd",cd>0?Math.round(360*cd/power.full)+"deg":"0deg");
      }
      box.classList.toggle("cool",!ready);
      box.classList.toggle("ready",ready);
      if(power.status!==level){
        power.status=level;
        btn.setAttribute("aria-label",letter+" "+name+" "+level);
        btn.setAttribute("aria-disabled",String(!ready));
      }
      if(plus.hidden===state.plus[i])plus.hidden=!state.plus[i];
    });
  };
  function bind(node,start,move,end){
    node.addEventListener("pointerdown",e=>{
      if(!active||e.button!==0)return;
      e.preventDefault();e.stopPropagation();
      node.setPointerCapture(e.pointerId);start(e);
    });
    node.addEventListener("pointermove",e=>{if(node.hasPointerCapture(e.pointerId))move(e)});
    node.addEventListener("pointerup",e=>end(e,false));
    for(const type of ["pointercancel","lostpointercapture"])node.addEventListener(type,e=>end(e,true));
  }
  // Keep visual movement continuous but send only the latest input vector per frame.
  function emit(control,kind,slot,force=false){
    const x=Math.round(control.dx*1000),y=Math.round(-control.dy*1000);
    if(!force&&control.xSent!==undefined&&Math.abs(control.xSent-x)+Math.abs(control.ySent-y)<16&&
       (x!==0||y!==0||(!control.xSent&&!control.ySent)))return;
    control.xSent=x;control.ySent=y;
    send([kind,slot,x,y].join(","));
  }
  function flush(){
    queued=0;
    if(active&&walk)emit(walk,"walk",0);
    if(active&&spell&&!spell.cancel)emit(spell,"aim",spell.slot);
  }
  window.flushLegionInput=()=>{
    if(!queued)return;
    cancelAnimationFrame(queued);flush();
  };
  function schedule(){
    if(!queued)queued=requestAnimationFrame(flush);
  }
  function steer(e,first=false){
    if(walk?.id!==e.pointerId)return;
    const dx=e.clientX-walk.x,dy=e.clientY-walk.y,d=Math.hypot(dx,dy);
    // Separate engage and release thresholds prevent stutter near neutral.
    const k=d<walk.r*(walk.dx||walk.dy ? .075 : .125)?0:Math.min(1,walk.r/d);
    walk.dx=dx*k/walk.r;walk.dy=dy*k/walk.r;
    stick.firstElementChild.style.transform="translate3d("+dx*k+"px,"+dy*k+"px,0)";
    if(first)emit(walk,"walk",0,true);else schedule();
  }
  bind(stick,e=>{
    if(walk)return;
    const b=stick.getBoundingClientRect();
    let x=b.left+b.width/2,y=b.top+b.height/2;
    // Allow a comfortable thumb rest near center without starting a walk.
    if(e.pointerType==="touch" && Math.hypot(e.clientX-x,e.clientY-y)<b.width*.15){
      x=e.clientX;y=e.clientY;
    }
    walk={id:e.pointerId,x,y,r:b.width*.36};
    stick.classList.add("moving");steer(e,true);
  },steer,e=>{if(walk?.id===e.pointerId)stopWalk()});
  el("halt").onclick=()=>{reset();send("stop")};
  for(const cmd of ["attack","minion","tower"])bind(el(cmd),e=>{
    if(attackId!=null||spell)return;
    attackId=e.pointerId;el(cmd).classList.add("pressed");
    send(cmd);repeat=setInterval(()=>{if(active&&!spell)send(cmd)},440);
  },()=>{},e=>{if(e.pointerId===attackId)stopAttack()});
  function point(e,final=false){
    if(spell?.id!==e.pointerId)return;
    const {x,y,r,box}=spell,dx=e.clientX-x,dy=e.clientY-y,d=Math.hypot(dx,dy);
    // Shorten the travel needed toward the display edge, especially on the rightmost spell.
    const roomX=dx<0?x:window.innerWidth-x,roomY=dy<0?y:window.innerHeight-y;
    const limitX=dx&&Number.isFinite(roomX)?(roomX-8)*d/Math.abs(dx):r;
    const limitY=dy&&Number.isFinite(roomY)?(roomY-8)*d/Math.abs(dy):r;
    const radius=Math.max(r*.35,Math.min(r,limitX,limitY));
    const scale=d<r*(spell.manual ? .085 : .15)?0:Math.min(r/radius,r/d);
    spell.manual=scale>0;
    spell.dx=dx*scale/r;spell.dy=dy*scale/r;
    const was=spell.cancel;
    spell.cancel=d>r*(was?1.51:1.62)||Math.hypot(e.clientX-box.x,e.clientY-box.y)<box.r*(was?1.12:1);
    if(was!==spell.cancel || spell.lastX!=null && Math.hypot(spell.lastX-spell.dx,spell.lastY-spell.dy)>.12){
      spell.target=spell.why="";spell.meters=0;spell.valid=undefined;
    }
    spell.lastX=spell.dx;spell.lastY=spell.dy;
    aim.classList.toggle("cancel",spell.cancel);
    cancel.classList.toggle("hot",spell.cancel);
    aim.firstElementChild.style.transform="translate3d("+dx*scale+"px,"+dy*scale+"px,0)";
    aim.lastElementChild.style.transform="rotate("+Math.atan2(dy,dx)+"rad) scaleX("+Math.min(1,d/radius)+")";
    guidance();
    if(spell.cancel&&!was)send("cancel");
    if(!final&&!spell.cancel){
      if(was||spell.xSent===undefined)emit(spell,"aim",spell.slot,true);else schedule();
    }
  }
  powers.forEach(({btn},i)=>bind(btn,e=>{
    if(spell)return;
    if(powers[i].block){
      hint.textContent=powers[i].block;hint.hidden=false;warnUntil=Date.now()+800;
      hint.classList.add("warn");
      return;
    }
    stopAttack();
    const rect=pad.getBoundingClientRect(),r=Math.min(94,rect.width*.10);
    cancel.hidden=false;
    const zone=cancel.getBoundingClientRect();
    spell={btn,slot:i,id:e.pointerId,x:e.clientX,y:e.clientY,r,
      box:{x:zone.left+zone.width/2,y:zone.top+zone.height/2,r:zone.width*.54}};
    Object.assign(aim.style,{width:r*2+"px",height:r*2+"px",left:(e.clientX-rect.left-r)+"px",top:(e.clientY-rect.top-r)+"px"});
    pad.classList.add("aiming");btn.classList.add("pressed");aim.hidden=hint.hidden=false;point(e);
  },point,(e,aborted)=>{
    if(spell?.id!==e.pointerId)return;
    if(aborted){stopAim();return}
    point(e,true);
    const cast=active&&!spell.cancel;
    if(cast)emit(spell,"skill",i,true);
    stopAim(!cast);
  }));
  pad.addEventListener("contextmenu",e=>e.preventDefault());
  for(const type of ["blur","orientationchange","resize"])window.addEventListener(type,reset);
  let away=false;
  function suspend(event){
    if(away)return;
    away=true;reset();window.recordPause?.();
    const why=event?.type;
    send(why==="freeze"||why==="pagehide"?"background,"+why:"background");
  }
  function restore(){
    if(!away||document.hidden)return;
    away=false;reset();window.resetPacing?.();send("foreground");
  }
  document.addEventListener("visibilitychange",()=>document.hidden?suspend():restore());
  document.addEventListener("freeze",suspend);
  document.addEventListener("resume",restore);
  window.addEventListener("pagehide",suspend);
  window.addEventListener("pageshow",restore);
  document.addEventListener("fullscreenchange",reset);
})();
