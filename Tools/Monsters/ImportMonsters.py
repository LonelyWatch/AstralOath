"""Selective original-monster import. Never mutates the source pack or hero manifests."""
from pathlib import Path, PurePosixPath
import argparse
import hashlib
import importlib.util
import json
import re
import shutil
import sys
import uuid

ROOT=Path(__file__).resolve().parents[2]
OUTPUT='Assets/Game/Modules/CharacterPresentation/Res/Monsters'
KINDS={'.scsp':('Skeletons','Spine.json'),'.sct':('Textures','.png'),'.sct2':('Textures','.png'),
       '.atlas':('Atlas','Atlas.txt'),'.stg':('Graphs','.json'),'.cfx':('Effects','.json'),
       '.particle':('Effects','Particle.json'),'.timeline':('Configs','Timeline.json'),
       '.png':('Ui','.png'),'.jpg':('Textures','.jpg'),'.jpeg':('Textures','.jpeg'),'.webp':('Effects','.webp'),
       '.opt':('Configs','Opt.json'),'.frag':('Shaders','.txt')}

def checked(source):
    if not isinstance(source,str) or not source.isascii() or '\\' in source or ':' in source or source.startswith('/'):
        raise ValueError('Expected a relative ASCII source identity.')
    parts=source.split('/')
    if any(p in ('','.','..') for p in parts) or PurePosixPath(source).suffix not in KINDS:
        raise ValueError('Unsupported or unsafe monster source: '+source)
    return PurePosixPath(source)

def guid(identity):
    return uuid.uuid5(uuid.NAMESPACE_URL,'astraloath/monster/'+identity).hex

def output_name(source):
    path=checked(source);tokens=re.findall(r'[A-Za-z]+[0-9]*|[0-9]+',path.stem)
    while tokens and tokens[0] in ('m','c','eff'):tokens.pop(0)
    aliases={'eff':'Fx','skeff':'Fx','skill':'Skill','sk1':'Sk1','sk2':'Sk2','sk3':'Sk3','skeleton':'Skel','undead':'Undead','pati':'Pt','pati1':'Pt1','pati2':'Pt2','pati3':'Pt3'}
    stem=''.join(aliases.get(t,t[:1].upper()+t[1:]) for t in tokens)
    suffix=KINDS[path.suffix][1];stem+=suffix.rsplit('.',1)[0] if not suffix.startswith('.') else ''
    if len(stem)>20:
        short=''.join(aliases.get(t,t[:1].upper()+t[1:]) for t in tokens[:2])
        stem=short[:14]+hashlib.sha256(source.encode()).hexdigest()[:6].upper()
    return stem+'.'+suffix.rsplit('.',1)[-1]

def plan_sources(sources,existing,texture_sources=()):
    result=[];paths={}
    for source in sorted(set(sources)):
        p=checked(source)
        if source in existing:
            old=existing[source]
            row={'source':source,'path':old['path'],'address':old['address'],'reused':True}
        else:
            category='Textures' if source in texture_sources else KINDS[p.suffix][0]
            target=OUTPUT+'/'+category+'/'+p.parts[0].capitalize()+'/'+output_name(source)
            row={'source':source,'path':target,'address':'monster/source/'+source,'reused':False}
        old=paths.get(row['path'].casefold())
        if old and old!=source:raise ValueError('Canonical monster output collision: '+source+' / '+old)
        paths[row['path'].casefold()]=source;result.append(row)
    return result

def skeleton_plan(plan):
    """Keep raw converted JSON and runtime skeleton descriptors at separate identities."""
    result=[]
    for entry in plan:
        if entry['reused'] or not entry['source'].endswith('.scsp'):
            result.append(entry);continue
        raw=dict(entry);raw['address']+='/json';raw['derivedJson']=True
        result.append(raw)
        descriptor=dict(entry);descriptor['descriptor']=True
        descriptor['jsonAddress']=raw['address']
        descriptor['path']=OUTPUT+'/Sources/'+PurePosixPath(entry['source']).parts[0].capitalize()+'/'+output_name(entry['source']).replace('Spine.json','Source.json')
        result.append(descriptor)
    return result

