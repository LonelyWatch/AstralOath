"""Selective original Damed stage: original layers, Spine rigs and effect closure, never a flat composite."""
from pathlib import Path,PurePosixPath
import argparse,hashlib,importlib.util,io,json,math,re,sys,uuid
ROOT=Path(__file__).resolve().parents[2]
sys.path[:0]=[str(ROOT/'Tools'),str(ROOT/'Tools/CharacterAssets'),str(ROOT/'Tools/Arena')]
from SourceOrigins import SourceOrigins
import ImportCharacters as characters
from Convert import decode_scsp,decode_sct
from PIL import Image
characters._name_paths.configure_project(ROOT)
OUTPUT=Path('Assets/Game/Modules/BattleScene/Res/DungeonStages/Damed')
CONFIG=Path('Config/Dungeons/Presentation.json')
def data_bytes(value):return (json.dumps(value,ensure_ascii=False,indent=2,allow_nan=False)+'\n').encode('utf-8')
def digest(data):return hashlib.sha256(data).hexdigest()
def require(condition,message):
    if not condition:raise ValueError(message)
def read_stage(source):
    spec=importlib.util.spec_from_file_location('dungeon_help_reader',ROOT/'Tools/Help/ImportHelp.py');reader=importlib.util.module_from_spec(spec);spec.loader.exec_module(reader)
    key=reader.derive_key(source/'db/equip_stat.db');tables={};pins=[]
    for name in ['background_main','background_ambient','level_stage_1_info','level_battlemenu_genie']:
        path=source/'db'/(name+'.db');tables[name]=reader.read_table(path,key);pins.append(dict(sourceId='SevenEpicRaw/db/'+name+'.db',sha256=digest(path.read_bytes())))
    layers=[r for r in tables['background_main'] if re.fullmatch(r'damed_[0-9]+',r['id'])]
    require([int(r['layer']) for r in layers]==list(range(1,26)),'Reviewed Damed layer order changed.')
    require([r['type'] for r in layers]==['bg']*17+['land']+['fg']*7,'Reviewed Damed world layer bands changed.')
    level=[r for r in tables['level_stage_1_info'] if r['id'].startswith('cmon')]
    menu=[r for r in tables['level_battlemenu_genie'] if r['id']=='cmon']
    require(len(level)==4 and all(r['image']=='damed' for r in level) and menu[0]['monster_id']=='spirit_d_b_mon1','Original dark altar no longer selects Damed.')
    ambient=next(r['ambient_color'] for r in tables['background_ambient'] if r['id']=='damed')
    return dict(id='damed',layers=layers,ambient=ambient,levelRows=level,menuRows=menu,tables=pins)
