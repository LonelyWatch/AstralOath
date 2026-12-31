"""Import selected original sprites and regenerate only the owned commerce label keys."""
from pathlib import Path
import hashlib
import json
import re
import sys
import uuid

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / 'Tools'))
from SourceOrigins import SourceOrigins
RAW = SourceOrigins(project=ROOT).resolve('SevenEpicRaw')

def guid(path):
    return uuid.uuid5(uuid.NAMESPACE_URL, 'AstralOath/Commerce/' + path.relative_to(ROOT).as_posix()).hex

shop = ROOT / 'Assets/Game/Modules/Shop/Res/Textures/Commerce'

# Keep this list explicit. A new file in the source archive is not an instruction
# to import it. The catalog-only path leaves shared UI, labels and prior art alone.
def catalog_assets():
    groups = {
        'img': 'renew_box_shop_long shop_icon_free_c icon_menu_recallpercent',
        'shop': '''
            shop_product_ef500_b shop_product_est2f_b shop_product_est4f_b
            shop_icon_ma_m8021 shop_ma_elemental_2 shop_product_name_change
            shop_product_light_b shop_product_ticketrarebox_b shop_product_gold_1
            shop_product_devotion1_b shop_daily_reward_box shop_goods_ticket_rare_b
            shop_goods_ticket_moon_b sp_herobox_3_b
            pk_10rankup1_free pk_20rankup1_free pk_25rankup1_30 pk_30rankup1_30
            pk_30rankup1_free pk_35rankup1_30 pk_40rankup1_50 pk_40rankup1_free
            pk_45rankup1_30 pk_ticketrare_3 pk_ticketrare_5 pk_ticketrare_10
            pk_sp_herombox_3_free pk_icon_ma_dv_d0005_50 pk_sp_tr_material_new_50
            pk_token_ticket_moon_100 pk_icon_eq_stone_equip_2_free pk_token_ticket_special_100
        ''',
    }
    for folder, names in groups.items():
        for name in names.split():
            alias = ''.join(word[0].upper() + word[1:] for word in name.split('_'))
            destination = ROOT / 'Assets/Game/Common/Res/Textures/ItemIcon' if name == 'shop_product_ef500_b' else shop
            yield destination / (alias + '.png'), folder + '/' + name + '.png'


# document 为 dict 来源清单。对照现有资源身份写回商品清单，返回 None。
def write_manifest(document):
    manifest = shop / 'Source.json'
    known = {row['asset']: row for row in json.loads(manifest.read_text(encoding='utf-8-sig'))['assets']} if manifest.exists() else {}
    rows = {row['asset']: row for row in document['assets']}
    # 知识罐已移至公共道具图集，保留源文件、原 GUID 和目录行的位置。
    prior = (shop / 'ShopProductEf500B.png').relative_to(ROOT).as_posix()
    shared = 'Assets/Game/Common/Res/Textures/ItemIcon/ShopProductEf500B.png'
    if prior in rows:
        if shared in rows:
            raise ValueError("Duplicate knowledge bottle artwork")
        rows = {shared if k == prior else k: v for k, v in rows.items()}
        known[shared] = rows[shared]
    for target, original in catalog_assets():
        path = target.relative_to(ROOT).as_posix()
        source = (RAW / original).resolve(strict=True)
        if not source.is_relative_to(RAW.resolve()):
            raise ValueError('Invalid source: ' + original)
        data = source.read_bytes()
        if target.exists() and target.read_bytes() != data:
            raise ValueError('Existing catalog art differs: ' + path)
        if not target.exists():
            target.write_bytes(data)
        meta = target.with_name(target.name + '.meta')
        if not meta.exists():
            key = known[path]['guid'] if path in known else guid(target)
            template = (shop / 'SkySmall.png.meta').read_text(encoding='utf-8-sig')
            template = re.sub(r'(?m)^guid: [0-9a-f]{32}$', 'guid: ' + key, template)
            template = re.sub(r'(?m)^(\s+textureCompression:) \d+$', r'\1 0', template)
            template = re.sub(r'(?m)^  userData:.*$', '  userData: AstralOath.ImportOverride', template)
            meta.write_text(template, encoding='utf-8')
        key = re.search(r'(?m)^guid: ([0-9a-f]{32})$', meta.read_text(encoding='utf-8-sig'))[1]
        if path in known and key != known[path]['guid']:
            raise ValueError('Existing catalog GUID differs: ' + path)
        rows[path] = {'asset': path, 'source': original, 'sourceSha256': hashlib.sha256(data).hexdigest(),
                      'guid': key, 'border': [0, 0, 0, 0]}
    document['assets'] = list(rows.values())
    document['catalogReferences'] = ['2026-12-19 01-50-26 07:20-09:10', '2026-12-19 15-20-40 00:05-01:25']
    manifest.write_text(json.dumps(document, ensure_ascii=False, indent=2) + '\n', encoding='utf-8')


