"""Import the 82 explicitly sorted original filter rows and only their 55 original UI glyphs."""
from pathlib import Path
import argparse
import hashlib
import importlib.util
import json
import re
import sys
import uuid

ROOT=Path(__file__).resolve().parents[2]
sys.path.insert(0,str(ROOT/'Tools'))
from SourceOrigins import SourceOrigins
SOURCE_ORIGINS=SourceOrigins(project=ROOT)
SOURCE_ID='SevenEpicRaw'
COMMON={
    'buff_remove':'effect_dispel','debuff_remove':'effect_cleanse','buff_down':'effect_reduce_buff',
    'debuff_down':'effect_reduce_debuff','coop':'effect_dual_attack','dhp':'effect_injury',
    'counter':'effect_counter','nocounterattack':'effect_no_counter','revive':'effect_revive',
    'reviveblock':'effect_no_revive','soul_down':'effect_reduce_soul','ab_up':'effect_raise','ab_down':'effect_reduce',
    'add_turn':'effect_extra_turn','cool_down':'effect_reduce_cd','cool_up':'effect_extend_cd',
    'con_up':'effect_hit','cri_confirmed':'effect_critical','dmg_reduce':'effect_guard','guard':'effect_share',
    'dodge_up':'effect_evasion','ignore_guard':'effect_ignore_damage_share',
    'dmg_limit':'status_DamageLimit','defpen_reduce':'status_PenetrationResistanceUp'}

def sha(raw):return hashlib.sha256(raw).hexdigest()
def require(condition,message):
    if not condition:raise ValueError(message)

def source_id(path,root):
    relative=path.relative_to(root).as_posix()
    return SOURCE_ORIGINS.logical(SOURCE_ORIGINS.origins[SOURCE_ID]+'/'+relative)

def status_keys(world):
    # Imported PascalCase filenames are not the source identities used in skill_effectexplain.
    sources={f['asset']:Path(f['source']).stem for f in world['files'] if 'asset' in f}
    keys={sources[row['asset']]:row['kind'] for row in world['statuses']}
    # The revival and penetration slots reuse art belonging to different conditions.
    for shared in ('stic_bless','stic_att_inc'):
        keys.pop(shared,None)
    keys['stic_endure']='SkillNullifier'
    return keys

def refresh_keys(data,world):
    keys=status_keys(world)
    sprites={Path(entry['target']).stem:Path(entry['source']).stem for entry in data['textures']}
    require(len(data['choices'])==82 and len(sprites)==55,'Unexpected original filter shape')
    for row in data['choices']:
        if row['group']=='general':
            effect=row['sourceTextId'].removeprefix('filter_').removesuffix('_de')
            target=COMMON.get(effect)
        else:
            stem=sprites[row['icon']]
            target='status_'+keys[stem] if stem in keys else None
        row['key']=target or 'native_'+row['id']
    require(len({row['key'] for row in data['choices']})==82,'Filter key collision')
    return data

def prepare(source,locale):
    spec=importlib.util.spec_from_file_location('filter_source',ROOT/'Tools/Help/ImportHelp.py')
    module=importlib.util.module_from_spec(spec);spec.loader.exec_module(module)
    key=module.derive_key(source/'db/equip_stat.db')
    rows=module.read_table(source/'db/skill_effectfilter.db',key)
    descriptions={r['id']:r for r in module.read_table(source/'db/skill_effectexplain.db',key)}
    text=json.loads(locale.read_text(encoding='utf-8-sig'))
    world=json.loads((ROOT/'Assets/Game/Modules/BattleScene/Res/Textures/Hud/Statuses/Source.json').read_text(encoding='utf-8'))
    icons=status_keys(world)
    choices=[];textures=[]
    for kind,group in [('buff','enhance'),('debuff','weaken'),('common','general')]:
        expected=28 if kind=='buff' else 27
        ordered=sorted((r for r in rows if r['type']==kind),key=lambda r:int(r['sort']))
        require(len(ordered)==expected and [int(r['sort']) for r in ordered]==list(range(1,expected+1)), 'Unexpected original group/order: '+kind)
        for row in ordered:
            description=descriptions.get(row['effect_id']);stem=description['icon'] if description else None
            target=COMMON.get(row['effect_id']) if kind=='common' else ('status_'+icons[stem] if stem in icons else None)
            text_id=row['effect_description'] if kind=='common' else description['name']
            label=text[text_id]
            require(bool(re.search('[\u3400-\u9fff]',label)) and label!=text_id,'Original Chinese label is missing: '+row['id'])
            icon='' if kind=='common' else 'Effect'+('Buff' if kind=='buff' else 'Debuff')+row['sort'].zfill(2)
            choices.append({'id':row['id'],'group':group,'order':int(row['sort']),'key':target or 'native_'+row['id'],
                'icon':icon,'labelKey':'arena.draft.filter.native.'+row['id'],'text':label,'sourceTextId':text_id})
            if icon:
                require(bool(re.fullmatch('[a-z0-9_]+',stem)),'Unsafe original icon identity')
                original=source/'buff'/(stem+'.png');raw=original.read_bytes()
                require(raw.startswith(b'\x89PNG\r\n\x1a\n'),'Expected original PNG: '+stem)
                target='Assets/Game/Common/Res/Textures/Formation/Controls/'+icon+'.png'
                textures.append({'source':source_id(original,source),'sourceSha256':sha(raw),'target':target,'bytes':len(raw)})
    require(len(choices)==82 and len(textures)==55,'Original filter source cardinality changed')
    require(len({(r['group'],r['key']) for r in choices})==82,'A source filter key collides')
    return {'schemaVersion':1,'sources':[{'path':source_id(source/'db'/(n+'.db'),source),'sha256':sha((source/'db'/(n+'.db')).read_bytes())}
        for n in ['skill_effectfilter','skill_effectexplain']], 'choices':choices,'textures':textures}

