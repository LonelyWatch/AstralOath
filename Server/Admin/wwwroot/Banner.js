'use strict';

// 渲染卡池管理页。ui (object) 包含后台共用的控件、请求、时间转换及页面取消信号。
// 返回 Promise<void>，初始化失败时交由后台统一显示错误和重试按钮。
window.renderBanners=async function renderBanners(ui){
  const {signal,request,$,node,div,text,hint,title,button,field,input,option,fmt,notify,dialog,
    summary,render,view,tools,subtitle,beijingInput,beijingUtc}=ui;
  const data=await request('banners',{signal});
  if(signal.aborted)return;
  const {heroes,artifacts,banners,version,nowUtc}=data;
  const now=Date.parse(nowUtc);
  const kinds={pickup:'普通 UP',mystic:'神秘召唤',group:'自选组合',galaxy:'月光召唤',covenant:'誓约召唤'};
  const heroMap=new Map(heroes.map(h=>[h.id,h])),artifactMap=new Map(artifacts.map(a=>[a.id,a]));
  const editable=['pickup','mystic','group'];
  const sorted=[...banners].sort((a,b)=>phase(a)-phase(b)||Date.parse(a.startUtc)-Date.parse(b.startUtc));
  let busy=false;

  // 判断卡池状态。b (object) 为卡池，返回 number，0 进行中、1 未开始、2 常驻、3 已结束。
  function phase(b){
    if(!editable.includes(b.kind))return 2;
    if(b.endUtc&&Date.parse(b.endUtc)<=now)return 3;
    return b.startUtc&&Date.parse(b.startUtc)>now?1:0;
  }
  // 展示消耗和保底。b (object) 为服务器卡池，返回 string，保底次数按未命中次数解释。
  function rules(b){
    const currency=b.kind==='mystic'?'神秘奖牌':b.kind==='galaxy'?'银河书签':'誓约书签';
    const terms=['每次 '+b.cost+' '+currency];
    if(b.pity)terms.push('5★ 未中 '+b.pity+' 次后必出');
    if(b.fourPity)terms.push('4★ 未中 '+b.fourPity+' 次后必出');
    if(b.bonusAfter)terms.push('每 '+b.bonusAfter+' 次额外召唤');
    return terms.join(' · ');
  }
  // 组合出玩家能看到的名单。b (object) 为排期，返回 string[]，每条包括英雄及对应神器。
  function lineup(b){
    if(b.kind==='group')return b.pairs.map(p=>(heroMap.get(p.heroId)?.name??p.heroId)+' ＋ '+
      (artifactMap.get(p.artifactId)?.name??p.artifactId));
    const names=(b.heroes||[]).map(id=>{
      const hero=heroMap.get(id);
      return hero?hero.stars+'★ '+hero.name:id;
    });
    if(b.artifact)names.push('神器 '+(artifactMap.get(b.artifact)?.name??b.artifact));
    return names;
  }
  // 渲染所有排期。无参数，返回 void，已结束池只允许复制，常驻池只读。
  function list(){
    subtitle.textContent='北京时间（UTC+8） · 数据截至 '+fmt(nowUtc)+' · 版本 '+version;
    const add=button('新建排期',()=>{
      const choices=editable.map(kind=>sorted.find(b=>b.kind===kind)).filter(Boolean);
      dialog('选择卡池模板');
      $('body').replaceChildren(hint('从同类型卡池复制召唤规则，可重新选择 UP 名单和时间。'),
        ...choices.map(b=>button(kinds[b.kind],()=>{$('detail').close();edit(b,true);},'','add')));
    },'primary','add');
    tools.replaceChildren(button('刷新',render,'','refresh'),add);
    const head=node('tr',null,...['卡池 / 编号','状态','开放时间','UP 名单','操作'].map(label=>node('th',null,label)));
    const body=node('tbody');
    for(const b of sorted){
      const status=phase(b),names=lineup(b);
      const badge=text(['进行中','未开始','常驻','已结束'][status],['token good','token','token stale','token stale'][status]);
      const detail=names.length>2?node('details',null,node('summary',null,b.kind==='group'?names.length+' 组候选':names.length+' 项 UP'),
        ...names.map(name=>div('',name))):names.length?div('',...names.map(name=>div('',name))):hint('固定规则');
      const actions=div('inline',status<2?button('编辑',()=>edit(b,false),'link'):null,
        status===2?hint('只读'):button('复制新期',()=>edit(b,true),'link'));
      const time=status===2?'长期开放':div('',b.startUtc?fmt(b.startUtc):'已开放',hint(b.endUtc?'至 '+fmt(b.endUtc):'未设结束时间'));
      body.append(node('tr',null,node('td',null,node('strong',null,b.title),hint(kinds[b.kind]+' · '+b.id)),
        node('td',null,badge),node('td',null,time),node('td',null,detail),node('td',null,actions)));
    }
    view.replaceChildren(div('card',div('bar wrap',title('全部排期 · '+sorted.length),
      hint('普通 UP 可并行，神秘与组合各自的排期不可重叠。')),
      div('scroll',node('table','banner-list',node('thead',null,head),body))));
  }
  // 编辑或复制排期。source (object) 为原卡池，create (boolean) 表示新增。返回 void，不修改原数据。
  function edit(source,create){
    const kind=source.kind,group=kind==='group',mystic=kind==='mystic';
    const active=!create&&phase(source)===0,locked=active&&!mystic;
    const candidates=heroes.filter(h=>{
      const moon=h.element==='light'||h.element==='dark';
      return mystic?moon&&[4,5].includes(h.stars):!moon&&h.stars===5;
    });
    const id=input('卡池编号'),name=input('卡池标题'),start=input('开始时间','datetime-local'),end=input('结束时间','datetime-local');
    id.required=name.required=start.required=true;
    const keepOpen=active&&!source.endUtc&&!group;
    end.required=!keepOpen;
    id.value=create?'':source.id;id.disabled=!create;id.maxLength=name.maxLength=40;id.pattern='[a-z0-9_]{3,40}';
    name.value=source.title;start.disabled=active;start.step=end.step=1;
    start.value=beijingInput(create&&source.endUtc&&Date.parse(source.endUtc)>now?source.endUtc:create?null:source.startUtc);
    end.value=beijingInput(create?null:source.endUtc);
    const selected=group?source.pairs.map(p=>({...p})):(source.heroes||[]).map(heroId=>({heroId}));
    const rows=div('banner-slots'),count=hint(''),error=div('error');error.setAttribute('role','alert');
    // 从 names (object[]) 生成带编号的选择器，value (string) 为当前编号，label (string) 为可访问名称。
    // 返回 HTMLSelectElement，仅允许服务端提供的目录项。
    function picker(names,value,label){
      const select=node('select',null,option('请选择',''),...names.map(item=>
        option((item.stars?item.stars+'★ ':'')+item.name+' · '+item.id,item.id)));
      select.setAttribute('aria-label',label);select.required=true;select.value=value??'';
      return select;
    }
    const artifact=kind==='pickup'?picker(artifacts,source.artifact,'UP 神器'):null;
    const add=button(group?'添加配对':'添加英雄',()=>{
      if(selected.length>=16||locked)return;
      selected.push({heroId:'',artifactId:''});showSlots();
    },'link','add');
    // 按当前顺序重建名单。无参数，返回 void，删除候选后同步更新序号。
    function showSlots(){
      rows.replaceChildren();count.textContent=selected.length+' / 16';
      add.disabled=locked||selected.length>=16;
      selected.forEach((entry,index)=>{
        const n=index+1;
        const hero=picker(candidates,entry.heroId,'UP 英雄 '+n);
        hero.disabled=locked;hero.onchange=()=>entry.heroId=hero.value;
        const paired=group?picker(artifacts,entry.artifactId,'配对神器 '+n):null;
        if(paired){paired.disabled=locked;paired.onchange=()=>entry.artifactId=paired.value;}
        const remove=button('',()=>{selected.splice(index,1);showSlots();},'icon','close');
        remove.setAttribute('aria-label','删除第 '+n+' 项');remove.disabled=locked||selected.length<=(group?3:mystic?2:1);
        rows.append(div(group?'banner-slot pair':'banner-slot',text(n,'muted'),hero,paired,remove));
      });
    }
    showSlots();
    const save=button('预览排期',null,'primary','eye');
    const restrictions=group?'选择 3 至 16 组非光暗五星英雄和神器，英雄与神器各自不能重复。':
      mystic?'光暗五星和四星英雄各至少一名，合计最多 16 名。更改名单保留原有保底。':'选择 1 至 16 名非光暗五星英雄，另选一件 UP 神器。';
    const lockInfo=active?(group?'已开池，配对和起点已锁定。':mystic?'已开池，起点已锁定。':'已开池，英雄和起点已锁定，可更换神器。'):'';
    const form=node('form','compose banner-editor',
      div('card',div('bar',title(group?'英雄与神器配对':'UP 英雄'),count,add),hint(restrictions),rows,
        artifact?field('UP 神器',artifact):null,lockInfo?div('note',lockInfo):null),
      div('card',div('bar',title(create?'新建排期':'编辑排期'),text(kinds[kind],'token')),
        field('卡池标题',name),field('卡池编号',id),create?hint('3 至 40 位，仅限小写字母、数字及下划线。'):null,
        field('开始时间（北京时间）',start),field('结束时间（不含）',end),keepOpen?hint('留空则保持当前长期开放状态。'):null,div('note',rules(source)),error,save));
    subtitle.textContent='参考卡池 '+source.id+' · 召唤消耗和保底沿用服务端规则';
    const back=button('返回排期',list,'','left');
    tools.replaceChildren(back);view.replaceChildren(form);
    // 提交前检查时段和名单。event (SubmitEvent) 为表单事件，返回 Promise<void>，只有预览成功才显示确认。
    form.onsubmit=async event=>{
      event.preventDefault();
      if(busy||signal.aborted)return;
      error.textContent='';
      const key=id.value.trim(),heroIds=selected.map(e=>e.heroId),artIds=selected.map(e=>e.artifactId);
      const startUtc=active?source.startUtc:beijingUtc(start.value),endUtc=beijingUtc(end.value);
      const from=startUtc?Date.parse(startUtc):-Infinity,to=endUtc?Date.parse(endUtc):Infinity;
      const conflict=banners.find(b=>b.kind===kind&&(create||b.id!==source.id)&&
        (kind!=='pickup'||b.heroes.some(h=>heroIds.includes(h)))&&
        (!b.startUtc||Date.parse(b.startUtc)<to)&&(!b.endUtc||Date.parse(b.endUtc)>from));
      if(!name.value.trim()||/[<>]/.test(name.value))error.textContent='请填写不含尖括号的卡池标题。';
      else if(create&&(!/^[a-z0-9_]{3,40}$/.test(key)||banners.some(b=>b.id===key)))error.textContent='请填写格式正确且未使用的卡池编号。';
      else if((!active&&!startUtc)||(!endUtc&&!keepOpen)||to<=from||to<=now)error.textContent='结束时间须晚于开始时间及当前时间。';
      else if(!active&&from<now-300000)error.textContent='新排期不能从过去开始，请核对北京时间。';
      else if(conflict)error.textContent=(kind==='pickup'?'同一名 UP 英雄的排期':'排期')+'与「'+conflict.title+'」重叠。'+
        (conflict.endUtc?'该期结束于 '+fmt(conflict.endUtc)+'。':'请先为该期设置结束时间。');
      else if(selected.length>16||selected.length<(group?3:1)||new Set(heroIds).size!==selected.length||
        heroIds.some(h=>!candidates.some(item=>item.id===h)))error.textContent='请按要求选择英雄，名单内不能重复。';
      else if(mystic&&![4,5].every(stars=>heroIds.some(h=>heroMap.get(h).stars===stars)))error.textContent='神秘召唤至少各选一名光暗四星和五星英雄。';
      else if(group&&(new Set(artIds).size!==selected.length||artIds.some(a=>!artifactMap.has(a))))error.textContent='配对神器不能为空或重复。';
      else if(artifact&&!artifactMap.has(artifact.value))error.textContent='请选择 UP 神器。';
      if(error.textContent)return;
      const banner={...source,id:key,title:name.value.trim(),startUtc,endUtc,heroes:group?[]:heroIds,
        artifact:artifact?.value??null,pairs:group?selected.map(p=>({...p})):[]};
      const body={version,banner,create};
      busy=save.disabled=back.disabled=true;
      try{
        const preview=await request('banners/preview',{method:'POST',body,signal});
        if(signal.aborted)return;
        const result=preview.banners.find(b=>b.id===key);
        if(!result||preview.version!==version)throw new Error('排期版本已更新，请刷新后重试。');
        confirmSchedule(body,result);
      }catch(err){if(!signal.aborted)error.textContent=err.message;}
      finally{busy=save.disabled=back.disabled=false;}
    };
  }
  // 将服务器预览与实际请求绑定。body (object) 含版本、排期和新增标识，b (object) 是预览结果，返回 void。
  function confirmSchedule(body,b){
    const modal=dialog(body.create?'确认新建排期':'确认修改排期');
    const check=input('核对排期','checkbox'),error=div('error');error.setAttribute('role','alert');
    const cancel=button('返回修改',()=>$('detail').close());
    const save=button('确认保存',async()=>{
      if(busy||!check.checked||signal.aborted||modal.aborted)return;
      busy=save.disabled=cancel.disabled=check.disabled=$('close').disabled=true;
      $('detail').oncancel=e=>e.preventDefault();
      try{
        await request('banners/save',{method:'POST',body,signal:AbortSignal.any([modal,signal])});
        if(signal.aborted||modal.aborted)return;
        $('detail').close();notify('排期已保存。');render();
      }catch(err){
        if(!modal.aborted&&!signal.aborted){error.textContent=err.message+' 请刷新排期核实结果。';check.checked=false;}
      }finally{
        busy=check.disabled=cancel.disabled=$('close').disabled=false;
        $('detail').oncancel=null;
      }
    },'primary');
    save.disabled=true;check.onchange=()=>save.disabled=!check.checked;
    $('body').replaceChildren(title(b.title),hint(kinds[b.kind]+' · '+b.id+' · 北京时间'),
      summary([{label:'开始时间',value:b.startUtc},{label:'结束时间',value:b.endUtc||'未设结束时间'}]),
      div('note',rules(b)),div('banner-preview',...lineup(b).map(name=>div('',name))),
      node('label','inline banner-check',check,'已核对开放时间和 UP 名单'),error,div('buttons',cancel,save));
  }
  list();
};
