"""Compile only explicitly implemented original monster kits; reject unknown source operations."""
from pathlib import Path
from decimal import Decimal
import argparse
import hashlib
import importlib.util
import json
import sys

ROOT=Path(__file__).resolve().parents[2]
STATUS={'202':('AttackDown',5000),'203':('DefenseDown',7000),'204':('SpeedDown',3000),
        '205':('Stun',0),'208':('HitChanceDown',5000)}

def bp(value):return int(Decimal(value or '0')*10000)
def fail(message):raise ValueError(message)
def effect(skill,order,operation,status='none',recipient='targets',chance=10000,turns=0,value=0,phase='impact'):
    return dict(id=skill+'.'+str(order),skillId=skill,order=order,phase=phase,operation=operation,
                recipient=recipient,status=status,chanceBp=chance,turns=turns,value=value,condition='none')

def compile_skill(source,owner,slot,acts,cs):
    sid=source['id']
    if source.get('sk_before_eff') not in ('',None,'none'):fail('Unsupported original before effect: '+sid)
    for field in ['coop_con','resource_id','sk_ai','sk_after_eff']:
        if source.get(field) not in ('',None,'none'):fail('Unsupported original skill field '+field+': '+sid)
    passive=source.get('sk_passive')
    if passive:
        if passive!='pa_m9055_3':fail('Unsupported original passive: '+passive)
        rule=cs[passive];status=cs[rule['cs_eff_value1']]
        if (rule.get('cs_timing_target'),rule.get('cs_timing'),rule.get('cs_eff1'),status.get('cs_eff1'))!=('2','2','CS_ADD','CSP_ATT_UP'):
            fail('Original attack-growth passive contract differs: '+sid)
        if status.get('cs_eff_value1')!=status.get('cs_stackinc1'):fail('Original attack-growth first/next stack differs: '+sid)
        row=dict(id=sid,heroId=owner,slot=slot,nameKey=source['name'],presentationId='',target='passive',soulBurnKind='none')
        return row,[effect(sid,1,'stack_attack_momentum','AttackMomentum','self',turns=int(status['cs_addmax']),
                           value=bp(status['cs_eff_value1']),phase='turn_start')]
    if source.get('attribute_advantage') not in ('',None,'no_weak'):fail('Unsupported original elemental rule: '+sid)
    if source.get('attribute_advantage')=='no_weak' and owner!='spirit_d_b_mon1':
        fail('No-weak rule needs an explicit implemented elemental context: '+sid)
    target={'12':'one_enemy','13':'all_enemies'}.get(source.get('target'))
    if not target:fail('Unsupported original target: '+sid+'/'+str(source.get('target')))
    if source.get('skillact') not in acts:fail('Missing original skill action: '+sid)
    row=dict(id=sid,heroId=owner,slot=slot,nameKey=source['name'],presentationId=acts[source['skillact']]['action'],
        target=target,soulBurnKind='none',cooldownTurns=int(source.get('turn_cool') or '0'),
        attackRateBp=bp(source.get('att_rate')),powerBp=bp(source.get('pow') or '1'),defensePenetrationBp=bp(source.get('def_pen')))
    result=[]
    def add(operation,**kwargs):result.append(effect(sid,len(result)+1,operation,**kwargs))
    if source.get('deal_damage')=='y':add('damage')
    for index in range(1,11):
        kind=source.get('sk_add_eff'+str(index))
        if kind in ('',None,'none'):continue
        condition=source.get('sk_add_con'+str(index));value=source.get('sk_eff_value'+str(index))
        if condition not in ('ALWAYS','ATTACK_HIT'):fail('Unsupported original condition: '+sid+'/'+str(condition))
        target=source.get('sk_add_target'+str(index))
        recipient={'12':'targets','1':'self','32':'self'}.get(target)
        if not recipient:fail('Unsupported original recipient: '+sid+'/'+str(target))
        phase='after_hit' if condition=='ATTACK_HIT' else 'after_attack'
        chance=bp(source.get('sk_add_rate'+str(index)) or '1')
        turns=int(source.get('sk_eff_turn'+str(index)) or '0')
        if kind=='CS_ADD':
            if value not in STATUS:fail('Unsupported original status: '+sid+'/'+str(value))
            if not 1<=turns<=60:fail('Unsupported original status duration: '+sid+'/'+str(turns))
            name,strength=STATUS[value]
            add('apply_status_unresistable' if source.get('sk_add_resist_ignore'+str(index))=='y' else 'apply_status',
                status=name,recipient=recipient,chance=chance,turns=turns,value=strength,phase=phase)
        elif kind=='AB_DOWN':add('reduce_readiness',recipient=recipient,chance=chance,value=bp(value),phase=phase)
        elif kind=='SUMMON':
            if target!='32' or condition!='ALWAYS' or chance!=10000:fail('Unsupported conditional monster summon: '+sid)
            add('monster_summon',status=value,recipient='self',phase=phase,
                value=1 if sid=='ms_undead_c_d_daily_2' else 0)
        elif kind=='CS_REMOVE':
            if target!='1' or value!='3075' or condition!='ALWAYS':fail('Unsupported original status removal: '+sid)
            add('remove_status',status='SpeedMomentum',recipient='self',phase=phase)
        else:fail('Unsupported original effect: '+sid+'/'+kind)
    return row,result

