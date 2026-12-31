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
  calendar:'M3 5h18v16H3z M3 10h18 M8 3v4 M16 3v4 M8 15h2 M14 15h2',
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
  campaigns:['邮件活动','calendar'],
  heroes:['英雄','star'], equipment:['装备','shield'], artifacts:['神器','gem'], arena:['竞技场','cup'],
  battles:['竞技场战斗','sword'], dungeons:['副本战斗','map'], summons:['召唤记录','spark'], banners:['卡池排期','star'],
  shop:['商店订单','cart'], wallet:['召唤货币流水','wallet'], audit:['操作日志','logs']
};
function link(route, css, ...children) {
  const a=node('a',css,...children); a.href='#'+route;
  a.onclick=e=>{e.preventDefault(); go(route);};
  return a;
}
let csrf = '', current = '', realm = '', filter = '', page=1, size=20, toastTimer;
let viewTask, detailTask, resize, draftTarget='', mailState;
let accountBusy=false;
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
// 切换管理页。route (string) 为目标分类，query (string) 为可选筛选。返回 void，写账号期间保持当前页。
function go(route,query=''){
  if (!csrf || accountBusy) return;
  menu(false);
  if(!Object.hasOwn(routes,route)) route='overview';
  if (mailState?.busy) {notify('正在处理邮件，请稍候。');return;}
  $('detail').close();
  if(location.hash!=='#'+route) history.pushState(null,'','#'+route);
  current=route;filter=query;page=1;
  $('lookup').reset();
  $('realmBox').hidden=['compose','campaigns','banners'].includes(route);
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
      const catalog=await loadCatalog(signal);
      if(!signal.aborted) compose(catalog,signal);
    }else if(current==='campaigns'){
      const [catalog,data]=await Promise.all([loadCatalog(signal),request('mail/campaigns',{signal})]);
      if(!signal.aborted)campaignList(catalog,data.items,signal);
    }else if(current==='banners'){
      await window.renderBanners({signal,request,$,node,div,text,hint,title,icon,button,field,input,option,number,
        fmt,notify,blank,dialog,summary,render,view,tools:$('tools'),subtitle:$('subtitle'),beijingInput,beijingUtc});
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
    {key:'at',label:'发生时间'},{key:'name',label:'玩家'},{key:'detail',label:'操作详情'},
    {key:'operation',label:'操作'},{key:'subject',label:'关联对象'}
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
  if(key==='detail'||key==='rewards')return text(fmt(value),value==='未记录'?'muted':'operation-detail');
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
// 读取档案。id (string) 是玩家编号，area (string?) 是区服。返回 Promise<void>，仅注册玩家可管理账号。
async function profile(id,area){
  const signal=dialog('玩家档案',true);
  try{
    const p=await request('players/'+encodeURIComponent(id)+'?'+new URLSearchParams({realm:area||realm}),{signal});
    if(signal.aborted)return;
    const identity=div('inline wrap',title(p.name||'未命名玩家'),text(p.realm,'token'),hint('UID '+fmt(p.uid)));
    if(!p.registered)identity.append(text(p.hasAccount?'尚未入区 · 暂不可收件':'游客 · 暂不可收件','token stale'));
    const send=button('给此玩家发邮件',()=>writeTo(p.playerId),'primary','send');
    if(!p.registered){send.disabled=true;send.title='尚未建立区服档案';}
    const tabs=div('tabbar'), content=div('card');
    const mailbox=p.hasAccount===true && p.playerId===id && p.registrationEmail
      ?copyButton(p.registrationEmail,false):hint('未绑定邮箱');
    const contact=div('inline wrap account-email',hint('注册邮箱'),mailbox);
    const actions=div('bar',div('inline wrap',hint('玩家 ID'),copyButton(id,false)));
    if(p.hasAccount===true && p.playerId===id && typeof p.uid==='string' && /^\d{10}$/.test(p.uid)){
      actions.append(div('inline',button('重置进度',()=>previewAccount(p,'reset')),
        button('删除账号',()=>previewAccount(p,'delete'),'danger-link')));
    }
    $('body').replaceChildren(div('bar',identity,send),actions,contact,summary(p.summary),hint('各分类最多显示 20 条。可在相应列表输入玩家 ID 查看更多。'),tabs,content);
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
// 从当前玩家档案请求一次性预览。player (object) 为服务端档案，action (string) 为 reset 或 delete。
// 返回 Promise<void>，仅当目标、操作和期限匹配时允许手工确认。
async function previewAccount(player,action){
  const label=action==='reset'?'重置进度':'删除账号';
  const signal=dialog('确认'+label);
  const {playerId,uid}=player;
  const back=button('返回档案',()=>profile(playerId,player.realm));
  const error=div('error');error.setAttribute('role','alert');
  $('body').replaceChildren(hint('正在核对账号…'),back);
  try{
    const data=await request('accounts/preview',{method:'POST',body:{playerId,action},signal});
    if(signal.aborted)return;
    if(data.playerId!==playerId || data.uid!==uid || data.action!==action || !data.token || !data.summary)
      throw new Error('预览与玩家档案不一致，请返回档案重新核对。');
    const expires=Date.parse(data.expiresAt);
    const expired='预览已过期，请返回档案重新核对。';
    if(!(expires>Date.now()))throw new Error(expired);
    const code=input('输入完整 UID');
    code.autocomplete='off';code.inputMode='numeric';code.maxLength=10;
    const submit=button('确认'+label,async()=>{
      if(signal.aborted||accountBusy||code.disabled||code.value!==uid)return;
      if(Date.now()>=expires){invalidate();return;}
      clearTimeout(timer);
      accountBusy=submit.disabled=back.disabled=code.disabled=$('close').disabled=true;
      $('detail').oncancel=e=>e.preventDefault();
      try{
        const result=await request('accounts/execute',{method:'POST',
          body:{playerId,action,token:data.token,confirmUid:code.value},signal});
        if(signal.aborted)return;
        $('detail').close();notify(result.message);render();
      }catch(err){
        if(!signal.aborted)error.textContent=err.message+' 请刷新玩家列表核对处理结果。';
      }finally{
        accountBusy=back.disabled=$('close').disabled=false;
        $('detail').oncancel=null;
      }
    },'danger');
    // 到期禁用当前预览。无参数，返回 void。
    function invalidate(){
      code.disabled=submit.disabled=true;
      error.textContent=expired;
    }
    const timer=setTimeout(invalidate,expires-Date.now());
    signal.addEventListener('abort',()=>clearTimeout(timer),{once:true});
    code.oninput=()=>submit.disabled=code.disabled||code.value!==uid;
    submit.disabled=true;
    $('body').replaceChildren(summary([{label:'玩家',value:data.name||'未命名玩家'},{label:'区服',value:player.realm},
      {label:'公开 UID',value:uid}]),div('account-warning',node('strong',null,'此操作无法撤销'),node('p',null,data.summary)),
      field('核对目标后，输入玩家的 10 位公开 UID',code),hint('预览有效至 '+fmt(data.expiresAt)+'（北京时间）'),
      error,div('buttons',back,submit));
    code.focus();
  }catch(err){
    if(!signal.aborted){error.textContent=err.message;$('body').replaceChildren(error,div('buttons',back));}
  }
}
function writeTo(playerId){
  draftTarget=playerId;
  go('compose');
}
const gearUi={node,div,text,hint,field,input,option};
// signal 随本次导航取消。返回当前区服的附件规则和已登记的图片标签，兼容未开放定制的旧服。
async function loadCatalog(signal){
  const catalog=await request('mail/catalog',{signal});
  if(catalog.equipmentRules){
    const pictures=await request('mail/equipment-icons',{signal});
    catalog.pictures=Array.isArray(pictures)?pictures:[];
  }
  return catalog;
}
function rewardList(items){
  if(!items?.length) return hint('无附件');
  return div('chips',...items.map(i=>i.equipment&&window.mailEquipment.isCustom(i)?
    window.mailEquipment.preview(gearUi,i):text(i.name+' × '+number(i.quantity),'token')));
}
const rewardKinds={currency:'货币',energy:'行动力',material:'材料',hero:'英雄',artifact:'神器',equipment:'装备',bundle:'礼包'};
// 按服务端目录选择单个奖励。resources (object[]) 是可投递物品，choose (Function) 接收选中的资源。
// 返回 void，分页渲染检索结果，关闭时保留原草稿。
function pickReward(resources,choose){
  const signal=dialog('选择邮件附件');
  const search=input('搜索名称或编号','search');
  const category=node('select',null,option('全部类型（'+number(resources.length)+'）',''));
  category.setAttribute('aria-label','物品类型');
  const counts=new Map();
  for(const {kind} of resources)counts.set(kind,(counts.get(kind)||0)+1);
  for(const [kind,count] of counts)
    category.append(option((rewardKinds[kind]||kind)+'（'+number(count)+'）',kind));
  const list=div('reward-options'),count=hint(''),index=text('');
  count.setAttribute('role','status');
  const limit=20;
  let matches=[],offset=0;
  const prev=button('',()=>show(offset-limit),'','left'),next=button('',()=>show(offset+limit),'','right');
  prev.setAttribute('aria-label','物品上一页');next.setAttribute('aria-label','物品下一页');
  // 显示匹配结果。start (number) 为从零开始的物品位置，返回 void。
  function show(start){
    offset=start;
    list.replaceChildren();list.scrollTop=0;
    for(const item of matches.slice(offset,offset+limit)){
      const {kind,name,key}=item;
      const pick=button('',()=>{
        if(signal.aborted)return;
        $('detail').close();choose(item);
      },'reward-choice');
      pick.setAttribute('aria-label','选择 '+name+(kind==='hero'?'':'（'+key+'）'));
      pick.append(text(rewardKinds[kind]||kind,'token'),div('',text(name),kind==='hero'?null:hint(key)),icon('right'));
      list.append(pick);
    }
    if(!matches.length)list.append(blank('没有符合条件的物品。请更换类型或关键词。'));
    prev.disabled=offset===0;next.disabled=offset+limit>=matches.length;
    index.textContent=matches.length?(offset/limit+1)+' / '+Math.ceil(matches.length/limit):'0 / 0';
    count.textContent='共 '+number(matches.length)+' 项';
  }
  // 按名称、编号和类型的全部关键词过滤，切换后回到首页。无参数，返回 void。
  function filterRewards(){
    const words=search.value.trim().toLowerCase().split(/\s+/);
    matches=resources.filter(({kind,name,key})=>{
      if(category.value && category.value!==kind)return false;
      const terms=[name,key,kind,rewardKinds[kind]].join(' ').toLowerCase();
      return words.every(word=>terms.includes(word));
    });
    show(0);
  }
  search.oninput=category.onchange=filterRewards;
  $('body').replaceChildren(div('reward-query',category,search),list,div('pager reward-pages',count,div('inline',prev,index,next)));
  filterRewards();search.focus();
}
// 共用邮件编辑器。catalog (object) 为服务器道具与模板目录，initial (object?) 为已有邮件。
// 返回 object，包含表单、有效天数、模板控件与读取草稿函数。
function draftEditor(catalog,initial){
  const {letterTypes,senders,templates}=catalog;
  const resources=catalog.resources.filter(r=>catalog.equipmentRules||!window.mailEquipment.isCustom(r))
    .map(r=>r.key==='voucher'?{...r,name:'代金券（RMB）'}:r);
  const custom=resources.find(window.mailEquipment.isCustom);
  const template=node('select',null,option('自定义邮件',''),...templates.map((t,i)=>option(t.title,i)));
  const sender=node('select',null,...senders.map(s=>option(s.name,s.id)));
  const type=node('select',null,...letterTypes.map(t=>option(t.bulkEligible?'普通邮件 · 可一键领取':'GM 邮件 · 单独领取',t.id)));
  const days=input('1 至 90','number'); days.min=1;days.max=90;days.value=7;days.required=true;
  const subject=input('最多 120 字');subject.maxLength=120;subject.required=true;
  const message=node('textarea');message.placeholder='输入邮件正文，最多 8,000 字';message.rows=5;message.maxLength=8000;
  const rows=div('attachments'),selections=new Map();
  const invalid=div('error');invalid.setAttribute('role','alert');
  const add=button('添加附件',()=>pickReward(resources,attach),'link','add');
  const createGear=custom?button('定制装备',()=>attach(custom),'','shield'):null;
  function refreshLimit(){
    add.disabled=rows.childElementCount>=20;
    if(createGear)createGear.disabled=add.disabled;
  }
  // 添加附件选择行。item (object) 为要添加的资源或已有附件，返回 void，最多 20 行。
  function attach(item){
    if(rows.childElementCount>=20)return;
    const quantity=input('数量','number');quantity.required=true;quantity.min=1;
    quantity.value=item.quantity??1;
    const resource=button('',()=>pickReward(resources,select),'reward-selected');
    const maximum=hint(''),row=div('attachment',resource,div('reward-count',quantity,maximum));
    // 以类型和编号定位资源。value (object?) 为空表示原奖励已下架，返回 void，更新数量上限和提示。
    const config=div('gear-config');
    function select(value,previous){
      invalid.textContent='';
      config.replaceChildren();
      const editor=window.mailEquipment.isCustom(value)?
        window.mailEquipment.editor(gearUi,catalog.equipmentRules,catalog.pictures??[],previous):null;
      if(editor)config.append(editor.group);
      selections.set(row,{value,quantity,editor});
      const {name,key,kind,maxQuantity}=value??item;
      resource.setAttribute('aria-label','更换 '+(name||'失效物品')+(kind==='hero'?'':'（'+key+'）'));
      resource.replaceChildren(div('',text(value?name:'物品已失效，请更换',value?'':'error'),
        hint(editor?'按本区服装备规则定制':(rewardKinds[kind]||kind)+(kind==='hero'?'':' · '+key))),icon('search'));
      quantity.disabled=!value;quantity.max=maxQuantity??0;
      maximum.textContent=value?'上限 '+number(maxQuantity):'已失效';
    }
    select(window.mailEquipment.isCustom(item)?custom:resources.find(r=>r.kind===item.kind&&r.key===item.key),item.equipment);
    const remove=button('',()=>{selections.delete(row);row.remove();refreshLimit();invalid.textContent='';},'icon','close');
    remove.setAttribute('aria-label','移除附件');
    row.append(remove,config);rows.append(row);refreshLimit();
  }
  // 将 t (object?) 的邮件内容回填到所有控件，无内容时清空。返回 void。
  function populate(t){
    subject.value=t?.title||'';message.value=t?.body||'';days.value=t?.expiresInDays||7;
    type.value=t?.letterType||letterTypes[0].id;sender.value=t?.senderId||senders[0].id;
    rows.replaceChildren();selections.clear();invalid.textContent='';refreshLimit();
    t?.attachments?.forEach(attach);
  }
  template.onchange=()=>populate(templates[template.value]);
  populate(initial);
  const form=node('form','card',title('撰写邮件'),field('模板',template),
    div('fields',field('发件人',sender),field('领取方式',type)),field('邮件标题',subject),
    field('正文',message),div('bar wrap',node('h3',null,'奖励附件'),hint('可选 '+number(resources.length)+' 项 · 最多 20 个附件'),
      div('inline',createGear,add)),rows,invalid);
  form.id='composeForm';
  // 读取邮件内容。无参数，返回 object|null，附件已下架或数量不正确时拒绝提交并提示。
  function readDraft(){
    const attachments=[];
    invalid.textContent='';
    for(const {value,quantity,editor} of selections.values()){
      if(!value){invalid.textContent='请更换或移除已失效的物品。';return null;}
      const amount=Number(quantity.value);
      if(!Number.isSafeInteger(amount)||amount<1||amount>value.maxQuantity){
        invalid.textContent=value.name+' 的数量须为 1 至 '+number(value.maxQuantity)+' 的整数。';return null;
      }
      const attachment={kind:value.kind,key:value.key,quantity:amount};
      if(editor){
        try{attachment.equipment=editor.read();}
        catch(error){invalid.textContent=error.message;return null;}
      }
      attachments.push(attachment);
    }
    return {title:subject.value.trim(),body:message.value,expiresInDays:Number(days.value),
      letterType:type.value,senderId:sender.value,attachments};
  }
  return {form,days,template,readDraft};
}
// 指定玩家投递。catalog (object) 为区服目录，signal (AbortSignal) 表示页面生命周期，返回 void。
function compose(catalog,signal){
  const {realmId}=catalog;
  const {form,days,template,readDraft}=draftEditor(catalog);
  $('subtitle').textContent='当前区服 '+realmId+'  ·  投递前必须预览并确认';
  $('tools').append(button('邮件活动',()=>go('campaigns'),'','calendar'));
  const recipients=node('textarea');
  recipients.required=true;recipients.rows=3;recipients.maxLength=2000;
  recipients.placeholder='粘贴 32 位玩家 ID，用空格、逗号或换行分隔';
  recipients.value=draftTarget;
  draftTarget='';
  const error=div('error');error.setAttribute('role','alert');
  const preview=button('预览投递',null,'primary','eye');
  const batch=input('32 位投递批次 ID');
  batch.required=true;batch.pattern='[a-fA-F0-9]{32}';batch.maxLength=32;
  const tracker=node('form','card',title('跟踪投递'),batch,button('查询批次',null,'','search'));
  tracker.onsubmit=e=>{e.preventDefault();openBatch(batch.value.trim());};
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
    const draft=readDraft();
    if(!draft)return;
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
const triggerNames={
  registeredLogin:'登录发奖 · 每人一次',periodicLogin:'每日登录发奖',once:'定时投递 · 单次',
  daily:'定时投递 · 每日',weekly:'定时投递 · 每周'
};
// 将 utc (string|null) 转换为北京时间的输入值，返回 string，未设置时间时为空串。
function beijingInput(utc){
  return utc?new Date(Date.parse(utc)+8*3600000).toISOString().slice(0,19):'';
}
// 将本地日期控件值 value (string) 固定按 UTC+8 解析，返回 string|null，独立于浏览器时区。
function beijingUtc(value){
  return value?new Date(value+'+08:00').toISOString():null;
}
// 描述触发条件。参数为活动对象，含触发方式、UTC 时间和注册后服务日数，返回供编辑与确认共用的说明文本。
function campaignRule({trigger,startUtc,endUtc,registeredBeforeUtc,registrationDays,registrationFromUtc}){
  const start=startUtc?fmt(startUtc):'指定时间';
  if(trigger==='registeredLogin'){
    const limits=[startUtc&&'严格晚于 '+start,registeredBeforeUtc&&'严格早于 '+fmt(registeredBeforeUtc)].filter(Boolean);
    return (limits.length?'注册时间'+limits.join(' 且 '):'请指定至少一个注册时间边界')+'。'+
      (endUtc?'在 '+fmt(endUtc)+' 前':'活动启用后')+'首次登录时发放，每人一次。'+
      (registeredBeforeUtc?'边界时刻注册的玩家不参与。':'包含符合条件的新注册玩家。');
  }
  const local=beijingInput(startUtc),time=local.slice(11)||'指定时间';
  const weekday=local?'周'+'日一二三四五六'[new Date(local.slice(0,10)+'T00:00:00Z').getUTCDay()]:'首发当天';
  const limit=endUtc?'，到 '+fmt(endUtc)+' 截止（不含）':'，无截止时间';
  if(trigger==='periodicLogin'){
    const audience=registrationFromUtc?'仅限 '+fmt(registrationFromUtc)+' 起（含）注册的玩家。':'';
    const days=registrationDays?'注册当天为第 1 个服务日，仅前 '+registrationDays+' 个服务日有效，未登录不补发。':'';
    return '从 '+start+' 开始，每天 '+time+' 重置。'+audience+days+'玩家在每个周期首次登录时收到一封邮件'+limit+'。';
  }
  if(trigger==='once')return '在 '+start+' 向本区服符合条件的全部玩家投递一次，无需登录。'+(endUtc?'截止于 '+fmt(endUtc)+'（不含）。':'');
  return '从 '+start+' 开始，'+(trigger==='weekly'?'每'+weekday:'每天')+' '+time+' 向本区服符合条件的全部玩家投递，无需登录'+limit+'。';
}
// 显示邮件活动。catalog (object) 是区服邮件目录，items (object[]) 是活动列表，signal (AbortSignal) 随页面结束取消，返回 void。
function campaignList(catalog,items,signal){
  const state=mailState={busy:false};
  signal.addEventListener('abort',()=>{if(mailState===state)mailState=null;},{once:true});
  $('subtitle').textContent='当前区服 '+catalog.realmId+'  ·  北京时间（UTC+8）';
  const add=button('新建活动',()=>editCampaign(catalog,null,signal,state),'primary','add');
  $('tools').append(add);
  const header=node('tr',null,...['活动名称','触发方式','下次执行 / 截止','当前受众','已投递','待投递','状态','操作'].map(label=>node('th',null,label)));
  const body=node('tbody');
  // 操作前读取最新版本。item (object) 是所选行，toggle (boolean) 为真时切换启用状态。返回 Promise<void>。
  async function open(item,toggle){
    if(state.busy)return;
    state.busy=add.disabled=true;
    try{
      const value=await request('mail/campaigns/'+encodeURIComponent(item.id),{signal});
      if(signal.aborted)return;
      if(toggle){
        if(value.version!==item.version||value.enabled!==item.enabled){notify('活动状态有变，请重新核对。');render();return;}
        confirmCampaign(catalog,value,{id:value.id,version:value.version,enabled:!value.enabled},true,state);
      }else editCampaign(catalog,value,signal,state);
    }catch(err){if(!signal.aborted)notify(err.message);}
    finally{state.busy=add.disabled=false;}
  }
  for(const c of items){
    const ended=c.endUtc&&Date.parse(c.endUtc)<=Date.now();
    const finished=c.trigger==='once'&&!c.nextRunUtc;
    const status=ended?text('已截止','token stale'):finished?text('已执行','token stale'):
      c.enabled?text('已启用','token good'):text('已停用','token warn');
    const time=c.trigger==='registeredLogin'?'首次登录时':c.trigger==='periodicLogin'?
      '每日 '+beijingInput(c.startUtc).slice(11)+' 重置':fmt(c.nextRunUtc);
    const row=node('tr',null,node('td',null,node('strong',null,c.name),hint(c.frozen?.title??c.draft.title)),
      node('td',null,triggerNames[c.trigger],c.startUtc?hint((c.trigger==='registeredLogin'?'注册晚于 ':'开始 ')+fmt(c.startUtc)):null,
        c.registeredBeforeUtc?hint('注册早于 '+fmt(c.registeredBeforeUtc)):null,
        c.registrationFromUtc?hint('注册自 '+fmt(c.registrationFromUtc)+'（含）'):null,
        c.registrationDays?hint('注册后前 '+c.registrationDays+' 个服务日'):null),
      node('td',null,time,hint(c.endUtc?'截止 '+fmt(c.endUtc):'无截止时间')),
      node('td',null,fmt(c.eligibleCount)),node('td',null,fmt(c.deliveredCount)),node('td',null,fmt(c.pendingCount)),
      node('td',null,status),node('td',null,div('inline',button('编辑',()=>open(c,false),'link'),
        button(c.enabled?'停用':'启用',()=>open(c,true),'link'))));
    body.append(row);
  }
  const tableArea=items.length?div('scroll',node('table','campaigns',node('thead',null,header),body)):
    div('empty',icon('calendar'),'还没有邮件活动。新建活动可选择登录发奖或定时投递。');
  $('view').replaceChildren(div('card',div('bar wrap',title('全部活动 · '+number(items.length)),
    hint('当前受众随注册和登录情况变化，已投递按邮件封数累计。')),tableArea));
}
// 新建或编辑。catalog (object) 为目录，source (object|null) 为原活动，signal (AbortSignal) 随导航取消，state (object) 防止重复请求。返回 void。
function editCampaign(catalog,source,signal,state){
  const id=source?.id??crypto.randomUUID().replaceAll('-','');
  const {form,days,readDraft}=draftEditor(catalog,source?.frozen??source?.draft);
  const name=input('活动名称');name.required=true;name.maxLength=60;name.value=source?.name??'';
  const trigger=node('select',null,...Object.entries(triggerNames).map(([key,label])=>option(label,key)));
  trigger.setAttribute('aria-label','触发方式');trigger.value=source?.trigger??'registeredLogin';
  const start=input('活动起点','datetime-local'),end=input('活动截止','datetime-local');
  const before=input('注册时间上界','datetime-local'),beforeField=field('注册时间早于（不含）',before);
  const from=input('注册起始时间','datetime-local'),fromField=field('注册时间起（含，选填）',from);
  const span=input('注册后服务日数','number'),spanField=field('注册后服务日数（含注册日，留空不限）',span);
  start.step=end.step=before.step=from.step=span.step=1;
  span.min=1;span.value=String(source?.registrationDays??'');
  from.value=beijingInput(source?.registrationFromUtc);
  before.value=beijingInput(source?.registeredBeforeUtc);
  start.value=beijingInput(source?.startUtc);end.value=beijingInput(source?.endUtc);
  start.disabled=trigger.disabled=before.disabled=!!source?.triggerLocked;
  const startLabel=text(''),endLabel=text(''),rule=div('note');
  const enabled=node('select',null,option('停用 · 仅保存配置','false'),option('启用 · 按规则发放','true'));
  enabled.value=String(source?.enabled??false);enabled.setAttribute('aria-label','保存后状态');
  const preview=button('预览活动',null,'primary','eye'),error=div('error');error.setAttribute('role','alert');
  // 同步时间字段的说明和必填性。无参数，返回 void。
  function updateRule(){
    const login=trigger.value==='registeredLogin',periodic=trigger.value==='periodicLogin';
    startLabel.textContent=login?'注册时间晚于（不含）':trigger.value==='periodicLogin'?'首次重置时间':'首次投递时间';
    endLabel.textContent=login?'登录截止（选填，不含）':'活动截止（选填，不含）';
    start.required=!login;beforeField.hidden=!login;
    fromField.hidden=spanField.hidden=!periodic;
    from.disabled=span.disabled=!periodic||!!source?.triggerLocked;
    span.required=periodic&&!!from.value;
    rule.textContent=campaignRule({trigger:trigger.value,startUtc:beijingUtc(start.value),endUtc:beijingUtc(end.value),
      registrationFromUtc:periodic?beijingUtc(from.value):null,registrationDays:periodic?span.value:null,
      registeredBeforeUtc:login?beijingUtc(before.value):null});
  }
  start.oninput=end.oninput=before.oninput=from.oninput=span.oninput=trigger.onchange=updateRule;updateRule();
  const settings=div('card',div('bar',title('投递规则'),hint('北京时间 UTC+8')),field('活动名称',name),
    field('触发方式',trigger),field(startLabel,start),beforeField,fromField,spanField,field(endLabel,end),rule,
    source?.triggerLocked?hint('此活动的触发方式和时间起点已锁定。'):null,
    div('fields',field('邮件有效天数',days),field('保存后状态',enabled)),error,preview);
  for(const control of [name,trigger,start,before,from,span,end,days,enabled,preview])control.setAttribute('form',form.id);
  $('pageTitle').textContent=source?'编辑邮件活动':'新建邮件活动';
  $('tools').replaceChildren(button('返回活动列表',render,'','left'));
  $('view').replaceChildren(div('compose campaign-editor',form,settings));
  // 只发送预览。e (SubmitEvent) 为表单事件，返回 Promise<void>，确认前不写入活动。
  form.onsubmit=async e=>{
    e.preventDefault();
    if(state.busy||signal.aborted)return;
    const draft=readDraft();
    if(!draft)return;
    const payload={id,version:source?.version??0,name:name.value.trim(),trigger:trigger.value,
      startUtc:source?.triggerLocked?source.startUtc:beijingUtc(start.value),endUtc:beijingUtc(end.value),
      registeredBeforeUtc:trigger.value==='registeredLogin'?
        (source?.triggerLocked?source.registeredBeforeUtc??null:beijingUtc(before.value)):null,
      registrationFromUtc:trigger.value==='periodicLogin'?
        (source?.triggerLocked?source.registrationFromUtc??null:beijingUtc(from.value)):null,
      registrationDays:trigger.value==='periodicLogin'&&span.value?Number(span.value):null,
      enabled:enabled.value==='true',draft};
    if(!payload.name||!payload.draft.title){error.textContent='请填写活动名称和邮件标题。';return;}
    if(!payload.startUtc&&!payload.registeredBeforeUtc){
      error.textContent=trigger.value==='registeredLogin'?'请至少设置一个注册时间边界。':'请填写活动起点。';return;
    }
    if(payload.startUtc&&payload.registeredBeforeUtc&&Date.parse(payload.registeredBeforeUtc)<=Date.parse(payload.startUtc)){
      error.textContent='注册时间上界必须晚于下界。';return;
    }
    if((payload.registrationFromUtc||payload.registrationDays!==null)&&
        (!Number.isInteger(payload.registrationDays)||payload.registrationDays<1)){
      error.textContent='请填写正整数的注册后服务日数。';return;
    }
    if(payload.registrationFromUtc&&payload.endUtc&&Date.parse(payload.registrationFromUtc)>=Date.parse(payload.endUtc)){
      error.textContent='注册起始时间必须早于活动截止时间。';return;
    }
    if(payload.startUtc&&payload.endUtc&&Date.parse(payload.endUtc)<=Date.parse(payload.startUtc)){error.textContent='截止时间必须晚于起点。';return;}
    state.busy=preview.disabled=true;error.textContent='';
    try{
      const result=await request('mail/campaigns/preview',{method:'POST',body:payload,signal});
      if(!signal.aborted)confirmCampaign(catalog,result,payload,false,state);
    }catch(err){if(!signal.aborted)error.textContent=err.message;}
    finally{state.busy=preview.disabled=false;}
  };
}
// 复核邮件及受众。catalog (object) 为目录，data (object) 为服务端预览，payload (object) 为已预览的请求，
// toggle (boolean) 区分启停与保存，state (object) 防止重复请求。返回 void，只有人工确认才提交。
function confirmCampaign(catalog,data,payload,toggle,state){
  const action=toggle?(payload.enabled?'启用':'停用'):'保存';
  const signal=dialog('确认'+action+'邮件活动');
  const mail=data.frozen??data.draft;
  const error=div('error');error.setAttribute('role','alert');
  const check=input('核对活动','checkbox');
  const cancel=button('返回',()=>$('detail').close());
  const confirm=button('确认'+action,async()=>{
    if(state.busy||!check.checked||signal.aborted)return;
    state.busy=confirm.disabled=cancel.disabled=check.disabled=$('close').disabled=true;
    $('detail').oncancel=e=>e.preventDefault();
    error.textContent='';
    try{
      await request('mail/campaigns/'+(toggle?'toggle':'save'),{method:'POST',body:payload,signal});
      if(signal.aborted)return;
      $('detail').close();notify('活动已'+action+'。');render();
    }catch(err){
      if(!signal.aborted){error.textContent=err.message+' 请刷新活动列表核实结果。';check.checked=false;}
    }finally{
      state.busy=cancel.disabled=check.disabled=$('close').disabled=false;
      $('detail').oncancel=null;
    }
  },'primary');
  confirm.disabled=true;check.onchange=()=>confirm.disabled=!check.checked;
  const warning=payload.enabled?'启用后将按规则发放。已投递邮件无法撤回，请核对奖励和时间。':
    '保存为停用状态。已投递邮件不会撤回。';
  $('body').replaceChildren(div('bar wrap',title(data.name),text(triggerNames[data.trigger],'token')),
    hint('区服 '+catalog.realmId+'  ·  北京时间（UTC+8）'),div('note',campaignRule(data)),
    summary([{label:'当前受众',value:data.eligibleCount},{label:'已投递',value:data.deliveredCount},
      {label:'待投递',value:data.pendingCount}]),title(mail.title),
    hint('发件人 '+(mail.senderName??mail.senderId)+'  ·  有效 '+mail.expiresInDays+' 天  ·  '+
      (mail.bulkEligible?'一键领取':'单独领取')),
    div('pre',mail.body),node('h3',null,'每人每次附件'),rewardList(mail.attachments),
    div('campaign-warning',warning),node('label','inline campaign-check',check,'已核对受众、发放规则和每份奖励'),
    error,div('buttons',cancel,confirm));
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
