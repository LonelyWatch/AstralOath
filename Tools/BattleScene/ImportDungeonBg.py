"""Selectively copy seven pinned original whole-image dungeon backgrounds without altering pixels."""
from pathlib import Path,PurePosixPath
import argparse,hashlib,io,json,math,re,sys,uuid
from PIL import Image

ROOT=Path(__file__).resolve().parents[2]
sys.path[:0]=[str(ROOT/'Tools'),str(ROOT/'Tools/Arena')]
from SourceOrigins import SourceOrigins
from ImportArenaArt import texture_importer

CONFIG=Path('Config/Dungeons/Backdrops.json')
PRESENTATION=Path('Config/Dungeons/Presentation.json')
OUTPUT=Path('Assets/Game/Common/Res/Textures/DungeonBackdrops')


def require(condition,message):
    if not condition:raise ValueError(message)


def data_bytes(value):
    return (json.dumps(value,ensure_ascii=False,indent=2,allow_nan=False)+'\n').encode('utf-8')


def digest(data):return hashlib.sha256(data).hexdigest()


# value 为背景目录 dict，返回经校验的同一 dict。神器强化石借用饰品遗迹，不增加纹理。
def validate_config(value):
    fields={'schemaVersion','sourceDirectory','sourcePrefix','sourcePixel','combatBrightness','entries'}
    require(type(value) is dict and set(value)==fields and value['schemaVersion']==1,'Unsupported backdrop configuration fields.')
    require(value['sourceDirectory']=='SevenEpicRaw' and value['sourcePrefix']=='story/bg','Original backdrop source root and shared prefix must remain explicit and bounded.')
    for key in ['sourcePixel','combatBrightness']:
        require(type(value[key]) in (int,float) and math.isfinite(value[key]),'Backdrop '+key+' must be finite.')
    require(0<value['sourcePixel']<=1 and 0<=value['combatBrightness']<=1,'Invalid backdrop scale or combat brightness.')
    types={r['id'] for r in json.loads((ROOT/'Config/Dungeons/Catalog.json').read_text(encoding='utf-8'))['types']}
    require({'artifact_stone','accessory'} <= types, 'The artifact trial must point to the accessory backdrop.')
    types.remove('artifact_stone')
    rows=value['entries']
    require(type(rows) is list and len(rows)==len(types)==7,'Exactly seven unique backdrops are required.')
    seen={key:set() for key in ['id','name','source','sha256']}
    for row in rows:
        require(type(row) is dict and set(row)=={'id','name','source','sha256','width','height','menu','battle','battleScale','battleAnchorY'},'Unknown backdrop entry fields.')
        require(type(row['id']) is str and row['id'] in types,'Unknown dungeon backdrop type.')
        require(type(row['name']) is str and re.fullmatch(r'[A-Z][A-Za-z0-9]{0,14}',row['name']) is not None,'Backdrop output names must leave room for the Stage prefab suffix within twenty ASCII characters.')
        require(type(row['source']) is str and re.fullmatch(r'[A-Za-z0-9_]+\.png',row['source']) is not None,'Backdrop source must be one original ASCII PNG leaf under the shared prefix.')
        require(type(row['sha256']) is str and re.fullmatch(r'[0-9a-f]{64}',row['sha256']) is not None,'Backdrop source needs a pinned SHA256.')
        require(all(type(row[k]) is int and 1<=row[k]<=8192 for k in ['width','height']) and row['width']>row['height'],'Only bounded original whole horizontal backgrounds are allowed.')
        require(row['menu'] is True and type(row['battle']) is bool and row['battle']==(row['id']!='equipment'),'Each menu uses its assigned original backdrop and equipment battle keeps the reviewed Damed stage.')
        for key,minimum,maximum in [('battleScale',1,2),('battleAnchorY',0,1)]:
            require(type(row[key]) in (int,float) and math.isfinite(row[key]) and minimum<=row[key]<=maximum,'Invalid finite backdrop framing: '+key)
        for key in seen:
            identity=row[key].casefold()
            require(identity not in seen[key],'Duplicate backdrop '+key+'.');seen[key].add(identity)
    require(seen['id']==types,'Backdrop identities differ from the current dungeon types.')
    return value