def immune_statuses(skill_id,skills,cs,groups):
    if skill_id in ('',None,'none'):return []
    passive=skills[skill_id]['sk_passive'];rule=cs[passive]
    if rule.get('cs_eff1')!='CSP_DEBUFF_BLOCK':fail('Unsupported original innate immunity: '+skill_id)
    ids=groups[rule['cs_eff_value1']]['cs'].split(',')
    if any(i not in ('205','243','1406') for i in ids):fail('Unsupported original innate status group: '+skill_id)
    return ids

def build(source_root):
    sys.path.insert(0,str(ROOT/'Tools'));from SourceOrigins import SourceOrigins
    origins=SourceOrigins(ROOT);source=origins.resolve('SevenEpicRaw',source_root)
    spec=importlib.util.spec_from_file_location('monster_source_help',ROOT/'Tools/Help/ImportHelp.py')
    helper=importlib.util.module_from_spec(spec);spec.loader.exec_module(helper)
    key=helper.derive_key(source/'db/equip_stat.db');cache={};pins={}
    def table(name):
        if name not in cache:
            path=source/'db'/(name+'.db');cache[name]={r['id']:r for r in helper.read_table(path,key) if r['id']}
            pins[origins.logical(path,source_root)]=hashlib.sha256(path.read_bytes()).hexdigest()
        return cache[name]
    characters={**table('character_monster_normal'),**table('character_monster_daily')}
    skills={**table('skill_monster_normal'),**table('skill_monster_daily')}
    statuses={**table('cs_monster_normal'),**table('cs_monster_daily')}
    acts=table('skillact');groups=table('skill_immune_group')
    selection=json.loads((ROOT/'Config/Monsters/Selection.json').read_text(encoding='utf-8'))
    ids=selection['playableMonsterIds'];definitions=[];compiled={};effects=[];summons=set();proof=[]
    for mid in ids:
        original=characters[mid];skill_ids=[]
        if original['type']!='monster':fail('Expected an original monster: '+mid)
        for slot in range(1,10):
            sid=original['skill'+str(slot)]
            if sid in ('','none'):continue
            row,program=compile_skill(skills[sid],mid,slot,acts,statuses)
            skill_ids.append(sid)
            if sid not in compiled:compiled[sid]=row;effects.extend(program)
            for e in program:
                if e['operation']=='monster_summon':summons.add(e['status'])
            proof.append({'monsterId':mid,'skillId':sid,'sourceSkill':skills[sid],'compiledSkill':row,'effects':program})
        definitions.append(dict(id=mid,nameKey=original['name'],formId='ordinary',presentationId=original['model_id'],
            element=original['ch_attribute'],skillIds=skill_ids,hiddenSkillIds=[],
            immuneStatusIds=immune_statuses(original['skill_immune'],skills,statuses,groups)))
    if not summons.issubset(ids):fail('Playable summon is absent from the explicit source selection: '+','.join(sorted(summons-set(ids))))
    normal=json.loads((ROOT/'Config/Dungeons/Enemies.json').read_text(encoding='utf-8'))['templates']
    anchors=[dict(level=r['level'],**r['stats']) for r in normal if r['id'].endswith('_normal')]
    anchors.sort(key=lambda r:r['level'])
    if len(anchors)!=7 or len(set(a['level'] for a in anchors))!=7:fail('Expected the seven project normal-monster budget anchors.')
    result=dict(schemaVersion=1,definitions=definitions,skills=list(compiled.values()),effects=effects,
        summons=[dict(id=mid,definitionId=mid,rank='Normal',levelOffset=0,statProfileId='normal') for mid in sorted(summons)],
        statProfiles=[dict(id='normal',levelPolicy='clamp',anchors=anchors)])
    provenance=dict(schemaVersion=1,sourcePins=pins,selectionSha256=hashlib.sha256((ROOT/'Config/Monsters/Selection.json').read_bytes()).hexdigest(),
        projectBalanceSource='Config/Dungeons/Enemies.json',projectBalanceSha256=hashlib.sha256((ROOT/'Config/Dungeons/Enemies.json').read_bytes()).hexdigest(),
        limitations=['Source 243 Fear and 1406 death-declaration are retained innate immunity identities; neither status is emitted by the current battle skill catalog.',
        'Dark source no_weak has no disadvantaged elemental matchup in this five-element model; no blanket elemental advantage is granted.'],
        passiveSourceRows={key:statuses[key] for key in ['pa_m9055_3','3031','3075','pa_boss_res_1406']},
        immuneSourceSkill=skills['ps_boss_res_1406'],immuneSourceGroup=groups['g_boss_general1_1406'],
        sourceCharacters=[characters[mid] for mid in ids],skills=proof)
    return result,provenance

