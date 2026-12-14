'use strict';
// Интерфейс не вычисляет игровые правила: он передаёт приказы в Game.
let game=new Game(),selected=null,buildMode=false,paused=false;
const $=id=>document.getElementById(id);
const unitLabel=u=>(u.worker?'Р':'С')+u.id.slice(1);
const resourceLabel=t=>t==='gold'?'золота':'дерева';
const bar=e=>`<div class="hp"><i style="width:${100*e.health/e.maxHealth}%"></i></div>`;
function tell(text){game.message=text;render();}
function pick(e){selected=e;buildMode=false;game.message=e.name+' выбран'+(e instanceof Unit?'':'о')+'.';render();}
function onCell(p){
  const n=game.resourceAt(p),b=game.buildingAt(p),us=game.unitsAt(p);
  if(buildMode){if(game.orderBuild(selected,p))buildMode=false;render();return;}
  if(n){if(selected instanceof Unit&&selected.worker){if(game.orderGather(selected,n))tell('Приказ: добывать '+resourceLabel(n.type)+'.');else tell('Добыча недоступна.');}else tell('Сначала выбери рабочего.');return;}
  if(b){if(selected instanceof Unit&&b.enemy){game.orderAttack(selected,b);tell('Приказ: атаковать.');return;}if(selected instanceof Unit&&selected.worker&&!b.completed&&!b.enemy){game.orderAssist(selected,b);tell('Приказ: достроить казарму.');return;}pick(b);return;}
  if(us.length){let i=us.indexOf(selected);pick(us[(i+1)%us.length]);return;}
  if(selected instanceof Unit){if(game.orderMove(selected,p))tell('Приказ: идти к клетке.');}else{selected=null;render();}
}
function render(){
  if(selected&&!selected.alive){selected=null;buildMode=false;}
  $('gold').textContent=game.storage.gold;$('wood').textContent=game.storage.wood;$('time').textContent=game.time+' с';$('count').textContent=game.units.filter(u=>u.alive).length;
  $('status').textContent=paused?'Пауза':game.home.alive?'Игра идёт':'База уничтожена';$('pause').textContent=paused?'Продолжить':'Пауза';$('message').textContent=game.message;
  $('board').classList.toggle('build-mode',buildMode);$('board').replaceChildren();
  for(let y=0;y<SIZE;y++)for(let x=0;x<SIZE;x++){
    const p=cell(x,y),n=game.resourceAt(p),b=game.buildingAt(p),us=game.unitsAt(p),u=us[0],btn=document.createElement('button');btn.type='button';btn.className='cell';
    let content='',desc=`Клетка ${x}, ${y}`;
    if(n){btn.classList.add('occupied',n.type==='gold'?'mine':'tree');content=`<span class="icon">${n.type==='gold'?'⛏':'🌲'}</span><span class="label">${n.amount}</span>`;desc+=`, ${n.amount} ${resourceLabel(n.type)}`;}
    else if(b){btn.classList.add('occupied',b.type);content=`<span class="icon">${b.type==='base'?'🏠':b.enemy?'🏴':b.completed?'🏰':'🛠'}</span><span class="label">${b.type==='base'?'База':b.enemy?'Враг':b.completed?'Казарма':b.remainingTime+' с'}</span>${bar(b)}`;desc+=', '+b.name;}
    else if(u){btn.classList.add('occupied');const labels=us.map(unitLabel).join(' ');content=`<span class="icon">${u.worker?'👷':'⚔'}</span><span class="label">${labels}</span>${u.carriedAmount?`<span class="cargo">${u.carriedAmount} ${u.carriedType==='gold'?'з':'д'}</span>`:''}${bar(u)}`;desc+=', '+labels;}
    if(b===selected||us.includes(selected))btn.classList.add('selected');btn.setAttribute('aria-label',desc);btn.innerHTML=`<span class="coord">${x},${y}</span>${content}`;btn.addEventListener('click',()=>onCell(p));$('board').append(btn);
  }
  if(selected instanceof Unit){$('selection').textContent=`${selected.name} ${unitLabel(selected)} · ${selected.health}/${selected.maxHealth} HP · урон ${selected.damage} · ${STATES[selected.state]}${selected.worker?' · груз '+selected.carriedAmount+'/50'+(selected.carriedType?' '+resourceLabel(selected.carriedType):''):''}`;}
  else if(selected instanceof Building){$('selection').textContent=`${selected.name} · ${selected.health}/${selected.maxHealth} HP · ${selected.completed?'Готово':'Строится: '+selected.remainingTime+' с'} · очередь: ${selected.queue.length}${selected.queue.length?', '+selected.queue[0].time+' с до появления':''}`;}
  else $('selection').textContent='Ничего не выбрано.';
  $('build').disabled=!(selected instanceof Unit&&selected.worker&&game.home.alive);$('build').classList.toggle('active',buildMode);$('build').innerHTML=buildMode?'Выбери свободную клетку (отмена — повторное нажатие)':'Построить казарму <small>100 золота · 75 дерева · 8 с</small>';
  $('produce').disabled=!(selected instanceof Building&&selected.completed&&!selected.enemy);$('produce').innerHTML=selected?.type==='base'?'Создать рабочего <small>25 золота · 10 дерева · 3 с</small>':selected?.type==='barracks'?'Создать солдата <small>50 золота · 20 дерева · 5 с</small>':'Произвести юнита';$('stop').disabled=!(selected instanceof Unit);
  $('hurt').disabled=!selected;$('destroy').disabled=!game.home.alive;
  $('units').replaceChildren();for(const u of game.units.filter(u=>u.alive)){const btn=document.createElement('button');btn.className='unit'+(selected===u?' active':'');btn.textContent=`${unitLabel(u)} · ${u.name} — ${STATES[u.state]} (${u.health} HP)`;btn.addEventListener('click',()=>pick(u));$('units').append(btn);}
  $('nodes').replaceChildren();for(const n of game.nodes){const el=document.createElement('div');el.className='node';el.textContent=`${n.type==='gold'?'Рудник':'Дерево '+n.id.slice(4)} · (${n.position.x}, ${n.position.y}) — ${n.amount}${n.available?'':' · исчерпан'}`;$('nodes').append(el);}
}
$('pause').onclick=()=>{paused=!paused;render();};$('step').onclick=()=>{paused=true;game.tick();render();};$('reset').onclick=()=>{if(confirm('Начать заново? Текущий прогресс будет потерян, сохранение останется.')){game=new Game();selected=null;buildMode=false;paused=false;render();}};
$('build').onclick=()=>{buildMode=!buildMode;tell(buildMode?'Выбери свободную клетку для казармы.':'Строительство не назначено.');};$('produce').onclick=()=>{game.queueUnit(selected);render();};$('stop').onclick=()=>{game.idle(selected);buildMode=false;tell('Приказ отменён. Груз сохранён.');};$('enemy').onclick=()=>{if(!game.addEnemy())game.message='Нет свободной клетки для врага.';render();};$('hurt').onclick=()=>{game.damage(selected,90);tell('Выбранная цель получила удар.');};$('destroy').onclick=()=>{if(confirm('Уничтожить главное здание для проверки остановки добычи?')){game.damage(game.home,10000);tell('База разрушена. Добыча остановлена.');}};
$('save').onclick=()=>{try{localStorage.setItem('trial-rts-save-v1',JSON.stringify(game.snapshot()));tell('Игра сохранена.');}catch(e){tell('Сохранить не удалось: '+e.message);}};
$('load').onclick=()=>{try{const raw=localStorage.getItem('trial-rts-save-v1');if(!raw){tell('Сохранения нет.');return;}game=Game.restore(JSON.parse(raw));selected=null;buildMode=false;render();}catch(e){tell('Загрузить не удалось: '+e.message);}};
render();setInterval(()=>{if(!paused){game.tick();render();}},1000);