if '--catalog-only' in sys.argv[1:]:
    write_manifest(json.loads((shop / 'Source.json').read_text(encoding='utf-8-sig')))
    sys.exit(0)

OUT = ROOT / 'Assets/Game/Common/Res/Textures/Quantity'
OUT.mkdir(parents=True, exist_ok=True)
folder = OUT.with_name(OUT.name + '.meta')
if not folder.exists():
    folder.write_text('fileFormatVersion: 2\nguid: ' + guid(OUT) + '\nfolderAsset: yes\nDefaultImporter:\n  externalObjects: {}\n  userData:\n  assetBundleName:\n  assetBundleVariant:\n', encoding='utf-8')
records = []
for alias, original, template in (
    ('SliderTrack', 'img/_slider_bg.png', 'SliderBg'),
    ('SliderHandle', 'img/option_bar_circle.png', 'OptionBarCircle'),
):
    source = (RAW / original).resolve(strict=True)
    assert source.is_relative_to(RAW.resolve())
    data = source.read_bytes()
    target = OUT / (alias + '.png')
    if target.exists() and target.read_bytes() != data:
        raise ValueError('Existing commerce art differs: ' + str(target))
    target.write_bytes(data)
    meta = target.with_name(target.name + '.meta')
    if not meta.exists():
        importer = (ROOT / ('Assets/Game/Modules/Home/Res/Textures/Inventory/EquipmentEnhancement/' + template + '.png.meta')).read_text(encoding='utf-8-sig')
        importer = re.sub(r'(?m)^guid: [0-9a-f]{32}$', 'guid: ' + guid(target), importer)
        importer = re.sub(r'(?m)^  spriteID:.*$', '  spriteID: ' + uuid.uuid5(uuid.NAMESPACE_URL, 'Sprite/' + guid(target)).hex, importer)
        importer = re.sub(r'(?m)^(\s+textureCompression:) \d+$', r'\1 0', importer)
        meta.write_text(importer, encoding='utf-8')
    records.append({'asset': target.relative_to(ROOT).as_posix(), 'source': original,
                    'sourceSha256': hashlib.sha256(data).hexdigest(), 'guid': guid(target)})
(OUT / 'Source.json').write_text(json.dumps({'sourceRoot': 'SevenEpicRaw', 'assets': records,
    'layout': 'wnd/pvp_config_buy_slidebar.csb',
    'reference': 'User-provided quantity screenshot, 1/88, inspected 2026-12-04. Original bytes; no redraw.'},
    ensure_ascii=False, indent=2) + '\n', encoding='utf-8')
manifest_meta = OUT / 'Source.json.meta'
if not manifest_meta.exists():
    manifest_meta.write_text('fileFormatVersion: 2\nguid: ' + guid(OUT / 'Source.json') + '\nTextScriptImporter:\n  externalObjects: {}\n  userData:\n  assetBundleName:\n  assetBundleVariant:\n', encoding='utf-8')
print('Imported2 original shared quantity PNGs; no source archive modifications.')

shop.mkdir(parents=True, exist_ok=True)
popup = ROOT / 'Assets/Game/Common/Res/Textures/Popup'
popup.mkdir(parents=True, exist_ok=True)
popup_meta = popup.with_name(popup.name + '.meta')
if not popup_meta.exists():
    popup_meta.write_text('fileFormatVersion: 2\nguid: ' + guid(popup) + '\nfolderAsset: yes\nDefaultImporter:\n  externalObjects: {}\n  userData:\n  assetBundleName:\n  assetBundleVariant:\n', encoding='utf-8')
