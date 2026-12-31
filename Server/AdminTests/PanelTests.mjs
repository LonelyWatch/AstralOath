import test from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { runInNewContext } from 'node:vm';
import { webcrypto as crypto } from 'node:crypto';
import { setImmediate as tick } from 'node:timers/promises';

const script=readFileSync(new URL('../Admin/wwwroot/Panel.js',import.meta.url),'utf8');
const bannerScript=readFileSync(new URL('../Admin/wwwroot/Banner.js',import.meta.url),'utf8');
const gearScript=readFileSync(new URL('../Admin/Gear.js',import.meta.url),'utf8');
const mailCatalog=JSON.parse(readFileSync(new URL('../../Config/Mail/Catalog.json',import.meta.url),'utf8'));
const catalog={realmId:'test',letterTypes:[{id:'ordinary',bulkEligible:true}],senders:[{id:'gm',name:'测试'}],
  resources:[{kind:'item',key:'leaf',name:'测试叶子',maxQuantity:100},
    ...mailCatalog.resources.map(item=>({...item,maxQuantity:['equipment','artifact','hero'].includes(item.kind)?10:1000000}))],templates:[]};
const campaign={id:'a'.repeat(32),version:3,name:'每日登录测试',trigger:'periodicLogin',enabled:true,
  startUtc:'2031-01-01T19:00:00Z',endUtc:null,eligibleCount:21,deliveredCount:12,pendingCount:1,triggerLocked:true,
  draft:{title:'测试标题',body:'测试正文',senderId:'gm',letterType:'ordinary',expiresInDays:7,
    attachments:[{kind:'item',key:'leaf',quantity:5}]}};

// 建立仅容纳本页控件的模拟节点。tag (string) 是标签名，返回 object 供脚本挂载子节点和事件。
function element(tag){
  return {tag,children:[],style:{},classList:{toggle(){}},value:'',textContent:'',required:false,
    // 追加控件，items (Array) 为子项。无返回值 (void)。
    append(...items){this.children.push(...items);},
    // 前插控件，items (Array) 为子项。无返回值 (void)。
    prepend(...items){this.children.unshift(...items);},
    // 更新节点，items (Array) 为新子项。无返回值 (void)。
    replaceChildren(...items){this.children=items;},
    // 读取子节点数，无参数，返回 number。
    get childElementCount(){return this.children.length;},
    // 筛选区服时将子项视为可用选项。无参数，返回 object[]。
    get options(){return this.children;},
    // 记录输入焦点。无参数，返回 void。
    focus(){this.focused=true;},
    // 记录属性，key、value (string) 为名称与属性值。无返回值 (void)。
    setAttribute(key,value){this[key]=value;},
    // 删除属性，key (string) 为属性名。无返回值 (void)。
    removeAttribute(key){delete this[key];},
    // 查找附件中的字段，name (string) 为标签名，返回 object 或 undefined。
    querySelector(name){return this.children.find(x=>x.tag===name);},
    // 打开对话框，无参数，无返回值 (void)。
    showModal(){this.open=true;},
    // 关闭对话框，无参数，无返回值 (void)。
    close(){this.open=false;this.onclose?.();},
    // 其余节点无须保存表单初值。无参数，无返回值 (void)。
    reset(){}
  };
}