def meta_text():
    return 'fileFormatVersion: 2\nguid: '+uuid.uuid4().hex+'\nTextureImporter:\n  externalObjects: {}\n  serializedVersion: 12\n  mipmaps:\n    enableMipMap: 0\n    sRGBTexture: 1\n  isReadable: 0\n  textureSettings:\n    filterMode: 1\n    wrapU: 1\n    wrapV: 1\n  textureType: 8\n  spriteMode: 1\n  spritePixelsToUnits: 100\n  alphaIsTransparency: 1\n  textureCompression: 0\n'

def import_combat(source,check):
    original=source/'img/cm_icon_etcbattle.png';raw=original.read_bytes()
    target=ROOT/'Assets/Game/Common/Res/Textures/Formation/Controls/FilterCombat.png'
    meta=Path(str(target)+'.meta')
    proof={'source':source_id(original,source),'sourceSha256':sha(raw),'target':target.relative_to(ROOT).as_posix(),
        'bytes':len(raw),'targetSha256':sha(raw),'sourceLayout':source_id(source/'wnd/sorting_filter_stat_list.csb',source),
        'layoutSha256':sha((source/'wnd/sorting_filter_stat_list.csb').read_bytes()),
        'sourceNode':'Node/n_stat_box/btn_sort1/icon','sourceSize':[40,40],'sourceScale':[.8,.8]}
    record=target.with_name('FilterCombatSrc.json')
    if not check:
        require(not target.exists() or target.read_bytes()==raw,'Refusing changed combat-power glyph')
        target.write_bytes(raw)
        if not meta.exists():meta.write_text(meta_text(),encoding='utf-8')
        record.write_text(json.dumps(proof,ensure_ascii=False,indent=2)+'\n',encoding='utf-8')
        if not Path(str(record)+'.meta').exists():
            Path(str(record)+'.meta').write_text('fileFormatVersion: 2\nguid: '+uuid.uuid4().hex+'\nTextScriptImporter:\n  externalObjects: {}\n',encoding='utf-8')
    require(target.is_file() and meta.is_file() and target.read_bytes()==raw,'Missing original combat-power glyph')
    require(record.is_file() and json.loads(record.read_text(encoding='utf-8'))==proof,'Stale combat-power source provenance')

def import_toggle(source,check):
    folder=ROOT/'Assets/Game/Modules/Arena/Res/Textures/Draft/Filters'
    layout=source/'wnd/filter_toggle_item.csb'
    proof={'sourceLayout':source_id(layout,source),'layoutSha256':sha(layout.read_bytes()),'sourceRootSize':[266,62],
        'offBackgroundRgba':[136,136,136,127],'onBackgroundRgba':[107,193,27,255],'icons':[]}
    for stem,name in [('bg_toggle','FilterToggle'),('icon_menu_x','FilterToggleOff'),('icon_menu_one_select','FilterToggleOn')]:
        original=source/'img'/(stem+'.png');raw=original.read_bytes();target=folder/(name+'.png');meta=Path(str(target)+'.meta')
        if not check:
            require(not target.exists() or target.read_bytes()==raw,'Refusing changed compact-toggle PNG')
            target.write_bytes(raw)
            if not meta.exists():meta.write_text(meta_text(),encoding='utf-8')
        require(target.is_file() and meta.is_file() and target.read_bytes()==raw,'Missing original compact-toggle PNG: '+name)
        proof['icons'].append({'source':source_id(original,source),'target':target.relative_to(ROOT).as_posix(),'sourceSha256':sha(raw),'targetSha256':sha(raw),'bytes':len(raw)})
    record=folder/'FilterToggleSrc.json'
    if not check:
        record.write_text(json.dumps(proof,ensure_ascii=False,indent=2)+'\n',encoding='utf-8')
        if not Path(str(record)+'.meta').exists():Path(str(record)+'.meta').write_text('fileFormatVersion: 2\nguid: '+uuid.uuid4().hex+'\nTextScriptImporter:\n  externalObjects: {}\n',encoding='utf-8')
    require(record.is_file() and json.loads(record.read_text(encoding='utf-8'))==proof,'Stale compact-toggle source provenance')

