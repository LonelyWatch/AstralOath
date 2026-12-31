'use strict';

// 规则与图片目录均由本区服提供。浏览器只组织选项，最终词条及外观由投递预览再次校验。
window.mailEquipment=(()=>{
  const slots={weapon:'武器',helmet:'头盔',armor:'铠甲',boots:'鞋子',necklace:'项链',ring:'戒指'};
  const grades={normal:'一般',good:'高级',rare:'稀有',heroic:'英雄',epic:'传说'};
  const sets={attack:'攻击',health:'生命值',defense:'防御',critical:'暴击',hit:'命中',resistance:'抵抗',
    speed:'速度',destruction:'破灭',lifesteal:'吸血',counter:'反击',unity:'夹攻',immunity:'免疫',rage:'愤怒',
    revenge:'复仇',injury:'伤口',penetration:'穿透',protection:'守护',torrent:'激流',revenant:'逆袭',
    riposte:'回击',opener:'开战',chase:'追击',weak:'弱化',might:'全力'};
  const stats={attack:'攻击力',defense:'防御力',health:'生命值',speed:'速度',attackPct:'攻击力 %',
    defensePct:'防御力 %',healthPct:'生命值 %',critChanceBp:'暴击率',critDamageBp:'暴击伤害',
    effectivenessBp:'效果命中',resistanceBp:'效果抗性'};
  const statValue=(key,v)=>/Pct$|Bp$/.test(key)?(v/100)+'%':String(v);
  const statName=key=>(stats[key]||key).replace(/ %$/,'');
  const title=g=>[g.itemLevel+' 级',grades[g.grade],slots[g.slot],'+'+g.enhanceLevel,sets[g.setId]+'套装'].join(' · ');
  const isCustom=item=>item?.kind==='equipment' && (item.key==='custom'||item.key?.startsWith('mail_'));
  const range=(lo,hi)=>Array.from({length:hi-lo+1},(_,i)=>lo+i);
  const unique=values=>Array.from(new Set(values));
  // 一次初始取值加 count (number) 次强化，重铸增量最后加一次。返回 number[]，保留不可达的数值间隔。
  function outcomes(roll,count){
    const {values,reforge}=roll;
    let sums=values;
    for(let i=0;i<count;i++){
      if(values.at(-1)-values[0]===values.length-1){
        sums=range(values[0]*(count+1),values.at(-1)*(count+1));
        break;
      }
      sums=unique(sums.flatMap(n=>values.map(v=>n+v)));
    }
    return sums.map(n=>n+(reforge[count]??0)).sort((a,b)=>a-b);
  }
  // quality (object) 给出初始条数和新增档位。返回每行可用的强化次数上限，越晚出现的词条可用档位越少。
  function caps(quality,level){
    const starts=Array(quality.initialSubstats).fill(0).concat(quality.addMilestones.filter(step=>step<=level));
    const upgrades=range(1,Math.floor(level/3)).map(step=>step*3).filter(step=>!quality.addMilestones.includes(step));
    return starts.map(start=>upgrades.filter(step=>step>start).length);
  }
  // 创建只读图标。icon (string) 只来自服务端图录。返回 HTMLElement，部署环境缺图时仍可看到外观名称。
  function picture({node,div},icon,label){
    const box=div('gear-art');
    if(!icon){box.textContent='默认';return box;}
    const img=node('img');img.alt=label;img.width=58;img.height=58;
    img.onerror=()=>box.replaceChildren('暂无图');
    img.src='/api/mail/equipment-icons/'+encodeURIComponent(icon);
    box.append(img);return box;
  }
  // 新建或者回填一个定制附件。返回节点及读取函数，保留操作者已选的合法值，不接受脚本注入的无效选项。
  function editor(ui,rules,pictures,initial){
    const {node,div,hint,text,field,input,option}=ui;
    const group=div('gear-editor'),base=div('gear-selectors'),details=div('gear-identity'),lines=div('gear-lines');
    const name=input('装备名称'),description=input('装备描述');
    name.maxLength=40;description.maxLength=240;
    name.placeholder='留空使用默认名称';description.placeholder='留空使用默认描述';
    name.value=initial?.displayName??initial?.name??'';
    description.value=initial?.displayDescription??initial?.description??'';
    const imageNames=new Map(pictures.map(p=>[p.icon,p.label||p.name]));
    let error='',draft;
    const art=div('gear-icon'),mainValue=node('strong','gear-primary'),countNote=hint(''),rollNote=hint('');
    const make=label=>{const select=node('select');select.setAttribute('aria-label',label);return select;};
    const slot=make('装备部位'),level=make('装备等级'),grade=make('装备品质'),set=make('套装'),enhance=make('强化等级');
    const main=make('主属性'),icon=make('装备图片');
    const inputs=[];
    base.append(field('部位',slot),field('等级',level),field('品质',grade),field('套装',set),
      field('强化等级',enhance),field('主属性',main));
    details.append(art,field('装备图片',icon),field('装备名称',name),field('装备描述',description));
    group.append(base,div('gear-main',hint('主属性由等级与强化进度决定'),mainValue),details,
      div('bar wrap',node('strong',null,'副属性'),countNote),lines,rollNote);
    // 取合法控制值。只在选项变化时更新节点，保持键盘焦点和展开位置。
    function choose(control,values,preferred,format=v=>v,fallback=values[0]){
      if(!values.length)throw new Error('装备规则不完整，请刷新物品目录。');
      const selected=values.includes(preferred)?preferred:fallback;
      const options=values.map(v=>[String(format(v)),String(v)]);
      const fingerprint=JSON.stringify(options);
      if(control.fingerprint!==fingerprint){
        control.replaceChildren(...options.map(([label,value])=>option(label,value)));
        control.fingerprint=fingerprint;
      }
      control.value=String(selected);
      control.disabled=values.length===1;
      return selected;
    }
    // 依次缩小品级、主属性和副属性取值集合。附加次数只允许占用该词条解锁以后的档位。
    function update(g){
      const bySlot=choose(slot,rules.slots.map(s=>s.slot),g.slot,key=>slots[key]||key);
      let profiles=rules.profiles.filter(p=>p.slot===bySlot);
      const itemLevel=choose(level,unique(profiles.map(p=>p.itemLevel)).sort((a,b)=>a-b),g.itemLevel,v=>v+' 级');
      profiles=profiles.filter(p=>p.itemLevel===itemLevel);
      const rank=choose(grade,unique(profiles.map(p=>p.grade)),g.grade,key=>grades[key]||key);
      profiles=profiles.filter(p=>p.grade===rank);
      const mainKind=choose(main,profiles.map(p=>p.mainKind),g.mainKind,key=>stats[key]||key);
      const profile=profiles.find(p=>p.mainKind===mainKind);
      const enhanceLevel=choose(enhance,range(profile.minEnhance,profile.maxEnhance),g.enhanceLevel,v=>'+'+v,profile.maxEnhance);
      const setId=choose(set,rules.sets,g.setId,key=>sets[key]||key);
      const icons=['',...rules.icons.filter(p=>p.slot===bySlot).map(p=>p.icon)];
      const selectedIcon=choose(icon,icons,g.icon,key=>key?(imageNames.get(key)||key):'按装备自动匹配');
      if(art.icon!==selectedIcon){
        art.icon=selectedIcon;
        art.replaceChildren(picture(ui,selectedIcon,imageNames.get(selectedIcon)||selectedIcon));
      }
      mainValue.textContent=statName(mainKind)+'  '+statValue(mainKind,profile.mainValues[enhanceLevel]);
      rollNote.textContent='按顺序分配强化次数，最后一项自动补齐。'+(itemLevel===90?'数值已计入重铸加成。':'');
      const quality=rules.grades.find(q=>q.grade===rank),capacity=caps(quality,enhanceLevel);
      const options=rules.slots.find(s=>s.slot===bySlot).subKinds.filter(key=>key!==mainKind);
      const substats=[];
      let remaining=capacity[0]??0;
      countNote.textContent=capacity.length+' 条 · 可分配 '+remaining+' 次强化';
      if(inputs.length!==capacity.length || !lines.childElementCount){
        inputs.length=0;
        lines.replaceChildren();
        if(!capacity.length)lines.append(hint('当前强化等级尚未解锁副属性。'));
        for(let i=1;i<=capacity.length;i++){
          const kind=make('副属性 '+i),count=make('强化次数 '+i),value=make('最终数值 '+i);
          inputs.push({kind,count,value});
          lines.append(div('gear-line',field('副属性 '+i,kind),field('强化次数',count),field('最终数值',value)));
          kind.onchange=count.onchange=value.onchange=sync;
        }
      }
      for(const [i,row] of inputs.entries()){
        const previous=g.substats[i];
        const kind=choose(row.kind,options,previous?.kind,key=>stats[key]||key);
        options.splice(options.indexOf(kind),1);
        const min=Math.max(0,remaining-(capacity[i+1]??0)),max=Math.min(remaining,capacity[i]);
        const target=Math.ceil(remaining/(inputs.length-i));
        const enhancementCount=choose(row.count,range(min,max),previous?.enhancementCount,n=>n+' 次',
          Math.max(min,Math.min(max,target)));
        remaining-=enhancementCount;
        const roll=rules.rolls.find(r=>r.grade===rank && r.itemLevel===itemLevel && r.kind===kind);
        const possible=outcomes(roll,enhancementCount);
        const value=choose(row.value,possible,previous?.kind===kind?previous.value:null,n=>statValue(kind,n),
          possible[Math.floor(possible.length/2)]);
        substats.push({kind,value,enhancementCount});
      }
      draft={slot:bySlot,setId,itemLevel,grade:rank,enhanceLevel,mainKind,icon:selectedIcon,substats};
    }
    function sync(){
      update({slot:slot.value,setId:set.value,itemLevel:Number(level.value),grade:grade.value,
        enhanceLevel:Number(enhance.value),mainKind:main.value,icon:icon.value,
        substats:inputs.map(r=>({kind:r.kind.value,value:Number(r.value.value),enhancementCount:Number(r.count.value)}))});
    }
    for(const control of [slot,level,grade,main,set,enhance,icon])control.onchange=sync;
    const selected={slot:initial?.slot??'weapon',itemLevel:initial?.itemLevel??85,grade:initial?.grade??'epic',
      setId:initial?.setId??'speed',mainKind:initial?.mainKind??initial?.mainStat?.kind??'attack',
      enhanceLevel:initial?.enhanceLevel??15,icon:initial?.displayIcon??initial?.icon??'',substats:initial?.substats??[]};
    update(selected);
    if(initial && (Object.keys(draft).some(k=>k!=='substats'&&draft[k]!==selected[k])||
      draft.substats.length!==selected.substats.length||draft.substats.some((s,i)=>['kind','value','enhancementCount']
        .some(key=>s[key]!==selected.substats[i]?.[key])))){
      error='原定制装备已不符合当前区服规则，请移除或重新选择该附件。';
      group.prepend(div('error',error));
    }
    function read(){
      if(error)throw new Error(error);
      const clean=(s,n)=>{
        if(s.length>n||/[\u0000-\u001f\u007f-\u009f<>]/u.test(s))throw new Error('装备名称与描述须为纯文本，不可包含控制符或尖括号。');
        return s.trim();
      };
      return {...draft,name:clean(name.value,40),description:clean(description.value,240)};
    }
    return {group,read};
  }
  // 展示预览响应冻结的实际属性。item (object) 是单件奖励，返回 HTMLElement，不从页面输入反推服务端结果。
  function preview(ui,item){
    const {node,div,text,hint}=ui,g=item.equipment;
    const art=g.displayIcon||g.icon||'';
    const block=div('gear-summary',picture(ui,art,art),
      div('',node('strong',null,(g.displayName||g.name||item.name)+' × '+item.quantity),hint(title(g))),
      g.displayDescription||g.description?text(g.displayDescription||g.description):null);
    block.setAttribute('aria-label','定制装备预览');
    const main=g.mainStat;
    if(main)block.append(text(statName(main.kind)+'  '+statValue(main.kind,main.value),'gear-primary'));
    block.append(div('gear-stat-summary',...g.substats.map(s=>text(statName(s.kind)+
      (s.enhancementCount?' ('+s.enhancementCount+')':'')+'  '+statValue(s.kind,s.value)))));
    return block;
  }
  return {isCustom,editor,preview};
})();
