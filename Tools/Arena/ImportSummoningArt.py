"""Import the pinned original gacha interface and artifact illustrations."""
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
import base64
import subprocess
import csv
import io
import json
import re
from pathlib import Path

from PIL import Image
from ImportArenaArt import REPO, SOURCE_ORIGINS, SOURCE_ID, digest, metadata, read_source, texture_importer, write

NATIVE_UI = (
    "icon_menu_mic", "cm_talk_next1",
    "gacha_wish_deco_1", "gacha_wish_deco_2", "btn_minus", "glow_white_circle_2", "_checked",
    "_btn_white", "icon_menu_good", "cm_ballonsm_p", "cm_ballonsm_arrow",
    "renew_main_hud_btn_deco_pickup", "cm_icon_star_big", "glow_banner_right", "_bar_23", "_itembg_stuff_3",
    "_btn_gacha_gray", "_btn_gacha_gray_p", "_btn_gacha_gold", "_btn_gacha_gold_p",
    "gacha_title_bg", "gacha_title_arti_bg", "gacha_get_bg1", "gacha_get_bg2",
    "gacha_10bg_fire", "gacha_10bg_ice", "gacha_10bg_wind", "gacha_10bg_light", "gacha_10bg_dark",
    "icon_menu_bookmark", "icon_menu_bookmarkmoon", "gacha_renew_select_bg",
    "_btn_green", "_btn_green_p", "_btn_gold_p",
    "_btn_circle_black_76", "_btn_circle_black_76_p", "_btn_small_black", "_btn_small_black_p",
    "cm_icon_etctime_b", "icon_menu_info", "icon_quick_tmp_inven", "renew_icon_quick_setting", "icon_menu_change",
    "banner_cliping", "banner_cliping_outline", "gacha_banner_title", "cm_btn_helpd",
    "cm_hud_top_btn_plus", "cm_icon_etcarrow2", "_grow_white", "renew_popup_bg_2_alpha",
    "_itembg_stuff_2", "_btn_gold_r_2", "_btn_gold_r_p_2", "_btn_blue_r_3", "_btn_blue_r_p_3",
    "gacha_10frame_fire", "gacha_10frame_ice", "gacha_10frame_wind", "gacha_10frame_light",
    "gacha_10frame_dark", "gacha_new", "cm_icon_etcshare", "cm_ballonsm", "z_tile_bar",
    "gacha_wish_deco_3", "gacha_wish_deco_4", "gacha_wish_deco_5", "gacha_wish_deco_6",
    "gacha_wish_deco_7", "gacha_wish_deco_8", "arti_gauge_bg", "cm_icon_tmp_inven", "gacha_wish_slot_arti", "gacha_wish_slot_cir", "gacha_wish_box_1", "gacha_wish_box_2",
)
# Cocos cap rects in the source sprite's top-left coordinate system.
DRAW_CAP_RECTS = {
    "renew_popup_bg_2_alpha": (30, 38, 196, 334),
    "cm_ballonsm": (20, 20, 18, 18), "cm_ballonsm_p": (20, 20, 18, 18),
    "_btn_white": (18, 18, 116, 25), "_bar_23": (32, 4, 10, 4), "z_tile_bar": (5, 1, 54, 2),
    "gacha_wish_btn": (80, 11, 7, 53), "gacha_wish_btn_p": (80, 11, 7, 53),
    "_btn_gold_r_2": (100, 64, 1, 1), "_btn_gold_r_p_2": (100, 64, 1, 1),
    "_btn_blue_r_3": (100, 64, 1, 1), "_btn_blue_r_p_3": (100, 64, 1, 1),
    "_btn_gacha_gray": (40, 11, 176, 54), "_btn_gacha_gray_p": (40, 11, 176, 54),
    "_btn_gacha_gold": (40, 11, 176, 54), "_btn_gacha_gold_p": (40, 11, 176, 54),
    "_btn_small_black_p": (14, 12, 8, 6), "_btn_small_black": (14, 14, 8, 6),
    "_btn_gold": (40, 11, 72, 39), "_btn_gold_p": (40, 11, 72, 39),
    "_btn_green": (14, 14, 124, 33), "_btn_green_p": (14, 14, 124, 33),
}
LAYOUTS = ("gacha_renew", "gacha_renew_covenant", "gacha_renew_pickup", "gacha_renew_info_popup", "gacha_renew_bar_banner", "gacha_special_summon_p", "top_bar", "top_bar_token", "gacha_unit_bar",
           "gacha_wish", "gacha_wish_choose", "gacha_result_unit", "gacha_result_artifact", "gacha_summary",
           "gacha_inven", "gacha_skip_btn", "gacha_renew_special", "inventory_artifact_popup", "artifact_detail")