// 隔离加载网页。items (Array) 为活动列表，banners (object?) 为排期，direct (boolean) 指明单次投递页。
// mock (object) 为可选玩家资料、账号操作回复与目录。返回 Promise<object> 供断言节点与模拟请求。
async function panel(items=[],banners=null,direct=false,mock={}){
  const nodes={},calls=[];
  // 按 id (string) 取得页面固定节点，返回 object。
  const byId=id=>nodes[id]??=element(id);
  // 递归查找可见控件，root (object) 为起点，返回 object[]。
  const walk=root=>[root,...root.children.flatMap(x=>x?.children?walk(x):[])];
  // 按属性、标签或按钮文本定位，name (string) 为关键字，返回 object。
  const find=name=>{
    const found=['body','tools','view'].flatMap(key=>walk(byId(key))).find(x=>
      x.id===name||x.tag===name||x.placeholder===name||x['aria-label']===name||(x.tag==='button'&&x.children.includes(name)));
    assert.ok(found,'找不到控件 '+name);
    return found;
  };
  // 模拟后台，url (string) 为接口，options (object) 含提交参数。返回 Promise<object>，永远不访问网络。
  async function fetch(url,options){
    const body=options.body&&JSON.parse(options.body);
    calls.push({url,body,headers:options.headers});
    const {player}=mock;
    const replies={'/api/session':{authenticated:true,csrf:'test-token'},'/api/mail/catalog':mock.catalog??catalog,
      '/api/list/players?q=&realm=&page=1&size=20':{columns:[],rows:[player],total:1},
      ['/api/players/'+player?.playerId+'?realm=test']:player,
      '/api/accounts/preview':{...player,...body,token:'preview',summary:'操作不可撤销',
        expiresAt:new Date(Date.now()+120000).toISOString(),...mock.preview},
      '/api/accounts/execute':{...body,message:'已处理'},
      '/api/mail/preview':{mail:body?.draft,previewId:'test-preview',recipientCount:1,duplicateCount:0,totalRewards:[]},
      '/api/mail/campaigns':{items},...Object.fromEntries(items.map(c=>['/api/mail/campaigns/'+c.id,c]))};
    const data=url.startsWith('/api/banners')?(body?
      {...banners,banners:[...banners.banners.filter(b=>b.id!==body.banner.id),body.banner]}:banners):replies[url]??{...campaign,...body};
    if(url==='/api/accounts/execute'&&mock.error)return {ok:false,status:409,json:async()=>({error:mock.error})};
    return {ok:true,status:200,json:async()=>data};
  }
  const route=mock.player?'#players':direct?'#compose':banners?'#banners':'#campaigns';
  runInNewContext(bannerScript+'\n'+gearScript+'\n'+script,{document:{getElementById:byId,createElement:element,createElementNS:()=>element('svg'),
    addEventListener(){},querySelectorAll:()=>[]},window:{scrollTo(){}},history:{pushState(){}},location:{hash:route},
    Option:function(label,value){return {label,value};},fetch,crypto,AbortController,AbortSignal,URLSearchParams,
    clearTimeout,setTimeout:()=>0});
  await tick();
  assert.equal(nodes.pageTitle.textContent,mock.player?'玩家档案':direct?'投递中心':banners?'卡池排期':'邮件活动');
  return {find,calls,nodes,walk};
}

// 验证登录补偿的开闭区间、时区转换、预览冻结和显式确认。无参数，返回 Promise<void>。
test('登录活动必须先预览并确认，发送北京时间对应的 UTC 与唯一活动编号',async()=>{
  const {find,calls}=await panel();
  await find('新建活动').onclick();
  find('活动名称').value='维护补偿';
  find('最多 120 字').value='测试补偿';
  find('活动起点').value='2030-12-31T23:59:00';
  find('活动截止').value='2030-12-31T23:59:00';
  const submit=find('form').onsubmit;
  await submit({preventDefault(){}});
  assert.equal(calls.filter(c=>c.body).length,0);
  find('活动截止').value='2031-01-01T00:01:00';
  await submit({preventDefault(){}});
  const preview=calls.at(-1);
  assert.equal(preview.url,'/api/mail/campaigns/preview');
  assert.match(preview.body.id,/^[0-9a-f]{32}$/);
  assert.equal(preview.body.version,0);
  assert.equal(preview.body.trigger,'registeredLogin');
  assert.equal(preview.body.startUtc,'2030-12-31T15:59:00.000Z');
  assert.equal(preview.body.endUtc,'2030-12-31T16:01:00.000Z');
  assert.equal(preview.body.draft.title,'测试补偿');
  const save=find('确认保存');
  assert.equal(save.disabled,true);
  await save.onclick();
  assert.equal(calls.at(-1),preview);
  const check=find('核对活动');
  check.checked=true;check.onchange();
  await Promise.all([save.onclick(),save.onclick()]);
  const saved=calls.filter(c=>c.url.endsWith('/save'));
  assert.equal(saved.length,1);
  assert.deepEqual(saved[0].body,preview.body);
  assert.equal(saved[0].headers['X-Admin-CSRF'],'test-token');
});

// 验证已投递活动的时间锁、附件回填与版本。无参数，返回 Promise<void>。
test('编辑已投递活动保留锁定字段、附件、版本',async()=>{
  const {find,calls}=await panel([campaign]);
  await find('编辑').onclick();
  assert.equal(find('触发方式').disabled,true);
  assert.equal(find('活动起点').disabled,true);
  assert.equal(find('活动起点').value,'2031-01-02T03:00:00');
  assert.equal(find('数量').max,100);
  await find('form').onsubmit({preventDefault(){}});
  assert.equal(calls.at(-1).body.version,3);
  assert.equal(calls.at(-1).body.id,campaign.id);
  assert.deepEqual(calls.at(-1).body.draft,campaign.draft);
});

