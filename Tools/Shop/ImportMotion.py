"""Import the selected cash-shop decoration; --static-only leaves the CFX closure untouched."""
from pathlib import Path
import hashlib,json,re,sys,uuid

ROOT=Path(__file__).resolve().parents[2]
sys.path.insert(0,str(ROOT/'Tools'))
from SourceOrigins import SourceOrigins
RAW=SourceOrigins(project=ROOT).resolve('SevenEpicRaw/effect')
OUT=ROOT/'Assets/Game/Modules/Shop/Res/Effects/Motion'
def import_static():
    source=RAW.parent/'img/renew_shop_skystone_deco.png'
    content=source.read_bytes()
    expected='1aae265b96ea01604f969ee45081bc360bc3509b08f77fd94b7119b11fff4600'
    if hashlib.sha256(content).hexdigest()!=expected:
        raise ValueError('The selected original static Sky stone image changed.')
    target=OUT/'SkyStoneDeco.png'
    identity=uuid.uuid5(uuid.NAMESPACE_URL,'AstralOath/ShopMotion/'+target.relative_to(ROOT).as_posix()).hex
    meta=target.with_name(target.name+'.meta')
    template=(ROOT/'Assets/Game/Common/Res/Textures/Quantity/SliderHandle.png.meta').read_text(encoding='utf-8-sig')
    template=re.sub(r'(?m)^guid: [0-9a-f]{32}$','guid: '+identity,template)
    template=re.sub(r'(?m)^  spriteID:.*$','  spriteID: '+uuid.uuid5(uuid.NAMESPACE_URL,'Sprite/'+identity).hex,template)
    template=re.sub(r'(?m)^  spriteBorder:.*$','  spriteBorder: {x: 0, y: 0, z: 0, w: 0}',template)
    template=re.sub(r'(?m)^  alphaIsTransparency:.*$','  alphaIsTransparency: 0',template)
    for setting,value in [('textureType','8'),('spriteMode','1'),('nPOTScale','0')]:
        if re.search(r'(?m)^  '+setting+': '+value+r'$',template) is None:
            raise ValueError('Unexpected selected single-sprite importer template: '+setting)
    if target.exists() and target.read_bytes()!=content:
        raise ValueError('Refuse replacing a different existing static image.')
    if meta.exists() and meta.read_text(encoding='utf-8-sig')!=template:
        raise ValueError('Refuse replacing an existing static image importer or GUID.')
    OUT.mkdir(parents=True,exist_ok=True)
    if not target.exists(): target.write_bytes(content)
    if not meta.exists(): meta.write_text(template,encoding='utf8')
    print(json.dumps({'mode':'static-only','asset':target.relative_to(ROOT).as_posix(),
        'guid':identity,'sourceSha256':expected,'bytes':len(content),
        'source':'shop_skystone_base_renew.csb Layer/n_skystone/deco; normal ImageView,649x117,anchor.5,opacity255',
        'cfXFilesWritten':0},ensure_ascii=False))

if sys.argv[1:]==['--static-only']:
    import_static()
    raise SystemExit(0)
if sys.argv[1:]: raise ValueError('Only --static-only is supported.')
sys.path.insert(0,str(ROOT/'Tools/CharacterAssets'))
from Convert import decode_scsp,decode_sct

OUT.mkdir(parents=True,exist_ok=True)
def guid(path): return uuid.uuid5(uuid.NAMESPACE_URL,'AstralOath/ShopMotion/'+path.relative_to(ROOT).as_posix()).hex
def textmeta(path):
    meta=path.with_name(path.name+'.meta')
    if not meta.exists(): meta.write_text('fileFormatVersion: 2\nguid: '+guid(path)+'\nTextScriptImporter:\n  externalObjects: {}\n  userData:\n  assetBundleName:\n  assetBundleVariant:\n',encoding='utf8')