shop_folder = shop.with_name(shop.name + '.meta')
if not shop_folder.exists():
    shop_folder.write_text('fileFormatVersion: 2\nguid: ' + guid(shop) + '\nfolderAsset: yes\nDefaultImporter:\n  externalObjects: {}\n  userData:\n  assetBundleName:\n  assetBundleVariant:\n', encoding='utf-8')
assets = {
    'Friendship': ('item/token_friendpoint.png', (0, 0, 0, 0)),
    'Skystones': ('item/token_crystal.png', (0, 0, 0, 0)),
    'Leaf': ('item/token_light.png', (0, 0, 0, 0)),
    'Flags': ('item/token_pvpkey.png', (0, 0, 0, 0)),
    'Energy': ('item/token_stamina.png', (0, 0, 0, 0)),
    'Gold': ('item/token_gold.png', (0, 0, 0, 0)),
    'WalletFrame': ('img/renew_popup_bg_2_alpha.png', (0, 30, 0, 30)),
    'CashFrame': ('img/renew_popup_bg_alpha.png', (30, 30, 30, 30)),
    'RewardBase': ('img/_btn_white.png', (12, 12, 12, 12)),
    'Selection': ('img/_select.png', (20, 20, 20, 20)),
    'Arrow': ('img/_cm_arrow.png', (0, 29, 22, 29)),
    'GreenRound': ('img/_btn_green_r_2.png', (100, 63, 99, 64)),
    'GreenRoundP': ('img/_btn_green_r_p_2.png', (100, 63, 99, 64)),
    'ItemBase': ('img/_itembg_stuff_1.png', (0, 0, 0, 0)),
    'ItemBlue': ('img/_itembg_stuff_3.png', (0, 0, 0, 0)),
    'PopupRule': ('img/_bar_23.png', (30, 4, 30, 4)),
    'ProductShade': ('img/_gradient_side_2.png', (0, 0, 0, 0)),
    'SkySmall': ('shop/shop_product_crystal_1.png', (0, 0, 0, 0)),
    'SkyPile': ('shop/shop_product_crystal_3.png', (0, 0, 0, 0)),
    'SkyThree': ('shop/shop_product_crystal_2.png', (0, 0, 0, 0)),
    'SkyBag': ('shop/shop_product_crystal_4.png', (0, 0, 0, 0)),
    'SkyCrate': ('shop/shop_product_crystal_5.png', (0, 0, 0, 0)),
    'SkyCase': ('shop/shop_product_crystal_6.png', (0, 0, 0, 0)),
    'SkyChest': ('shop/shop_product_crystal_7.png', (0, 0, 0, 0)),
    'CashRibbon': ('img/shop_titlebg2.png', (20, 10, 20, 10)),
    'FlagProduct': ('shop/shop_product_pvpkey_b.png', (0, 0, 0, 0)),
    'BonusLeft': ('img/shop_bonus_bg_1.png', (0, 0, 0, 0)),
    'BonusRight': ('img/shop_bonus_bg_2.png', (0, 0, 0, 0)),
    'BonusBadge': ('img/shop_icon_bonus2.png', (0, 0, 0, 0)),
    'TabSelected': ('img/_tap_select_blue2.png', (0, 0, 0, 0)),
}
shop_records = []
for alias, (original, border) in assets.items():
    data = (RAW / original).read_bytes()
    shared = {'WalletFrame': 'Backdrop', 'PopupRule': 'Rule', 'Arrow': 'Exchange', 'GreenRound': 'GreenRound', 'GreenRoundP': 'GreenRoundP'}
    if alias == 'Leaf':
        target = ROOT / 'Assets/Game/Common/Res/Textures/ItemIcon/TokenLight.png'
        if not target.exists():
            raise FileNotFoundError('Missing shared currency icon: ' + str(target))
    elif alias == 'CashFrame':
        target = ROOT / 'Assets/Game/Modules/Shop/Res/Textures/Standalone/Commerce/CashFrame.png'
    elif alias in {'Friendship', 'Skystones', 'Flags', 'Energy', 'Gold'}:
        target = ROOT / 'Assets/Game/Common/Res/Textures/ItemIcon' / (alias + '.png')
    else:
        target = popup / (shared[alias] + '.png') if alias in shared else shop / (alias + '.png')
    if target.exists() and target.read_bytes() != data:
        raise ValueError('Existing commerce art differs: ' + str(target))
    target.write_bytes(data)
    meta = target.with_name(target.name + '.meta')
    if not meta.exists():
        importer = (ROOT / 'Assets/Game/Common/Res/Textures/Buttons/BtnSmallBlack.png.meta').read_text(encoding='utf-8-sig')
        importer = re.sub(r'(?m)^guid: [0-9a-f]{32}$', 'guid: ' + guid(target), importer)
        importer = re.sub(r'(?m)^  spriteID:.*$', '  spriteID: ' + uuid.uuid5(uuid.NAMESPACE_URL, 'Sprite/' + guid(target)).hex, importer)
        importer = re.sub(r'(?m)^  spriteBorder:.*$', '  spriteBorder: {x: %d, y: %d, z: %d, w: %d}' % border, importer)
        importer = re.sub(r'(?m)^(\s+textureCompression:) \d+$', r'\1 0', importer)
        meta.write_text(importer, encoding='utf-8')
    elif alias in shared:
        importer = meta.read_text(encoding='utf-8-sig')
        importer = re.sub(r'(?m)^  spriteBorder:.*$', '  spriteBorder: {x: %d, y: %d, z: %d, w: %d}' % border, importer)
        meta.write_text(importer, encoding='utf-8')
    shop_records.append({'asset': target.relative_to(ROOT).as_posix(), 'source': original,
                         'sourceSha256': hashlib.sha256(data).hexdigest(), 'guid': re.search(r'(?m)^guid: ([0-9a-f]{32})$', meta.read_text(encoding='utf-8-sig'))[1], 'border': border})
