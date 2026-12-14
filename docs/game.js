/* Браузерная реализация правил из RtsLogic.cs. Не зависит от интерфейса.
   Один вызов tick() — ровно одна секунда симуляции. */
'use strict';
const SIZE = 6;
const cell = (x, y) => ({x, y});
const same = (a,b) => a.x === b.x && a.y === b.y;
const distance = (a,b) => Math.abs(a.x-b.x) + Math.abs(a.y-b.y);
const key = p => `${p.x},${p.y}`;
const inside = p => Number.isInteger(p.x) && Number.isInteger(p.y) && p.x>=0 && p.y>=0 && p.x<SIZE && p.y<SIZE;
const neighbors = p => [cell(p.x+1,p.y),cell(p.x-1,p.y),cell(p.x,p.y+1),cell(p.x,p.y-1)].filter(inside);
const STATES = {idle:'Ожидает приказа', goResource:'Идёт к ресурсу', gather:'Добывает', home:'Несёт груз на базу', goBuild:'Идёт строить', build:'Строит', attack:'Атакует', move:'Идёт к клетке', dead:'Погиб'};

class Resources {
  constructor(){this.gold=0;this.wood=0;}
  // При недостатке хотя бы одного ресурса не списываем ничего.
  spend(gold,wood){if(gold<0||wood<0||this.gold<gold||this.wood<wood)return false;this.gold-=gold;this.wood-=wood;return true;}
}
class ResourceNode {
  constructor(id,type,x,y,amount,time){Object.assign(this,{id,type,position:cell(x,y),amount,gatherTime:time});}
  get available(){return this.amount>0;}
  // Два рабочих используют один и тот же остаток, не копируя ресурс.
  gather(amount){const taken=Math.min(Math.max(0,amount),this.amount);this.amount-=taken;return taken;}
}
class Entity {
  constructor(id,name,position,hp,armor,enemy=false){Object.assign(this,{id,name,position,health:hp,maxHealth:hp,armor,enemy});}
  get alive(){return this.health>0;}
  // Броня не расходуется; здоровье ограничено нулём снизу.
  takeDamage(damage){if(this.alive&&damage>0)this.health=Math.max(0,this.health-Math.max(0,damage-this.armor));}
}
class Building extends Entity {
  constructor(id,type,position){super(id,({base:'Главное здание',barracks:'Казарма',enemy:'Вражеское здание'})[type],position,type==='base'?500:250,40,type==='enemy');this.type=type;this.remainingTime=type==='barracks'?8:0;this.constructionTime=this.remainingTime;this.queue=[];}
  get completed(){return this.remainingTime===0;}
  build(){if(this.alive&&!this.completed)this.remainingTime--;}
}
class Unit extends Entity {
  constructor(id,position,worker=false){super(id,worker?'Рабочий':'Солдат',position,100,worker?0:10);this.worker=worker;this.damage=worker?10:60;this.moveSpeed=1;this.state='idle';this.target=null;this.lastResource=null;this.targetBuilding=null;this.carriedAmount=0;this.carriedType=null;this.gatherElapsed=0;}
  attack(target){if(this.alive&&target?.alive&&this.enemy!==target.enemy&&distance(this.position,target.position)===1)target.takeDamage(this.damage);}
  gatherResource(source){if(!this.worker||!this.alive||this.carriedAmount||!source.available)return;this.carriedAmount=source.gather(50);this.carriedType=this.carriedAmount?source.type:null;}
  deliver(storage){if(!this.alive)return;if(this.carriedType==='gold'||this.carriedType==='wood')storage[this.carriedType]+=this.carriedAmount;this.carriedAmount=0;this.carriedType=null;}
}
class Game {
  constructor(){
    this.storage=new Resources();this.time=0;this.nextId=3;this.message='Выбери рабочего, затем рудник или дерево.';
    this.nodes=[new ResourceNode('mine','gold',5,4,2000,1),...[[1,0],[2,0],[4,0],[5,1]].map(([x,y],i)=>new ResourceNode('tree'+(i+1),'wood',x,y,250,2))];
    this.home=new Building('base','base',cell(1,4));this.buildings=[this.home];this.units=[new Unit('u1',cell(2,4),true),new Unit('u2',cell(1,3),true)];
  }
  resourceAt(p){return this.nodes.find(n=>n.available&&same(n.position,p));}
  buildingAt(p){return this.buildings.find(b=>b.alive&&same(b.position,p));}
  unitsAt(p){return this.units.filter(u=>u.alive&&same(u.position,p));}
  walkable(p){return inside(p)&&!this.resourceAt(p)&&!this.buildingAt(p);}
  canPlace(p){return this.walkable(p)&&!this.unitsAt(p).length;}
  // BFS: ищем первый шаг кратчайшего пути, обходя здания и ресурсы.
  // Для непроходимой цели (например, дерево) ищем соседнюю клетку.
  nextStep(start,goal,adjacent=false){
    if(!inside(start)||!inside(goal))return null;
    const at=p=>adjacent?distance(p,goal)===1:same(p,goal);
    if(at(start))return start;
    const q=[start],seen=new Set([key(start)]),first=new Map();
    for(let i=0;i<q.length;i++)for(const p of neighbors(q[i])){
      if(!this.walkable(p)||seen.has(key(p)))continue;
      seen.add(key(p));first.set(key(p),i===0?p:first.get(key(q[i])));
      if(at(p))return first.get(key(p));q.push(p);
    }
    return null; // Если обхода нет, повторим поиск на следующей секунде.
  }
  moveOne(u,goal,adjacent){const next=this.nextStep(u.position,goal,adjacent);if(next)u.position=next;return adjacent?distance(u.position,goal)===1:same(u.position,goal);}
  idle(u){u.state='idle';u.target=null;u.targetBuilding=null;u.gatherElapsed=0;}
  orderGather(u,node){
    if(!u?.alive||!u.worker||!node?.available||!this.home.alive)return false;
    u.lastResource=node;u.targetBuilding=null;u.target=null;u.gatherElapsed=0;
    if(u.carriedAmount)this.goHome(u);else this.resume(u);return true;
  }
  // Запомненный источник не меняется автоматически. Если исчерпан — ждём приказа.
  resume(u){u.targetBuilding=null;u.gatherElapsed=0;u.target=null;
    if(!this.home.alive||!u.lastResource?.available){this.idle(u);return;}
    u.state=distance(u.position,u.lastResource.position)===1?'gather':'goResource';
  }
  goHome(u){if(!this.home.alive){this.idle(u);return;}u.state='home';if(distance(u.position,this.home.position)===1)this.finishDelivery(u);}
  finishDelivery(u){if(!this.home.alive||distance(u.position,this.home.position)!==1)return;u.deliver(this.storage);if(u.targetBuilding)this.goBuild(u);else this.resume(u);}
  orderBuild(u,p){
    if(!u?.alive||!u.worker||!this.home.alive||!this.canPlace(p)){this.message='Нельзя строить здесь.';return false;}
    if(!this.nextStep(u.position,p,true)){this.message='Нет пути к стройке.';return false;}
    if(!this.storage.spend(100,75)){this.message='Не хватает ресурсов: нужно 100 золота и 75 дерева.';return false;}
    const b=new Building('b'+this.nextId++,'barracks',p);this.buildings.push(b);this.orderAssist(u,b);this.message='Казарма заложена.';return true;
  }
  orderAssist(u,b){if(!u?.alive||!u.worker||!b?.alive||b.enemy||b.completed)return false;
    if(!this.home.alive&&u.carriedAmount){this.idle(u);return false;}
    u.targetBuilding=b;u.target=null;u.gatherElapsed=0;
    if(u.carriedAmount)this.goHome(u);else this.goBuild(u);return true;
  }
  goBuild(u){const b=u.targetBuilding;if(!b?.alive||b.completed){this.resume(u);return;}u.state=distance(u.position,b.position)===1?'build':'goBuild';}
  orderMove(u,p){if(!u?.alive||!this.walkable(p))return false;this.idle(u);u.target=p;u.state='move';return true;}
  orderAttack(u,target){if(!u?.alive||!target?.alive||u.enemy===target.enemy)return false;this.idle(u);u.target=target;u.state='attack';return true;}
  queueUnit(b){if(!b?.alive||!b.completed||b.enemy)return false;const worker=b.type==='base';if(!this.storage.spend(worker?25:50,worker?10:20)){this.message='Недостаточно ресурсов для производства.';return false;}b.queue.push({worker,time:worker?3:5});this.message='Юнит поставлен в очередь.';return true;}
  damage(target,amount){if(target)target.takeDamage(amount);this.handleDeaths();}
  handleDeaths(){
    for(const u of this.units)if(!u.alive){this.idle(u);u.state='dead';u.carriedAmount=0;u.carriedType=null;}
    for(const b of this.buildings)if(!b.alive)b.queue=[];
    // Уничтожение базы останавливает экономику; живые рабочие сохраняют груз.
    if(!this.home.alive)for(const u of this.units)if(u.alive&&['goResource','gather','home'].includes(u.state))this.idle(u);
  }
  addEnemy(){for(let y=0;y<SIZE;y++)for(let x=0;x<SIZE;x++)if(this.canPlace(cell(x,y))){this.buildings.push(new Building('e'+this.nextId++,'enemy',cell(x,y)));this.message='Добавлена вражеская цель.';return true;}return false;}
  tick(){
    this.time++;this.handleDeaths();const worked=new Set();
    // Одно состояние — одно действие в течение секунды.
    for(const u of this.units){if(!u.alive)continue;const n=u.lastResource,b=u.targetBuilding;
      switch(u.state){
        case 'goResource': if(!this.home.alive||!n?.available)this.idle(u);else if(this.moveOne(u,n.position,true)){u.state='gather';u.gatherElapsed=0;}break;
        case 'gather': if(!this.home.alive||!n?.available){this.idle(u);break;}if(distance(u.position,n.position)!==1){u.state='goResource';u.gatherElapsed=0;break;}if(++u.gatherElapsed>=n.gatherTime){u.gatherResource(n);u.gatherElapsed=0;if(u.carriedAmount)this.goHome(u);else this.idle(u);}break;
        case 'home': if(!this.home.alive)this.idle(u);else if(this.moveOne(u,this.home.position,true))this.finishDelivery(u);break;
        case 'goBuild': if(!b?.alive||b.completed)this.resume(u);else if(this.moveOne(u,b.position,true))u.state='build';break;
        case 'build': if(!b?.alive||b.completed){this.resume(u);break;}if(distance(u.position,b.position)!==1){this.goBuild(u);break;}if(!worked.has(b)){worked.add(b);b.build();}if(b.completed)this.resume(u);break;
        case 'attack': {const target=u.target;if(!target?.alive){this.idle(u);break;}if(distance(u.position,target.position)===1){u.attack(target);this.handleDeaths();if(!target.alive)this.idle(u);}else this.moveOne(u,target.position,true);break;}
        case 'move': if(this.moveOne(u,u.target,false))this.idle(u);break;
      }
    }
    for(const u of this.units){if(!u.alive)continue;if(['gather','goResource'].includes(u.state)&&!u.lastResource?.available)this.idle(u);if(u.state==='build'&&u.targetBuilding?.completed)this.resume(u);}
    // Здание производит юнитов только после завершения строительства.
    for(const b of this.buildings){if(!b.alive||!b.completed||!b.queue.length)continue;const job=b.queue[0];job.time=Math.max(0,job.time-1);if(job.time===0){const p=neighbors(b.position).find(p=>this.walkable(p));if(p){this.units.push(new Unit('u'+this.nextId++,p,job.worker));b.queue.shift();}}}
  }
  // Сохранение ссылок по ID, чтобы рабочие после загрузки вернулись к тем же источникам.
  snapshot(){return {version:1,time:this.time,nextId:this.nextId,storage:{...this.storage},nodes:this.nodes.map(n=>({...n})),buildings:this.buildings.map(b=>({...b})),units:this.units.map(u=>({...u,lastResource:u.lastResource?.id??null,targetBuilding:u.targetBuilding?.id??null,target:u.state==='attack'?u.target?.id:u.target})),home:this.home.id};}
  static restore(s){
    if(s?.version!==1||!Array.isArray(s.nodes)||!Array.isArray(s.buildings)||!Array.isArray(s.units))throw Error('Неподдерживаемое сохранение');
    const g=new Game();g.time=s.time;g.nextId=s.nextId;Object.assign(g.storage,s.storage);
    g.nodes=s.nodes.map(n=>Object.assign(Object.create(ResourceNode.prototype),n));g.buildings=s.buildings.map(b=>Object.assign(Object.create(Building.prototype),b));g.units=s.units.map(u=>Object.assign(Object.create(Unit.prototype),u));g.home=g.buildings.find(b=>b.id===s.home);if(!g.home)throw Error('Нет главного здания');
    for(const u of g.units){u.lastResource=g.nodes.find(n=>n.id===u.lastResource)||null;u.targetBuilding=g.buildings.find(b=>b.id===u.targetBuilding)||null;if(u.state==='attack')u.target=[...g.units,...g.buildings].find(e=>e.id===u.target)||null;}
    g.message='Игра восстановлена.';return g;
  }
}
if(typeof module!=='undefined')module.exports={Game,Resources,ResourceNode,Building,Unit,cell,distance,STATES,SIZE};