// 无参数，返回 Promise<void>。验证新人登录活动的注册下界和重置时间分别显示，编辑锁定的活动不会丢失注册窗口。
test('新人邮件按注册后服务日数限制，注册下界与每日重置时间独立',async()=>{
  const gift={...campaign,startUtc:'2026-12-24T19:00:00Z',registrationFromUtc:'2026-12-25T16:00:00Z',registrationDays:3};
  const {find,calls}=await panel([gift]);
  await find('编辑').onclick();
  assert.equal(find('注册起始时间').value,'2026-12-26T00:00:00');
  assert.equal(find('注册后服务日数').value,'3');
  assert.equal(find('活动起点').value,'2026-12-25T03:00:00');
  assert.equal(find('注册后服务日数').disabled,true);
  await find('form').onsubmit({preventDefault(){}});
  assert.equal(calls.at(-1).body.registrationDays,3);
  assert.equal(calls.at(-1).body.registrationFromUtc,gift.registrationFromUtc);
});

// 无参数，返回 Promise<void>。验证新建每日登录活动的注册条件、北京日界及预览确认。
test('注册窗口可按活动新建并在预览确认后保存',async()=>{
  const {find,calls}=await panel();
  await find('新建活动').onclick();
  const trigger=find('触发方式'),submit=find('form').onsubmit;
  trigger.value='periodicLogin';trigger.onchange();
  find('活动名称').value='新手礼包';
  find('最多 120 字').value='每日欢迎';
  find('活动起点').value='2031-01-05T03:00';
  find('注册起始时间').value='2031-01-06T00:00';
  find('注册起始时间').oninput();
  assert.equal(find('注册后服务日数').required,true);
  await submit({preventDefault(){}});
  assert.equal(calls.filter(c=>c.body).length,0);
  find('注册后服务日数').value='3';
  await submit({preventDefault(){}});
  const preview=calls.at(-1);
  assert.equal(preview.body.startUtc,'2031-01-04T19:00:00.000Z');
  assert.equal(preview.body.registrationFromUtc,'2031-01-05T16:00:00.000Z');
  assert.equal(preview.body.registrationDays,3);
  const check=find('核对活动');
  check.checked=true;check.onchange();
  await find('确认保存').onclick();
  assert.deepEqual(calls.find(c=>c.url.endsWith('/save')).body,preview.body);
});

// 验证停用前必须确认，且只传编号、版本和启用状态。无参数，返回 Promise<void>。
test('停用需核对并提交当前版本',async()=>{
  const {find,calls}=await panel([campaign]);
  await find('停用').onclick();
  assert.equal(calls.filter(c=>c.body).length,0);
  const check=find('核对活动');
  check.checked=true;check.onchange();
  await find('确认停用').onclick();
  assert.deepEqual(calls.find(c=>c.url.endsWith('/toggle')).body,{id:campaign.id,version:3,enabled:false});
});

// 逐类验证定时发放和一次性限制互不串用。无参数，返回 Promise<void>。
test('其他发放方式可不设截止，首发时间跨 UTC 日期无偏移',async()=>{
  for(const trigger of ['once','daily','weekly','periodicLogin']){
    const {find,calls}=await panel();
    await find('新建活动').onclick();
    if(trigger!=='periodicLogin'){
      find('触发方式').value='periodicLogin';find('触发方式').onchange();
      find('注册起始时间').value='2031-01-06T00:00';find('注册后服务日数').value='3';
    }
    find('触发方式').value=trigger;find('触发方式').onchange();
    assert.equal(find('活动截止').required,false);
    find('活动名称').value='定时发放';
    find('最多 120 字').value='定时邮件';
    find('活动起点').value='2031-01-06T00:15';
    await find('form').onsubmit({preventDefault(){}});
    assert.equal(calls.at(-1).body.trigger,trigger);
    assert.equal(calls.at(-1).body.enabled,false);
    assert.equal(calls.at(-1).body.endUtc,null);
    assert.equal(calls.at(-1).body.registrationDays,null);
    assert.equal(calls.at(-1).body.registrationFromUtc,null);
    assert.equal(calls.at(-1).body.startUtc,'2031-01-05T16:15:00.000Z');
  }
});

