"""Minimal Common single-item reward assets; original archive is strictly read only."""
# AstralOath naming I/O boundary
import importlib.util as __names_import
import pathlib as __names_pathlib
import sys as __names_sys
__names_file = (__names_pathlib.Path(__file__).resolve().parent / '../CharacterAssets/NamePaths.py').resolve()
__name_paths = __names_sys.modules.get('astraloath_name_paths')
if __name_paths is None or __names_pathlib.Path(__name_paths.__file__).resolve() != __names_file:
    __names_spec = __names_import.spec_from_file_location('astraloath_name_paths', __names_file)
    __name_paths = __names_import.module_from_spec(__names_spec)
    __names_sys.modules['astraloath_name_paths'] = __name_paths
    __names_spec.loader.exec_module(__name_paths)
__name_paths.install_modules()
from pathlib import Path
import hashlib,json,plistlib,re,sys,uuid
ROOT=Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / 'Tools'))
from SourceOrigins import SourceOrigins
MAIL=ROOT/'Assets/Game/Modules/Mail'
COMMON=ROOT/'Assets/Game/Common/Res'
OUT=COMMON/'SingleItemReward'
FRAME_GUID='2541e29b5dbb58759159550eb674bb7f'

def sha(path):return hashlib.sha256(__name_paths.read_path(path).read_bytes()).hexdigest()
def identifier(path):
 meta=Path(str(path)+'.meta')
 return re.search(r'^guid: (\w+)',__name_paths.read_path(meta).read_text(encoding='utf-8'),re.M)[1] if __name_paths.read_path(meta).exists() else uuid.uuid5(uuid.NAMESPACE_URL,'AstralOath/'+path.relative_to(ROOT).as_posix()).hex
def move_with_guid(source,destination):
 for old,new in [(source,destination),(Path(str(source)+'.meta'),Path(str(destination)+'.meta'))]:
  if __name_paths.read_path(old).exists():
   if __name_paths.read_path(new).exists():raise FileExistsError('Refuse ambiguous duplicate during GUID-preserving move: '+str(new))
   __name_paths.write_path(new.parent).mkdir(parents=True,exist_ok=True);__name_paths.entry_path(old).rename(__name_paths.entry_path(new))
def sprite_meta(path,srgb=False):
 meta=Path(str(path)+'.meta')
 text=__name_paths.read_path(meta).read_text(encoding='utf-8') if __name_paths.read_path(meta).exists() else (__name_paths.read_path(COMMON/'Textures/cm_item_slot.png.meta')).read_text(encoding='utf-8')
 text=re.sub(r'^guid: .*$', 'guid: '+identifier(path),text,flags=re.M)
 for key,value in [('enableMipMap',0),('sRGBTexture',int(srgb)),('spriteMode',1),('textureType',8),('spriteMeshType',0),('alphaIsTransparency',0)]:
  text=re.sub(r'\b'+key+r': \d+',key+': '+str(value),text)
 text=re.sub(r'^  spriteBorder: .*$', '  spriteBorder: {x: 0, y: 0, z: 0, w: 0}',text,flags=re.M)
 text=re.sub(r'^  userData:.*$', '  userData: AstralOath.ImportOverride',text,flags=re.M)
 text=re.sub(r'textureCompression: \d+','textureCompression: 0',text)
 text=re.sub(r'textureFormat: -1','textureFormat: 4',text)
 __name_paths.write_path(meta).write_text(text,encoding='utf-8',newline='\n')
def plain_meta(path,kind):
 meta=Path(str(path)+'.meta')
 if not __name_paths.read_path(meta).exists():__name_paths.write_path(meta).write_text('fileFormatVersion: 2\nguid: '+identifier(path)+'\n'+kind+':\n  externalObjects: {}\n  userData: \n  assetBundleName: \n  assetBundleVariant: \n',encoding='utf-8')

def migrate_legacy_assets():
 __name_paths.write_path(OUT).mkdir(parents=True,exist_ok=True)
 move_with_guid(MAIL/'Res/Textures/SingleRewardFrames.png',OUT/'SingleRewardFrames.png')
 for name in ['SourceAdditive.shader','SourceAdditive.mat']:
  move_with_guid(MAIL/'Res/Materials'/name,COMMON/'Materials'/name)