HOME = REPO / "Assets/Game/Modules/Home"
SUMMON = REPO / "Assets/Game/Modules/Summon"
SHARED_MESSAGE_BUTTONS = {
    "_btn_blue_r_3": "BtnBlueR3",
    "_btn_blue_r_p_3": "BtnBlueRP3",
    "_btn_gold_r_2": "BtnGoldR2",
    "_btn_gold_r_p_2": "BtnGoldRP2",
}
TEXT_IMPORTER = "TextScriptImporter:\n  externalObjects: {}\n  userData:\n  assetBundleName:\n  assetBundleVariant:\n"

def linear_black_overlay(image):
    # Cocos mixed the black badge directly into sRGB. Preserve its visible transmission
    # when Unity's linear framebuffer blends it over the gold or blue button.
    def alpha(value):
        transmission = 1 - value / 255
        linear = transmission / 12.92 if transmission <= .04045 else ((transmission + .055) / 1.055) ** 2.4
        return round(255 * (1 - linear))
    overlay = image.convert("RGBA")
    overlay.putalpha(overlay.getchannel("A").point([alpha(value) for value in range(256)]))
    output = io.BytesIO()
    overlay.save(__name_paths.write_path(output), format="PNG")
    return output.getvalue()

def linear_confirmation_rules(image):
    rgba = image.convert("RGBA")
    for y in (*range(8), *range(rgba.height - 9, rgba.height)):
        for x in range(rgba.width):
            r, g, b, a = rgba.getpixel((x, y))
            if min(r, g, b) < 230:
                continue
            coverage = a / 255
            linear = coverage / 12.92 if coverage <= .04045 else ((coverage + .055) / 1.055) ** 2.4
            rgba.putpixel((x, y), (r, g, b, round(255 * linear)))
    output = io.BytesIO()
    rgba.save(__name_paths.write_path(output), format="PNG")
    return output.getvalue()

def import_sprite(root, relative, dest, check, linear_price=False, linear_rules=False):
    data = read_source(root, relative)
    source_checksum = digest(data)
    with Image.open(__name_paths.read_path(io.BytesIO(data))) as image:
        width, height = image.size
        if linear_price:
            data = linear_black_overlay(image)
        if linear_rules:
            data = linear_confirmation_rules(image)
    write(dest, data, check)
    importer = texture_importer(dest, sprite=True)
    importer = re.sub(r"(?m)^(\s+textureCompression:) \d+$", r"\1 0", importer)
    importer = re.sub(r"(?m)^  userData:.*$", "  userData: AstralOath.ImportOverride", importer)
    cap = DRAW_CAP_RECTS.get(Path(relative).stem)
    if cap:
        left, top, mid_width, mid_height = cap
        right, bottom = width - left - mid_width, height - top - mid_height
        border = f"  spriteBorder: {{x: {left}, y: {bottom}, z: {right}, w: {top}}}"
        pattern = r"(?m)^  spriteBorder: [^\r\n]+"
        importer = re.sub(pattern, border, importer)
        meta = dest.with_name(dest.name + ".meta")
        if not check and __name_paths.read_path(meta).is_file():
            meta_data = __name_paths.read_path(meta).read_bytes()
            updated, count = re.subn(pattern.encode(), border.encode(), meta_data)
            if count != 1:
                raise ValueError(f"Missing sprite border in {meta}")
            if updated != meta_data:
                __name_paths.write_path(meta).write_bytes(updated)
    metadata(dest, check, importer)
    record = {"asset": __name_paths.read_path(dest).relative_to(REPO).as_posix(), "source": relative, "sourceSha256": source_checksum,
              "outputSha256": digest(data), "width": width, "height": height}
    if linear_price:
        record["conversion"] = "sRGB black-overlay transmission to linear alpha"
    if linear_rules:
        record["conversion"] = "sRGB white top and bottom rules on the dark dialog to linear alpha"
    return record