// 验证每日配置中的附件可编辑并保持数量。无参数，返回 Promise<void>。
test('每日登录活动可回填全部奖励，普通活动使用同一物品目录',async()=>{
  const daily=JSON.parse(readFileSync(new URL('../../Config/Mail/DailyQuest.json',import.meta.url),'utf8'));
  const attachments=daily.rewards.map(({key,quantity})=>({key,quantity,
    kind:mailCatalog.resources.find(r=>r.key===key)?.kind??'material'}));
  const extra=daily.rewards.filter(r=>!catalog.resources.some(c=>c.key===r.key))
    .map(r=>({...r,kind:'material',maxQuantity:1000000}));
  const mock={catalog:{...catalog,resources:[...catalog.resources,...extra]}};
  const {find,calls}=await panel([{...campaign,id:'dailyQuest',draft:{...campaign.draft,attachments}}],null,false,mock);
  await find('编辑').onclick();
  assert.equal(find('数量').max,1000000);
  await find('form').onsubmit({preventDefault(){}});
  assert.deepEqual(calls.at(-1).body.draft.attachments,attachments);
  const other=await panel([{...campaign,draft:{...campaign.draft,attachments}}],null,false,mock);
  await other.find('编辑').onclick();
  await other.find('form').onsubmit({preventDefault(){}});
  assert.deepEqual(other.calls.at(-1).body.draft.attachments,attachments);
});

// 验证开服时点前注册的登录活动，无参数，返回 Promise<void>。
test('登录活动支持只设注册上界，两端同时为空或倒序时不可提交',async()=>{
  const {find,calls}=await panel();
  await find('新建活动').onclick();
  find('活动名称').value='开服奖励';find('最多 120 字').value='代金券';
  const submit=find('form').onsubmit;
  await submit({preventDefault(){}});
  assert.equal(calls.filter(c=>c.body).length,0);
  find('注册时间上界').value='2031-01-01T00:00';
  find('活动起点').value='2031-02-01T00:00';
  await submit({preventDefault(){}});
  assert.equal(calls.filter(c=>c.body).length,0);
  find('活动起点').value='';
  await submit({preventDefault(){}});
  assert.equal(calls.at(-1).body.registeredBeforeUtc,'2030-12-31T16:00:00.000Z');
  assert.equal(calls.at(-1).body.startUtc,null);
  assert.equal(calls.at(-1).body.endUtc,null);
});

const roster=['fire','ice','wind','dark','light','light'].map((element,i)=>({id:'c'+i,name:'测试英雄'+i,element,stars:i===4?4:5}));
const arts=[0,1,2].map(i=>({id:'ef'+i,name:'测试神器'+i}));
const pickup={id:'test1',title:'普通测试',kind:'pickup',startUtc:'2030-01-01T00:00:00Z',endUtc:null,
  heroes:['c0'],artifact:'ef1',pairs:[],cost:5,pity:120,fourPity:0,bonusAfter:0};
const rosterData={version:6,nowUtc:'2030-01-02T00:00:00Z',heroes:roster,artifacts:arts,banners:[pickup]};

// 验证普通排期的锁定规则与预览确认。无参数，返回 Promise<void>。
test('进行中的普通 UP 锁定起点和主角，使用已预览版本保存',async()=>{
  const {find,calls}=await panel([],rosterData);
  find('编辑').onclick();
  assert.equal(find('开始时间').disabled,true);
  assert.equal(find('UP 英雄 1').disabled,true);
  find('结束时间').value='2030-01-12T03:00';
  await find('form').onsubmit({preventDefault(){}});
  const preview=calls.at(-1);
  assert.equal(preview.url,'/api/banners/preview');
  assert.equal(preview.body.version,6);
  assert.equal(preview.body.create,false);
  assert.equal(preview.body.banner.endUtc,'2030-01-11T19:00:00.000Z');
  assert.equal(preview.body.banner.pity,120);
  const check=find('核对排期');check.checked=true;check.onchange();
  const save=find('确认保存');
  await Promise.all([save.onclick(),save.onclick()]);
  const writes=calls.filter(c=>c.url.endsWith('/save'));
  assert.equal(writes.length,1);
  assert.deepEqual(writes[0].body,preview.body);
});

// 验证神秘卡池多选及相邻档期。无参数，返回 Promise<void>。
test('神秘卡池可复制新期，重叠被拒绝，首尾相接可新增五星 UP',async()=>{
  const mystic={...pickup,kind:'mystic',heroes:['c3','c4'],artifact:null,endUtc:'2030-01-12T00:00:00Z'};
  const {find,calls}=await panel([],{...rosterData,banners:[mystic]});
  find('复制新期').onclick();
  find('卡池编号').value='test2';
  find('开始时间').value='2030-01-10T08:00';
  find('结束时间').value='2030-01-15T08:00';
  const submit=find('form').onsubmit;
  await submit({preventDefault(){}});
  assert.equal(calls.filter(c=>c.body).length,0);
  find('开始时间').value='2030-01-12T08:00';
  find('添加英雄').onclick();
  find('UP 英雄 3').value='c5';
  find('UP 英雄 3').onchange();
  await submit({preventDefault(){}});
  assert.equal(calls.at(-1).body.create,true);
  assert.deepEqual(calls.at(-1).body.banner.heroes,['c3','c4','c5']);
});

