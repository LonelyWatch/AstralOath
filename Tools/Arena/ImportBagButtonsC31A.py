"""Import only the shared inventory button styles from the read-only source pack."""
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
import io
import json
import re
from pathlib import Path

from PIL import Image
from ImportArenaArt import REPO, SOURCE_FOLDER, digest, guid, read_source, write
from ImportSummoningArt import linear_black_overlay

DEST = REPO / 'Assets/Game/Common/Res/Textures/InventoryButtons'
GOLD_STYLES = {
    '_btn_gold': ('BtnGold', '71e8a869dea458afae381a9e8860a72a'),
    '_btn_gold_p': ('BtnGoldP', '179c92f193fc552a8e63738a20e68871'),
}
CURRENT_SMALL_CAPS = {
    '_btn_small_black': (13, 16, 15, 12),
    '_btn_small_black_p': (13, 14, 14, 14),
    '_btn_small_white': (13, 14, 14, 11),
    '_btn_small_white_p': (13, 13, 14, 14),
}
TEXT = 'TextScriptImporter:\n  externalObjects: {}\n  userData:\n  assetBundleName:\n  assetBundleVariant:\n'
FOLDER = 'folderAsset: yes\nDefaultImporter:\n  externalObjects: {}\n  userData:\n  assetBundleName:\n  assetBundleVariant:\n'


def meta(path, body, check):
    target = path.with_name(path.name + '.meta')
    expected = f'fileFormatVersion: 2\nguid: {guid(path)}\n{body}'
    if not __name_paths.read_path(target).exists():
        if check:
            raise ValueError(f'Missing metadata: {target}')
        __name_paths.write_path(target).write_text(expected, encoding='utf-8')
    elif check:
        content = __name_paths.read_path(target).read_text(encoding='utf-8-sig')
        border = re.search(r'(?m)^  spriteBorder: .*', body)
        if border and border[0] not in content:
            raise ValueError(f'Sprite border differs: {target}')
        if border and any(v != '0' for v in re.findall(r'(?m)^\s+textureCompression: (\d+)$', content)):
            raise ValueError(f'UI texture compression differs: {target}')


