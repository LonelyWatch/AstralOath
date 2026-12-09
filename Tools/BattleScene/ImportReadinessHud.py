"""Copy the small set of original readiness details sprites; source stays read-only."""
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
import argparse
import hashlib
import io
import json
import sys
from pathlib import Path
import sys as OriginSys
OriginSys.path.insert(0, str(Path(__file__).resolve().parents[1]))
from SourceOrigins import SourceOrigins
SOURCE_ORIGINS = SourceOrigins()
from PIL import Image

REPO = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(__name_paths.read_path(str(REPO / 'Tools/Profile'))))
from ImportProfileAssets import dark_coverage
DEST = REPO / 'Assets/Game/Modules/BattleScene/Res/Textures/Hud/Readiness'
FILES = ['img/_grow_s_white.png', 'img/_btn_small_white.png', 'img/cm_icon_etctime_b2.png', 'img/mob_icon3.png',
         'buff/stic_att_up.png', 'buff/stic_def_up.png', 'buff/stic_debuf_impossible.png',
         'buff/stic_protect.png', 'buff/stic_stun.png',
         'face/m0001_s.png', 'face/m0002_s.png', 'face/m0003_s.png', 'face/m0005_s.png']
LAYOUTS = ['wnd/inbattle_order_detail.csb', 'wnd/inbattle_detail.csb', 'wnd/hud_face.csb']

def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--source', type=Path, default=None)
    parser.add_argument('--check', action='store_true')
    args = parser.parse_args()
    if args.source is None: args.source = SOURCE_ORIGINS.resolve("SevenEpicRaw")
    entries = []
    for relative in FILES + LAYOUTS:
        source = args.source / relative
        data = __name_paths.read_path(source).read_bytes()
        item = {'source': 'SevenEpicRaw/' + relative, 'sha256': hashlib.sha256(data).hexdigest()}
        if relative in FILES:
            item['asset'] = Path(relative).name
            target = DEST / item['asset']
            if relative == 'img/_grow_s_white.png':
                glow = Image.open(__name_paths.read_path(io.BytesIO(data))).convert('RGBA')
                glow.putalpha(glow.getchannel('A').point([dark_coverage(23,29,35,a) for a in range(256)]))
                encoded = io.BytesIO()
                glow.save(__name_paths.write_path(encoded), format='PNG')
                data = encoded.getvalue()
                item['assetSha256'] = hashlib.sha256(data).hexdigest()
                item['fitting'] = 'Preserve source RGB and map the alpha for its (23,29,35) node tint to white-reference linear coverage, as in PlayerProfile.'
            if args.check:
                assert __name_paths.read_path(target).read_bytes() == data, str(target)
            else:
                __name_paths.write_path(DEST).mkdir(parents=True, exist_ok=True)
                __name_paths.write_path(target).write_bytes(data)
        entries.append(item)
    manifest = {'sourceRoot': 'SevenEpic', 'transfer': 'Source PNGs retain their bytes unless a fitting is recorded. CSB files are evidence only.', 'assets': entries,
                'previewSlimeFaces': {'basis': 'Visual comparison of local slime skin attachments and original face PNGs; not decoded monster database records.',
                                      'fire': 'm0001_s.png', 'ice': 'm0002_s.png', 'wind': 'm0003_s.png', 'dark': 'm0005_s.png'}}
    target = DEST / 'source.json'
    if args.check:
        assert json.loads(__name_paths.read_path(target).read_text(encoding='utf-8')) == manifest
    else:
        __name_paths.write_path(target).write_text(json.dumps(manifest, ensure_ascii=False, indent=2) + '\n', encoding='utf-8')
    print('Verified' if args.check else 'Imported', len(FILES), 'readiness sprites and', len(LAYOUTS), 'layout hashes.')

if __name__ == '__main__':
    main()
