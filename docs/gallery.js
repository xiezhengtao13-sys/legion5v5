"use strict";
(()=>{
  const dlg=el("roster"),catalog=el("catalog"),details=el("details"),review=el("review");
  const missing=["41303","43701","45001","46301"];
  let rows,slots,groups,total,last={},chosen,suspended=false,run,summary="";
  const button=(name,click)=>{
    const b=document.createElement("button");
    b.textContent=name;b.onclick=click;return b;
  };
  function portrait(row){
    const i=slots.get(row.skin),face=document.createElement("i");
    if(row.skin==="44902")face.textContent=row.name[0];
    else face.style.backgroundPosition=(i%13*100/12)+"% "+(Math.floor(i/13)*100/12)+"%";
    return face;
  }
  function select(row){
    chosen=row;details.scrollTop=0;
    for(const b of catalog.children)b.setAttribute("aria-pressed",b.dataset.id===row.hero);
    const list=groups.get(row.hero);
    const caption=document.createElement("strong");caption.textContent=row.name+"  /  "+row.hero;
    const body=document.createElement("div");body.className="variants";body.append(caption);details.replaceChildren(body);
    const skins=document.createElement("div");skins.className="skins";
    for(const id of new Set(list.map(x=>x.skin))){
      const look=list.find(x=>x.skin===id);
      const b=button(id.endsWith("00")?"经典":id,()=>select(look));
      b.prepend(portrait(look));b.setAttribute("aria-pressed",row.skin===id);skins.append(b);
    }
    for(const id of missing.filter(x=>x.startsWith(row.hero))){
      const b=button(id+" 缺模型");b.disabled=true;skins.append(b);
    }
    body.append(skins);
    const options=document.createElement("div");options.className="weapons";
    for(const look of list.filter(x=>x.skin===row.skin)){
      const b=button("武器 "+look.weapon,()=>select(look));
      b.setAttribute("aria-pressed",row.index===look.index);options.append(b);
    }
    const use=button("选用并预览",()=>{if(!last.checking){send("look,"+chosen.index);dlg.close()}});
    use.id="useLook";use.disabled=!!last.checking;body.append(options);details.append(use);
  }
  function display(){
    if(!rows||!dlg.open)return;
    const busy=last.checking;
    el("useLook").disabled=review.disabled=busy;
    el("shortRun").disabled=el("longRun").disabled=busy||!last.legion;
    const msg=last.loading || (!last.legion?"请先选择 5v5 分路":last.reviewed?
      "已检查 "+last.reviewed+" 套 · 失败 "+last.failed:"全量约 "+total+" MiB · 按套验证并释放");
    if(el("reviewStatus").textContent!==msg)el("reviewStatus").textContent=msg;
  }
  const search=el("heroSearch");
  function filterHeroes(){
    const q=search.value.trim().toLowerCase();
    let count=0;
    for(const b of catalog.children){
      const list=groups.get(b.dataset.id);
      const match=list.find(x=>x.name.toLowerCase().includes(q)||x.skin.includes(q)||x.hero===q)
        || (missing.some(id=>id.startsWith(b.dataset.id)&&id.includes(q))?list[0]:null);
      b.hidden=!match;
      if(match){
        count++;
        b.onclick=()=>select(match);
        if(q&&count===1)select(match);
      }
    }
    el("noHero").hidden=count>0;
    details.hidden=count===0;
  }
  search.oninput=()=>{if(rows)filterHeroes()};
  el("rosterOpen").onclick=async()=>{
    dlg.showModal();
    if(!rows){
      try{
        el("reviewStatus").textContent="读取造型…";
        const [looks,bundles]=await Promise.all(["looks","index"].map(async name=>{
          const res=await fetch("Heroes/"+name+".json?v=7");
          if(!res.ok)throw Error(name);return res.json();
        }));
        total=Math.ceil(Object.values(bundles).reduce((n,b)=>n+b.bytes,0)/1048576);
        groups=new Map();slots=new Map();
        for(const row of looks){
          if(!groups.has(row.hero))groups.set(row.hero,[]);
          groups.get(row.hero).push(row);
          if(!slots.has(row.skin))slots.set(row.skin,slots.size);
        }
        for(const [id,list] of groups){
          const b=button(list[0].name,()=>select(list[0]));
          b.dataset.id=id;b.prepend(portrait(list[0]));catalog.append(b);
        }
        rows=looks;el("collection").textContent=groups.size+" 位英雄　/　"+slots.size+" 款造型";
      }catch{el("reviewStatus").textContent="图鉴加载失败，请重新打开";return}
    }
    search.value="";filterHeroes();
    select(rows[last.selected]||rows[0]);display();
    catalog.querySelector('[aria-pressed=true]')?.scrollIntoView({block:"nearest"});
  };
  el("rosterClose").onclick=()=>dlg.close();
  dlg.addEventListener("close",()=>canvas.focus({preventScroll:true}));
  dlg.addEventListener("wheel",e=>e.stopPropagation(),{passive:true});
  review.onclick=()=>{if(rows&&!last.checking){review.disabled=true;send("review")}};
  for(const [key,n] of [["shortRun",15],["longRun",30]]){
    el(key).onclick=()=>{
      if(last.legion&&!last.checking){run=null;summary="";window.clearReport?.();dlg.close();send("trial,"+n)}
    };
  }
  // Keep Unity from receiving keyboard shortcuts typed in the search field.
  for(const type of ["keydown","keyup"])search.addEventListener(type,e=>e.stopPropagation());
  window.recordPause=()=>{suspended=!last.menu&&!last.paused&&!!last.playing};
  el("wake").onclick=()=>{suspended=false;el("wake").hidden=true;send("resume");canvas.focus()};
  const time=s=>Math.floor(s/60)+":"+String(s%60).padStart(2,"0");
  window.updateLobby=(st,heap)=>{
    last=st;
    if(el("rosterOpen").hidden===st.menu)el("rosterOpen").hidden=!st.menu;
    if(!st.menu&&dlg.open)dlg.close();
    if(st.menu){suspended=false;display()}
    if(!st.paused&&st.playing&&!document.hidden)suspended=false;
    const waiting=st.paused&&(suspended||["hidden","pagehide","freeze"].includes(st.pauseReason));
    if(el("wake").hidden===waiting)el("wake").hidden=!waiting;
    const strip=el("trialStrip");
    if(st.trialSeconds){
      if(!run)run={peak:0,min:Infinity,max:0,stalled:false};
      if(st.paused||!st.playing||!st.fps&&!st.slow){
        strip.textContent="团战 "+time(st.elapsed)+" / "+time(st.trialSeconds)+(st.paused?" · 已暂停":" · 等待采样");
        strip.hidden=false;
        if(st.elapsed<st.trialSeconds)return;
      }
      run.peak=Math.max(run.peak,st.managed);
      if(st.fps>0)run.min=Math.min(run.min,st.fps);
      if(st.playing && !st.fps && st.slow>=1000)run.stalled=true;
      run.max=Math.max(run.max,st.p95);
      const prefix="团战 "+time(st.elapsed)+" / "+time(st.trialSeconds)+" · "+st.hits+" 命中 · ";
      const msg=prefix+(st.paused?"已暂停":!st.fps&&!st.slow?"正在采样":(st.fps||"<1")+" FPS"+(measured?" · 调度 "+measured+"/"+previousRate:"")+" · P95 "+st.p95+" ms · 托管 "+st.managed+" MiB");
      if(strip.textContent!==msg)strip.textContent=msg;
      if(strip.hidden)strip.hidden=false;
      if(st.elapsed>=st.trialSeconds)summary="完成 "+time(st.elapsed)+" · "+st.hits+" 命中 · 最低 "+(run.stalled?"<1":Number.isFinite(run.min)?run.min:"—")+" FPS · 最差 P95 "+run.max+" ms · 托管峰值 "+run.peak+" MiB · 堆容量 "+Math.round(heap/1048576)+" MiB";
    }else if(st.paused&&summary){strip.hidden=false;strip.textContent=summary}
    else if(!strip.hidden)strip.hidden=true;
  };
})();