def main():
 RAW=SourceOrigins(project=ROOT).resolve('SevenEpicRaw')
 migrate_legacy_assets()
 frames=OUT/'SingleRewardFrames.png'
 if not __name_paths.read_path(frames).exists():raise FileNotFoundError('Bake the original64 frame atlas with ImportMailAssets.py first.')
 if identifier(frames)!=FRAME_GUID:raise ValueError('Existing single-reward atlas GUID must survive the move.')
 sprite_meta(frames)
 sys.path.insert(0,str(__name_paths.read_path(str(ROOT/'Tools/CharacterAssets'))))
 from convert import decode_sct
 original=RAW/'particle/zodiac_star1.sct';star,decode=decode_sct(__name_paths.read_path(original).read_bytes());star=star.convert('RGBA')
 partial=[p for p in star.getdata() if 0<p[3]<255]
 if not partial or any(r!=a or g!=a or b!=a for r,g,b,a in partial):raise ValueError('Source star is no longer the audited neutral PMA texture; review its blend before importing.')
 destination=OUT/'ZodiacStar.png';star.save(__name_paths.write_path(destination));sprite_meta(destination)
 slot=OUT/'ItemSlot.png';__name_paths.write_path(slot).write_bytes((__name_paths.read_path(RAW/'img/_itembg_stuff_1.png')).read_bytes());sprite_meta(slot,True)
 cfx=RAW/'effect/item_get_panel_eff.cfx';particle=RAW/'effect/item_get_panel_pati1_2.particle'
 primitive=next(x for x in plistlib.loads(__name_paths.read_path(cfx).read_bytes())['primitive'] if x['format']=='particle')
 emitters=plistlib.loads(__name_paths.read_path(particle).read_bytes())['emitters']
 document={'schemaVersion':1,'sourcePrimitiveDelayMilliseconds':int(primitive['delay']),'sourceY':float(primitive['y']),'sourceZ':int(primitive['z']),
  'sourceToDesignScale':.51*1024/768,'texturePremultiplied':True,'frameCount':64,'framesPerSecond':30,'columns':4,'rows':16,'cellWidth':768,'cellHeight':192,'emitters':emitters}
 text=json.dumps(document,ensure_ascii=False,separators=(',',':'),allow_nan=False)
 data=OUT/'source-particles.json';__name_paths.write_path(data).write_text(json.dumps(document,ensure_ascii=False,indent=2)+'\n',encoding='utf-8');plain_meta(data,'TextScriptImporter')
 code=MAIL/'Scripts/SingleItemRewardSource.Generated.cs'
 __name_paths.write_path(code).write_text('// Generated by Tools/Mail/ImportSingleItemRewardAssets.py; edit source/importer, never this result.\nnamespace AstralOath.Client.Mail\n{\n    internal static class SingleItemRewardSource\n    {\n        internal const string Json = '+json.dumps(text,ensure_ascii=True)+';\n    }\n}\n',encoding='utf-8');plain_meta(code,'MonoImporter')
 manifest={'schemaVersion':1,'sourceCfx':{'path':'effect/item_get_panel_eff.cfx','sha256':sha(cfx),'primitive':primitive},'sourceParticle':{'path':'effect/item_get_panel_pati1_2.particle','sha256':sha(particle)},
  'star':{'source':'particle/zodiac_star1.sct','sha256':sha(original),'decoded':decode,'output':destination.relative_to(ROOT).as_posix(),'outputSha256':sha(destination),'partialPixels':len(partial),'allPartialRgbEqualAlpha':True,'blend':'Original770/1 with decoded PMA RGB; reuse existing SourceAdditive shader/mat unchanged, no extra texture-alpha multiplication.'},
  'frameAtlas':{'path':frames.relative_to(ROOT).as_posix(),'sha256':sha(frames),'guid':identifier(frames),'frames':64,'fps':30,'cell':[768,192],'layout':[4,16],'sourceRasterScale':.51,'display':[1024,256],'sourceToDesignScale':document['sourceToDesignScale'],'note':'Existing raster bytes moved unchanged; Image slices are runtime Sprite rectangles indexed000..063, no new texture allocation or atlas recoloring.'},
  'itemSlot':{'source':'img/_itembg_stuff_1.png','sourceSha256':sha(RAW/'img/_itembg_stuff_1.png'),'outputSha256':sha(slot)},
  'runtimeData':{'json':data.relative_to(ROOT).as_posix(),'sha256':sha(data),'generatedCode':code.relative_to(ROOT).as_posix(),'codeSha256':sha(code),'colorColumnOrder':['time','alpha','red','green','blue'],'mode':'burningType1 bursts max50+30 after267ms; duration-1 does not mean a continuous stream'},
  'reference':{'video':'11/22 user recording,54.000..56.917,36 consecutive12fps samples','versionDateSpeed':'not confirmed','review':'source images/motion viewed; implementation Native/render/audio still pending'}}
 path=OUT/'source-manifest.json';__name_paths.write_path(path).write_text(json.dumps(manifest,ensure_ascii=False,indent=2)+'\n',encoding='utf-8');plain_meta(path,'TextScriptImporter')
 mail_manifest=MAIL/'Res/mail-source.json'
 if __name_paths.read_path(mail_manifest).exists():
  catalog=json.loads(__name_paths.read_path(mail_manifest).read_text(encoding='utf-8'))
  for row in catalog.get('assets',[]):
   if row.get('id')=='SingleRewardFrames':row['path']=frames.relative_to(ROOT).as_posix();row['sha256']=sha(frames)
  catalog['singleItemRewardCommon']='Common owns the original atlas and shared visual prefab; exact source burst data/provenance are Common/Res/SingleItemReward/source-manifest.json. The ordinary Binder remains in the existing Mail hot assembly.'
  __name_paths.write_path(mail_manifest).write_text(json.dumps(catalog,ensure_ascii=False,indent=2)+'\n',encoding='utf-8')
 print('Prepared Common single-item reward: existing atlas/material GUIDs retained, original PMA star and exact source particle data.')
if __name__=='__main__':main()