def import_native_sprite(root, name, check):
    relative = f"img/{name}.png"
    if name not in SHARED_MESSAGE_BUTTONS:
        return import_sprite(root, relative, SUMMON / "Res/Textures" / (name + ".png"), check)

    sprite = REPO / "Assets/Game/Common/Res/Textures/MessageBoxButtons" / (SHARED_MESSAGE_BUTTONS[name] + ".png")
    exact = read_source(root, relative)
    write(sprite, exact, check=True)
    with Image.open(__name_paths.read_path(io.BytesIO(exact))) as image:
        width, height = image.size
    left, top, mid_width, mid_height = DRAW_CAP_RECTS[name]
    border = f"{{x: {left}, y: {height - top - mid_height}, z: {width - left - mid_width}, w: {top}}}"
    importer = __name_paths.read_path(sprite.with_suffix(".png.meta")).read_text(encoding="utf-8-sig")
    for setting in ("  spriteMode: 1", "  textureType: 8", "  spritePixelsToUnits: 100", "  spriteBorder: " + border):
        if setting not in importer.splitlines():
            raise ValueError(f"Shared message button has a different importer setting: {sprite} ({setting})")
    checksum = digest(exact)
    return {"asset": sprite.relative_to(REPO).as_posix(), "source": relative, "sourceSha256": checksum,
            "outputSha256": checksum, "width": width, "height": height}

def moon_light(root, check):
    # The native loop consists of three additive quads, one with a single linear spin track.
    # Keep the PMA page intact. The UI author consumes these UVs and setup transforms.
    from Convert import decode_scsp, decode_sct
    prefix = "effect/gacha_special_ceiling_select."
    raw = {ext: read_source(root, prefix + ext) for ext in ("sct", "atlas", "scsp", "cfx")}
    page, _ = decode_sct(raw["sct"])
    skeleton, _ = decode_scsp(raw["scsp"])
    animation = skeleton["animations"]["animation"]
    rotation = animation["bones"]["ring_2"]["rotate"]
    spin = [(round(key["time"], 4), key["angle"]) for key in rotation]
    if spin != [(0, 0), (.3333, 90), (.6666, 190), (1, 270), (1.3333, 0)] or any("curve" in key for key in rotation):
        raise ValueError("Moon ring timeline changed. Update the view's rotation curve.")
    atlas = raw["atlas"].decode("utf-8").replace("\r\n", "\n")
    layers = []
    for slot in skeleton["slots"]:
        name = slot["name"]
        attachment = skeleton["skins"]["default"][name][name]
        bone = animation["bones"][slot["bone"]]
        track = animation["slots"][name]
        match = re.search(r"(?m)^" + re.escape(name) + r"\n  rotate: (true|false)\n  xy: (\d+), (\d+)\n  size: (\d+), (\d+)", atlas)
        if (not match or not slot.get("additive") or len(track["color"]) != 1 or
                len(bone["scale"]) != 1 or any(key["name"] != name for key in track["attachment"])):
            raise ValueError("Unsupported moon effect slot: " + name)
        rotated = match[1] == "true"
        x, y, w, h = map(int, match.groups()[1:])
        if rotated:
            w, h = h, w
        scale = bone["scale"][0]
        translation = bone.get("translate", [{}])[0]
        layers.append({"name": name, "spin": slot["bone"] == "ring_2", "rotated": rotated,
                       "rect": [x, y, w, h], "color": track["color"][0]["color"],
                       "bone": [translation.get("x", 0), translation.get("y", 0)],
                       "offset": [attachment.get("x", 0) * scale["x"], attachment.get("y", 0) * scale["y"]],
                       "size": [attachment["width"] * scale["x"], attachment["height"] * scale["y"]]})
    if len(layers) != 3 or sum(layer["spin"] for layer in layers) != 1:
        raise ValueError("Unexpected number of moonlight layers.")
    dest = SUMMON / "Res/Textures/MoonRing.png"
    output = io.BytesIO()
    page.save(__name_paths.write_path(output), format="PNG")
    data = output.getvalue()
    write(dest, data, check)
    importer = texture_importer(dest, sprite=False)
    importer = re.sub(r"(?m)^(\s+(?:textureCompression|sRGBTexture|alphaIsTransparency|spriteMode):) \d+$", r"\1 0", importer)
    importer = re.sub(r"(?m)^  userData:.*$", "  userData: AstralOath.ImportOverride", importer)
    metadata(dest, check, importer)
    return {"asset": __name_paths.read_path(dest).relative_to(REPO).as_posix(), "source": prefix + "sct",
            "sourceSha256": digest(raw["sct"]), "outputSha256": digest(data), "width": page.width, "height": page.height,
            "tracks": {prefix + ext: digest(raw[ext]) for ext in ("atlas", "scsp", "cfx")}, "layers": layers}