// 验证组合英雄与神器的唯一性和开始后的锁定。无参数，返回 Promise<void>。
test('组合池开池后配对只读，复制新期不能选择相同神器',async()=>{
  const group={...pickup,kind:'group',heroes:[],artifact:null,pairs:arts.map((a,i)=>({heroId:'c'+i,artifactId:a.id})),
    endUtc:'2030-01-12T00:00:00Z'};
  const {find,calls}=await panel([],{...rosterData,banners:[group]});
  find('编辑').onclick();
  assert.equal(find('配对神器 1').disabled,true);
  await find('返回排期').onclick();
  find('复制新期').onclick();
  find('卡池编号').value='test3';
  find('开始时间').value='2030-01-12T08:00';
  find('结束时间').value='2030-01-18T08:00';
  const submit=find('form').onsubmit;
  find('配对神器 3').value='ef0';
  find('配对神器 3').onchange();
  await submit({preventDefault(){}});
  assert.equal(calls.filter(c=>c.body).length,0);
  find('配对神器 3').value='ef2';
  find('配对神器 3').onchange();
  await submit({preventDefault(){}});
  assert.deepEqual(calls.at(-1).body.banner.pairs,group.pairs);
});

// 检查共享附件控件不改变原投递协议。无参数，返回 Promise<void>。
test('指定玩家预览沿用原有接口，活动规则不混入正文',async()=>{
  const {find,calls,nodes}=await panel([],null,true);
  const id='c'.repeat(32);
  const inputs=find('textarea');
  inputs.value='正文';
  find('最多 120 字').value='测试标题';
  find('添加附件').onclick();
  find('选择 测试叶子（leaf）').onclick();
  find('数量').value='7';
  find('粘贴 32 位玩家 ID，用空格、逗号或换行分隔').value=id;
  await find('form').onsubmit({preventDefault(){}});
  const request=calls.at(-1);
  assert.equal(request.url,'/api/mail/preview');
  assert.equal(nodes.detailTitle.textContent,'确认邮件投递');
  assert.deepEqual(request.body,{realmId:'test',playerIds:[id],draft:{...campaign.draft,body:'正文',
    attachments:[{kind:'item',key:'leaf',quantity:7}]}});
});

// 检查普通池并行范围。无参数，返回 Promise<void>。
test('普通 UP 可与不同英雄排期并行，同一英雄不可重叠',async()=>{
  const {find,calls}=await panel([],rosterData);
  find('复制新期').onclick();
  find('卡池编号').value='test4';
  find('开始时间').value='2030-01-12T08:00';
  find('结束时间').value='2030-01-18T08:00';
  const submit=find('form').onsubmit;
  await submit({preventDefault(){}});
  assert.equal(calls.filter(c=>c.body).length,0);
  find('UP 英雄 1').value='c1';
  find('UP 英雄 1').onchange();
  await submit({preventDefault(){}});
  assert.equal(calls.at(-1).body.banner.heroes[0],'c1');
});
// 当前轮换只调整 UP 时可保持原有的未设截止状态。无入参，返回 Promise<void>。
test('神秘池只换英雄时允许保留原来的空结束时间',async()=>{
  const mystic={...pickup,kind:'mystic',heroes:['c3','c4'],artifact:null};
  const {find,calls}=await panel([],{...rosterData,banners:[mystic]});
  find('编辑').onclick();
  assert.equal(find('结束时间').required,false);
  find('UP 英雄 1').value='c5';
  find('UP 英雄 1').onchange();
  await find('form').onsubmit({preventDefault(){}});
  assert.equal(calls.at(-1).body.banner.endUtc,null);
  assert.deepEqual(calls.at(-1).body.banner.heroes,['c5','c4']);
});