def write_meta(path,identity,texture=False,sprite=False,linear=False):
    path=Path(path)
    text_asset=path.name.endswith(('.json.meta','.txt.meta'))
    if path.exists():
        # Correct only this importer's own new text assets; never rewrite a
        # reused original dependency or change the established GUID.
        if text_asset:
            old=path.read_text(encoding='utf-8')
            if 'guid: '+guid(identity)+'\n' in old and '\nDefaultImporter:\n' in old:
                path.write_text(old.replace('\nDefaultImporter:\n','\nTextScriptImporter:\n'),encoding='utf-8',newline='\n')
        return
    if texture:
        importer='''TextureImporter:
  internalIDToNameTable: []
  externalObjects: {}
  serializedVersion: 12
  mipmaps:
    mipMapMode: 0
    enableMipMap: 0
    sRGBTexture: 1
  isReadable: 0
  streamingMipmaps: 0
  textureSettings:
    serializedVersion: 2
    filterMode: 1
    aniso: 1
    mipBias: 0
    wrapU: 1
    wrapV: 1
    wrapW: 1
  nPOTScale: 0
  textureType: 0
  textureShape: 1
  maxTextureSize: 8192
  textureFormat: 1
  textureCompression: 0
  compressionQuality: 100
  spriteMode: 0
  spriteMeshType: 0
  spritePixelsToUnits: 100
  spritePivot: {x: 0.5, y: 0.5}
  spriteBorder: {x: 0, y: 0, z: 0, w: 0}
  alphaUsage: 1
  alphaIsTransparency: 0
  spriteGenerateFallbackPhysicsShape: 0
  platformSettings:
  - serializedVersion: 3
    buildTarget: DefaultTexturePlatform
    maxTextureSize: 8192
    resizeAlgorithm: 0
    textureFormat: -1
    textureCompression: 0
    compressionQuality: 100
    crunchedCompression: 0
    allowsAlphaSplitting: 0
    overridden: 0
    androidETC2FallbackOverride: 0
    forceMaximumCompressionQuality_BC6H_BC7: 0
  spriteSheet:
    serializedVersion: 2
    sprites: []
    outline: []
    physicsShape: []
    bones: []
    spriteID: 
    internalID: 0
    vertices: []
    indices: 
    edges: []
    weights: []
    secondaryTextures: []
    nameFileIdTable: {}
  mipmapLimitGroupName: 
  userData: 
  assetBundleName: 
  assetBundleVariant: 
'''
        if sprite:importer=importer.replace('  textureType: 0','  textureType: 8').replace('  spriteMode: 0','  spriteMode: 1')
        if linear:importer=importer.replace('  sRGBTexture: 1','  sRGBTexture: 0')
    else:importer=('TextScriptImporter' if text_asset else 'DefaultImporter')+':\n  externalObjects: {}\n  userData: \n  assetBundleName: \n  assetBundleVariant: \n'
    folder='folderAsset: yes\n' if path.with_suffix('').is_dir() else ''
    path.write_text('fileFormatVersion: 2\nguid: '+guid(identity)+'\n'+folder+importer,encoding='utf-8',newline='\n')

def write_json(path,data):
    path=Path(path);path.parent.mkdir(parents=True,exist_ok=True)
    text=json.dumps(data,ensure_ascii=False,indent=2,allow_nan=False)+'\n'
    if not path.is_file() or path.read_text(encoding='utf-8')!=text:path.write_text(text,encoding='utf-8',newline='\n')

def body_material(source,body,opt):
    """Read the original opt instead of guessing a shader from a monster ID or white pixel."""
    if not opt:return None
    checked(opt);data=json.loads((source/opt).read_text(encoding='utf-8-sig'))
    if set(data)!={'body','attach'} or data['attach'] or set(data['body'])!={'source','shader'}:
        raise ValueError('Unsupported original body material envelope: '+opt)
    spec=data['body'];shader=spec['shader']
    if spec['source']!=PurePosixPath(body).name or set(shader)!={'name','args'} or shader['name']!='dreamer_base' or len(shader['args'])!=2:
        raise ValueError('Unimplemented original body shader contract: '+opt)
    args=[]
    for argument in shader['args']:
        checked(argument);actual=argument if (source/argument).is_file() else str(PurePosixPath(argument).with_suffix('.sct'))
        checked(actual)
        if not (source/actual).is_file():raise ValueError('Missing original body shader texture: '+argument)
        args.append(actual)
    original_shader='system/program/'+shader['name']+'.frag'
    if not (source/original_shader).is_file():raise ValueError('Missing original fragment shader: '+original_shader)
    return dict(source=opt,shader=shader['name'],shaderSource=original_shader,texture=args[0],mask=args[1])