def build(source,configuration=None,presentation=None):
    source=Path(source).resolve(strict=True)
    configuration=validate_config(configuration or json.loads((ROOT/CONFIG).read_text(encoding='utf-8')))
    from ImportDungeonStage import validate_config as validate_presentation
    presentation=validate_presentation(presentation or json.loads((ROOT/PRESENTATION).read_text(encoding='utf-8')),configuration)
    payload={};rows=[]
    for row in configuration['entries']:
        relative=PurePosixPath(configuration['sourcePrefix'])/row['source']
        path=(source/str(relative)).resolve(strict=True)
        require(path.is_relative_to(source),'Original backdrop escaped its configured source root.')
        body=path.read_bytes();require(digest(body)==row['sha256'],'Original backdrop source SHA changed: '+str(relative))
        with Image.open(io.BytesIO(body)) as image:
            require(image.format=='PNG' and image.size==(row['width'],row['height']),'Original backdrop dimensions or format changed: '+str(relative))
            alpha=image.convert('RGBA').getchannel('A').getextrema()
            require(alpha==(255,255),'This reviewed whole-image material supports the pinned opaque originals; re-review translucent replacements.')
        file=row['name']+'.png';payload[file]=body
        presentation_id=row['id'] if row['battle'] else 'damed'
        stage_ids=[r['stageId'] for r in presentation['stages'] if r['presentationId']==presentation_id]
        require(len(stage_ids)==8,'Each current difficulty tier must retain the fixed category background: '+row['id'])
        rows.append(dict(row,file=file,sourceSha256=digest(body),outputSha256=digest(body),sourceBytes=len(body),alphaRange=list(alpha),stageIds=stage_ids))
    manifest=dict(schemaVersion=1,sourceDirectory=configuration['sourceDirectory'],sourcePrefix=configuration['sourcePrefix'],sourcePixel=configuration['sourcePixel'],combatBrightness=configuration['combatBrightness'],entries=rows,
        provenance=dict(selection='Project fixed category mapping using seven distinct original horizontal story images; this is not the unrecovered original giant-tree difficulty background.',
                        pixels='Whole original PNG bytes are copied exactly; no crop, stretch, composition, alpha edits, generated art or resolution upscaling.',
                        battle='Equipment retains its reviewed original dynamic Damed battle. The other six use their fixed full-image environment and preserve aspect with viewport cover.',
                        framing='battleScale and battleAnchorY are project composition calibration only. The original image, sprite rect and actor coordinates remain unchanged; the author enlarges the whole Sprite around the configured vertical anchor. Menus do not consume this world-only framing.',
                        brightness='Shared combatBrightness is an explicit project sRGB phase calibration; the runtime converts it once.'))
    payload['Source.json']=data_bytes(manifest)
    return payload,manifest


def metadata(asset,width=None,height=None):
    asset=Path(asset);existing=Path(str(asset)+'.meta')
    if existing.is_file():
        raw=existing.read_bytes();require(re.search(rb'(?m)^guid: [0-9a-f]{32}\r?$',raw) is not None,'Existing backdrop metadata has no valid GUID.')
        # Only this explicit, exclusive background purpose opts out of the global
        # 2048/compressed defaults. Preserve the GUID and every other metadata byte.
        if asset.suffix=='.png':raw=re.sub(rb'(?m)^(  userData:) *(?=\r?$)',rb'\1 AstralOath.ImportOverride',raw)
        return raw
    identity=(OUTPUT/asset.name).as_posix();guid=uuid.uuid5(uuid.NAMESPACE_URL,'AstralOath/DungeonBackdrop/'+identity).hex
    if asset.suffix=='.png':
        require(type(width) is int and type(height) is int,'Original backdrop dimensions are required for metadata.')
        size=max(1024,1<<(max(width,height)-1).bit_length())
        # Reuse the shared native TextureImporter template, with a module-local
        # virtual identity because that template reader has a module-path contract.
        importer=texture_importer(ROOT/'Assets/Game/Modules/BattleScene/Res/Textures'/asset.name,True)
        for field,value in [('textureCompression','0'),('maxTextureSize',str(size)),('enableMipMap','0'),('textureType','8'),('spriteMode','1'),('sRGBTexture','1'),('alphaIsTransparency','0'),('textureFormat','4')]:
            importer=re.sub(r'(?m)^(\s*'+field+r':) [-0-9]+$',r'\g<1> '+value,importer)
        importer=re.sub(r'(?m)^  spriteBorder:.*$','  spriteBorder: {x: 0, y: 0, z: 0, w: 0}',importer)
        importer=re.sub(r'(?m)^  spritePivot:.*$','  spritePivot: {x: 0.5, y: 0.5}',importer)
        importer=re.sub(r'(?m)^  spritePixelsToUnits:.*$','  spritePixelsToUnits: 100',importer)
        importer=re.sub(r'(?m)^    spriteID:.*$','    spriteID: '+uuid.uuid5(uuid.NAMESPACE_URL,'AstralOath/DungeonBackdrop/Sprite/'+identity).hex,importer)
        importer=re.sub(r'(?m)^  userData:.*$','  userData: AstralOath.ImportOverride',importer)
    else:importer='TextScriptImporter:\n  externalObjects: {}\n  userData: \n  assetBundleName: \n  assetBundleVariant: \n'
    return ('fileFormatVersion: 2\nguid: '+guid+'\n'+importer).encode('utf-8')