# value 为场景绑定 dict，backdrop_config 为可选背景目录 dict，返回通过校验的 value。
def validate_config(value,backdrop_config=None):
    require(isinstance(value,dict) and value.get('schemaVersion')==1,'Unsupported dungeon presentation schema.')
    presentations=value.get('presentations');bindings=value.get('stages')
    require(isinstance(presentations,list) and len(presentations)==1 and presentations[0].get('id')=='damed','Only the reviewed Damed stage is authored by this importer.')
    row=presentations[0]
    require(row.get('address')=='battle/dungeon-stage/damed' and row.get('asset')=='Damed/DamedStageArt.asset','Stage address and relative asset identity must be bounded ASCII.')
    require(row.get('anchorMode')=='SetupBounds','The reviewed source anchor must use a fixed setup-bounds reference.')
    require(row.get('viewportFillLayers')==[1] and type(row['viewportFillLayers'][0]) is int,'Only the original opaque gradient layer may fill the reference viewport.')
    brightness=row.get('combatBrightness')
    require(type(brightness) in (int,float) and math.isfinite(brightness) and 0<=brightness<=1,'Combat brightness must be an explicit finite sRGB calibration in zero to one.')
    for key in ['sourcePixel','runDistance','scrollScale','projectionScale']:
        require(type(row.get(key)) in (int,float) and math.isfinite(row[key]) and (row[key]>0 if key=='sourcePixel' else row[key]>=0),'Invalid presentation '+key)
    require(0<row['projectionScale']<=4,'Stage projection exceeds its reviewed finite range.')
    profiles=row.get('sourceProjections');require(isinstance(profiles,list),'Stage source projection policies are required.')
    allowed={'bg/damed6.png','bg/fog.scsp','bg/front_bush1.scsp','bg/front_bush2.scsp','bg/front_bush3.scsp','bg/thunder1.scsp','bg/thunder2.scsp'};seen=set()
    for profile in profiles:
        require(isinstance(profile,dict) and {'sources','anchorMode','cameraOriginY'}<=set(profile)<= {'sources','anchorMode','cameraOriginY','projectionScale'},'Invalid source projection fields.')
        require(isinstance(profile['sources'],list) and profile['sources'] and all(type(s) is str and s in allowed and s not in seen for s in profile['sources']),'Unknown or duplicate source projection.')
        require(len(set(profile['sources']))==len(profile['sources']),'Duplicate source projection within a profile.');seen.update(profile['sources'])
        require(profile['anchorMode'] in ['SetupBounds','SourceOrigin'],'Unknown source anchor policy.')
        require(type(profile['cameraOriginY']) in (int,float) and math.isfinite(profile['cameraOriginY']) and abs(profile['cameraOriginY'])<=10000,'Invalid source camera calibration.')
        if 'projectionScale' in profile:require(type(profile['projectionScale']) in (int,float) and math.isfinite(profile['projectionScale']) and 0<profile['projectionScale']<=4,'Invalid source projection scale.')
    for key,fields in [('cameraOrigin',['x','y']),('cameraOffset',['x','y']),('referenceFrame',['x','y','width','height']),('designSize',['x','y'])]:
        require(isinstance(row.get(key),dict) and set(row[key])==set(fields),'Invalid presentation '+key)
        require(all(type(row[key][k]) in (int,float) and math.isfinite(row[key][k]) for k in fields),'Non-finite presentation transform.')
    frame=row['referenceFrame'];require(0<=frame['x']<=1 and 0<=frame['y']<=1 and frame['width']>0 and frame['height']>0 and frame['x']+frame['width']<=1 and frame['y']+frame['height']<=1,'Invalid normalized stage reference frame.')
    require(all(0<row['designSize'][k]<=10000 for k in ['x','y']),'Invalid authored design size.')
    from ImportDungeonBg import validate_config as validate_backdrops
    backdrops=validate_backdrops(backdrop_config or json.loads((ROOT/'Config/Dungeons/Backdrops.json').read_text(encoding='utf-8')))
    allowed={'damed'}|{r['id'] for r in backdrops['entries'] if r['battle']}
    stage_rows=json.loads((ROOT/'Config/Dungeons/Catalog.json').read_text(encoding='utf-8'))['stages']
    # 客户端按关卡 ID 后缀复用相同难度的饰品遗迹，作者文件只存唯一场景绑定。
    aliases=[r for r in stage_rows if r['typeId']=='artifact_stone']
    stage_rows=[r for r in stage_rows if r['typeId']!='artifact_stone']
    ruins={r['id']:r['difficulty'] for r in stage_rows if r['typeId']=='accessory'}
    require(len(aliases)==len(ruins)==8 and
            {r['id']:r['difficulty'] for r in aliases}==
            {'artifact_stone_'+k.removeprefix('accessory_'):v for k,v in ruins.items()},
            'Every artifact trial requires a distinct accessory stage at the same difficulty.')
    ids={r['id'] for r in stage_rows}
    expected={r['id']:('damed' if r['typeId']=='equipment' else r['typeId']) for r in stage_rows}
    require(isinstance(bindings,list) and len(bindings)==len(ids) and all(type(r) is dict and set(r)=={'stageId','presentationId'} and r['presentationId'] in allowed for r in bindings),'Every dungeon needs one explicit known presentation binding.')
    require({r['stageId'] for r in bindings}==ids,'Dungeon presentation bindings differ from the current stable stage IDs.')
    require(all(r['presentationId']==expected[r['stageId']] for r in bindings),'Each dungeon type must retain its fixed environment across every difficulty tier.')
    return value