# 导入神秘与月光召唤的独立背景、页签和装饰。
# 参数 root（Path）为只读素材根目录，check（bool）为真时只校验已有文件。
# 返回 list[dict]，每项记录资源路径、原图与产物哈希及像素尺寸。
def moon_art(root, check):
    # Keep large images and the original PMA page standalone. Only the small overlays belong to Panels.
    images = [import_sprite(root, f"img/{name}.png", SUMMON / "Res/Textures" / dest, check) for name, dest in (
        ("gacha_special_bg_1", "GachaSpecialBg1.png"),
        ("_grow_c", "Panels/MoonCount.png"),
        ("renew_main_hud_btn_deco_special", "Panels/MoonTag.png"),
        ("cm_icon_etczoomer_b", "Panels/MoonZoom.png"),
        ("_bar_28", "Panels/MoonDivider.png"),
    )]
    images.append(import_sprite(root, "banner/gacha_bg_special.png", SUMMON / "Res/Textures/GachaBgSpecial.png", check))
    images.append(moon_light(root, check))
    images.append(import_sprite(root, "banner/banner_gacha_special.png", SUMMON / "Res/Textures/Panels/MoonBanner.png", check))
    images.append(import_sprite(root, "banner/gacha_bg_moonlight.png", SUMMON / "Res/Textures/MoonSky.png", check))
    images.append(import_sprite(root, "banner/banner_moonlight_summon.png", SUMMON / "Res/Textures/Panels/MoonTab.png", check))
    return images

def manifest(dest, root, layouts, assets, check):
    recorded = {"assets": assets, "referenceLayouts": [
        {"source": f"wnd/{name}.csb", "sha256": digest(read_source(root, f"wnd/{name}.csb"))} for name in layouts
    ]}
    write(dest, (json.dumps(recorded, ensure_ascii=False, indent=2) + "\n").encode(), check)
    metadata(dest, check, TEXT_IMPORTER)

ART_DIR = HOME / "Res/Textures/Artifacts"
ART_KINDS = (("", "Thumbnails", ".jpg", "{}_l.jpg"), ("Full", "Full", ".png", "{}_fu.png"),
             ("Combat", "Combat", ".png", "icon_{}.png"))


# rows (list[dict]) 是神器源表，check (bool) 仅校验。返回 None，增补资源路径和运行时反查表，保留原映射。
def register_art(rows, check):
    mapping = REPO / "Config/NameMap.json"
    keys = REPO / "Assets/Game/Common/Resources/SourceKeys.json"
    names = json.loads(mapping.read_bytes())
    aliases = json.loads(keys.read_bytes())
    moves = {row["From"]: row["To"] for row in names["PathMoves"]}
    root = ART_DIR.relative_to(REPO)
    for row in rows:
        key = row["id"]
        label = key.capitalize()
        for logical, physical, ext, _ in ART_KINDS:
            old = (root / logical / (key + ext)).as_posix()
            new = (root / physical / (label + ext)).as_posix()
            if old in moves and moves[old] != new:
                raise ValueError("Artifact path already mapped: " + old)
            if old not in moves:
                names["PathMoves"].append({"From": old, "To": new})
        for group in (names["SourceNames"], aliases["Entries"]):
            previous = [it["Source"] for it in group if it["Name"].casefold() == label.casefold()]
            if previous and previous != [key]:
                raise ValueError("Artifact name already mapped: " + key)
            if not previous:
                group.append({"Name": label, "Source": key})
    __name_paths.NamePaths(REPO, names)
    for file, data in ((mapping, names), (keys, aliases)):
        if data != json.loads(file.read_bytes()):
            write(file, (json.dumps(data, ensure_ascii=False, indent=2) + "\n").encode(), check)