def idle_contract(source,timeline):
    if not timeline:return [],[]
    data=json.loads((source/timeline).read_text(encoding='utf-8-sig'));frames=data['timeline'].get('default',{}).get('idle',{}).get('frames',[])
    rows=[]
    for frame in frames:
        if frame.get('func')!='effect':raise ValueError('Unsupported original idle model frame: '+timeline)
        p=frame['param'];allowed={'id','source','location','locationBone','x','y','scale','z'}
        if set(p)-allowed or p.get('location')!=1 or not p.get('locationBone'):raise ValueError('Unsupported original idle effect anchor: '+timeline)
        effect='effect/'+p['source']+'.cfx';checked(effect)
        if not (source/effect).is_file():raise ValueError('Missing original idle effect: '+effect)
        rows.append(dict(source=effect,bone=p['locationBone'],offset={'x':float(p.get('x',0)),'y':float(p.get('y',0))},
                         scale=float(p.get('scale',1)),sortingOrder=int(p.get('z',0)),loop=True))
    return (['idle'] if rows else []),rows

def import_selected(source_root,apply=False):
    sys.path.insert(0,str(ROOT/'Tools'));from SourceOrigins import SourceOrigins
    origins=SourceOrigins(ROOT);source=origins.resolve('SevenEpicRaw',source_root)
    sys.path.insert(0,str(ROOT/'Tools/CharacterAssets'));import ImportCharacters as convert
    convert._name_paths.configure_project(ROOT)
    selection=json.loads((ROOT/'Config/Monsters/Selection.json').read_text(encoding='utf-8'))
    spec=importlib.util.spec_from_file_location('monster_source_help',ROOT/'Tools/Help/ImportHelp.py')
    helper=importlib.util.module_from_spec(spec);spec.loader.exec_module(helper)
    key=helper.derive_key(source/'db/equip_stat.db')
    table_cache={}
    def table(name):
        if name not in table_cache:table_cache[name]=helper.read_table(source/'db'/(name+'.db'),key)
        return table_cache[name]
    characters={row['id']:row for name in ['character_monster_normal','character_monster_daily'] for row in table(name)}
    skills={row['id']:row for name in ['skill_monster_normal','skill_monster_daily'] for row in table(name)}
    acts={row['id']:row for row in table('skillact')}
    source_statuses={row['id']:row for name in ['cs_monster_normal','cs_monster_daily','cs_player'] for row in table(name)}
    existing_manifest=convert._name_paths.read_path(ROOT/convert.MANIFEST)
    existing={entry['source']:entry for entry in json.loads(existing_manifest.read_text(encoding='utf-8-sig'))['entries']}
    closure=convert.Closure(source);records=[];roots=[];related_statuses={};texture_sources=set();mask_sources=set()
    for identifier in selection['monsterIds']:
        row=characters.get(identifier)
        if row is None or row.get('type')!='monster' or re.fullmatch(r'c[0-9]{4}.*',identifier):
            raise ValueError('Explicit real monster ID not found: '+identifier)
        body='model/'+row['model_id']+'.scsp';root_set=[body]
        timeline=str(PurePosixPath(body).with_suffix('.timeline'))
        if (source/timeline).is_file():root_set.append(timeline)
        material=None;idle_animations=[];idle_effects=[]
        if identifier in selection.get('playableMonsterIds',[]):
            option=row.get('model_opt','');option='model/'+option if option else ''
            material=body_material(source,body,option)
            idle_animations,idle_effects=idle_contract(source,timeline if timeline in root_set else '')
            if material:
                deps=[material[k] for k in ['texture','mask','shaderSource']]
                closure.dependencies[option]=deps;closure.dependencies[material['shaderSource']]=[];root_set.append(option)
                texture_sources.update([material['texture'],material['mask']]);mask_sources.add(material['mask'])
        portrait='portrait/'+row['face_id']+'.scsp'
        if (source/portrait).is_file():root_set.append(portrait)
        face='face/'+row['face_id']+'_s.png';root_set.append(face)
        turn_portrait='face/'+row['face_id']+'_su.png' if identifier in selection['playableMonsterIds'] else None
        if turn_portrait:
            if not (source/turn_portrait).is_file():raise ValueError('Missing original turn portrait: '+turn_portrait)
            root_set.append(turn_portrait)
        active=[]
        for slot in range(1,10):
            skill_id=row['skill'+str(slot)]
            if skill_id in ('','none'):continue
            skill=skills.get(skill_id)
            if skill is None:raise ValueError('Missing monster skill: '+skill_id)
            act=acts.get(skill.get('skillact',''))
            icon='skill/'+skill['sk_icon']+'.png'
            if not (source/icon).is_file():raise ValueError('Missing original skill icon: '+icon)
            root_set.append(icon)
            if act:
                graph='stagept/'+act['action']+'.stg';root_set.append(graph)
            else:graph=''
            active.append({'id':skill_id,'slot':slot,'graph':graph,'icon':icon,'presentationId':act['action'] if act else '',
                           'passive':bool(skill.get('sk_passive')),'nameKey':skill['name'],'descriptionKey':skill['sk_description'],
                           'cooldownTurns':int(skill.get('turn_cool') or 0),
                           'relatedStatusIds':[s for i in range(1,5) for s in skill.get('sk_eff_explain'+str(i),'').split(',') if s and s!='none']})
        if identifier in selection.get('playableMonsterIds',[]):
            for status_id in sorted({sid for skill in active for sid in skill['relatedStatusIds']}):
                status=source_statuses[status_id];icon='buff/'+status['cs_icon'].split(',')[0]+'.png';root_set.append(icon)
                related_statuses[status_id]={'id':status_id,'nameKey':'monster.status.'+status_id+'.name',
                    'descriptionKey':'monster.status.'+status_id+'.description','icon':icon,'debuff':status['cs_type']=='debuff',
                    'sourceStatus':status}
        immunities=[]
        if identifier=='spirit_d_b_mon1':
            for status_id in ['205','243','1406']:
                status=source_statuses[status_id];icon='buff/'+status['cs_icon'].split(',')[0]+'.png';root_set.append(icon)
                immunities.append({'id':status_id,'nameKey':'monster.immune.'+status_id+'.name',
                    'descriptionKey':'monster.immune.'+status_id+'.description','icon':icon,'sourceIconSequence':status['cs_icon'].split(',')})
        for root in root_set:closure.include(root,identifier)
        roots.extend(root_set)
        records.append({'id':identifier,'playable':identifier in selection.get('playableMonsterIds',[]),'nameKey':row['name'],'model':body,'timeline':timeline if timeline in root_set else '',
                        'portrait':portrait if portrait in root_set else body,'face':face,'skin':row['skin'] or 'default',
                        **({'turnPortrait':turn_portrait} if turn_portrait else {}),
                        'scale':float(row['scale'] or 1),'element':row['ch_attribute'],'role':row['role'],
                        'sourceTable':'character_monster_daily' if any(x['id']==identifier for x in table('character_monster_daily')) else 'character_monster_normal',
                        'skills':active,'immunities':immunities,'sourceCharacter':row,'idleAnimations':idle_animations,'idleEffects':idle_effects,
                        **({'bodyMaterial':material} if material else {})})
    plan=skeleton_plan(plan_sources(closure.dependencies,existing,texture_sources));by_source={p['source']:p for p in plan if not p.get('derivedJson')}
    for entry in plan:
        raw=(source/entry['source']).read_bytes();entry['sourceId']=origins.logical(source/entry['source'],source_root)
        entry['sourceSha256']=hashlib.sha256(raw).hexdigest();entry['sourceBytes']=len(raw)
        entry['dependencies']=closure.dependencies[entry['source']]
    audio={}
    for bank in ['gerneal','sfx1']:
        for event,samples in convert.audio_events((source/f'sound/{bank}.yml').read_text(encoding='utf-8-sig')).items():
            audio[event]={'bank':'characterlab/source/sound/'+bank+'.bank','samples':samples}
    for record in records:
        model_id=record['sourceCharacter']['model_id']
        record['animationAudio']={k:v for k,v in audio.items() if k.startswith('event:/model/'+model_id+'/ani/')}
        for sk in record['skills']:
            event='event:/skill/'+sk['presentationId'];sk['effectEvent']=event if event in audio else ''
            sk['effectBank']=audio[event]['bank'] if event in audio else ''
    result={'schemaVersion':1,'sourceSelectionSha256':hashlib.sha256((ROOT/'Config/Monsters/Selection.json').read_bytes()).hexdigest(),
            'monsters':records,'statuses':list(related_statuses.values()),'assets':plan,'diagnostics':closure.diagnostics}
    out=ROOT/'.artifacts/DungeonRedo/Import'
    write_json(out/'Plan.json',result)
    if not apply:return result
    # Reuse the same audited neutral-white PMA rule and strict source checks as
    # the character importer; do not broaden thresholds or alter unlisted regions.
    white_pma=convert.load_white_pma_regions(source,closure.dependencies)
    # First convert the entire new closure into the owned artifacts directory.
    for entry in plan:
        if entry['reused']:
            actual=convert._name_paths.read_path(ROOT/entry['path'])
            if not actual.is_file():raise ValueError('Existing reusable dependency is missing: '+entry['path'])
            entry['outputSha256']=hashlib.sha256(actual.read_bytes()).hexdigest();continue
        src=source/entry['source'];dst=out/'Candidate'/entry['path'];dst.parent.mkdir(parents=True,exist_ok=True)
        ext=src.suffix
        if entry.get('descriptor'):
            raw=next(p for p in plan if p['address']==entry['jsonAddress'])
            atlas=next((d for d in closure.dependencies[entry['source']] if d.endswith('.atlas')),None)
            pages=convert.atlas_pages(source,atlas) if atlas else []
            write_json(dst,{'version':raw['conversion']['spineVersion'],'jsonAddress':raw['address'],
                'atlasAddress':by_source[atlas]['address'] if atlas else '',
                'pages':[{'name':p['name'],'address':by_source[p['source']]['address']} for p in pages],
                'premultipliedAlpha':True,'scale':.01})
        elif ext=='.scsp':
            try:entry['conversion']=convert.convert_scsp(src,dst)
            except ValueError as error:raise ValueError('Monster source conversion failed: '+entry['source']+': '+str(error)) from error
        elif ext in ('.sct','.sct2'):entry['conversion']=convert.convert_sct(src,dst,white_pma_regions=white_pma.get(entry['source']))
        elif ext=='.atlas':
            # The source can be an alias containing only another atlas filename.
            # Keep its source identity/hash and dependency edges, but feed the runtime real page/region data.
            resolved=convert.resolve_atlas(source,entry['source'])
            shutil.copyfile(convert.safe_source(source,resolved),dst)
        elif ext in ('.stg','.cfx','.particle','.timeline','.opt'):
            document=convert.load_structure(src)
            if ext=='.stg':document={'id':src.stem,'sourceFormat':'e7-stg','source':document,
                'assets':[{'source':dep,'address':by_source[dep]['address'],'type':convert.asset_type(dep)} for dep in closure.descendants(entry['source'])],'diagnostics':[]}
            write_json(dst,document)
        else:shutil.copyfile(src,dst)
        entry['outputSha256']=hashlib.sha256(dst.read_bytes()).hexdigest()
    for entry in plan:
        if entry['reused']:continue
        assert hashlib.sha256((source/entry['source']).read_bytes()).hexdigest()==entry['sourceSha256']
        dst=ROOT/entry['path'];dst.parent.mkdir(parents=True,exist_ok=True)
        if not dst.is_file() or hashlib.sha256(dst.read_bytes()).hexdigest()!=entry['outputSha256']:
            shutil.copyfile(out/'Candidate'/entry['path'],dst)
        write_meta(dst.with_name(dst.name+'.meta'),entry['source']+('/descriptor' if entry.get('descriptor') else ''),texture=dst.suffix in ('.png','.jpg','.jpeg'),sprite='/Ui/' in entry['path'],linear=entry['source'] in mask_sources)
    for record in records:
        for key in ['model','timeline','portrait','face']:
            if record[key]:record[key+'Address']=by_source[record[key]]['address']
        if 'turnPortrait' in record:record['turnPortraitAddress']=by_source[record['turnPortrait']]['address']
        for sk in record['skills']:
            sk['graphAddress']=by_source[sk['graph']]['address'] if sk['graph'] else '';sk['iconAddress']=by_source[sk['icon']]['address']
        for status in record['immunities']:status['iconAddress']=by_source[status['icon']]['address']
        if record.get('bodyMaterial'):
            profile=record['bodyMaterial']
            for key in ['source','shaderSource','texture','mask']:profile[key+'Address']=by_source[profile[key]]['address']
    for status in result['statuses']:status['iconAddress']=by_source[status['icon']]['address']
    target=ROOT/OUTPUT/'MonsterArt.json';write_json(target,result);write_meta(target.with_name(target.name+'.meta'),'monster/art-index')
    for folder in [ROOT/OUTPUT,*[p for p in (ROOT/OUTPUT).rglob('*') if p.is_dir()]]:
        write_meta(folder.with_name(folder.name+'.meta'),folder.relative_to(ROOT).as_posix())
    write_json(out/'Applied.json',result)
    return result

if __name__=='__main__':
    p=argparse.ArgumentParser(description=__doc__);p.add_argument('--source',default=None);p.add_argument('--apply',action='store_true');a=p.parse_args()
    r=import_selected(a.source,a.apply);print(json.dumps({'monsters':len(r['monsters']),'sourceAssets':len(r['assets']),
       'newAssets':sum(not e['reused'] for e in r['assets']),'diagnostics':r['diagnostics'],'applied':a.apply}))