for folder in [OUT.parent,OUT]:
    meta=folder.with_name(folder.name+'.meta')
    if not meta.exists(): meta.write_text('fileFormatVersion: 2\nguid: '+guid(folder)+'\nfolderAsset: yes\nDefaultImporter:\n  externalObjects: {}\n  userData:\n  assetBundleName:\n  assetBundleVariant:\n',encoding='utf8')
stem='uieff_shop_iap_crystal_deco'
skeleton,report=decode_scsp((RAW/(stem+'.scsp')).read_bytes())
image,texture=decode_sct((RAW/(stem+'.sct')).read_bytes())
assert skeleton['skeleton']['spine']=='3.8.99'
assert list(skeleton['animations'])==['animation']
(OUT/'CashSkeleton.json').write_text(json.dumps(skeleton,ensure_ascii=False,indent=2)+'\n',encoding='utf8')
(OUT/'CashAtlas.txt').write_bytes((RAW/(stem+'.atlas')).read_bytes())
image.save(OUT/'CashDeco.png')
import plistlib
effect=plistlib.loads((RAW/(stem+'.cfx')).read_bytes())
assert effect['primitive']==[{'source':stem,'format':'spine','loop':1}]
(OUT/'CashEffect.json').write_text(json.dumps(effect,ensure_ascii=False,indent=2)+'\n',encoding='utf8')
for name in ['CashSkeleton.json','CashAtlas.txt','CashEffect.json']: textmeta(OUT/name)
meta=OUT/'CashDeco.png.meta'
if not meta.exists():
    template=(ROOT/'Assets/Game/Common/Res/Textures/Quantity/SliderHandle.png.meta').read_text(encoding='utf-8-sig')
    template=re.sub(r'(?m)^guid: [0-9a-f]{32}$','guid: '+guid(OUT/'CashDeco.png'),template)
    template=re.sub(r'(?m)^  spriteID:.*$','  spriteID: '+uuid.uuid5(uuid.NAMESPACE_URL,'Sprite/'+guid(OUT/'CashDeco.png')).hex,template)
    template=re.sub(r'(?m)^  textureType:.*$','  textureType: 0',template)
    template=re.sub(r'(?m)^  spriteMode:.*$','  spriteMode: 0',template)
    template=re.sub(r'(?m)^  spriteBorder:.*$','  spriteBorder: {x: 0, y: 0, z: 0, w: 0}',template)
    template=re.sub(r'(?m)^  alphaIsTransparency:.*$','  alphaIsTransparency: 0',template)
    meta.write_text(template,encoding='utf8')
source={'sourceRoot':'SevenEpicRaw/effect','allowlist':[{ 'source':stem+extension,'sourceSha256':hashlib.sha256((RAW/(stem+extension)).read_bytes()).hexdigest() } for extension in ['.cfx','.scsp','.atlas','.sct']],
    'atlasPageIdentity':stem+'.sct','skeletonVersion':'3.8.99','animation':'animation','loop':True,'texture':texture,
    'converter':report,'premultipliedAlpha':'Original decoded RGB/alpha retained; importer alphaIsTransparency=false. Caller explicitly selects PMA.',
    'placementEvidence':'shop_skystone_base_renew.csb n_skystone=(640,66),scale.9; n_eff_skystone=(143,598). Global anchor768.7/604.2,scale.9. CFX-to-anchor assignment is an inference pending actual visual comparison; not the full background starfield.',
    'internalIdentityExceptions':['Original atlas page, bone, slot, attachment and animation identifiers preserved; project filenames are PascalCase.'],
    'assets':[{ 'path':path.relative_to(ROOT).as_posix(),'sha256':hashlib.sha256(path.read_bytes()).hexdigest(),'guid':guid(path) } for path in sorted(OUT.iterdir())if path.is_file()and path.suffix!='.meta'and path.name!='Source.json']}
(OUT/'Source.json').write_text(json.dumps(source,ensure_ascii=False,indent=2)+'\n',encoding='utf8');textmeta(OUT/'Source.json')
print('Imported only cash decoration CFX/SCSP/atlas/SCT closure; project output4assets+provenance, no external modification.')
