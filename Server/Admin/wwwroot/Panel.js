'use strict';
(() => {
const $ = id => document.getElementById(id);
const node = (tag, css, ...children) => {
  const n = document.createElement(tag);
  if (css) n.className = css;
  n.append(...children.filter(c => c != null));
  return n;
};
const div = (css, ...children) => node('div', css, ...children);
const text = (value, css) => node('span', css, value);
const hint = value => node('small', null, value);
const title = value => node('h2', null, value);
const paths = {
  grid:'M3 3h7v7H3z M14 3h7v7h-7z M3 14h7v7H3z M14 14h7v7h-7z',
  users:'M16 21v-2a4 4 0 0 0-4-4H6a4 4 0 0 0-4 4v2 M13 7a4 4 0 1 1-8 0 4 4 0 0 1 8 0 M16 3a4 4 0 0 1 0 8 M18 15q4 1 4 5',
  pulse:'M2 12h5l3-9 4 18 3-9h5',
  plus:'M16 21v-2q0-4-4-4H6q-4 0-4 4v2 M13 7a4 4 0 1 1-8 0 4 4 0 0 1 8 0 M16 10h6M19 7v6',
  mail:'M3 4h18v16H3z M3 5l9 8 9-8',
  send:'M22 2 2 10l8 4 4 8z M10 14 22 2',
  star:'m12 2 3 6 7 1-5 5 1 7-6-3-6 3 1-7-5-5 7-1z',
  shield:'M12 2 3 6v5q0 7 9 11 9-4 9-11V6z M12 7v9 M8 11h8',
  sword:'M2 3h4l13 13-3 3L2 6z M13 21l8-8 M18 18l4 4 M22 3h-4l-4 4 M22 3v3l-5 5 M7 13l-3 3 3 3 3-3 M2 13l9 9 M6 18l-4 4',
  gem:'M3 9 7 3h10l4 6-9 12z M3 9h18 M12 21 8 9l4-6 4 6-4 12',
  cup:'M6 3h12v6a6 6 0 0 1-12 0z M6 5H2q0 7 5 7 M18 5h4q0 7-5 7 M12 15v6 M8 21h8',
  cart:'M2 3h3l3 13h11l3-9H6 M11 20a1 1 0 1 1-2 0 1 1 0 0 1 2 0 M19 20a1 1 0 1 1-2 0 1 1 0 0 1 2 0',
  map:'M3 5 9 3l6 2 6-2v16l-6 2-6-2-6 2z M9 3v16 M15 5v16',
  logs:'M4 2h12l4 4v16H4z M9 9h4 M9 13h7 M9 17h7',
  wallet:'M20 6H5a2 2 0 0 1 0-4h12v4 M3 4v16h17V6 M21 11h-6v5h6z',
  spark:'m10 4 2 6 6 2-6 2-2 6-2-6-6-2 6-2z M19 2v5M16.5 4.5h5M19 17v5M16.5 19.5h5',
  search:'M18 10a7.5 7.5 0 1 1-15 0 7.5 7.5 0 0 1 15 0 M16 16l6 6',
  realm:'M3 4h18v6H3z M3 14h18v6H3z M7 7h1 M7 17h1',
  menu:'M3 6h18 M3 12h18 M3 18h18',close:'M5 5l14 14 M5 19 19 5',
  exit:'M10 3H4v18h6 M9 12h13 M17 7l5 5-5 5',
  refresh:'M21 10a9 9 0 0 0-17-2 M3 3v6h6 M3 14a9 9 0 0 0 17 2 M21 21v-6h-6',
  download:'M12 2v13 M7 10l5 5 5-5 M3 15v6h18v-6',
  right:'M9 5l7 7-7 7',left:'M15 5l-7 7 7 7',add:'M4 12h16 M12 4v16',
  copy:'M8 8h13v13H8z M4 16H3V3h13v1',
  eye:'M2 12Q12-4 22 12 12 28 2 12 M15 12a3 3 0 1 1-6 0 3 3 0 0 1 6 0',
  box:'M2 7 12 2l10 5v10l-10 5-10-5z M2 7l10 5 10-5M12 12v10',
  error:'M12 3 2 21h20z M12 10v4 M12 17v.2'
};
function svg(tag, attributes, value) {
  const s = document.createElementNS('http://www.w3.org/2000/svg',tag);
  for (const [k,v] of Object.entries(attributes)) s.setAttribute(k,v);
  if (value != null) s.textContent = value;
  return s;
}
function icon(name) {
  const s = svg('svg',{viewBox:'0 0 24 24',fill:'none',stroke:'currentColor','stroke-linecap':'round','stroke-linejoin':'round','stroke-width':1.75,'aria-hidden':true});
  s.append(svg('path',{d:paths[name]}));
  return s;
}
function button(label, fn, css = '', glyph) {
  const b = node('button',css,glyph && icon(glyph),label);
  b.type = fn ? 'button' : 'submit';
  if (fn) b.onclick = fn;
  return b;
}
function field(name, input) { return node('label','field',name,input); }
function input(placeholder, type='text') {
  const n = node('input');
  n.type=type; n.placeholder=placeholder; n.setAttribute('aria-label',placeholder);
  return n;
}
const option = (label,value) => new Option(label,value);
const number = n => Number(n).toLocaleString('zh-CN');
const dateFmt = new Intl.DateTimeFormat('zh-CN',{timeZone:'Asia/Shanghai',year:'numeric',month:'2-digit',day:'2-digit',hour:'2-digit',minute:'2-digit',second:'2-digit',hour12:false});
function fmt(v) {
  if (v == null || v === '') return '—';
  if (typeof v === 'boolean') return v ? '是' : '否';
  if (typeof v === 'number') return number(v);
  if (typeof v === 'string' && /^\d{4}-\d\d-\d\dT/.test(v) && !isNaN(Date.parse(v))) return dateFmt.format(new Date(v));
  return String(v);
}
const routes = {
  overview:['运营总览','grid'], players:['玩家档案','users'], mail:['邮件记录','mail'], compose:['投递中心','send'],
  heroes:['英雄','star'], equipment:['装备','shield'], artifacts:['神器','gem'], arena:['竞技场','cup'],
  battles:['竞技场战斗','sword'], dungeons:['副本战斗','map'], summons:['召唤记录','spark'],
  shop:['商店订单','cart'], wallet:['召唤货币流水','wallet'], audit:['操作日志','logs']
};
function link(route, css, ...children) {
  const a=node('a',css,...children); a.href='#'+route;
  a.onclick=e=>{e.preventDefault(); go(route);};
  return a;
}
let csrf = '', current = '', realm = '', filter = '', page=1, size=20, toastTimer;
let viewTask, detailTask, resize, draftTarget='', mailState;
function notify(message) {
  const toast=$('toast');
  timerClear();
  toast.textContent=message;
  toast.hidden=false;
  toastTimer=setTimeout(timerClear,3200);
}
function timerClear(){clearTimeout(toastTimer);$('toast').hidden=true;}
function clearSession(message='') {
  csrf=''; viewTask?.abort(); resize?.disconnect(); $('detail').close();
  current=''; filter=''; realm=''; draftTarget=''; mailState=null;
  menu(false);$('app').hidden=true; $('view').replaceChildren(); $('tools').replaceChildren();
  $('login').hidden=false; $('credentials').reset(); $('lookup').reset(); $('password').type='password';
  $('reveal').setAttribute('aria-label','显示密码');
  $('credentials').querySelector('[type=submit]').disabled=false;
  $('loginError').textContent=message;
  $('password').focus();
}
async function request(path,{method='GET',body,signal}={}) {
  const headers = {Accept:'application/json'};
  if (method !== 'GET') {
    headers['Content-Type']='application/json';
    if (csrf) headers['X-Admin-CSRF']=csrf;
  }
  const timeout=AbortSignal.timeout(path.startsWith('mail/') ? 95000 : 30000);
  let response,data;
  try {
    response=await fetch('/api/'+path,{method,headers,body:body && JSON.stringify(body),cache:'no-store',
      credentials:'same-origin',signal:signal ? AbortSignal.any([signal,timeout]) : timeout});
    data=response.status===204 ? {} : await response.json();
  } catch {
    throw new Error(timeout.aborted ? '响应超时，请核实处理结果后重试。' : '无法连接本机后台，请检查服务是否已启动。');
  }
  if (!response.ok) {
    if (response.status===401 && csrf) clearSession('登录已过期，请重新登录。');
    throw new Error(data?.error || '请求失败（'+response.status+'）');
  }
  return data;
}
function authenticate(data) {
  if (!data.authenticated || !data.csrf) return clearSession();
  csrf=data.csrf;
  $('credentials').reset(); $('login').hidden=true; $('app').hidden=false;
  $('realm').replaceChildren(option('全部区服',''));
  go(location.hash.slice(1) || 'overview');
}
$('credentials').onsubmit=async e=>{
  e.preventDefault();
  const submit=e.currentTarget.querySelector('[type=submit]');
  if (submit.disabled) return;
  submit.disabled=true; $('loginError').textContent='';
  try { authenticate(await request('session',{method:'POST',body:{password:$('password').value}})); }
  catch(err){clearSession(err.message);}
  finally{submit.disabled=false;}
};
$('reveal').onclick=()=>{
  const password=$('password');
  password.type=password.type==='password'?'text':'password';
  $('reveal').setAttribute('aria-label',password.type==='password'?'显示密码':'隐藏密码');
};
$('logout').onclick=async()=>{
  try { await request('session',{method:'DELETE'}); clearSession(); }
  catch(err){if(csrf)notify(err.message);}
};
function menu(open) {
  $('app').classList.toggle('open',open);
  $('menu').setAttribute('aria-expanded',String(open));
}
$('menu').onclick=()=>menu(true);
$('shade').onclick=()=>menu(false);
$('lookup').onsubmit=e=>{e.preventDefault();go('players',$('lookup').querySelector('input').value.trim());};
$('realm').onchange=()=>{realm=$('realm').value;page=1;render();};
document.addEventListener('keydown',e=>{
  if (!csrf || $('detail').open) return;
  if (e.key==='Escape') menu(false);
  if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase()==='k') {
    e.preventDefault(); $('lookup').querySelector('input').select();
  }
});
for(const [id,name] of Object.entries({reveal:'eye',menu:'menu',logout:'exit',close:'close',realmBox:'realm',lookup:'search'})) $(id).prepend(icon(name));
$('port').textContent=location.port;
for(const [id,[name,key]] of Object.entries(routes)){
  const group={overview:'工作台',heroes:'游戏数据',summons:'经济与审计'}[id];
  if(group) $('navigation').append(node('h3',null,group));
  $('navigation').append(link(id,'',icon(key),name));
}
function go(route,query=''){
  if (!csrf) return;
  menu(false);
  if(!Object.hasOwn(routes,route)) route='overview';
  if (current==='compose' && mailState?.busy) {notify('正在处理投递，请稍候。');return;}
  $('detail').close();
  if(location.hash!=='#'+route) history.pushState(null,'','#'+route);
  current=route;filter=query;page=1;
  $('lookup').reset();
  $('realmBox').hidden=route==='compose';
  document.querySelectorAll('nav a').forEach(a=>{
    if(a.hash==='#'+route) a.setAttribute('aria-current','page');
    else a.removeAttribute('aria-current');
  });
  window.scrollTo(0,0); render();
}
window.onhashchange=()=>go(location.hash.slice(1));
function blank(message, retry){
  return div('empty card',icon(retry?'error':'box'),message,retry && button('重新加载',retry));
}
async function render(){
  viewTask?.abort(); resize?.disconnect();
  viewTask=new AbortController();
  const {signal}=viewTask;
  const name=routes[current][0];
  $('path').textContent=$('pageTitle').textContent=name;
  document.title=name+' · AstralOath';
  $('subtitle').textContent='';
  $('tools').replaceChildren();
  if(current!=='compose') $('tools').append(button('刷新',render,'','refresh'));
  const view=$('view');
  view.replaceChildren();view.setAttribute('aria-busy','true');
  const delay=setTimeout(()=>view.append(div('empty','正在读取数据…')),350);
  signal.addEventListener('abort',()=>clearTimeout(delay),{once:true});
  try{
    if(current==='overview'){
      const data=await request('overview?'+new URLSearchParams({realm}),{signal});
      if(!signal.aborted) dashboard(data);
    }else if(current==='compose'){
      const catalog=await request('mail/catalog',{signal});
      if(!signal.aborted) compose(catalog,signal);
    }else{
      const result=await request('list/'+current+'?'+new URLSearchParams({q:filter,realm,page,size}),{signal});
      if(!signal.aborted) {
        // A direct link may bypass overview and its realm list.
        insertRealms(result.rows.map(r=>r.realm));
        listing(result);
      }
    }
  }catch(err){
    if(!signal.aborted)view.replaceChildren(blank(err.message,render));
  }finally{
    clearTimeout(delay);
    if(!signal.aborted)view.removeAttribute('aria-busy');
  }
}
function insertRealms(realms){
  const select=$('realm');
  const visible=new Set([...select.options].map(o=>o.value));
  for(const value of new Set(realms)) if(value && !visible.has(value))select.append(option(value,value));
}
function dashboard({metrics,realms,trend,recent,asOf}){
  insertRealms(realms);
  $('realm').value=realm;
  $('subtitle').textContent='更新于 '+fmt(asOf)+'  ·  北京时间';
  $('tools').append(button('新建邮件',()=>writeTo(''),'primary','send'));
  const badge=(key,color)=>text(icon(key),'badge '+color);
  const metricsRow=div('metrics');
  for(const [i,key,color,route] of [[0,'users','','players'],[1,'pulse','green','audit'],[2,'plus','purple','players'],[4,'sword','gold','battles']]){
    const m=metrics[i];
    metricsRow.append(link(route,'metric',div('',text(m.label,'muted'),div('value',number(m.value),hint(m.unit)),div('hint',m.hint)),badge(key,color)));
  }
  const chart=div(); chart.id='chart';
  const plot=div('card',div('bar',title('近七日玩家趋势'),div('legend',text('活跃玩家'),text('新增玩家'))),chart);
  const actions=div('shortcuts');
  for(const [route,description,color] of [
    ['players','检索账号、资产与养成进度',''],
    ['mail',metrics[3].label+'  ·  '+number(metrics[3].value)+' '+metrics[3].unit,'purple'],
    ['audit',metrics[5].label+'  ·  '+number(metrics[5].value)+' '+metrics[5].unit,'green']
  ]) {
    const label=text(routes[route][0]);
    label.append(hint(description));
    actions.append(link(route,'rowLink',badge(routes[route][1],color),label,icon('right')));
  }
  const all=link('audit','link inline','查看全部',icon('right'));
  const recentCard=div('card',div('bar',title('最近操作'),all),table([
    {key:'at',label:'发生时间'},{key:'name',label:'玩家'},{key:'operation',label:'操作'},{key:'subject',label:'关联对象'}
  ],recent));
  $('view').replaceChildren(metricsRow,div('split',plot,div('card',div('bar',title('快捷入口')),actions)),recentCard);
  resize=new ResizeObserver(()=>drawTrend(chart,trend));
  resize.observe(chart);
}
function drawTrend(host,trend){
  const w=host.clientWidth,h=host.clientHeight;
  if(!w || !trend.length)return;
  const graph=svg('svg',{viewBox:'0 0 '+w+' '+h,role:'img','aria-label':'最近七日活跃与新增玩家趋势'});
  const tip=div('tip');tip.hidden=true;
  const left=42, bottom=h-30, stride=(w-left-22)/Math.max(1,trend.length-1);
  const peak=Math.max(4,...trend.flatMap(d=>[d.active,d.created]));
  const unit=10**Math.floor(Math.log10(peak/4)),step=Math.ceil(peak/4/unit)*unit;
  const x=i=>left+i*stride,y=n=>bottom-n*(bottom-16)/(step*4);
  for(let i=0;i<=4;i++){
    const level=i*step;
    graph.append(svg('line',{x1:left,y1:y(level),x2:w-22,y2:y(level),stroke:'#e3e9f2','stroke-dasharray':'4 4'}),
      svg('text',{x:left-10,y:y(level)+4,'text-anchor':'end'},level>=10000?level/10000+'万':level));
  }
  const grad=svg('linearGradient',{id:'fade',x2:0,y2:1});
  grad.append(svg('stop',{'stop-color':'#487afe','stop-opacity':.21}),svg('stop',{offset:1,'stop-color':'#487afe','stop-opacity':.02}));
  graph.append(grad);
  for(const [key,color] of [['active','#416bea'],['created','#0aa98c']]){
    const points=trend.map((d,i)=>x(i)+','+y(d[key])).join(' ');
    if(key==='active')graph.append(svg('polygon',{points:left+','+bottom+' '+points+' '+x(trend.length-1)+','+bottom,fill:'url(#fade)'}));
    graph.append(svg('polyline',{points,fill:'none',stroke:color,'stroke-width':2.4,'stroke-linejoin':'round'}));
    trend.forEach((d,i)=>graph.append(svg('circle',{cx:x(i),cy:y(d[key]),r:3.4,stroke:color,'stroke-width':2,fill:'white'})));
  }
  trend.forEach((d,i)=>{
    if(w>330||i%2===0)graph.append(svg('text',{x:x(i),y:h-7,'text-anchor':'middle'},d.date.slice(5).replace('-','/')));
    const label=d.date+'\n活跃玩家  '+number(d.active)+'\n新增玩家  '+number(d.created);
    const zone=svg('rect',{x:x(i)-stride/2,y:0,width:stride,height:h,fill:'transparent',tabindex:0,'aria-label':label});
    zone.onpointerenter=zone.onfocus=()=>{tip.hidden=false;tip.textContent=label;tip.style.left=Math.max(0,Math.min(w-122,x(i)-55))+'px';};
    zone.onpointerleave=zone.onblur=()=>tip.hidden=true;
    graph.append(zone);
  });
  host.replaceChildren(graph,tip);
}
function copyButton(value,short=true){
  const raw=String(value);
  const label=short&&raw.length>17 ? raw.slice(0,8)+'…'+raw.slice(-5) : raw;
  const b=button(label,async()=>{
    try{await navigator.clipboard.writeText(raw);b.firstChild.textContent='已复制';setTimeout(()=>b.firstChild.textContent=label,1400);}
    catch{b.firstChild.textContent=raw;}
  },'id');
  b.title='点击复制 '+raw;
  b.append(icon('copy'));
  return b;
}
function cell(key,value,row) {
  if(key==='name' && row.playerId) {
    const name=value || String(row.playerId).slice(0,8);
    const b=button(name,()=>profile(row.playerId,row.realm),'user');
    b.prepend(text(Array.from(name)[0],'avatar'));
    b.title='打开玩家档案';return b;
  }
  if(value && key==='batchId'){
    return div('inline',copyButton(value),button('跟踪',()=>openBatch(value),'link'));
  }
  if(value && /^[0-9a-f]{32}$/i.test(value))return copyButton(value);
  if(key==='status' || key==='registered' || typeof value==='boolean'){
    const label=key==='registered'?(value?'已注册':'游客'):fmt(value);
    const good=['已读','已领取','已注册','成功','是','胜利'];
    const stale=['已过期','否','游客'];
    const warn=['失败','待投递','未领取'];
    return text(label,'token '+(good.includes(label)?'good':stale.includes(label)?'stale':warn.includes(label)?'warn':''));
  }
  return fmt(value);
}
function table(columns,rows,open=false){
  if(!rows.length)return div('empty',icon('box'),'暂无符合条件的记录');
  const head=node('tr',null,...columns.map(c=>node('th',null,c.label)));
  if(open)head.append(node('th',null,'操作'));
  const tbody=node('tbody');
  for(const row of rows){
    const tr=node('tr',null,...columns.map(c=>node('td',null,cell(c.key,row[c.key],row))));
    if(open)tr.append(node('td',null,button('查看档案',()=>profile(row.playerId,row.realm),'link')));
    tbody.append(tr);
  }
  return div('scroll',node('table',null,node('thead',null,head),tbody));
}
function csv(columns,rows,name){
  const escape=v=>{
    const s=String(v??'');
    const safe=/^[\s\u0000-\u001f]*[=+@\-＝＋－＠]|^[\t\r\n]/.test(s) || /^\d{16,}$/.test(s)?"'"+s:s;
    return '"'+safe.replaceAll('"','""')+'"';
  };
  const lines=[columns.map(c=>c.label),...rows.map(r=>columns.map(c=>r[c.key]))];
  const blob=new Blob(['\ufeff',lines.map(row=>row.map(escape).join(',')).join('\r\n')],{type:'text/csv;charset=utf-8'});
  const a=node('a'); a.href=URL.createObjectURL(blob);a.download=name+'.csv';
  a.click(); setTimeout(()=>URL.revokeObjectURL(a.href),1000);
}
function listing({columns,rows,total}){
  const exportPage=button('导出本页',()=>csv(columns,rows,routes[current][0]+'-'+page),'','download');
  exportPage.disabled=!rows.length;$('tools').prepend(exportPage);
  if(current==='mail')$('tools').append(button('新建邮件',()=>writeTo(''),'primary','send'));
  $('subtitle').textContent='共 '+number(total)+' 条记录  ·  北京时间';
  const query=input('搜索玩家昵称、UID 或 ID','search');
  query.maxLength=128;query.value=filter;
  const search=node('form','filters',query,button('搜索',null,'primary'),button('重置',()=>go(current)),hint('点击玩家名称查看档案'));
  search.onsubmit=e=>{e.preventDefault();go(current,query.value.trim());};
  const pages=Math.max(1,Math.ceil(total/size));
  function jump(to){page=to;render();window.scrollTo(0,0);}
  const prev=button('',()=>jump(page-1),'','left');
  prev.disabled=page<=1;prev.setAttribute('aria-label','上一页');
  const next=button('',()=>jump(page+1),'','right');
  next.disabled=page>=pages;next.setAttribute('aria-label','下一页');
  const limit=node('select',null,...[10,20,50,100].map(n=>option(n+' 条 / 页',n)));
  limit.setAttribute('aria-label','每页数量');limit.value=size;
  limit.onchange=()=>{size=Number(limit.value);jump(1);};
  const pager=div('pager',hint('共 '+number(total)+' 条'),div('inline',limit,prev,page+' / '+pages,next));
  $('view').replaceChildren(div('card',search,table(columns,rows,current==='players'),pager));
}
function dialog(name,drawer=false){
  detailTask?.abort();
  detailTask=new AbortController();
  $('detailTitle').textContent=name;
  $('detail').className=drawer?'drawer':'';
  $('body').replaceChildren();
  if(!$('detail').open)$('detail').showModal();
  $('detail').scrollTop=0;
  return detailTask.signal;
}
$('detail').onclose=()=>{
  if($('detail').open)return;
  detailTask?.abort();
  $('body').replaceChildren();
};
$('close').onclick=()=>$('detail').close();
function summary(rows){
  return node('dl',null,...rows.map(({label,value})=>div('',node('dt',null,label),node('dd',null,fmt(value)))));
}
async function profile(id,area){
  const signal=dialog('玩家档案',true);
  try{
    const p=await request('players/'+encodeURIComponent(id)+'?'+new URLSearchParams({realm:area||realm}),{signal});
    if(signal.aborted)return;
    const identity=div('inline wrap',title(p.name||'未命名玩家'),text(p.realm,'token'),hint('UID '+fmt(p.uid)));
    if(!p.registered)identity.append(text('游客 · 暂不可收件','token stale'));
    const send=button('给此玩家发邮件',()=>writeTo(p.playerId),'primary','send');
    if(!p.registered){send.disabled=true;send.title='该游客尚未建立区服档案';}
    const tabs=div('tabbar'), content=div('card');
    $('body').replaceChildren(div('bar',identity,send),div('inline',hint('玩家 ID'),copyButton(id,false)),summary(p.summary),hint('各分类最多显示 20 条。可在相应列表输入玩家 ID 查看更多。'),tabs,content);
    p.sections.forEach(s=>{
      const tab=button(s.title,()=>{
        [...tabs.children].forEach(b=>b.classList.toggle('active',b===tab));
        content.replaceChildren(table(s.columns,s.rows));
      });
      tabs.append(tab);
    });
    tabs.firstChild?.click();
  }catch(err){if(!signal.aborted)$('body').replaceChildren(blank(err.message,()=>profile(id,area)));}
}
function writeTo(playerId){
  draftTarget=playerId;
  go('compose');
}
function rewardList(items){
  if(!items?.length) return hint('无附件');
  return div('chips',...items.map(i=>text(i.name+' × '+number(i.quantity),'token')));
}
function compose(catalog,signal){
  const {realmId,letterTypes,senders,resources,templates}=catalog;
  $('subtitle').textContent='当前区服 '+realmId+'  ·  投递前必须预览并确认';
  const recipients=node('textarea');
  recipients.required=true;recipients.rows=3;recipients.maxLength=2000;
  recipients.placeholder='粘贴 32 位玩家 ID，用空格、逗号或换行分隔';
  recipients.value=draftTarget;
  draftTarget='';
  const template=node('select',null,option('自定义邮件',''),...templates.map((t,i)=>option(t.title,i)));
  const sender=node('select',null,...senders.map(s=>option(s.name,s.id)));
  const type=node('select',null,...letterTypes.map(t=>option(t.bulkEligible?'普通邮件 · 可一键领取':'GM 邮件 · 单独领取',t.id)));
  const days=input('1 至 90','number'); days.min=1;days.max=90;days.value=7;days.required=true;
  const subject=input('最多 120 字');subject.maxLength=120;subject.required=true;
  const message=node('textarea');message.placeholder='输入邮件正文，最多 8,000 字';message.rows=5;message.maxLength=8000;
  const rows=div('attachments');
  const add=button('添加附件',()=>attach(),'link','add');
  function attach(item){
    if(rows.childElementCount>=20)return;
    const resource=node('select',null,...resources.map((r,i)=>option(r.name,i)));
    resource.setAttribute('aria-label','物品');
    if(item)resource.value=resources.findIndex(r=>r.kind===item.kind&&r.key===item.key);
    const quantity=input('数量','number');quantity.required=true;quantity.min=1;
    quantity.value=item?.quantity||1;
    resource.onchange=()=>quantity.max=resources[resource.value].maxQuantity;
    resource.onchange();
    const row=div('attachment',resource,quantity);
    const remove=button('',()=>{row.remove();add.disabled=false;},'icon','close');
    remove.setAttribute('aria-label','移除附件');
    row.append(remove);rows.append(row);add.disabled=rows.childElementCount>=20;
  }
  template.onchange=()=>{
    const t=templates[template.value];
    subject.value=t?.title||'';message.value=t?.body||'';days.value=t?.expiresInDays||7;
    type.value=t?.letterType||letterTypes[0].id;sender.value=t?.senderId||senders[0].id;
    rows.replaceChildren();add.disabled=false;
    t?.attachments.forEach(attach);
  };
  const error=div('error');error.setAttribute('role','alert');
  const preview=button('预览投递',null,'primary','eye');
  const batch=input('32 位投递批次 ID');
  batch.required=true;batch.pattern='[a-fA-F0-9]{32}';batch.maxLength=32;
  const tracker=node('form','card',title('跟踪投递'),batch,button('查询批次',null,'','search'));
  tracker.onsubmit=e=>{e.preventDefault();openBatch(batch.value.trim());};
  const form=node('form','card',title('撰写邮件'),field('模板',template),
    div('fields',field('发件人',sender),field('领取方式',type)),field('邮件标题',subject),
    field('正文',message),div('bar',node('h3',null,'奖励附件'),add),rows);
  form.id='composeForm';
  const target=div('card',title('收件人设置'),field('玩家 ID',recipients),
    hint('限已注册并进入本区服的玩家，最多 50 人。可从玩家档案复制 ID。'),field('有效天数',days),
    div('note','确认后邮件将进入投递队列，请核对每份奖励与收件人数。'),error,preview);
  for(const control of [recipients,days,preview])control.setAttribute('form',form.id);
  const state=mailState={busy:false};
  signal.addEventListener('abort',()=>{if(mailState===state)mailState=null;},{once:true});
  form.onsubmit=async e=>{
    e.preventDefault();
    if(state.busy)return;
    const ids=recipients.value.trim().split(/[\s,，;；]+/).filter(Boolean);
    if(ids.length<1 || ids.length>50 || !ids.every(id=>/^[a-f0-9]{32}$/i.test(id))){
      error.textContent='请提供 1 到 50 个有效的 32 位玩家 ID。';return;
    }
    const attachments=[...rows.children].map(row=>{
      const {kind,key}=resources[row.querySelector('select').value];
      return {kind,key,quantity:Number(row.querySelector('input').value)};
    });
    const draft={title:subject.value.trim(),body:message.value,expiresInDays:Number(days.value),
      letterType:type.value,senderId:sender.value,attachments};
    state.busy=preview.disabled=true;error.textContent='';
    try{
      const data=await request('mail/preview',{method:'POST',body:{realmId,playerIds:ids,draft},signal});
      if(signal.aborted)return;
      previewDelivery(data,ids,batchId=>{
        form.reset();template.onchange();recipients.value='';batch.value=batchId;
      },state);
    }catch(err){error.textContent=err.message;}
    finally{state.busy=preview.disabled=false;}
  };
  $('view').replaceChildren(div('compose',form,div('stack',target,tracker)));
}
function previewDelivery(data,ids,done,state){
  const {mail,previewId,recipientCount,duplicateCount,totalRewards,previewExpiresAt}=data;
  const signal=dialog('确认邮件投递');
  const error=div('error');
  const check=input('已核对收件人和奖励','checkbox');check.style.width='auto';
  const checkLabel=node('label','inline',check,'已核对收件人和奖励总量');
  const cancel=button('返回修改',()=>$('detail').close());
  const confirm=button('确认投递',async()=>{
    if(state.busy || !check.checked)return;
    state.busy=confirm.disabled=cancel.disabled=check.disabled=$('close').disabled=true;
    error.textContent='';
    $('detail').oncancel=e=>e.preventDefault();
    try{
      const result=await request('mail/confirm',{method:'POST',body:{previewId},signal});
      if(signal.aborted)return;
      done(result.batchId);showBatch(result);
    }catch(err){error.textContent=err.message+' 如需重试，请使用当前预览。';}
    finally{
      state.busy=confirm.disabled=cancel.disabled=check.disabled=$('close').disabled=false;
      $('detail').oncancel=null;
    }
  },'primary','send');
  confirm.disabled=true;check.onchange=()=>confirm.disabled=!check.checked;
  const recipients=node('details',null,node('summary',null,'收件人明细'),div('pre',ids.join('\n')));
  $('body').replaceChildren(summary([{label:'实际收件人',value:recipientCount},{label:'重复 ID',value:duplicateCount},
    {label:'有效天数',value:mail.expiresInDays}]),recipients,title(mail.title),hint('发件人  '+mail.senderName),
    div('pre',mail.body),node('h3',null,'每人附件'),rewardList(mail.attachments),
    node('h3',null,'奖励总量'),rewardList(totalRewards),hint('预览有效至 '+fmt(previewExpiresAt)+'（北京时间）'),
    checkLabel,error,div('buttons',cancel,confirm));
}
async function openBatch(id){
  const signal=dialog('投递详情');
  try{
    const result=await request('mail/status/'+encodeURIComponent(id),{signal});
    if(!signal.aborted)showBatch(result);
  }catch(err){if(!signal.aborted)$('body').replaceChildren(blank(err.message,()=>openBatch(id)));}
}
function showBatch(b){
  const signal=dialog('投递详情');
  const error=div('error');
  const reload=button('刷新进度',()=>openBatch(b.batchId),'','refresh');
  const retry=button('重试满箱记录',async()=>{
    if(!window.confirm('仅重新投递该批次中因邮箱已满而失败的邮件，是否继续？'))return;
    retry.disabled=reload.disabled=true;error.textContent='';
    try{
      const result=await request('mail/retry',{method:'POST',body:{batchId:b.batchId},signal});
      if(!signal.aborted)showBatch(result);
    }catch(err){error.textContent=err.message;}
    finally{retry.disabled=reload.disabled=false;}
  },'primary');
  retry.disabled=!b.failedCount;
  $('body').replaceChildren(div('inline wrap',hint('批次 ID'),copyButton(b.batchId,false)),
    summary([['收件人',b.targetCount],['已投递',b.deliveredCount],['待投递',b.pendingCount],['失败',b.failedCount],['已领取',b.claimedCount]]
      .map(([label,value])=>({label,value}))),
    hint('到期时间 '+fmt(b.expiresAt)+'（北京时间）'),
    ...(b.failures||[]).map(reason=>div('note',reason.reason+' × '+number(reason.count))),
    error,div('buttons',reload,retry));
}
request('session').then(authenticate).catch(err=>clearSession(err.message));
})();