def atlas_payload(source,relative):
    resolved=characters.resolve_atlas(source,relative)
    characters.atlas_pages(source,relative)
    return characters.safe_source(source,resolved).read_bytes(),resolved

def name_for(relative):
    p=PurePosixPath(relative)
    if relative=='bg/damed.atlas':return 'DamedAtlas.txt'
    if relative=='bg/damed.sct':return 'DamedPage.png'
    if p.suffix=='.cfx':
        match=re.fullmatch(r'bgeff_sanctuarycenter_spark_([123])',p.stem);require(match is not None,'Unknown stage CFX.')
        return 'Spark'+match[1]+'Fx.json'
    stem=''.join(word[:1].upper()+word[1:] for word in p.stem.split('_'))
    suffix={'.scsp':'Spine.json','.atlas':'Atlas.txt','.sct':'Page.png'}[p.suffix]
    result=stem+suffix;require(re.fullmatch(r'[A-Z][A-Za-z0-9]{0,19}',Path(result).stem) is not None,'Stage output name exceeds the project boundary.')
    return result

def atlas_regions(text):
    result={}
    for m in re.finditer(r'(?m)^([^:\r\n ]+)\r?\n  rotate: (true|false)\r?\n  xy: (\d+), (\d+)\r?\n  size: (\d+), (\d+)',text):
        name,rot,x,y,w,h=m.groups();result[name]=dict(rotate=rot=='true',x=int(x),y=int(y),width=int(w),height=int(h))
    require(bool(result),'Atlas has no real source regions.');return result

def references(skeleton):
    found=set();skins=skeleton['skins'];skins=[s['attachments'] for s in skins] if isinstance(skins,list) else skins.values()
    for skin in skins:
        for attachments in skin.values():
            for name,attachment in attachments.items():
                if attachment.get('type','region') not in ['point','clipping','boundingbox']:found.add(attachment.get('path',name))
    return found