# rows (list[dict]) 是神器表，source (Path|None) 是原版简中词典，check (bool) 仅校验。
# 返回 None，沿用已有本地化，按模板补齐未登记的背景和各星级标签。
def artifact_labels(rows, source, check):
    locale = REPO / "Assets/Game/Modules/Arena/Configs/ArenaZhHans.json"
    body = locale.read_text(encoding="utf-8")
    labels = {row["key"]: row["text"] for row in json.loads(body)["rows"]}
    localized = json.loads(source.read_text(encoding="utf-8-sig")) if source else {}
    new = {}
    for row in rows:
        key = "home.artifacts.story." + row["id"]
        if not labels.get(key):
            story = localized.get(row["id"] + "_desc")
            if not story or localized.get(row["id"] + "_name") != row["name"]:
                raise ValueError("Need matching --text-zhs for " + row["id"])
            new[key] = story.replace("\\n", "\n")
    for field in ("rarity", "materialRarity"):
        for stars in (1, 2):
            key = "home.artifacts." + field + str(stars)
            if not labels.get(key):
                new[key] = localized[f"item_grade_{stars}"] + "神器级别"
    if new:
        anchor = '    { "key": "home.artifacts.skill_heading"'
        if body.count(anchor) != 1:
            raise ValueError("Missing or duplicate artifact skill heading")
        extra = "".join('    { "key": "' + k + '", "text": ' + json.dumps(v, ensure_ascii=False) + ' },\n'
                        for k, v in new.items())
        write(locale, body.replace(anchor, extra + anchor).encode(), check)


# root (Path) 为只读原包，source (Path|None) 为简中字典，check (bool) 仅校验。返回 int，实际处理的三类图片总数。
def import_artifacts(root, source, check):
    with (REPO / "Config/Tables/artifact_templates.csv").open(encoding="utf-8-sig", newline="") as stream:
        rows = list(csv.DictReader(stream))
    if not rows or len({row["id"] for row in rows}) != len(rows) or any(
            not re.fullmatch(r"ef[a-z0-9]{3}", row["id"]) or not re.fullmatch(r"art[a-z0-9_]+", row["icon"])
            for row in rows):
        raise ValueError("Invalid artifact id, icon or duplicate entry.")
    register_art(rows, check)
    artifact_labels(rows, source, check)
    portraits = [import_sprite(root, "item_arti/" + pattern.format(row["icon"]),
                               ART_DIR / logical / (row["id"] + ext), check)
                 for logical, _, ext, pattern in ART_KINDS for row in rows]
    metadata(ART_DIR / "Combat", check, "folderAsset: yes\nDefaultImporter:\n  externalObjects: {}\n")
    manifest(ART_DIR / "source-manifest.json", root, LAYOUTS[-2:], portraits, check)
    return len(portraits)


