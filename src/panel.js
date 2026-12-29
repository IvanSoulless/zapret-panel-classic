'use strict';
const $=s=>document.querySelector(s), all=s=>Array.from(document.querySelectorAll(s)), id=k=>document.getElementById(k);
const bridge=window.chrome.webview, send=(op,value)=>bridge.postMessage(JSON.stringify({op,value}));
const names=['FlowLink','Диагностика','Журнал','Настройки'];
const symbols=['M14 2 4 14h7l-1 8 10-12h-7z','M2 12h5l3-8 4 16 3-8h5','M5 3h14v18H5z M9 8h6M9 12h6M9 16h4','M3 6h4m4 0h10M3 18h10m4 0h4M7 4h4v4H7zM13 16h4v4h-4z'];
function change(i){
 all('nav button').forEach((b,j)=>b.setAttribute('aria-current',String(i===j)));
 all('section').forEach((s,j)=>s.hidden=i!==j);
 $('h1').textContent=names[i];$('main').scrollTop=0;
}
names.forEach((name,i)=>{
 const b=document.createElement('button');b.title=name;b.setAttribute('aria-label',name);
 b.innerHTML='<svg viewBox="0 0 24 24" aria-hidden="true"><path d="'+symbols[i]+'"/></svg><span>'+name+'</span>';
 b.onclick=()=>change(i);$('nav').append(b);
});
change(0);
all('[data-op]').forEach(b=>b.onclick=()=>send('panel:'+b.dataset.op));
all('[data-action]').forEach(c=>c.onchange=()=>send('panel:'+c.dataset.action,c.checked));
id('profiles').onchange=e=>send('panel:profile',Number(e.target.value));
id('theme').onchange=e=>send('theme',e.target.selectedIndex);
let items='',previous={};
function log(message){
 const slot=id('events'),line=document.createElement('div'),stamp=document.createElement('time');
 stamp.textContent=new Date().toLocaleTimeString('ru-RU');line.append(stamp,message);slot.prepend(line);
 if(slot.children.length>150)slot.lastChild.remove();
}
let current,lastView='';
function short(v){return (v||'Не проверено').replace(/^ОК · /,'');}
function rank(row){
 const good=[row.discord,row.youtube].map(short).filter(v=>/^\d+ мс$/.test(v)).map(v=>parseInt(v,10));
 return {ok:good.length,ms:good.length?Math.max(...good):Infinity};
}
function rows(){
 if(!current)return;
 const mode=id('sort').value;
 const sorted=[...current.items].sort((a,b)=>{
  if(mode==='best'&&current.recommended){const ar=a.name===current.recommended,br=b.name===current.recommended;if(ar!==br)return ar?-1:1;}
  const x=rank(a),y=rank(b);
  if(mode==='order')return a.id-b.id;
  return (mode==='speed'?x.ms-y.ms||y.ok-x.ok:y.ok-x.ok||x.ms-y.ms)||a.id-b.id;
 });
 const table=$('tbody');table.replaceChildren();
 for(const x of sorted){
  const row=table.insertRow(),cell=row.insertCell(),btn=document.createElement('button');
  btn.textContent=x.name;btn.disabled=!current.canPick;btn.onclick=()=>send('panel:profile',x.id);
  btn.setAttribute('aria-pressed',String(x.id===current.selected));cell.append(btn);
  const stamp=document.createElement('small');stamp.textContent='№'+(x.id+1)+(x.at?' · '+x.at:'');cell.append(stamp);
  for(const k of ['discord','youtube','result']){
   const td=row.insertCell();td.textContent=short(x[k]);if(/^\d+ мс$/.test(td.textContent))td.className='ok';
  }
 }
}
id('sort').onchange=rows;
id('repairRetry').onclick=()=>send('panel:dns-retry');
id('repairNic').onchange=e=>send('panel:dns-pick',e.target.value);
id('repairToggle').onchange=e=>{
 const on=e.target.checked;e.target.checked=!on;
 send(on?'panel:dns-enable':'panel:dns-disable');
};
id('restoreDns').onclick=()=>send('panel:dns-disable');
function render(f){
 if(f.kind!=='shell')return;
 const s=f.zapret;
 const choices=s.repairChoices||[],nic=id('repairNic'),choiceKey=JSON.stringify(choices);
 if(nic.dataset.key!==choiceKey){
  nic.replaceChildren(new Option('Выберите адаптер',''),...choices.map(a=>new Option(a.label,a.id)));
  nic.dataset.key=choiceKey;
 }
 nic.value=s.selectedId||'';nic.hidden=!choices.length;
 nic.disabled=!!(f.fixture||s.repairEnabled||s.repairBusy||s.repairBackup||choices.length===1);
 id('repairHint').textContent=s.diagnosticOnly?'Только диагностика · повторная проверка через две минуты.':'Google DNS для всех программ на адаптере. Перед сменой сети восстановите DNS.';
 id('repairRetry').disabled=!!(f.fixture||s.repairBusy||s.testing||s.probing);
 id('repairToggle').checked=!!s.repairEnabled;
 id('repairToggle').disabled=f.fixture||(!s.repairEnabled&&(s.diagnosticOnly||s.repairBackup||s.repairBusy||s.testing||s.probing||choices.length>1&&!s.selectedId));
 const repairWait=s.testing||s.probing?'Идёт проверка профилей или HTTPS. Дождитесь завершения.':null;
 id('repairState').textContent=(s.repairAdapter?s.repairAdapter+' · ':'')+(s.repairBusy?'Проверка…':repairWait||s.repairText||'Выключено');
 id('restoreDns').hidden=!s.repairBackup;
 id('restoreDns').disabled=f.fixture;

 id('probeLive').hidden=!s.online;
 id('probeLive').textContent=s.measureSource+' · '+(s.measureTime||'Нет замера')+' · '+s.discord+' · '+s.youtube;
 id('scope').textContent=s.measureSource+' · '+(s.measureTime||'Нет замера');
 id('baseTime').textContent=s.directTime||'Нет замера';
 id('baseD').textContent=short(s.baseD);id('baseY').textContent=short(s.baseY);
 id('banner').hidden=!s.showRelease;
 id('bannerTitle').textContent='Доступна FlowLink '+s.releaseTag;
 id('releasePage').hidden=!s.releaseTag||s.showRelease;
 id('dnsMode').textContent=(s.controlDns||'').includes('только панель')?'Google Public DNS · только в панели':'';
 id('sysDns').textContent=s.systemDns||'Не проверено';
 id('altDns').textContent=s.controlDns||'Не использован';
 id('releaseResult').textContent=s.releaseBusy?'Проверяем GitHub Releases…':s.releaseText;
 id('desktopNote').textContent=s.desktopNote;
 id('progress').hidden=!s.testing;
 id('step').textContent='Проверено '+s.completed+' из '+s.total+' · '+s.scanStep;
 id('bar').max=s.total||1;id('bar').value=s.completed||0;

 document.documentElement.dataset.theme=f.theme;
 id('theme').selectedIndex=f.themeMode;
 for(const k of ['headline','subtitle','engine','telegram','proxy'])id(k).textContent=s[k];
 id('power').textContent=s.primary;id('notice').textContent=s.status;
 id('version').textContent=(f.fixture?'Демо · ':'')+f.version;
 id('about').textContent=id('version').textContent;id('build').textContent=s.engine;
 id('live').textContent=s.testing?'Проверка':s.online?'Запущен':'Остановлен';
 id('live').classList.toggle('on',s.online);
 for(const k of ['discord','youtube']){
  const value=(s[k]||'').replace(/^[^·:]*[·:]\s*/,'')||'—';
  id(k).textContent=value;id(k).classList.toggle('on',/\d+ мс/.test(value));
 }
 const enabled={power:s.canPower,probe:s.probing||s.canProbe,quick:s.canQuick,telegram:s.canTelegram,'open-telegram':s.canTelegramOpen,'update-flowseal':s.canUpdateEngine,copy:true,folder:!f.fixture,shortcut:!f.fixture,'release-check':!s.releaseBusy&&!f.fixture,'release-open':!!s.releaseTag&&!f.fixture,'release-hide':true};
 all('[data-op]').forEach(b=>b.disabled=!enabled[b.dataset.op]);
 all('[data-op="probe"]').forEach((b,i)=>b.textContent=s.probing?'Отменить':i?'Проверить HTTPS':'Проверить');
 id('open').hidden=!s.proxyReady;
 for(const [k,op,text,can] of [['search','search','Автоподбор',s.canSearch],['full','full','Полная проверка',s.canFull]]){
  id(k).textContent=s.testing?'Отменить':text;
  id(k).disabled=s.testing?!s.canStop:!can;
  id(k).onclick=()=>send('panel:'+(s.testing?'stop':op));
 }
 all('[data-key]').forEach(b=>{b.checked=s[b.dataset.key];b.disabled=f.fixture});
 const p=id('profiles'),key=JSON.stringify(s.items);
 if(items!==key){
  items=key;p.replaceChildren(new Option('Выберите профиль',-1));p.options[0].disabled=true;
  
  for(const x of s.items){
   p.add(new Option(x.name,x.id));

  }
 }
 current=s;
 const view=key+s.selected+String(s.canPick);
 if(view!==lastView){lastView=view;rows();}
 p.disabled=!s.canPick||!s.items.length;p.value=String(s.selected);
 id('empty').hidden=s.items.length!==0;
 for(const k of ['status','proxy','headline'])if(s[k]&&s[k]!==previous[k])log(s[k]);
 previous=s;
}
bridge.addEventListener('message',e=>render(e.data));
send('ready');