def build(source,configuration=None):
    source=Path(source);configuration=validate_config(configuration or json.loads((ROOT/CONFIG).read_text(encoding='utf-8')))
    original=read_stage(source);closure=characters.Closure(source)
    for number in [1,2,3]:closure.include('effect/bgeff_sanctuarycenter_spark_'+str(number)+'.cfx','Damed')
    require(not closure.diagnostics,'Original stage CFX dependencies have unresolved content.')
    rigs={'bg/'+r['spr'] for r in original['layers'] if r['spr'].endswith('.scsp')}
    sources={'bg/damed.atlas','bg/damed.sct'}|rigs|set(closure.dependencies)
    require(len(sources)==34 and len(rigs)==11,'Reviewed original stage dependency scope changed.')
    names={s:name_for(s) for s in sources};require(len(set(names.values()))==len(names),'Stage output name collision.')
    payload={};assets=[];provenance=[]
    for relative in sorted(sources):
        source_path=characters.safe_source(source,relative);raw=source_path.read_bytes();extension=source_path.suffix
        row=dict(source=relative,sourceId='SevenEpicRaw/'+relative,sourceSha256=digest(raw),sourceBytes=len(raw),file=names[relative])
        if extension=='.sct':
            image,report=decode_sct(raw);stream=io.BytesIO();image.save(stream,format='PNG',optimize=False);output=stream.getvalue();row.update(kind='texture',width=image.width,height=image.height,conversion=report)
        elif extension=='.atlas':
            output,resolved=atlas_payload(source,relative);row.update(kind='atlas',resolvedSource='SevenEpicRaw/'+resolved)
        elif extension=='.scsp':
            skeleton,report=decode_scsp(raw);output=data_bytes(skeleton)
            atlas='bg/damed.atlas' if relative.startswith('bg/') else str(PurePosixPath(relative).with_suffix('.atlas'))
            text,_=atlas_payload(source,atlas);regions=atlas_regions(text.decode('utf-8-sig'));pages=characters.atlas_pages(source,atlas)
            missing=sorted(references(skeleton)-set(regions));require(not missing,'Stage skeleton references missing atlas regions: '+relative)
            row.update(kind='spine',spineVersion=report['spineVersion'],atlasFile=names[atlas],pageNames=[x['name'] for x in pages],pageFiles=[names[x['source']] for x in pages],premultipliedAlpha=True,scale=.01,animations=list(skeleton.get('animations',{})),missingAtlasRegions=missing)
        elif extension=='.cfx':
            document=characters.load_structure(source_path)
            require(set(document)=={'info','primitive'} and not document['info'],'Unsupported original stage CFX envelope.')
            allowed={'source','x','y','scale','rotate','delay','format','loop','timeScale'}
            require(all(x.get('format')=='spine' and set(x)<=allowed for x in document['primitive']),'Unsupported original background primitive.')
            output=data_bytes(document);row.update(kind='cfx')
        else:raise ValueError('Unsupported stage source '+relative)
        row['outputSha256']=digest(output);payload[names[relative]]=output;assets.append(row);provenance.append(dict(row))
    sca=source/'bg/damed.sca';provenance.append(dict(source='bg/damed.sca',sourceId='SevenEpicRaw/bg/damed.sca',sourceSha256=digest(sca.read_bytes()),sourceBytes=sca.stat().st_size,kind='provenance'))
    layer_data=dict(schemaVersion=1,id='damed',ambient=original['ambient'],layers=original['layers'],tableSources=original['tables'])
    payload['Layers.json']=data_bytes(layer_data)
    manifest=dict(schemaVersion=1,id='damed',presentation=configuration['presentations'][0],stageIds=[r['stageId'] for r in configuration['stages'] if r['presentationId']=='damed'],assets=assets,sources=provenance,
        atlasRegions=atlas_regions(payload['DamedAtlas.txt'].decode('utf-8-sig')),layersFile='Layers.json',sourceLayers=original['layers'],tableSources=original['tables'],
        provenance=dict(referenceVideo='UserRecording20261210T215549',referenceIntervals=['12:00','12:40'],originalBackground='damed',projectCategoryMapping='The seven equipment tiers retain this reviewed dark-altar battle environment. The other six project categories bind their own original whole-image backgrounds declared by Backdrops.json.',
        cameraBoundary='Battle source-rock registration at original 12:00/12:40 measures 3.55..3.58 screen px/source px at 1320px high. projectionScale1.942/cameraOriginY430 calibrate this project centered battle viewport. The 14:00 result frame is separately zoomed3.10, not the battle default. These are measured project profiles, not recovered engine camera/zoom/tile formulas.',
        anchorBoundary='Default SetupBounds is a project reconstruction; explicit sourceProjections preserve original negative bone origins for fog/foreground rather than lifting their AABBs onto actors. Fog calibration uses the actual idle .9 native upper bound, not only its setup box. Compound CFX retain one merged source-range anchor and all primitive relative transforms. The sky-lightning source profile preserves its previously checked far view independently of the near rock scale.',
        skyBoundary='viewportFillLayers explicitly extends the original opaque gradient region over the reference viewport; this is a project source-art adaptation, not a recovered native fill formula. Original pixels, atlas regions and source-layer rows remain unchanged.',
        brightnessBoundary='combatBrightness is a project sRGB frame-registration calibration, not an original background table value. Original entry/transition runs are bright, encounter/combat and CLEAR are dim, result buttons are bright. Runtime owns phase switching and converts this value once for its rendering color space; source alpha and original layer colors remain intact.',
        scrollBoundary='scrollScale converts original signed scroll values to project source-units/second; original temporal unit and sign are not proven and require Native comparison.',
        widthBoundary='Original width/repetition hints are retained in Layers.json; reconstructed repeat scheduling must not be described as recovered original engine code.'))
    payload['Source.json']=data_bytes(manifest)
    return payload,manifest