def main():
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--source-root',type=Path,default=None)
    parser.add_argument('--locale',type=Path,default=ROOT/'.artifacts/roster-data/text.zhs.json')
    parser.add_argument('--check',action='store_true')
    parser.add_argument('--refresh-keys',action='store_true',help='Rebind existing source slots without importing artwork')
    args=parser.parse_args()
    if args.refresh_keys:
        config=ROOT/'Assets/Game/Modules/Arena/Configs/FilterChoices.json'
        world=ROOT/'Assets/Game/Modules/BattleScene/Res/Textures/Hud/Statuses/Source.json'
        data=refresh_keys(json.loads(config.read_text(encoding='utf-8')),json.loads(world.read_text(encoding='utf-8')))
        if not args.check:
            config.write_text(json.dumps(data,ensure_ascii=False,indent=2)+'\n',encoding='utf-8',newline='\n')
        require(data==json.loads(config.read_text(encoding='utf-8')),'Source filter bindings are stale')
        return
    if args.source_root is None:args.source_root=SOURCE_ORIGINS.resolve(SOURCE_ID)
    data=prepare(args.source_root,args.locale)
    import_combat(args.source_root,args.check)
    import_toggle(args.source_root,args.check)
    config=ROOT/'Assets/Game/Modules/Arena/Configs/FilterChoices.json'
    if not args.check:
        config.write_text(json.dumps(data,ensure_ascii=False,indent=2)+'\n',encoding='utf-8')
    require(config.is_file() and json.loads(config.read_text(encoding='utf-8'))==data,'Source-ordered FilterChoices data is missing or stale')
    proof=[]
    for image in data['textures']:
        destination=ROOT/image['target'];meta=Path(str(destination)+'.meta');raw=(args.source_root/SOURCE_ORIGINS.relative(image['source'],SOURCE_ID)).read_bytes()
        if not args.check:
            destination.parent.mkdir(parents=True,exist_ok=True)
            require(not destination.exists() or destination.read_bytes()==raw,'Refusing to overwrite a changed UI import')
            destination.write_bytes(raw)
            if not meta.exists():meta.write_text(meta_text(),encoding='utf-8')
        require(destination.is_file() and meta.is_file() and destination.read_bytes()==raw,'Original filter icon/meta missing or changed: '+destination.name)
        proof.append({**image,'targetSha256':sha(destination.read_bytes()),'metaSha256':sha(meta.read_bytes())})
    labels=ROOT/'Assets/Game/Modules/Arena/Configs/ArenaZhHans.json';content=labels.read_text(encoding='utf-8-sig')
    parsed=json.loads(content);existing={r['key']:r['text'] for r in parsed['rows']}
    pending=[]
    for row in data['choices']:
        if row['labelKey'] not in existing:pending.append({'key':row['labelKey'],'text':row['text']})
        else:require(existing[row['labelKey']]==row['text'],'Changed source translation: '+row['labelKey'])
    if not args.check and pending:
        end=content.rindex('\n  ]');addition='\n'.join('    '+json.dumps(row,ensure_ascii=False) for row in pending)
        content=content[:end]+',\n'+addition.replace('}\n    {','},\n    {')+content[end:]
        json.loads(content);labels.write_text(content,encoding='utf-8',newline='\n')
    else:require(not pending,'The original filter locale entries are missing')
    if not args.check:
        path=ROOT/'Assets/Game/Modules/Arena/Res/Textures/Draft/Filters/Effects/FilterFxSource.json'
        path.write_text(json.dumps({'sourceTables':data['sources'],'uiTransfer':'Byte-identical original UI PNG; existing world gamma-transferred art unchanged.','icons':proof},ensure_ascii=False,indent=2)+'\n',encoding='utf-8')
    print('Verified 82 original Chinese choices; 55 effect PNG/meta pairs, original CP and 3 compact-toggle PNGs')

if __name__=='__main__':main()