def main():
    p=argparse.ArgumentParser(description=__doc__);p.add_argument('--source',default=None);p.add_argument('--check',action='store_true')
    p.add_argument('--presentation-only',action='store_true',help='Only refresh the independent monster text asset; never write Config or gameplay outputs.')
    args=p.parse_args()
    result,proof=build(args.source)
    translations=json.loads((ROOT/'Config/Monsters/TextZh.json').read_text(encoding='utf-8'))
    sys.path.insert(0,str(ROOT/'Tools'));from SourceOrigins import SourceOrigins
    source=SourceOrigins(ROOT).resolve('SevenEpicRaw',args.source)
    spec=importlib.util.spec_from_file_location('monster_text_help',ROOT/'Tools/Help/ImportHelp.py')
    helper=importlib.util.module_from_spec(spec);spec.loader.exec_module(helper)
    text_path=source/'text/ja/text.db';text={r['id']:r['text'] for r in helper.read_table(text_path,helper.derive_key(source/'db/equip_stat.db'))}
    messages={};sources=[]
    def add(key,display,source_key,origin='project-translation'):
        if source_key not in text:fail('Missing original Japanese monster text: '+source_key)
        messages[key]=display;sources.append(dict(key=key,sourceId='SevenEpicRaw/text/ja/text.db#'+source_key,
            text=text[source_key],displayOrigin=origin))
    for definition in result['definitions']:
        key=definition['nameKey'];add(key,translations['names'][key],key,'video-09:50-and-project-translation' if definition['id']=='spirit_d_b_mon1' else 'project-translation')
    for original in proof['sourceCharacters']:
        for field,section in [('2line','introductions'),('story','stories')]:
            key=original[field]
            if key not in messages:add(key,translations[section][key],key)
    for row in proof['skills']:
        raw=row['sourceSkill'];name,description=translations['skills'][raw['id']]
        if raw['name'] in messages:continue
        add(raw['name'],name,raw['name']);add(raw['sk_description'],description,raw['sk_description'])
    for status_id,(name,description) in translations['immunities'].items():
        icon={'205':'stic_stun','243':'stic_fear'}[status_id] if status_id!='1406' else ''
        add('monster.immune.'+status_id+'.name',name,'1406_csnm' if status_id=='1406' else icon+'_skeffnm')
        description_key='monster.immune.'+status_id+'.description';messages[description_key]=description
        sources.append(dict(key=description_key,sourceId='SevenEpicRaw/db/skill_immune_group.db#g_boss_general1_1406',
            text='205,243,1406',displayOrigin='project-rule-summary'))
    statuses={r['id']:r for r in helper.read_table(source/'db/cs_player.db',helper.derive_key(source/'db/equip_stat.db'))}
    localized=json.loads((ROOT/'Config/BattleText/OriginalZhs.json').read_text(encoding='utf-8'))['entries']
    related={s for row in proof['skills'] for i in range(1,5) for s in row['sourceSkill'].get('sk_eff_explain'+str(i),'').split(',') if s and s!='none'}
    for status_id in sorted(related):
        icon=statuses[status_id]['cs_icon'].split(',')[0]
        for suffix in ['name','description']:
            candidates=[(key,entry) for key,entry in localized.items() if key.startswith('battle.status.') and key.endswith('.'+suffix) and entry['sourceId']==icon]
            if len(candidates)!=1:fail('Original status localization does not resolve uniquely: '+status_id+'/'+suffix)
            original_key,entry=candidates[0];display=entry['text']
            if any(x in display for x in ['{','}','<#','</>']):fail('Related status text needs an explicit original parameter renderer: '+original_key)
            if hashlib.sha256(display.encode('utf-8')).hexdigest()!=entry['displaySha256']:fail('Existing original status localization hash differs: '+original_key)
            add('monster.status.'+status_id+'.'+suffix,display,entry['textId'],'project-localization-reused-status-text')
    text_result=dict(schemaVersion=1,locale='zh-CN',messages=[dict(key=k,zhCn=v) for k,v in sorted(messages.items())],
        sources=sources,sourceSha256=hashlib.sha256(text_path.read_bytes()).hexdigest(),translationProvenance=translations['provenance'])
    for path,value in [('Config/Monsters/Catalog.json',result),('Assets/Game/Modules/CharacterPresentation/Res/Monsters/MonsterRules.json',result),
                       ('Config/Monsters/SourceRules.json',proof),('Assets/Game/Modules/CharacterPresentation/Res/Monsters/MonsterText.json',text_result)]:
        if args.presentation_only and not path.endswith('/MonsterText.json'):continue
        dest=ROOT/path;data=json.dumps(value,ensure_ascii=False,indent=2,allow_nan=False)+'\n'
        if args.check:
            if not dest.is_file() or dest.read_text(encoding='utf-8')!=data:fail('Generated monster rules differ: '+path)
        elif not dest.is_file() or dest.read_text(encoding='utf-8')!=data:
            dest.parent.mkdir(parents=True,exist_ok=True);dest.write_text(data,encoding='utf-8',newline='\n')
    print(json.dumps({k:len(result[k]) for k in ['definitions','skills','effects','summons','statProfiles']}))

if __name__=='__main__':main()
