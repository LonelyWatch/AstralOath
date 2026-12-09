"""Import the lobby portrait frame, booster and account controls from the authorized archive."""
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
import hashlib,json,re,uuid
ROOT=Path(__file__).resolve().parents[2];OUT=ROOT/'Assets/Game/Modules/Home/Res/Textures/Header'
import sys
sys.path.insert(0, str(ROOT / 'Tools'))
from SourceOrigins import SourceOrigins
def main():
 RAW=SourceOrigins(project=ROOT).resolve('SevenEpicRaw')
 __name_paths.write_path(OUT).mkdir(parents=True,exist_ok=True);template=(__name_paths.read_path(ROOT/'Assets/Game/Common/Res/Textures/HeroRoster/PortraitFrame.png.meta')).read_text(encoding='utf-8');records=[]
 for name,rel in {'ProfileBorderBase':'item/border/icon_border_base.png','BoosterIcon':'img/cm_icon_booster_arti.png',
                  'account_tier_btn':'img/account_tier_btn.png','account_tier3_icon':'img/account_tier3_icon.png'}.items():
  data=(__name_paths.read_path(RAW/rel)).read_bytes();dest=OUT/(name+'.png');__name_paths.write_path(dest).write_bytes(data);meta=Path(str(dest)+'.meta')
  guid=re.search(r'^guid: (.+)$',__name_paths.read_path(meta).read_text(encoding='utf-8'),re.M).group(1) if __name_paths.read_path(meta).exists() else uuid.uuid5(uuid.NAMESPACE_URL,'AstralOath/'+dest.relative_to(ROOT).as_posix()).hex
  if not __name_paths.read_path(meta).exists():__name_paths.write_path(meta).write_text(re.sub(r'^guid: .*$','guid: '+guid,template,flags=re.M),encoding='utf-8',newline='\n')
  records.append({'source':rel,'sourceSha256':hashlib.sha256(data).hexdigest(),'output':dest.relative_to(ROOT).as_posix(),'outputSha256':hashlib.sha256(__name_paths.read_path(dest).read_bytes()).hexdigest()})
  if name.startswith('account_tier'):records[-1]['sourceLayout']='wnd/lobby_ui_account_item.csb'
 (__name_paths.write_path(OUT/'header-source.json')).write_text(json.dumps({'assets':records,'sourceLayout':'wnd/lobby_ui_renew.csb','sourceLayoutSha256':hashlib.sha256((__name_paths.read_path(RAW/'wnd/lobby_ui_renew.csb')).read_bytes()).hexdigest(),'notes':'Byte-identical original PNG. Base ring is presentation default; no earned season frame, booster count, Rank or experience is fabricated.'},ensure_ascii=False,indent=2)+'\n',encoding='utf-8')
 print(f'Imported {len(records)} original lobby header textures; GUIDs retained.')
if __name__=='__main__':main()
