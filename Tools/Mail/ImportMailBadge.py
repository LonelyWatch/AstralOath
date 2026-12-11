"""Import only the original HUD count font and its canonical scale-nine border.

The source archive is read-only. Existing Unity GUIDs are retained on every run.
The TMP digit-only atlas is baked by ArenaUiBuilder.MailBadge in Unity.
"""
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
import hashlib
import json
import re
import uuid

ROOT = Path(__file__).resolve().parents[2]
import sys
sys.path.insert(0, str(ROOT / 'Tools'))
from SourceOrigins import SourceOrigins
RES = ROOT / 'Assets/Game/Modules/Mail/Res'


def sha(path):
    return hashlib.sha256(__name_paths.read_path(path).read_bytes()).hexdigest()


def main():
    RAW = SourceOrigins(project=ROOT).resolve('SevenEpicRaw')
    source = RAW / 'font/Dinmed Regular.TTF'
    target = ROOT / 'Assets/Game/Common/Res/Fonts/MailCount.ttf'
    __name_paths.write_path(target.parent).mkdir(parents=True, exist_ok=True)
    __name_paths.write_path(target).write_bytes(__name_paths.read_path(source).read_bytes())
    meta = Path(str(target) + '.meta')
    if not __name_paths.read_path(meta).exists():
        value = (__name_paths.read_path(ROOT / 'Assets/Game/Common/Res/Fonts/EpicSeven.ttf.meta')).read_text('utf8')
        guid = uuid.uuid5(uuid.NAMESPACE_URL, 'AstralOath/' + target.relative_to(ROOT).as_posix()).hex
        value = re.sub(r'^guid: .*$', 'guid: ' + guid, value, flags=re.M)
        value = value.replace('  - EpicSeven', '  - Dinmed')
        __name_paths.write_path(meta).write_text(value, encoding='utf8', newline='\n')

    # top_bar.csb mail_count: capInsets x=13,y=9,w=3,h=12; source PNG 31x30.
    border = RES / 'Textures/_notification_num.png.meta'
    value = __name_paths.read_path(border).read_text('utf8')
    value = re.sub(r'^  spriteBorder: .*$', '  spriteBorder: {x: 13, y: 9, z: 15, w: 9}', value, flags=re.M)
    __name_paths.write_path(border).write_text(value, encoding='utf8', newline='\n')
    report = {
        'sourceFont': 'font/Dinmed Regular.TTF',
        'sourceFontSha256': sha(source),
        'outputFont': target.relative_to(ROOT).as_posix(),
        'outputFontSha256': sha(target),
        'sourceLayout': 'wnd/top_bar.csb',
        'sourceLayoutSha256': sha(RAW / 'wnd/top_bar.csb'),
        'sourceImage': 'img/_notification_num.png',
        'sourceImageSha256': sha(RAW / 'img/_notification_num.png'),
        'capInsets': [13, 9, 3, 12],
        'unityBorder': [13, 9, 15, 9],
    }
    (__name_paths.write_path(RES / 'mail-badge-source.json')).write_text(json.dumps(report, ensure_ascii=False, indent=2) + '\n', encoding='utf8')
    print(json.dumps(report, ensure_ascii=False))


if __name__ == '__main__':
    main()