def validate_metadata(body,width,height):
    text=body.decode('utf-8-sig')
    require(re.search(r'(?m)^  userData: AstralOath.ImportOverride\r?$',text) is not None,'Original backdrops must preserve their explicit platform policy through the global import postprocessor.')
    for field,value in [('sRGBTexture','1'),('enableMipMap','0'),('textureType','8'),('spriteMode','1'),('alphaIsTransparency','0'),('textureCompression','0'),('textureFormat','4')]:
        values=re.findall(r'(?m)^\s*'+field+r': ([-0-9]+)\r?$',text)
        require(values and all(v==value for v in values),'Original backdrop importer changed: '+field)
    sizes=re.findall(r'(?m)^\s*maxTextureSize: (\d+)\r?$',text)
    require(sizes and all(int(n)>=max(width,height) for n in sizes),'Original backdrop would be silently downsampled.')


def write_outputs(payload,manifest,check=False):
    changed=[];by_file={r['file']:r for r in manifest['entries']}
    for name,body in payload.items():
        require(PurePosixPath(name).name==name and re.fullmatch(r'[A-Z][A-Za-z0-9]{0,19}',Path(name).stem) is not None,'Backdrop output escaped its bounded directory.')
        target=ROOT/OUTPUT/name;row=by_file.get(name)
        meta=metadata(target,row['width'] if row else None,row['height'] if row else None)
        if row:validate_metadata(meta,row['width'],row['height'])
        for path,expected in [(target,body),(Path(str(target)+'.meta'),meta)]:
            if not path.is_file() or path.read_bytes()!=expected:
                changed.append(path.relative_to(ROOT).as_posix())
                if not check:path.parent.mkdir(parents=True,exist_ok=True);path.write_bytes(expected)
    if check:require(not changed,'Original dungeon background outputs differ: '+str(changed[:3]))
    elif not Path(str(ROOT/OUTPUT)+'.meta').exists():
        meta=Path(str(ROOT/OUTPUT)+'.meta');guid=uuid.uuid5(uuid.NAMESPACE_URL,'AstralOath/DungeonBackdrop/'+OUTPUT.as_posix()).hex
        meta.write_text('fileFormatVersion: 2\nguid: '+guid+'\nfolderAsset: yes\nDefaultImporter:\n  externalObjects: {}\n  userData: \n  assetBundleName: \n  assetBundleVariant: \n',encoding='utf-8')
    return changed


def main():
    parser=argparse.ArgumentParser(description=__doc__);parser.add_argument('--source',type=Path);parser.add_argument('--check',action='store_true');args=parser.parse_args()
    source=SourceOrigins(ROOT).resolve('SevenEpicRaw',args.source);payload,manifest=build(source)
    changed=write_outputs(payload,manifest,args.check)
    print(json.dumps(dict(images=len(manifest['entries']),bytes=sum(r['sourceBytes'] for r in manifest['entries']),staticStages=sum(r['battle'] for r in manifest['entries']),changed=len(changed),check=args.check)))


if __name__=='__main__':main()