def metadata(asset,identity):
    existing=Path(str(asset)+'.meta')
    if existing.is_file():
        raw=existing.read_bytes();require(re.search(rb'(?m)^guid: [0-9a-f]{32}\r?$',raw) is not None,'Existing stage metadata has no valid GUID.');return raw
    guid=uuid.uuid5(uuid.NAMESPACE_URL,'AstralOath/DungeonStage/'+identity).hex
    if Path(identity).suffix=='.png':
        from ImportArenaArt import texture_importer
        importer=texture_importer(ROOT/OUTPUT/Path(identity).name,False)
        for field,value in [('textureCompression','0'),('maxTextureSize','8192'),('enableMipMap','0'),('textureType','0'),('spriteMode','0'),('alphaIsTransparency','0')]:
            importer=re.sub(r'(?m)^(\s*'+field+r':) \d+$',r'\g<1> '+value,importer)
    else:importer='TextScriptImporter:\n  externalObjects: {}\n  userData: \n  assetBundleName: \n  assetBundleVariant: \n'
    return ('fileFormatVersion: 2\nguid: '+guid+'\n'+importer).encode('utf-8')

def write_outputs(payload,check=False):
    changed=[]
    for name,body in payload.items():
        require(PurePosixPath(name).name==name and re.fullmatch(r'[A-Z][A-Za-z0-9]{0,19}',Path(name).stem) is not None,'Stage output escaped its bounded directory.')
        target=ROOT/OUTPUT/name
        if check and target.suffix=='.png' and Path(str(target)+'.meta').is_file():
            importer=Path(str(target)+'.meta').read_text(encoding='utf-8')
            require(all(v=='0' for v in re.findall(r'(?m)^\s+textureCompression: (\d+)$',importer)),'Stage atlas compression changed.')
            for setting in ['enableMipMap: 0','textureType: 0','spriteMode: 0','alphaIsTransparency: 0']:
                require(setting in importer,'Stage PMA page importer changed: '+setting)
        for path,expected in [(target,body),(Path(str(target)+'.meta'),metadata(target,(OUTPUT/ name).as_posix()))]:
            if not path.is_file() or path.read_bytes()!=expected:
                changed.append(path.relative_to(ROOT).as_posix())
                if not check:path.parent.mkdir(parents=True,exist_ok=True);path.write_bytes(expected)
    if check:require(not changed,'Original dungeon stage outputs differ: '+str(changed[:3]))
    if not check:
        for folder in [ROOT/OUTPUT.parent,ROOT/OUTPUT]:
            meta=Path(str(folder)+'.meta')
            if not meta.exists():meta.write_text('fileFormatVersion: 2\nguid: '+uuid.uuid5(uuid.NAMESPACE_URL,'AstralOath/DungeonStage/'+folder.relative_to(ROOT).as_posix()).hex+'\nfolderAsset: yes\nDefaultImporter:\n  externalObjects: {}\n  userData: \n  assetBundleName: \n  assetBundleVariant: \n',encoding='utf-8')
    return changed

def main():
    parser=argparse.ArgumentParser(description=__doc__);parser.add_argument('--source',type=Path);parser.add_argument('--check',action='store_true');args=parser.parse_args()
    source=SourceOrigins(ROOT).resolve('SevenEpicRaw',args.source);payload,manifest=build(source);changed=write_outputs(payload,args.check)
    print(json.dumps(dict(files=len(payload),sourceFiles=len(manifest['sources']),layers=len(manifest['sourceLayers']),spines=sum(x['kind']=='spine' for x in manifest['assets']),changed=len(changed),check=args.check)))
if __name__=='__main__':main()