// 无参数，返回 Promise<void>。以服务端目录中的材料身份查找星辉熔晶，预览使用材料编号和整次重铸用量。
test('运营邮件可按名称和编号检索星辉熔晶并预览 200 个',async()=>{
  const crystal={kind:'material',key:'reforge_crystal',name:'星辉熔晶',maxQuantity:1000000};
  const {find,calls}=await panel([],null,true,{catalog:{...catalog,resources:[...catalog.resources,crystal]}});
  find('添加附件').onclick();
  const filter=find('物品类型'),search=find('搜索名称或编号');
  filter.value='material';filter.onchange();
  for(const term of [crystal.name,crystal.key]){
    search.value=term;search.oninput();
    find('选择 星辉熔晶（reforge_crystal）');
  }
  find('选择 星辉熔晶（reforge_crystal）').onclick();
  find('数量').value='200';
  find('最多 120 字').value='重铸材料';
  find('粘贴 32 位玩家 ID，用空格、逗号或换行分隔').value='a'.repeat(32);
  await find('form').onsubmit({preventDefault(){}});
  const request=calls.at(-1);
  assert.equal(request.url,'/api/mail/preview');
  assert.deepEqual(request.body.draft.attachments,[{kind:'material',key:'reforge_crystal',quantity:200}]);
});

// 模拟千项道具，确保检索只渲染当页，改选后保持模板准确性。无参数，返回 Promise<void>。
test('附件支持分类和名称编号联合检索、翻页、取消、改选与数量上限',async()=>{
  const resources=Array.from({length:1200},(_,i)=>({kind:'equipment',key:'EQ'+i,name:'试用装备 '+i,maxQuantity:10}));
  resources.push({kind:'artifact',key:'EQ1199',name:'试用神器',maxQuantity:10});
  const {find,nodes,calls,walk}=await panel([],null,true,{catalog:{...catalog,resources}});
  find('添加附件').onclick();
  const list=()=>walk(nodes.body).filter(n=>n['aria-label']?.startsWith('选择 '));
  assert.ok(list().length>1&&list().length<50);
  find('物品下一页').onclick();
  assert.ok(!list().some(n=>n['aria-label']==='选择 试用装备 0（EQ0）'));
  const filter=find('物品类型'),search=find('搜索名称或编号');
  search.value='试用 eq1199';search.oninput();
  assert.equal(list().length,2);
  filter.value='artifact';filter.onchange();
  assert.equal(list().length,1);
  search.value='不存在';search.oninput();assert.equal(list().length,0);
  search.value='';search.oninput();
  find('选择 试用神器（EQ1199）').onclick();
  assert.equal(find('数量').max,10);
  find('数量').value='8';
  find('更换 试用神器（EQ1199）').onclick();
  nodes.close.onclick();
  assert.equal(find('数量').value,'8');
  find('更换 试用神器（EQ1199）').onclick();
  find('选择 试用装备 0（EQ0）').onclick();
  find('最多 120 字').value='装备';
  find('粘贴 32 位玩家 ID，用空格、逗号或换行分隔').value='c'.repeat(32);
  find('数量').value='11';
  await find('form').onsubmit({preventDefault(){}});
  assert.equal(calls.filter(c=>c.body).length,0);
  find('数量').value='7';
  await find('form').onsubmit({preventDefault(){}});
  assert.deepEqual(calls.at(-1).body.draft.attachments,[{key:'EQ0',kind:'equipment',quantity:7}]);
});

// 不静默替换旧活动中的无效附件。无参数，返回 Promise<void>。
test('失效附件需主动更换或移除，不能直接提交',async()=>{
  const {find,calls}=await panel([campaign],null,false,{catalog:{...catalog,resources:[]}});
  await find('编辑').onclick();
  await find('form').onsubmit({preventDefault(){}});
  assert.equal(calls.filter(c=>c.body).length,0);
});

