"""Import the original battle combo decoration and verify the bitmap font sources."""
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
import json
from pathlib import Path
import sys as OriginSys
OriginSys.path.insert(0, str(Path(__file__).resolve().parents[1]))
from SourceOrigins import SourceOrigins
SOURCE_ORIGINS = SourceOrigins()

REPO = Path(__file__).resolve().parents[2]
HUD = REPO / 'Assets/Game/Modules/BattleScene/Res/Textures/Hud'
DEST = HUD / 'Damage'
COMBO = ['game_eff_dmg_hits.png', 'ef_blood03.png']
DIGITS = {f'img/game_eff_dmg_p{number}.png': None for number in range(10)}
SOURCES = {**DIGITS, **{f'img/{name}': DEST / name for name in COMBO}}
SOURCES.update({
    'font/damage.fnt': HUD / 'Fonts/damage.fnt.txt',
    'font/damage_0.png': HUD / 'Fonts/damage_0.png',
    'wnd/combo.csb': None,
})


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--source', type=Path, default=None)
    parser.add_argument('--check', action='store_true')
    args = parser.parse_args()
    if args.source is None: args.source = SOURCE_ORIGINS.resolve("SevenEpicRaw")
    manifest = {
        'sourceRoot': 'SevenEpic',
        'transfer': 'Byte-identical decoration and damage BMFont inputs. Original combo numerals are packed into BattleComboDigits.asset.',
        'comboLayout': {
            'layerSize': [320, 100],
            'tens': [90, 42],
            'ones': [130, 42],
            'caption': [215, 42],
            'backdrop': [205, 50],
            'pivot': [0.5, 0.5],
            'timelines': 0,
        },
        'assets': [],
    }
    for name, target in SOURCES.items():
        data = (__name_paths.read_path(args.source / name)).read_bytes()
        row = {'source': f'SevenEpicRaw/{name}', 'sha256': hashlib.sha256(data).hexdigest()}
        if name in DIGITS:
            row['font'] = 'BattleComboDigits.asset'
        if target is not None:
            row['asset'] = target.relative_to(HUD).as_posix()
            if args.check:
                if __name_paths.read_path(target).read_bytes() != data:
                    raise ValueError(f'Original battle feedback asset mismatch: {target}')
            else:
                __name_paths.write_path(target.parent).mkdir(parents=True, exist_ok=True)
                __name_paths.write_path(target).write_bytes(data)
        manifest['assets'].append(row)
    target = DEST / 'source.json'
    if args.check:
        if json.loads(__name_paths.read_path(target).read_text(encoding='utf-8')) != manifest:
            raise ValueError(f'Original battle feedback manifest mismatch: {target}')
    else:
        __name_paths.write_path(target).write_text(json.dumps(manifest, ensure_ascii=False, indent=2) + '\n', encoding='utf-8')
    print('Verified' if args.check else 'Imported', len(COMBO), 'combo sprites, 12 font inputs and 1 layout hash.')


if __name__ == '__main__':
    main()
