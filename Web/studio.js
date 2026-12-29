"use strict";
const $=id=>document.getElementById(id);
const wall=new URLSearchParams(location.search).has("wall"), bridge=window.chrome.webview;
const send=(type,o={})=>bridge.postMessage({type,...o});
const icons={
  folder:"M3 18V6a2 2 0 0 1 2-2h5l3 3h6a2 2 0 0 1 2 2v1M3 18l2-7h17l-2 7a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2Z",
  save:"M4 4h12l4 4v12H4zM8 4v6h7V4M8 20v-6h8v6",
  desktop:"M3 4h18v13H3zM12 17v4M8 21h8", gallery:"M3 5h18v15H3zM3 17l5-5 4 4 3-3 6 5M14 9a1 1 0 1 0 .01 0",
  compare:"M12 3v18M8 6H3v12h5M16 6h5v12h-5", pause:"M9 6v12M15 6v12",play:"M8 5l11 7-11 7z", stop:"M5 5h14v14H5z",
  expand:"M4 9V4h5m6 0h5v5M4 15v5h5m6 0h5v-5",shrink:"M9 4v5H4m11-5v5h5M4 15h5v5m6 0v-5h5",
  wave:"M3 10v4M7.5 6v12M12 3v18M16.5 7v10M21 9v6",
  brush:"m9 14 9-11q4-1 3 3L10 16M9 14c-6-1-3 6-7 6 6 2 11-1 7-6Z",
  reset:"M3.5 4.5v6h6M4 10a8.2 8.2 0 1 1 1 7",undo:"M4 11h11a5 5 0 0 1 0 10h-3M10 5l-6 6 6 6",
  clock:"M21 12a9 9 0 1 1-18 0 9 9 0 1 1 18 0ZM12 7v5l4 2",
  gauge:"M3 18a10 10 0 1 1 18 0zM12 14l5-6",
  eraser:"m4 12 9-9 8 8-10 10H8l-6-6zM7 9l8 8M11 21h10",
  check:"m4 12 5 5L20 6",shield:"M12 3 4 6v6q0 6 8 9 8-3 8-9V6zM8 12l3 3 5-6",
  sky:"M7 18h10a4.5 4.5 0 1 0-1-9A6 6 0 0 0 4 11a3.8 3.8 0 0 0 3 7Z",
  water:"M2 6q2-2 5 0t5 0 5 0 5 0M2 12q2-2 5 0t5 0 5 0 5 0M2 18q2-2 5 0t5 0 5 0 5 0",
  plant:"M4 21 16 9M7 18C-1 5 16 7 20 3q2 17-13 15Z",
  hair:"M3 8h9a3 3 0 1 0-3-3M2 12h17a2.5 2.5 0 1 0-2.5-2.5M5 16h8a2.5 2.5 0 1 1-2.5 2.5",
  whale:"M2 12q1-6 10-3 6 3 7-1l-3-3q4 0 4 2l3-2-2 4q-1 10-13 8-6-1-6-5ZM6 12h.2M10 14q0 4 4 5l-1-4",
  lights:"M10 4q1.5 7 7 8-6 1-7 8-1-7-7-8 6-2 7-8ZM19 2v5m-2.5-2.5h5M19 16v5m-2.5-2.5h5",
  depth:"m2 8 10-5 10 5-10 5zM2 12l10 5 10-5M2 16l10 5 10-5"
};
function svg(name){return '<svg aria-hidden="true" class="ico" viewBox="0 0 24 24"><path d="'+icons[name]+'"/></svg>';}
const channels=[["sky","하늘과 구름",55],["water","물결",64],["plant","풀과 나뭇잎",40],["hair","머리카락",48],["whale","고래 유영",72],["lights","반딧불이",55],["depth","마우스 입체감",45]];
// Built-in scenes that have a place for the clock, weather and music sign.
const hasStation=key=>key==="coast-v2"||key==="pier-v1";
const reduced=matchMedia("(prefers-reduced-motion: reduce)");
const defaults=()=>({...Object.fromEntries(channels.map(([k,,n])=>[k,n])),speed:1,fps:15,clock:hasStation(scene?.key),strokes:[]});
const numeric=(v,lo,hi,d)=>typeof v==="number"&&Number.isFinite(v)?Math.min(hi,Math.max(lo,v)):d;
function parseConfig(o,key=scene?.key){
  const c=defaults();c.clock=hasStation(key); if(!o||typeof o!=="object")return c;
  for(const [key] of channels)c[key]=numeric(o[key],0,100,c[key]);
  if([15,24,30].includes(o.fps))c.fps=o.fps;
  if([.5,1,1.5,2].includes(o.speed))c.speed=o.speed;
  c.clock=o.clock===true;
  let count=0;
  if(Array.isArray(o.strokes)) for(const s of o.strokes.slice(0,500)){
    if(!s||![0,1,2,3].includes(s.channel))continue;
    if(s.reset===true){ c.strokes.push({reset:true,channel:s.channel});continue; }
    if(!Array.isArray(s.points)||s.points.length%2||s.points.some(n=>typeof n!=="number"||!(n>=0&&n<=1)))continue;
    count+=s.points.length;if(count>60000)break;
    c.strokes.push({r:numeric(s.r,.0003,.25,.02),channel:s.channel,erase:s.erase===true,points:s.points});
  }
  return c;
}
let engine,scene,config=defaults(),id=-1,busy=true,applying=false,playing=wall||!reduced.matches,hidden=false;
let generation=0,releaseTimer,restoreSeq=0;
let t=0,last=0,lastUI=0,planned=0,clockTimer,timer,toastTimer,mx=0,my=0,targetX=0,targetY=0,editing=false,comparing=false,erase=false,channel=0,stroke=null,scrub=false;
function toast(msg){
  if(wall)return;
  $("toast").textContent=msg;$("toast").hidden=false;
  clearTimeout(toastTimer);toastTimer=setTimeout(()=>$("toast").hidden=true,4300);
}
function report(e){send("error",{detail:String(e).slice(0,450)});toast("그래픽을 초기화하지 못했어요. WebGL 2 지원을 확인해 주세요.");}
function enter(el){
  if(!reduced.matches&&window.Motion)Motion.animate(el,{opacity:[.45,1],transform:["translateY(4px)","translateY(0px)"]},{duration:.22});
}
function fill(el){el.style.setProperty("--val",100*(el.value-el.min)/(el.max-el.min)+"%");}
let ornaments,clockLive=false;
function placeWidgets(){
  if(wall)return;
  const show=!!ornaments&&!wall&&hasStation(scene?.key)&&!editing&&!comparing;
  $("skyWeather").hidden=!show||!ornaments.weather;
  $("stationPlayer").hidden=!show||!ornaments.music;
  $("skyWeather").classList.toggle("solo",!config.clock);
  $("widgets").disabled=!hasStation(scene?.key);
  $("widgets").title=$("widgets").disabled?"하늘고래역 C와 달빛 바다역에서 음악과 날씨를 설정할 수 있어요":"음악과 날씨 설정";
}
function refreshClock(){
  placeWidgets();
  clearTimeout(clockTimer);
  $("clock").hidden=!config.clock||editing||comparing;
  if($("clock").hidden||(hidden&&!clockLive))return;
  const d=new Date();
  $("hours").textContent=[d.getHours(),d.getMinutes()].map(n=>String(n).padStart(2,"0")).join(":");
  $("date").textContent=d.toLocaleDateString("ko-KR",{month:"long",day:"numeric",weekday:"long"});
  clockTimer=setTimeout(refreshClock,60100-d.getSeconds()*1000);
}
function resize(){
  if(!scene)return;
  const w=$("frame").clientWidth,h=$("frame").clientHeight;
  const ratio=engine.width/engine.height;
  $("art").style.width=wall?"100%":Math.min(w,h*ratio)+"px";
  $("art").style.height=wall?"100%":Math.min(h,w/ratio)+"px";
  // One 1280 x 720 picture unit, to keep the panels inside the painted boards.
  $("art").classList.toggle("boards",scene.key==="pier-v1");
  $("art").style.setProperty("--unit",Math.max($("art").clientWidth/1280,$("art").clientHeight/720)+"px");
  if(!busy)render();
}
function timeUI(){
  $("now").textContent="00:"+String(Math.floor(t)).padStart(2,"0");
  if(!scrub)$("seek").value=t;
  fill($("seek"));
}
function render(){
  if(!scene||hidden||engine.cold)return;
  engine.draw(config,t,mx,my,comparing?-1:editing?channel:-2);
}
function loop(now=performance.now()){
  clearTimeout(timer);
  if(!scene||hidden||busy||!playing||editing||scrub||comparing||engine.cold){last=planned=0;return;}
  const dt=last?Math.min(.12,(now-last)/1000):0;
  t=(t+dt*config.speed)%24;
  last=now;
  const k=1-Math.exp(-dt*7);
  mx+=(targetX-mx)*k;my+=(targetY-my)*k;
  render();
  if(!wall && now-lastUI>80){timeUI();lastUI=now;}
  const step=1000/config.fps;
  planned=Math.max(now,planned+step);
  if(planned<=now)planned=now+step;
  timer=setTimeout(()=>loop(),Math.max(2,planned-performance.now()));
}
function cache(){
  if(!scene||wall||stroke)return;
  try{localStorage.setItem("luma-1-"+scene.key,JSON.stringify(config));}
  catch{toast("자동 저장 공간이 부족해요. 파일로 저장해 주세요.");}
}
function update(){
  for(const [key] of channels){
    $(key).value=config[key];fill($(key));$(key+"Out").textContent=config[key]+"%";
  }
  $("whaleRow").hidden=!engine?.sample;
  $("showClock").checked=config.clock;$("fps").value=config.fps;$("speed").value=config.speed;
  $("play").innerHTML=svg(playing?"pause":"play");
  $("play").title=playing?"일시정지 (Space)":"재생 (Space)";
  $("play").setAttribute("aria-label",$("play").title);
  $("state").textContent=busy?"준비 중":!scene?"이미지 열기":editing?"영역 편집 중":playing?"재생 중":"일시정지";
  $("hint").textContent=editing?"Ctrl+Z로 마지막 칠을 되돌릴 수 있어요.":playing?"미리보기 위로 마우스를 움직여 보세요.":"Space 키로 다시 재생할 수 있어요.";
  $("undo").disabled=!config.strokes.length;
  $("loading").hidden=!busy;
  $("apply").disabled=applying||!scene||busy||editing;
  $("save").disabled=!scene||busy;
  for(const key of ["compare","expand","edit","play","seek"])$(key).disabled=!scene||busy;
  $("animate").setAttribute("aria-pressed",!editing);
  $("edit").setAttribute("aria-pressed",editing);
  $("masks").hidden=!editing;$("tweaks").hidden=editing;
  $("stage").classList.toggle("editing",editing);
  $("brush").hidden=true;
  refreshClock();timeUI();
}
function restart(){
  loop();
  if(!playing||editing||comparing||scrub)render();
}
function finish(){busy=false;if(!wall)update();restart();if(hidden&&!wall)queueRelease();}
function queueRelease(){
  clearTimeout(releaseTimer);
  releaseTimer=setTimeout(()=>{
    if(!hidden||!scene||busy||stroke)return;
    if(!engine.cold)engine.releasePreview();
    if(!editing&&!scrub&&!comparing&&!applying)
      send("park",{id,config,resume:{playing,t,large:document.body.classList.contains("large")}});
  },1400);
}
async function setIdle(paused,clock){
  hidden=paused;clockLive=clock;
  clearTimeout(releaseTimer);
  const seq=++restoreSeq;
  refreshClock();
  if(hidden){
    loop();
    if(!wall)queueRelease();
    return;
  }
  if(!wall&&engine.cold&&scene&&!busy){
    const prior=scene,rev=id;
    document.body.inert=true;
    try{
      if(!await engine.load(prior,()=>seq===restoreSeq&&rev===id&&prior===scene&&!busy))return;
      if(config.strokes.length)engine.rebuild(config.strokes);
    }catch(e){report(e);}
    finally{if(seq===restoreSeq||hidden)document.body.inert=false;}
  }
  restart();
}
async function receive({data:m}){
  switch(m.type){
    case "start":
      id=m.id;busy=true;loop();$("progress").removeAttribute("value");
      $("progressText").textContent="미리보기를 준비하고 있어요";update();break;
    case "progress":
      if(m.id===id){$("progress").value=m.p;$("progressText").textContent=m.text;}
      break;
    case "end":id=m.id;finish();break;
    case "scene":
      if(!wall&&m.id!==id)return;
      try{
        const d=m.scene;
        const token=++generation;
        let prefs=d.project;
        if(!prefs&&(!wall||m.direct))try{
          prefs=JSON.parse(localStorage.getItem("luma-1-"+d.key));
          if(prefs&&d.key==="coast-v2"&&localStorage.getItem("luma-3-migrated")!=="yes")prefs.fps=15;
        }catch{}
        const next=parseConfig(prefs,d.key);
        if(!(await engine.load(d,()=>token===generation&&(wall||m.id===id),wall&&next.fps===15,wall&&next.strokes.length===0)))return;
        scene=d;config=next;
        if((!wall||m.direct)&&scene.key==="coast-v2")try{
          localStorage.setItem("luma-3-migrated","yes");
          if(m.direct)localStorage.setItem("luma-1-"+scene.key,JSON.stringify(config));
        }catch{}
        if(config.strokes.length)engine.rebuild(config.strokes);
        editing=comparing=scrub=false;stroke=null;
        mx=my=targetX=targetY=t=0;
        if(m.resume){
          playing=!!m.resume.playing;t=numeric(m.resume.t,0,24,0);
          if(m.resume.large)full(true);
        }
        if(!wall){
          $("name").textContent=scene.name;$("name").title=scene.name;
          $("kind").hidden=!engine.sample;
          $("dimensions").textContent=engine.width+" × "+engine.height;
        }
        resize();refreshClock();finish();
        if(!wall){enter($("art"));cache();if(scene.manual&&!m.resume){mode(true);toast("자동 분석을 사용할 수 없어 수동 편집을 열었어요. 영역을 선택하고 칠해 주세요.");}}
        else {engine.maps=null;engine.base=null;}
        send("drawn",m.direct?{id:m.id,config,resume:{playing:!reduced.matches,t:0,large:false}}:{id:m.id});
      }catch(e){if(wall||id===m.id){finish();report(e);}}
      break;
    case "idle":await setIdle(m.paused,!!m.clock);break;
    case "theme":
      $("clock").dataset.theme=m.style;
      $("clock").style.setProperty("--station-accent",m.accent);
      break;
    case "dock":$("dock").setAttribute("aria-pressed",String(m.active));break;
    case "widgets":{
      ornaments=m;
      for(const [panel,img] of [["skyWeather",m.city],["stationPlayer",m.sign]]){
        const pic=$(panel).querySelector("img");
        if(img)pic.src=img;else pic.removeAttribute("src");
      }
      document.querySelector('[data-widget="4"]').title=m.info+" · 지역 변경";
      document.querySelector('[data-widget="7"]').title=m.track+" · 재생 소스 선택";
      const play=document.querySelector('[data-widget="1"]');
      play.title=m.playing?"음악 일시정지":"음악 재생";
      play.setAttribute("aria-label",play.title);
      play.disabled=!m.canPlay;
      document.querySelector('[data-widget="0"]').disabled=!m.canPrev;
      document.querySelector('[data-widget="2"]').disabled=!m.canNext;
      placeWidgets();break;
    }
    case "mouse":targetX=m.x;targetY=m.y;break;
    case "toast":toast(m.text);break;
    case "applying":applying=true;update();break;
    case "applied":applying=false;$("stop").hidden=!m.active;update();if(m.active&&hidden)queueRelease();break;
  }
}
function mode(on){
  if(!scene||busy)return;
  editing=on;
  update();render();loop();enter(on?$("masks"):$("tweaks"));
}
function pick(ch){
  channel=ch;
  Array.from($("layers").children).forEach((el,i)=>el.setAttribute("aria-pressed",i===ch));
  render();
}
function changeTool(on){
  erase=on;
  $("erase").setAttribute("aria-pressed",on);$("paint").setAttribute("aria-pressed",!on);
}
function shiftPoint(e){
  const r=$("view").getBoundingClientRect();
  const x=e.clientX-r.left,y=e.clientY-r.top;
  targetX=x/r.width*2-1;targetY=y/r.height*2-1;
  if(!editing)return;
  const b=$("brush");b.hidden=false;
  b.style.width=b.style.height=$("size").value+"px";b.style.left=x+"px";b.style.top=y+"px";
  if(!stroke || stroke.points.length>=6000)return;
  let a=stroke.points,off=a.length;
  const clamp=n=>Math.min(1,Math.max(0,Math.round(n*10000)/10000));
  a.push(clamp(x/r.width),clamp(y/r.height));
  engine.mark(stroke,off);engine.commit();render();
}
function finishStroke(){
  if(!stroke)return;
  config.strokes.push(stroke);stroke=null;
  $("undo").disabled=false;cache();
}
function allowed(){
  if(config.strokes.length>=499||config.strokes.reduce((sum,s)=>sum+(s.points?.length||0),0)>54000){
    toast("편집 기록이 가득 찼어요. 실행 취소 후 다시 칠해 주세요.");return false;
  }return true;
}
function full(on){document.body.classList.toggle("large",on);resize();}
function comparison(on){comparing=on;refreshClock();render();loop();}
function setup(){
  document.querySelectorAll("[data-widget]").forEach(el=>{
    el.onclick=()=>send("widget",{button:Number(el.dataset.widget)});
  });
  for(const el of document.querySelectorAll("[data-icon]")){
    el.insertAdjacentHTML("afterbegin",svg(el.dataset.icon));
    if(!el.textContent)el.setAttribute("aria-label",el.title);
  }
  channels.forEach(([key,label],i)=>{
    const row=document.createElement("div");row.id=key+"Row";
    row.innerHTML='<div class="row"><label for="'+key+'">'+svg(key)+label+'</label><output id="'+key+'Out"></output></div><input id="'+key+'" type="range" min="0" max="100">';
    $("sliders").append(row);
    $(key).oninput=e=>{config[key]=+e.target.value;$(key+"Out").textContent=config[key]+"%";fill(e.target);render();};
    $(key).onchange=cache;
    if(i<4){
      const b=document.createElement("button");b.innerHTML=svg(key)+label;
      b.onclick=()=>pick(i);$("layers").append(b);
    }
  });
  for(const a of ["open","stop","cancel"])$(a).onclick=()=>send(a);
  $("customize").onclick=()=>send("customize");
  $("dock").onclick=()=>send("dock");
  $("sample").onchange=e=>{const choice=e.target.value;e.target.selectedIndex=0;if(choice)send(choice);};
  for(const a of ["save","apply"])$(a).onclick=()=>{cache();send(a,{config});};
  $("apply").onpointerenter=()=>$("hint").textContent="기본 모니터에 적용해요. 작업 표시줄에서 다시 열거나 트레이에서 해제할 수 있어요.";
  $("apply").onpointerleave=()=>{if(!busy&&!editing) $("hint").textContent=playing?"미리보기 위로 마우스를 움직여 보세요.":"Space 키로 다시 재생할 수 있어요.";};
  $("play").onclick=()=>{playing=!playing;update();loop();};
  $("reset").onclick=()=>{config={...defaults(),strokes:config.strokes};update();cache();render();loop();};
  $("seek").onpointerdown=()=>{scrub=true;loop();};
  $("seek").oninput=e=>{t=+e.target.value;timeUI();render();};
  $("seek").onchange=()=>{scrub=false;loop();};
  $("seek").onpointerup=$("seek").onpointercancel=()=>{scrub=false;loop();};
  $("compare").onpointerdown=e=>{e.currentTarget.setPointerCapture(e.pointerId);comparison(true);};
  $("compare").onlostpointercapture=()=>comparison(false);
  $("compare").onkeydown=e=>{if(e.key==="Enter")comparison(true);};
  $("compare").onkeyup=()=>comparison(false);
  $("expand").onclick=()=>full(true);$("collapse").onclick=()=>full(false);
  $("fps").onchange=()=>{config.fps=+$("fps").value;cache();render();loop();};
  $("speed").onchange=()=>{config.speed=+$("speed").value;cache();};
  $("showClock").onchange=()=>{config.clock=$("showClock").checked;cache();refreshClock();};
  $("edit").onclick=()=>mode(true);
  $("animate").onclick=$("done").onclick=()=>mode(false);
  $("paint").onclick=()=>changeTool(false);$("erase").onclick=()=>changeTool(true);
  $("size").oninput=()=>{$("sizeValue").textContent=$("size").value+" px";fill($("size"));};
  $("size").oninput();pick(0);
  $("undo").onclick=()=>{config.strokes.pop();engine.rebuild(config.strokes);render();cache();$("undo").disabled=!config.strokes.length;};
  $("clear").onclick=()=>{
    if(!allowed())return;
    config.strokes.push({channel,reset:true});engine.rebuild(config.strokes);
    $("undo").disabled=false;render();cache();
  };
  $("view").onpointerdown=e=>{
    if(!editing||busy||!allowed())return;
    e.currentTarget.setPointerCapture(e.pointerId);
    stroke={channel,erase:erase||e.button===2,r:Math.min(.25,+$("size").value/2/e.currentTarget.clientWidth),points:[]};shiftPoint(e);
  };
  $("view").onpointermove=shiftPoint;
  $("view").onlostpointercapture=finishStroke;
  $("view").onpointerleave=()=>{targetX=targetY=0;$("brush").hidden=true;};
  document.onkeydown=e=>{
    if(e.repeat)return;
    if(e.key===" "&&(e.target.closest("[data-widget]")||e.target.closest("button")?.matches(":focus-visible")))return;
    const k=e.key.toLowerCase();
    if(e.ctrlKey&&k==="o")$("open").click();
    else if(e.ctrlKey&&k==="s")$("save").click();
    else if(e.ctrlKey&&k==="z"&&editing&&!stroke)$("undo").click();
    else if(k==="escape"){
      if(busy)$("cancel").click();
      else if(document.body.classList.contains("large"))full(false);
      else if(editing)mode(false);
    }else if(!e.ctrlKey&&k==="f"&&scene&&!busy&&!editing)full(!document.body.classList.contains("large"));
    else if(k===" "&&!editing&&e.target.tagName!=="SELECT"&&e.target.type!=="checkbox")$("play").click();
    else return;
    e.preventDefault();
  };
  update();
}
try{
  document.body.classList.toggle("wall",wall);
  engine=new Engine($("view"));
  if(!wall)setup();
  new ResizeObserver(resize).observe($("frame"));
  $("view").addEventListener("webglcontextlost",e=>{
    e.preventDefault();
    // The wallpaper reloads when the driver recovers. Give up only if it does not.
    if(wall)setTimeout(()=>report("WebGL context lost"),10000);
    else toast("그래픽 장치를 다시 연결하고 있어요.");
  });
  $("view").addEventListener("webglcontextrestored",()=>location.reload());
  bridge.addEventListener("message",receive);
  send("ready");
}catch(e){report(e);}
