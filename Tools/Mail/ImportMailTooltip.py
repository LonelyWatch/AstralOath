"""Import the authorized original item-card frame, without reading or changing unrelated assets."""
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
import hashlib,json,re

ROOT=Path(__file__).resolve().parents[2]
import sys
sys.path.insert(0, str(ROOT / 'Tools'))
from SourceOrigins import SourceOrigins
MAIL=ROOT/'Assets/Game/Modules/Mail/Res'
COMMON=ROOT/'Assets/Game/Common/Res'
FRAME_GUID='0f0d9652b6f05298a5aafd3dddccd0af'

def digest(data):return hashlib.sha256(data).hexdigest()

def main():
 RAW=SourceOrigins(project=ROOT).resolve('SevenEpicRaw')
 source=RAW/'img/_box_equip_0.png'
 target=COMMON/'Textures/Popup/MailItemTooltipFrame.png'
 data=__name_paths.read_path(source).read_bytes()
 meta=Path(str(target)+'.meta')
 if __name_paths.read_path(meta).exists():
  importer=__name_paths.read_path(meta).read_text(encoding='utf8')
  if not re.search(r'^guid: '+FRAME_GUID+r'$',importer,re.M) or not re.search(r'^  spriteBorder: \{x: 65, y: 60, z: 65, w: 60\}$',importer,re.M):
   raise ValueError('The shared item tooltip frame must keep its original GUID and slice border.')
 else:
  template=(__name_paths.read_path(MAIL/'Textures/_box_popup.png.meta')).read_text(encoding='utf8')
  template=re.sub(r'^guid: .*$', 'guid: '+FRAME_GUID,template,flags=re.M)
  template=re.sub(r'^  spriteBorder: .*$', '  spriteBorder: {x: 65, y: 60, z: 65, w: 60}',template,flags=re.M)
  template=re.sub(r'^  userData:.*$', '  userData: AstralOath.ImportOverride',template,flags=re.M)
  template=re.sub(r'textureFormat: -1', 'textureFormat: 4',template)
  template=re.sub(r'textureCompression: 1', 'textureCompression: 0',template)
  __name_paths.write_path(meta).write_text(template,encoding='utf8',newline='\n')
 __name_paths.write_path(target).write_bytes(data)
 layout=RAW/'wnd/item_tooltip_simple.csb'
 manifest=dict(schemaVersion=1,source='img/_box_equip_0.png',sourceSha256=digest(data),outputSha256=digest(__name_paths.read_path(target).read_bytes()),
  output=target.relative_to(ROOT).as_posix(),layout='wnd/item_tooltip_simple.csb',layoutSha256=digest(__name_paths.read_path(layout).read_bytes()),
  sourceNode='Layer/frame',sourceCapXywh=[65,60,310,266],sourceSize=[440,386],unityBorder=[65,60,65,60],
  notes='Byte-identical original PNG; fixed-size item cards, no synthetic gradient or enlarged white centre frame. Original capture 2026-11-22 at 25/96/99 seconds; original app version and playback speed unconfirmed.')
 (__name_paths.write_path(MAIL/'tooltip-source.json')).write_text(json.dumps(manifest,ensure_ascii=False,indent=2)+'\n',encoding='utf8')
 print('Imported original shared item-card frame (440 x 386), exact tooltip cap(65,60,310,266).')

if __name__=='__main__':main()