write_manifest({'sourceRoot': 'SevenEpicRaw', 'assets': shop_records,
    'references': 'New recording2/10/20/30/82seconds, actually viewed; cash layout shop_popup_purchase4 and item.',
    'limits': 'Byte-identical sprites only; actual runtime rendering and animations require separate Unity verification.'})
if not (shop / 'Source.json.meta').exists():
    (shop / 'Source.json.meta').write_text('fileFormatVersion: 2\nguid: ' + guid(shop / 'Source.json') + '\nTextScriptImporter:\n  externalObjects: {}\n  userData:\n  assetBundleName:\n  assetBundleVariant:\n', encoding='utf-8')
print('Imported' + str(len(assets)) + ' original commerce PNGs; no source archive modifications.')

# Other ArenaZhHans rows remain their existing authored input; this namespace is generated from Labels.json.
label_source = ROOT / 'Config/Shop/Labels.json'
label_rows = json.loads(label_source.read_text(encoding='utf-8'))['rows']
assert len({row['key'] for row in label_rows}) == len(label_rows)
assert all(row['key'].startswith(('commerce.', 'common.quantity.')) for row in label_rows)
label_target = ROOT / 'Assets/Game/Modules/Arena/Configs/ArenaZhHans.json'
label_raw = label_target.read_text(encoding='utf-8-sig')
for row in label_rows:
    pattern = r'(?m)^(\s*)\{\s*"key"\s*:\s*"' + re.escape(row['key']) + r'"\s*,\s*"text"\s*:\s*"(?:[^"\\]|\\.)*"\s*\}(,?)$'
    found = list(re.finditer(pattern, label_raw))
    encoded = json.dumps(row, ensure_ascii=False)
    if len(found) == 1:
        match = found[0]
        label_raw = label_raw[:match.start()] + match[1] + encoded + match[2] + label_raw[match.end():]
    elif not found:
        closing = label_raw.rfind(']')
        assert closing > 0
        head = label_raw[:closing].rstrip()
        label_raw = head + ',\n    ' + encoded + '\n  ' + label_raw[closing:]
    else:
        raise ValueError('Duplicate commerce label: ' + row['key'])
decoded = json.loads(label_raw)['rows']
assert len({row['key'] for row in decoded}) == len(decoded)
label_target.write_text(label_raw, encoding='utf-8')
print('Generated' + str(len(label_rows)) + ' owned commerce label keys; other runtime JSON rows preserved.')
