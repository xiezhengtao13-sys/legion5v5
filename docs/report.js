"use strict";
// Only the optional stress test is sampled. Keep compact rows in this page,
// never upload them. A minute is grouped by the end of its sampling window.
(()=>{
  const dialog=el("reportDialog"),open=el("reportOpen");
  const causes={hidden:"切到后台",freeze:"页面冻结",pagehide:"离开页面",button:"暂停按钮",escape:"Esc",manual:"手动暂停",complete:"到达测试时长"};
  let run=null;
  window.clearReport=()=>{
    run=null;open.hidden=true;
    if(dialog.open)dialog.close();
    el("reportBody").replaceChildren();
  };
  function begin(limit){
    window.clearReport();
    run={limit,start:performance.now(),elapsed:0,last:-1,pauses:0,events:[],rows:[],minutes:[],maxHeap:0,maxManaged:0,hits:0};
  }
  const seconds=n=>Math.floor(n/60)+":"+String(n%60).padStart(2,"0");
  function event(kind){
    if(run&&run.events.length<100)run.events.push(seconds(run.elapsed)+" "+kind);
  }
  window.recordMatch=(s,heap)=>{
    if(!s.trialSeconds){
      if(run&&s.menu)window.clearReport();
      else if(run&&run.finished&&!s.paused)open.hidden=true;
      return;
    }
    if(!run||run.finished||s.elapsed<run.elapsed)begin(s.trialSeconds);
    run.elapsed=s.elapsed;run.hits=s.hits;
    if(s.natural){
      if((run.rounds??0)<s.rounds)event("第 "+s.rounds+" 局结束，"+(s.wins>(run.wins??0)?"蓝方":"红方")+"胜");
      run.rounds=s.rounds;run.wins=s.wins;
      run.summary=" · 已结束 "+s.rounds+" 局 · 蓝方胜 "+s.wins+" · 测试英雄补兵 "+s.cs+" / 施法 "+s.casts+" / 团战决策 "+s.groupTicks+
        " · 困难 AI 集火决策 "+(s.focusTicks||0)+" / 控制延后 "+(s.ccDeferrals||0)+" / 保护后排 "+(s.peels||0)+" / 多目标区域施法 "+(s.zonePlans||0)+
        (s.prepareMs ? " · 战场准备 "+s.prepareMs+" ms / 最慢批次 "+s.prepareStage+" "+s.prepareWorst+" ms" : "")+
        (s.openingMs ? " · 计时后首分钟最慢帧 "+s.openingMs+" ms（开局 "+(s.openingAt/1000).toFixed(2)+" 秒）" : "");
    }
    if(s.paused!==run.paused){
      if(s.paused){
        run.pauses++;event(causes[s.pauseReason]||"未知暂停");
      }else if(run.paused)event("恢复");
      run.paused=s.paused;
    }
    const now=performance.now();
    if(s.playing&&s.sample!==run.last&&s.frames>0&&!document.hidden){
      run.last=s.sample;
      run.frames=(run.frames||0)+s.frames;
      run.minWidth=Math.min(run.minWidth||Infinity,canvas.width);
      run.maxWidth=Math.max(run.maxWidth||0,canvas.width);
      run.backup=(run.backup||0)+(timerPacing?1:0);
      run.downscaled=(run.downscaled||0)+(canvas.width<1280?1:0);
      run.busy=(run.busy||0)+(s.fx>=18 ? 1 : 0);
      run.maxFx=Math.max(run.maxFx||0,s.fx||0);
      run.stalls=(run.stalls||0)+s.stalls;
      const wasm=Math.round(heap/1048576),m=Math.min(run.limit/60-1,Math.floor(s.elapsed/60));
      const row=run.minutes[m]??={minute:m+1,min:Infinity,p95:0,worst:0,stalls:0,heap:0,managed:0,hits:0};
      if(s.fps<row.min || s.fps===row.min && s.p95>row.low[1])
        row.low=[s.elapsed,s.p95,(s.meanWork10||0)/10,(s.meanLogic10||0)/10,canvas.width];
      row.min=Math.min(row.min,s.fps);row.p95=Math.max(row.p95,s.p95);
      const timing=[s.peakMs||0,s.workMs||0,Math.max(0,s.slow-(s.workMs||0)),s.logicMs||0,s.brainMs||0,s.visionMs||0,s.gcOnPeak||0];
      if(!row.peak||s.slow>row.worst)row.peak=[...timing,s.units||0,s.fx||0,canvas.width];
      row.worst=Math.max(row.worst,s.slow);row.stalls+=s.stalls;
      row.heap=Math.max(row.heap,wasm);row.managed=Math.max(row.managed,s.managed);row.hits=s.hits;
      run.maxHeap=Math.max(run.maxHeap,wasm);run.maxManaged=Math.max(run.maxManaged,s.managed);
      if(run.rows.length<1500)run.rows.push([s.elapsed,Math.round(now-run.start),s.hits,s.fps,s.frames,
        s.p95,s.slow,s.stalls,s.managed,wasm,s.collections,s.units,s.fx,s.shots,canvas.width,canvas.height,previousRate,
        Number(timerPacing),timerStarts,...timing,(s.meanWork10||0)/10,(s.meanLogic10||0)/10]);
    }
    if(s.elapsed>=run.limit){
      run.finished=true;run.duration=Math.round((now-run.start)/1000);
      const end=run.minutes[run.limit/60-1];if(end)end.hits=s.hits;
      open.hidden=false;
    }
  };
  open.onclick=()=>{
    if(!run)return;
    const body=el("reportBody");body.replaceChildren();
    for(const item of run.minutes){
      if(!item)continue;
      const tr=document.createElement("tr");
      for(const value of [item.minute,item.min||"<1",item.p95,item.worst,item.stalls,item.heap,item.managed,item.hits,...item.peak,...item.low]){
        const cell=document.createElement("td");cell.textContent=value;tr.append(cell);
      }
      body.append(tr);
    }
    el("reportSummary").textContent="对局 "+seconds(run.elapsed)+" · 实际 "+seconds(run.duration)+" · 命中 "+run.hits+
      " · 暂停 "+run.pauses+" 次 · "+run.rows.length+" 个采样窗口 · 堆峰值 "+run.maxHeap+" MiB · 托管峰值 "+run.maxManaged+" MiB"+(run.summary||"")+
      " · 采样帧 "+(run.frames||0)+" / 慢帧 "+(run.stalls||0)+" · 活动特效采样峰值 "+(run.maxFx||0)+" / 高负载窗口 "+(run.busy||0)+
      " · 渲染宽度 "+run.minWidth+"–"+run.maxWidth+" px / 低于 1280 的窗口 "+(run.downscaled||0)+" / 备用调度窗口 "+(run.backup||0);
    el("reportEvents").textContent=(run.events.join("  /  ")||"无中途暂停")+"。逐分钟表按采样结束时间归档，首行含入场切换帧。发生时刻与分项对应每分钟最慢帧，时间单位 ms，内存单位 MiB。回调外为帧间隔减回调耗时的估计。战斗含 AI 和视野。GC 为回收次数。末五列对应帧率最低的采样窗口。";
    dialog.showModal();
  };
  el("reportClose").onclick=()=>dialog.close();
  el("reportCSV").onclick=()=>{
    if(!run)return;
    const header="match_s,wall_ms,hits,fps,frames,p95_ms,slowest_ms,frames_ge100ms,managed_MiB,wasm_MiB,gc,units,fx,shots,width,height,cap_fps,timer_active,timer_starts_since_load,peak_at_ms,callback_ms,outside_est_ms,combat_ms,ai_ms,vision_ms,gc_on_peak,mean_callback_ms,mean_combat_ms";
    const url=URL.createObjectURL(new Blob([[header,...run.rows.map(row=>row.join(","))].join("\r\n")],{type:"text/csv"}));
    const link=document.createElement("a");link.href=url;link.download="Legion-"+run.limit/60+"min.csv";link.click();
    setTimeout(()=>URL.revokeObjectURL(url),30000);
  };
})();