const player={playerId:'a'.repeat(32),uid:'1098765432',name:'样例',realm:'test',registered:true,hasAccount:true,summary:[],sections:[]};
// 无参数，返回 Promise<void>。邮箱只在查看单个玩家后出现，游客和未入区账号分开处理。
test('查看档案时展示完整可复制的注册邮箱，游客不显示地址', async()=>{
  const email='sample+123456789123456789@example.test';
  const member=await panel([],null,false,{player:{...player,registered:false,registrationEmail:email}});
  await member.find('查看档案').onclick();
  assert.equal(member.find(email).title,'点击复制 '+email);
  assert.ok(member.walk(member.nodes.body).some(n=>n.children.includes('注册邮箱')));
  const guest=await panel([],null,false,{player:{...player,hasAccount:false,registrationEmail:null}});
  await guest.find('查看档案').onclick();
  assert.ok(guest.walk(guest.nodes.body).some(n=>n.children.includes('未绑定邮箱')));
});
// 注册后尚未入区的登录身份仍可删除。无参数，返回 Promise<void>。
test('未入区正式账号可管理但不能收件，游客即使入区也不能管理',async()=>{
  const {find,calls}=await panel([],null,false,{player:{...player,registered:false}});
  await find('查看档案').onclick();
  assert.equal(find('给此玩家发邮件').disabled,true);
  await find('删除账号').onclick();
  assert.equal(calls.at(-1).url,'/api/accounts/preview');
  const guest=await panel([],null,false,{player:{...player,hasAccount:false}});
  await guest.find('查看档案').onclick();
  assert.ok(!guest.walk(guest.nodes.body).some(n=>n.children.includes('删除账号')));
});
// 提交前核对身份，提交后刷新当前列表。无参数，返回 Promise<void>。
test('重置或删除账号需分别预览、核对 UID，双击只执行一次',async()=>{
  for(const [action,label] of [['reset','重置进度'],['delete','删除账号']]){
    const {find,nodes,calls}=await panel([],null,false,{player});
    await find('查看档案').onclick();
    await find(label).onclick();
    assert.equal(calls.at(-1).url,'/api/accounts/preview');
    assert.deepEqual(calls.at(-1).body,{playerId:player.playerId,action});
    assert.equal(calls.at(-1).headers['X-Admin-CSRF'],'test-token');
    const submit=find('确认'+label),uid=find('输入完整 UID');
    assert.equal(submit.disabled,true);
    uid.value='1098765431';uid.oninput();await submit.onclick();
    assert.equal(calls.at(-1).url,'/api/accounts/preview');
    uid.value=player.uid;uid.oninput();
    assert.equal(submit.disabled,false);
    await Promise.all([submit.onclick(),submit.onclick()]);
    const writes=calls.filter(c=>c.url==='/api/accounts/execute');
    assert.equal(writes.length,1);
    assert.deepEqual(writes[0].body,{playerId:player.playerId,action,token:'preview',confirmUid:player.uid});
    assert.equal(writes[0].headers['X-Admin-CSRF'],'test-token');
    assert.equal(nodes.detail.open,false);
    assert.equal(nodes.toast.textContent,'已处理');
    assert.ok(calls.at(-1).url.startsWith('/api/list/players?'));
  }
});

// 避免对无玩家身份、过期或已取消的目标发起操作。无参数，返回 Promise<void>。
test('游客无危险入口，预览失效、身份不符或取消后不可执行',async()=>{
  for(const mock of [{player:{...player,registered:false,hasAccount:false}},{player:{...player,uid:null}},
    {player,preview:{uid:'1098765431'}},{player,preview:{action:'reset'}},{player,preview:{expiresAt:'2020-01-01T00:00:00Z'}}]){
    const {find,walk,nodes}=await panel([],null,false,mock);
    await find('查看档案').onclick();
    if(mock.preview)await find('删除账号').onclick();
    assert.ok(!walk(nodes.body).some(n=>n.children.includes(mock.preview?'确认删除账号':'删除账号')));
  }
  const {find,calls}=await panel([],null,false,{player});
  await find('查看档案').onclick();await find('删除账号').onclick();
  const submit=find('确认删除账号'),uid=find('输入完整 UID');
  uid.value=player.uid;uid.oninput();
  await find('返回档案').onclick();
  await submit.onclick();
  assert.equal(calls.filter(c=>c.url==='/api/accounts/execute').length,0);
});

// 发生冲突时不得自动重发。无参数，返回 Promise<void>。
test('账号执行失败后须重新核对，不重复提交原预览',async()=>{
  const {find,calls,walk,nodes}=await panel([],null,false,{player,error:'预览已失效'});
  await find('查看档案').onclick();await find('重置进度').onclick();
  const submit=find('确认重置进度'),uid=find('输入完整 UID');
  uid.value=player.uid;uid.oninput();await submit.onclick();await submit.onclick();
  assert.equal(calls.filter(c=>c.url==='/api/accounts/execute').length,1);
  assert.ok(walk(nodes.body).some(n=>n.textContent?.includes('预览已失效')));
});

// 模拟装备规则。无参数，返回 object，主属性、可达跳值和重铸增量来自测试目录。
function withCustomGear(){
  const grades=[{grade:'epic',initialSubstats:4,addMilestones:[]},{grade:'rare',initialSubstats:2,addMilestones:[9,12]}];
  const kinds=['attack','speed','attackPct','health','critChanceBp','resistanceBp'];
  const levels=[85,90];
  const slots=[{slot:'weapon',subKinds:kinds.slice(1)},{slot:'ring',subKinds:kinds}];
  const profiles=slots.flatMap(s=>levels.flatMap(itemLevel=>grades.map(({grade})=>({
    grade,itemLevel,slot:s.slot,mainKind:s.slot==='ring'?'attackPct':'attack',minEnhance:itemLevel===90?15:0,
    maxEnhance:15,mainValues:Array.from({length:16},(_,i)=>i+100)}))));
  const rolls=levels.flatMap(itemLevel=>grades.flatMap(({grade})=>kinds.map(kind=>({
    itemLevel,grade,kind,values:kind==='speed'?[2,4]:[200,400],reforge:itemLevel===90?[0,1,2,3,4,4]:[]}))));
  return {catalog:{...catalog,resources:[...catalog.resources,{key:'custom',kind:'equipment',name:'自定义装备',maxQuantity:10}],
    equipmentRules:{grades,profiles,slots,sets:['speed','attack'],rolls,
      icons:[{icon:'sword01',slot:'weapon'},{icon:'ring01',slot:'ring'}]}}};
}