# 根据命令行选项导入或核验召唤素材。无函数参数，返回 None，校验不通过时抛出异常。
def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--source", type=Path)
    parser.add_argument("--check", action="store_true")
    parser.add_argument("--moon-recording", type=Path, help="Original Simplified Chinese capture for rebuilding the moonlight lettering")
    parser.add_argument("--text-zhs", type=Path, help="Original Simplified Chinese text dictionary for new artifact stories")
    scope = parser.add_mutually_exclusive_group()
    scope.add_argument("--pair-only", action="store_true", help="Process group selection sprites only")
    scope.add_argument("--artifacts-only", action="store_true", help="Only process the registered artifact templates")
    opts = parser.parse_args()
    root = SOURCE_ORIGINS.resolve(SOURCE_ID, opts.source)
    if opts.artifacts_only:
        count = import_artifacts(root, opts.text_zhs, opts.check)
        print(f"{'Verified' if opts.check else 'Imported'} {count} artifact images.")
        return
    # 只处理组合选择所需的独立小图。与通用召唤的整批导入隔离，保留原始字节和布局来源。
    panels = SUMMON / "Res/Textures/Panels"
    pair_art = [import_sprite(root, f"img/{source}.png", panels / f"{name}.png", opts.check)
                for name, source in (("ChoiceBackdrop", "base_choose_gacha"),
                                     ("PairSlot", "cm_item_slot_hero_arti"),
                                     ("LimitedBadge", "shop_icon_limited"),
                                     ("ContentTag", "hero_tag_contents"),
                                     ("ExpeditionTag", "icon_menu_expedition"))]
    manifest(panels / "PairSources.json", root,
             ("choose_gacha", "choose_gacha_card", "choose_gacha_info_hero", "hero_tag_icon",
              "gacha_renew_bar_banner", "gacha_renew_pickup_group"), pair_art, opts.check)
    if opts.pair_only:
        print(f"{'Verified' if opts.check else 'Imported'} {len(pair_art)} group selection images.")
        return
    portrait_count = import_artifacts(root, opts.text_zhs, opts.check)
    artwork = [import_native_sprite(root, name, opts.check) for name in NATIVE_UI]
    artwork.append(import_sprite(root, "img/renew_popup_bg_2_alpha.png",
                                 SUMMON / "Res/Textures/renew_popup_bg_2_linear.png", opts.check, linear_rules=True))
    for name in ("_btn_small_black", "_btn_small_black_p", "_btn_circle_black_76", "_btn_circle_black_76_p"):
        artwork.append(import_sprite(root, f"img/{name}.png",
                                     SUMMON / "Res/Textures" / (name + "_linear.png"), opts.check, linear_price=True))
    for name in ("gacha_wish_bg_2", "gacha_wish_bg_3", "banner_gacha_wish", "gacha_c1024_01_bg", "gacha_c1024_01_banner"):
        artwork.append(import_sprite(root, f"banner/{name}.png", SUMMON / "Res/Textures" / (name + ".png"), opts.check))
    for source, name in (("gacha_c1019_01_bg", "GachaC101901Bg"), ("gacha_c1019_01_banner", "GachaC101901Banner")):
        artwork.append(import_sprite(root, f"banner/{source}.png", SUMMON / "Res/Textures" / (name + ".png"), opts.check))
    for name in ("renew_popup_bg_alpha", "_btn_blue", "_btn_gold", "_box_w5", "gacha_title_flag", "gacha_wish_btn", "gacha_wish_btn_p", "gacha_wish_mask", "gacha_wish_bar"):
        artwork.append(import_sprite(root, f"img/{name}.png", SUMMON / "Res/Textures" / (name + ".png"), opts.check))
    for name in ("arti_frame_deco_1", "arti_frame_small"):
        artwork.append(import_sprite(root, f"item_arti/{name}.png",
                                     SUMMON / "Res/Textures" / (name + ".png"), opts.check))
    for name in ("token_ticket_rare", "token_rarecoin", "token_hero2", "token_ticket_moon", "token_ticket_special", "token_crystal"):
        artwork.append(import_sprite(root, f"item/{name}.png", SUMMON / "Res/Textures" / (name + ".png"), opts.check))
    artwork.extend(moon_art(root, opts.check))
    # 原始美术字只有韩日资源。简中按同一布局从指定录屏恢复月光与誓约的透明字图。
    # 未传录屏时核对归档字图哈希，不能用新语言或其他录像无声覆盖现有素材。
    capture = None
    if opts.moon_recording:
        capture = json.loads(subprocess.check_output(
            ["node", str(REPO / "Tools/Summon/MoonLetters.mjs"), str(opts.moon_recording.resolve(strict=True))],
            timeout=45))
    for name, width, height, expected in (
        ("CovenantIdle", 222, 80, "8e563cec48668d1d5856a47c0642c6c22bade466ef5502f7b6d93fbb8682bc1a"),
        ("CovenantMark", 244, 88, "dfc4a819bef0d7416bb7be8a076318747ffc54772bd08319a92fe4f7903c671a"),
        ("LunarTitle", 724, 220, "80083ad0ea8ae12f2bd8d9d37160df04ae1dd2c934836487d5b1f100cd018678"),
        ("LunarInfo", 1000, 160, "0cba99ffea1ffc03c17cfb2437983ad7840ee352392d63569b45869e370c760d"),
    ):
        dest = SUMMON / "Res/Textures" / (name + ".png")
        contents = base64.b64decode(capture[name]) if capture else dest.read_bytes()
        if digest(contents) != expected:
            raise ValueError(f"Unverified localized lettering: {name}")
        write(dest, contents, opts.check)
        importer = texture_importer(dest, sprite=True)
        importer = re.sub(r"(?m)^(\s+textureCompression:) \d+$", r"\1 0", importer)
        importer = re.sub(r"(?m)^  userData:.*$", "  userData: AstralOath.ImportOverride", importer)
        metadata(dest, opts.check, importer)
        source = {"CovenantMark": "CovenantZhHans@216.85", "CovenantIdle": "CovenantZhHans@219.738"}.get(
            name, "MoonlightZhHans@217.04-220.14")
        artwork.append({"asset": dest.relative_to(REPO).as_posix(), "source": source,
                        "sourceSha256": "9abb843f3bbaab81a545c913713f09b752adcc72850dd054ae62fbcc13c923d6",
                        "outputSha256": expected, "width": width, "height": height})
    manifest(SUMMON / "Res/Textures/source-manifest.json", root, LAYOUTS[:-2], artwork, opts.check)
    print(f"{'Verified' if opts.check else 'Imported'} {len(artwork)} native UI images and {portrait_count} artifact cards.")

if __name__ == "__main__":
    main()