def native_gold(name, source, raw, border):
    style, sprite_guid = GOLD_STYLES[name]
    asset = DEST / (style + '.asset')
    texture = DEST.parent / 'Buttons' / (style + '.png')
    if __name_paths.read_path(DEST / (name + '.png')) != asset:
        raise ValueError(f'Inventory asset lookup must resolve to the native Sprite: {asset}')
    if (DEST / (style + '.png')).exists() or (DEST / (style + '.png.meta')).exists():
        raise ValueError(f'Retired inventory PNG or metadata exists: {style}')
    texture_bytes = texture.read_bytes()
    if texture_bytes != raw:
        raise ValueError(f'Shared texture differs from original {source}: {texture}')

    texture_meta = texture.with_suffix('.png.meta').read_text(encoding='utf-8-sig')
    texture_guid = re.search(r'(?m)^guid: ([0-9a-f]{32})$', texture_meta)
    if not texture_guid or not re.search(r'(?m)^TextureImporter:$', texture_meta):
        raise ValueError(f'Missing imported texture GUID: {texture}')
    texture_guid = texture_guid[1]
    sprite_data = asset.read_bytes()
    serialized = sprite_data.decode('utf-8-sig').splitlines()
    x, y, z, w = border
    if ('--- !u!213 &21300000' not in serialized or
            f'  m_Border: {{x: {x}, y: {y}, z: {z}, w: {w}}}' not in serialized or
            f'    texture: {{fileID: 2800000, guid: {texture_guid}, type: 3}}' not in serialized):
        raise ValueError(f'Native Sprite file ID, border or shared texture differs: {asset}')
    sprite_meta = asset.with_suffix('.asset.meta').read_text(encoding='utf-8-sig').splitlines()
    if not {f'guid: {sprite_guid}', 'NativeFormatImporter:', '  mainObjectFileID: 21300000'}.issubset(sprite_meta):
        raise ValueError(f'Native Sprite identity differs: {asset}')
    return {'asset': asset.relative_to(REPO).as_posix(), 'source': source, 'sourceSha256': digest(raw),
            'outputSha256': digest(sprite_data), 'unityBorderLbrt': list(border), 'spriteGuid': sprite_guid,
            'sharedTexture': texture.relative_to(REPO).as_posix(), 'sharedTextureGuid': texture_guid,
            'sharedTextureSha256': digest(texture_bytes)}


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--source', type=Path, default=Path('D:/sevenepic'))
    parser.add_argument('--check', action='store_true')
    args = parser.parse_args()
    source = (args.source / SOURCE_FOLDER).resolve(strict=True)
    if not args.check:
        __name_paths.write_path(DEST).mkdir(parents=True, exist_ok=True)
    meta(DEST, FOLDER, args.check)
    template = (__name_paths.read_path(REPO / 'Assets/Game/Modules/BattleScene/Res/Textures/Hud/Skills/sk_c1001_1.png.meta')).read_text(encoding='utf-8-sig').splitlines()[2:]
    template = '\n'.join(template) + '\n'
    entries = []
    # Unity borders are left/bottom/right/top, derived from the cited source cap rects.
    for name, source_border in [('_btn_blue', (45, 14, 45, 12)), ('_btn_blue_p', (45, 14, 45, 12)),
                         ('_btn_green', (40, 11, 40, 11)), ('_btn_green_p', (40, 11, 40, 11)),
                         ('_btn_gold', (40, 11, 40, 11)), ('_btn_gold_p', (40, 11, 40, 11)),
                         ('_btn_small_black', (14, 16, 14, 12)), ('_btn_small_black_p', (14, 16, 14, 12)),
                         ('_btn_small_white', (14, 16, 14, 12)), ('_btn_small_white_p', (14, 16, 14, 12)),
                         ('cost_plate', (14, 14, 14, 14)), ('token_gold', (0, 0, 0, 0))]:
        relative = 'item/token_gold.png' if name == 'token_gold' else 'img/' + ('_btn_small_black_p' if name == 'cost_plate' else name) + '.png'
        raw = read_source(source, relative)
        border = CURRENT_SMALL_CAPS.get(name, source_border)
        if name in GOLD_STYLES:
            entries.append(native_gold(name, relative, raw, border))
            continue
        data = raw
        conversion = None
        if name == 'cost_plate':
            with Image.open(__name_paths.read_path(io.BytesIO(raw))) as image:
                image = image.convert('RGBA')
                image.putalpha(image.getchannel('A').point(lambda a: round(a * 127 / 255)))
                data = linear_black_overlay(image)
            conversion = 'Source node opacity127 integrated into alpha, then sRGB black transmission converted to linear alpha.'
        output = DEST / (name + '.png')
        read_only = args.check or name == 'token_gold'
        write(output, data, read_only)
        importer = re.sub(r'(?m)^(\s+textureCompression:) \d+$', r'\1 0', template)
        importer = re.sub(r'(?m)^  userData:.*$', '  userData: AstralOath.ImportOverride', importer)
        x, y, z, w = border
        importer = re.sub(r'(?m)^  spriteBorder: .*', f'  spriteBorder: {{x: {x}, y: {y}, z: {z}, w: {w}}}', importer)
        meta(output, importer, read_only)
        record = {'asset': __name_paths.read_path(output).relative_to(REPO).as_posix(), 'source': relative, 'sourceSha256': digest(raw),
                  'outputSha256': digest(data), 'unityBorderLbrt': list(border)}
        if border != source_border:
            record['sourceBorderLbrt'] = list(source_border)
        if conversion:
            record['conversion'] = conversion
        entries.append(record)
    manifest = DEST / 'source-manifest.json'
    layouts = ['inventory_equip_popup', 'unit_item_upgrade', 'equip_belt']
    value = {'assets': entries, 'referenceLayouts': [
        {'source': 'wnd/' + name + '.csb', 'sha256': digest(read_source(source, 'wnd/' + name + '.csb'))} for name in layouts]}
    write(manifest, (json.dumps(value, ensure_ascii=False, indent=2) + '\n').encode('utf-8'), args.check)
    meta(manifest, TEXT, args.check)
    print(f'Verified {len(entries)} shared inventory styles, including {len(GOLD_STYLES)} native Sprites.')


if __name__ == '__main__':
    main()