// 验证定制装备只出现可达值并提交完整参数。无参数，返回 Promise<void>。
test('定制装备按部位、主属性、强化次数和重铸限制候选，投递预览保存最终属性',async()=>{
  const {find,calls,nodes,walk}=await panel([],null,true,withCustomGear());
  find('定制装备').onclick();
  const set=(key,value)=>{const n=find(key);n.value=String(value);n.onchange();};
  const values=key=>find(key).options.map(o=>String(o.value));
  set('装备部位','ring');
  assert.deepEqual(values('装备图片'),['','ring01']);
  assert.ok(!values('副属性 1').includes('attackPct'));
  set('装备部位','weapon');
  set('装备图片','sword01');
  const note=()=>walk(nodes.view).filter(n=>n.tag==='small')
    .map(n=>[n.textContent,...n.children].join('')).filter(line=>line.includes('重铸加成'));
  assert.equal(note().length,0);
  set('装备等级',90);
  assert.equal(note().length,1);
  assert.deepEqual(values('强化等级'),['15']);
  set('副属性 1','speed');
  set('强化次数 1',2);
  assert.deepEqual(values('最终数值 1'),['8','10','12','14']);
  set('最终数值 1',12);
  assert.ok(!values('副属性 2').includes('speed'));
  find('装备名称').value='静夜之剑';find('装备描述').value='测试外观';
  find('最多 120 字').value='奖励';
  find('粘贴 32 位玩家 ID，用空格、逗号或换行分隔').value='a'.repeat(32);
  await find('form').onsubmit({preventDefault(){}});
  const {url,body}=calls.at(-1);
  assert.equal(url,'/api/mail/preview');
  const [item]=body.draft.attachments;
  assert.equal(item.key,'custom');assert.equal(item.kind,'equipment');
  const gear=item.equipment;
  assert.equal(gear.name,'静夜之剑');assert.equal(gear.description,'测试外观');assert.equal(gear.icon,'sword01');
  assert.equal(gear.mainKind,'attack');assert.equal(gear.enhanceLevel,15);assert.equal(gear.itemLevel,90);
  assert.deepEqual(gear.substats[0],{kind:'speed',enhancementCount:2,value:12});
  assert.equal(gear.substats.reduce((n,v)=>n+v.enhancementCount,0),5);
  assert.equal(new Set(gear.substats.map(s=>s.kind)).size,4);
  assert.equal(find('定制装备预览').tag,'div');
});

// 已冻结活动必须从属性快照回填，不能将旧模板当成下架物品。无参数，返回 Promise<void>。
test('活动定制装备回填时保留文案、图片、稀有装备各段的次数和可达值',async()=>{
  const substats=['speed','attackPct','health','critChanceBp'].map((kind,i)=>({
    kind,value:[6,200,200,400][i],enhancementCount:[2,0,0,1][i]}));
  const gear={slot:'weapon',grade:'rare',itemLevel:85,setId:'attack',enhanceLevel:15,mainStat:{kind:'attack',value:115},
    displayName:'自选剑',displayDescription:'纪念装备',displayIcon:'sword01',substats};
  const frozen={...campaign.draft,attachments:[{key:'mail_0',kind:'equipment',quantity:2,equipment:gear}]};
  const {find,calls}=await panel([{...campaign,frozen}],null,false,withCustomGear());
  await find('编辑').onclick();
  assert.equal(find('装备名称').value,'自选剑');
  assert.equal(find('装备图片').value,'sword01');
  assert.equal(find('强化次数 3').options.length,2);
  await find('form').onsubmit({preventDefault(){}});
  const [item]=calls.at(-1).body.draft.attachments;
  assert.equal(item.key,'custom');assert.equal(item.quantity,2);
  assert.deepEqual(item.equipment.substats,substats);
  assert.equal(item.equipment.description,gear.displayDescription);
  assert.equal(item.equipment.setId,'attack');
});
