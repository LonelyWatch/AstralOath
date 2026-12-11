"""Import the pinned, read-only Epic Seven UI art needed by Home and Arena."""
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
import re
import sys
import uuid
from pathlib import Path

import numpy as np
from PIL import Image, ImageChops, ImageDraw

REPO = Path(__file__).resolve().parents[2]
MODULES = REPO / "Assets/Game/Modules"
sys.path.insert(0, str(REPO / "Tools"))
from SourceOrigins import SourceOrigins
SOURCE_ORIGINS = SourceOrigins(project=REPO)
SOURCE_ID = "SevenEpicRaw"
# Legacy callers join this physical relative directory to their explicit dump root.
SOURCE_FOLDER = SOURCE_ORIGINS.origins[SOURCE_ID]
sys.path.insert(0, str(__name_paths.read_path(str(REPO / "Tools/CharacterAssets"))))
from Convert import decode_scsp, decode_sct
from UnityMeta import native_texture_meta

ARENA_IMAGES = """
_bg_black_gold_c _bg_black_gold_s _box_black_gold _box_blue2 _box_w4 _box_r_w4 _box_r_op80
_tap_select _tap_select_p _btn_small_white _btn_small_white_p _btn_white_flat _btn_white_flat_p _select _select2 _sorting2
_battle_pvp_icon_vs _bar_1 _bar_2 _bar_4 _bar_5 _bar_9 _bar_23 z_tile_bar _dim _grow_s _grow _white
battle_pvp_icon_win battle_pvp_icon_draw battle_pvp_icon_lose
cm_btn_sorting_up cm_btn_sorting_down cm_btn_sorting_up_p cm_btn_sorting_down_p cm_hud_top_btn_esc cm_hud_top_btn_back cm_hud_top_btn_help
cm_icon_etcarrow2 cm_icon_etcinfor cm_icon_etclock cm_icon_etcrepeat cm_icon_etczoomer cm_icon_etcclose cm_icon_etcback
icon_menu_all icon_menu_battle icon_menu_battle_add icon_menu_member icon_menu_global icon_menu_arena
icon_menu_talk icon_menu_emoji icon_menu_onlychat icon_menu_noti_setting icon_menu_opacity icon_menu_banned
icon_menu_bgmusic icon_menu_bgpack icon_menu_invite icon_menu_pick icon_menu_roundcard icon_menu_safeguard
icon_quick_setting icon_rta_openingrule vignetting vignetting4 pvp_rta_ss21_d game_hud_target_c2 renew_popup_bg_alpha
pvplive_mod_01 pvplive_mod_02 pvplive_mod_03 pvplive_mod_04 pvplive_mod_05
""".split()
HOME_IMAGES = """
renew_cm_hud_coreloop renew_cm_hud_epicpass renew_cm_hud_evnet renew_gauge_profile_bar renew_gauge_profile_bg
renew_icon_quick_sanctuary renew_icon_quick_secretshop main_hud_btn_bunny main_hud_btn_rhianna
main_hud_btn_arena main_hud_btn_arena_p cm_hud_top_btn_mail cm_hud_top_btn_bag cm_hud_top_btn_alarm
cm_hud_top_btn_chatting cm_hud_top_btn_quick cm_hud_top_titlebg_renew hero_rank
""".split()
BORDERS = {
    "vignetting": (16, 29, 50, 29),  # unit_max_level_upgrad/bg_Panel, 160 × 90 source.
    "filter_main_bg": (55, 50, 55, 50), "filter_img_deco": (10, 5, 19, 5),
    "_box_black_gold": (32, 32, 32, 32), "_box_blue2": (10, 10, 10, 10),
    "_box_w4": (13, 13, 13, 13), "_box_r_w4": (16, 16, 16, 16),
    "_box_r_op80": (16, 16, 16, 16), "_tap_select": (24, 20, 24, 20),
    "_tap_select_p": (24, 20, 24, 20), "_btn_small_white": (13, 13, 13, 13),
    "_btn_small_white_p": (13, 13, 13, 13), "_select": (25, 25, 25, 25),
    "_btn_white_flat": (25, 25, 25, 25), "_btn_white_flat_p": (25, 25, 25, 25),
    "_bar_1": (40, 0, 40, 0), "_bar_2": (40, 0, 40, 0), "_bar_5": (40, 0, 40, 0),
    "emoji_picker_frame": (14, 14, 14, 14), "room_protection_frame": (14, 14, 14, 14), "arena_create_dialog_bg": (54, 54, 54, 54),
    "directory_create": (14, 16, 14, 12), "directory_create_pressed": (14, 16, 14, 12),
    "directory_refresh": (14, 16, 14, 12), "directory_refresh_pressed": (14, 16, 14, 12),
    "directory_rule": (32, 4, 32, 4), "directory_tab": (41, 0, 10, 0),
    "_btn_red": (14, 12, 14, 13), "_btn_red_p": (14, 12, 14, 13),
    "renew_popup_bg": (46, 55, 46, 55), "renew_popup_bg_2_alpha": (30, 38, 30, 38),
    "_bar_4": (32, 0, 32, 0), "_bar_23": (30, 0, 30, 0), "renew_popup_bg_alpha": (34, 38, 34, 38),
}


def digest(data):
    return hashlib.sha256(data).hexdigest()


def guid(path):
    return uuid.uuid5(uuid.NAMESPACE_URL, "astraloath:" + path.relative_to(REPO).as_posix()).hex


def read_source(root, relative):
    path = (root / relative).resolve(strict=True)
    if not path.is_relative_to(root):
        raise ValueError(f"Source escaped its root: {relative}")
    return __name_paths.read_path(path).read_bytes()


def png_bytes(image):
    stream = io.BytesIO()
    image.save(__name_paths.write_path(stream), format="PNG")
    return stream.getvalue()


def write(path, data, check):
    if check:
        if not __name_paths.read_path(path).is_file() or __name_paths.read_path(path).read_bytes() != data:
            raise ValueError(f"Missing or different import: {path.relative_to(REPO)}")
        return
    __name_paths.write_path(path).parent.mkdir(parents=True, exist_ok=True)
    if not __name_paths.read_path(path).is_file() or __name_paths.read_path(path).read_bytes() != data:
        __name_paths.write_path(path).write_bytes(data)


def metadata(path, check, importer):
    meta = path.with_name(path.name + ".meta")
    old = __name_paths.read_path(meta).read_text(encoding="utf-8-sig") if __name_paths.read_path(meta).is_file() else ""
    match = re.search(r"(?m)^guid: ([0-9a-f]{32})$", old)
    if old and not match:
        raise ValueError(f"Unity GUID missing: {meta}")
    identifier = match[1] if match else guid(path)
    if check:
        if not match or importer.split(":", 1)[0] not in old:
            raise ValueError(f"Unity importer missing: {meta}")
        border = re.search(r"(?m)^  spriteBorder: .*", importer)
        if border and border[0] not in old:
            raise ValueError(f"Unity sprite border differs: {meta}")
        if (path.stem in UNCOMPRESSED_UI or "Draft" in path.relative_to(MODULES).parts) and any(value != "0" for value in re.findall(r"(?m)^\s+textureCompression: (\d+)$", old)):
            raise ValueError(f"Unity compression would alter interface artwork: {meta}")
    elif not old:
        write(meta, f"fileFormatVersion: 2\nguid: {identifier}\n{importer}".encode(), False)


UNCOMPRESSED_UI = {"emoji_picker_frame", "room_protection_frame", "z_tile_bar", "c1001_avatar_room", "arena_avatar_frame", "arena_create_dialog_bg", "directory_tab", "directory_rule", "directory_refresh", "directory_refresh_pressed", "directory_create", "directory_create_pressed", "_grow_s", "_grow"}
SHARED_HUD = {"_grow.png": "Grow.png", "cm_hud_top_btn_esc.png": "CmHudTopBtnEsc.png",
              "game_hud_target_c2.png": "GameHudTargetC2.png",
              "cm_hud_top_btn_back.png": "CmHudTopBtnBack.png"}
SHARED_FORMATION = {"game_hud_bar_hp.png": "GameHudBarHp.png", "game_hud_bar_split.png": "GameHudBarSplit.png",
                    "game_hud_bar_norm.png": "GameHudBarNorm.png"}


def texture_importer(path, sprite):
    if sprite:
        template = MODULES / "BattleScene/Res/Textures/Hud/Skills/sk_c1001_1.png.meta"
    else:
        template = MODULES / "CharacterPresentation/Res/Characters/c1031/Textures/portrait/c1031.png.meta"
    text = __name_paths.read_path(template).read_text(encoding="utf-8-sig")
    result = native_texture_meta(text.split("\n", 2)[2])
    if (path.stem in UNCOMPRESSED_UI or "Draft" in path.relative_to(MODULES).parts):
        result = re.sub(r"(?m)^(\s+textureCompression:) \d+$", r"\1 0", result)
    if (path.stem in UNCOMPRESSED_UI or "Draft" in path.relative_to(MODULES).parts):
        result = re.sub(r"(?m)^  userData:.*$", "  userData: AstralOath.ImportOverride", result)
    border = BORDERS.get(path.stem)
    if path.parent.name == "Filters" and path.stem in {"_btn_small_black", "_btn_small_black_p"}:
        border = (13, 13, 13, 13)
    if border:
        x, y, z, w = border
        result = re.sub(r"(?m)^  spriteBorder: .*", f"  spriteBorder: {{x: {x}, y: {y}, z: {z}, w: {w}}}", result)
    return result


def source_pngs(module, sources, root, check):
    entries = []
    for source in sources:
        data = read_source(root, source)
        name = Path(source).name
        shared = SHARED_HUD.get(name) if module == "Arena" else None
        path = MODULES / module / "Res/Textures" / name
        with Image.open(__name_paths.read_path(io.BytesIO(data))) as image:
            if image.format != "PNG" or not image.convert("RGBA").getchannel("A").getbbox():
                raise ValueError(f"Invalid source sprite: {source}")
            width, height = image.size
        if name in SHARED_FORMATION:
            path = existing_shared_formation(SHARED_FORMATION[name], data)
        elif shared:
            path = existing_shared_hud(shared, data)
        else:
            write(path, data, check)
            metadata(path, check, texture_importer(path, sprite=True))
        entries.append({"asset": __name_paths.read_path(path).relative_to(REPO).as_posix(), "source": source,
                        "sourceSha256": digest(data), "outputSha256": digest(data),
                        "width": width, "height": height})
    return entries


def existing_shared_hud(name, data):
    path = MODULES.parent / "Common/Res/Textures/Hud" / name
    if __name_paths.read_path(path).read_bytes() != data:
        raise ValueError(f"Shared HUD sprite differs from the original: {path}")
    importer = __name_paths.read_path(path.with_suffix(".png.meta")).read_text(encoding="utf-8-sig")
    if not (re.search(r"(?m)^guid: [0-9a-f]{32}$", importer) and
            re.search(r"(?m)^  textureType: 8$", importer) and re.search(r"(?m)^  spriteMode: 1$", importer)):
        raise ValueError(f"Shared HUD sprite importer is missing or invalid: {path}")
    return path


def existing_shared_formation(name, data):
    path = MODULES.parent / "Common/Res/Textures/Formation/Controls" / name
    if __name_paths.read_path(path).read_bytes() != data:
        raise ValueError(f"Shared formation sprite differs from the original: {path}")
    importer = __name_paths.read_path(path.with_suffix(".png.meta")).read_text(encoding="utf-8-sig")
    if not (re.search(r"(?m)^guid: [0-9a-f]{31,32}$", importer) and re.search(r"(?m)^  textureType: 8$", importer)):
        raise ValueError(f"Shared formation sprite importer is missing or invalid: {path}")
    return path


def write_converted(module, relative, data, sources, check, conversion):
    path = MODULES / module / "Res" / relative
    write(path, data, check)
    importer = texture_importer(path, sprite=not conversion.get("premultipliedAlpha")) if path.suffix == ".png" else (
        "TextScriptImporter:\n  externalObjects: {}\n  userData:\n  assetBundleName:\n  assetBundleVariant:\n")
    metadata(path, check, importer)
    return {"asset": __name_paths.read_path(path).relative_to(REPO).as_posix(), "sources": sources,
            "outputSha256": digest(data), "conversion": conversion}


def home_portrait(root, check):
    model = "portrait/c5009"
    scsp, atlas, sct = (read_source(root, model + suffix) for suffix in (".scsp", ".atlas", ".sct"))
    document, report = decode_scsp(scsp)
    if "idle" not in document["animations"] or not any(skin["name"] == "normal" for skin in document["skins"]):
        raise ValueError("The selected Home animation or skin is missing.")
    image, texture = decode_sct(sct)
    if image.size != (1636, 1032) or "c5009.sct" not in atlas.decode("utf-8-sig"):
        raise ValueError("Home portrait atlas does not match its authored page.")
    converted = []
    inputs = (
        ("Animations/c5009.spine.json", (json.dumps(document, ensure_ascii=False, separators=(",", ":")) + "\n").encode(),
         model + ".scsp", scsp, {"spineVersion": report["spineVersion"], "converterVersion": report["converterVersion"],
                                  "animations": report["animations"], "skin": "normal", "scale": 0.01}),
        ("Atlas/c5009.atlas.txt", atlas, model + ".atlas", atlas, {"texturePage": "c5009.sct"}),
        ("Textures/c5009.png", png_bytes(image), model + ".sct", sct,
         {"premultipliedAlpha": True, "width": image.width, "height": image.height}),
    )
    for relative, data, source, original, conversion in inputs:
        converted.append(write_converted("Home", relative, data,
                                         [{"source": source, "sha256": digest(original)}], check, conversion))
    return converted



def courtyard(root, check):
    source = "bg/tireil_4_garden"
    atlas = read_source(root, source + ".atlas")
    texture = read_source(root, source + ".sct")
    image, _ = decode_sct(texture)
    geometry = re.compile(
        r"(?m)^([^:\r\n ]+)\r?\n +rotate: (true|false)\r?\n +xy: (\d+), (\d+)\r?\n +size: (\d+), (\d+)"
    )
    regions = {row[0]: row[1:] for row in geometry.findall(atlas.decode("utf-8-sig"))}

    def region(name):
        rotate, x, y, width, height = regions[name]
        x, y, width, height = map(int, (x, y, width, height))
        w, h = (height, width) if rotate == "true" else (width, height)
        piece = image.crop((x, y, x + w, y + h))
        if rotate == "true":
            piece = piece.transpose(Image.Transpose.ROTATE_270)
        # SCT pages store premultiplied color. The derived UI sprite uses straight alpha.
        pixels = np.asarray(piece, dtype=np.uint8).copy()
        alpha = pixels[:, :, 3:4].astype(np.uint32)
        rgb = pixels[:, :, :3].astype(np.uint32)
        pixels[:, :, :3] = np.minimum(255, (rgb * 255 + alpha // 2) // np.maximum(1, alpha))
        pixels[alpha[:, :, 0] == 0, :3] = 0
        return Image.fromarray(pixels, "RGBA")

    # Still scene assembled from exact source atlas regions. Positions and scales are
    # screen-matched to the room reference, so the original world atlas remains intact.
    layers = (
        ("garden_11", (0, 0), (1580, 435), 0),
        ("garden_10", (0, 115), (1580, 128), 0),
        ("garden_8", (-28, 192), (1636, 247), 0),
        ("garden_9", (800, 42), (801, 365), 0),
        ("garden_0", (0, 311), (1580, 409), 0),
        ("garden_4", (-118, 252), (1003, 200), 34),
        ("garden_4", (743, 246), (913, 200), 34),
        ("forest2_2", (-165, -12), (540, 456), 0),
        ("forest2_3", (386, -111), (755, 557), 0),
        ("garden_1", (-40, -32), (720, 175), 0),
        ("forest2_18_3", (-23, 573), (419, 198), 0),
        ("forest2_17_1", (38, 594), (292, 122), 0),
        ("forest2_16_2", (630, 578), (186, 145), 0),
        ("forest2_15_1", (757, 640), (202, 108), 0),
    )
    result = Image.new("RGBA", (1580, 720), (9, 15, 13, 255))
    for name, position, size, bottom_feather in layers:
        layer = region(name).resize(size, Image.Resampling.LANCZOS)
        if bottom_feather:
            alpha = np.array(layer.getchannel("A"), dtype=np.float32)
            alpha[-bottom_feather:, :] *= np.linspace(1.0, 0.0, bottom_feather)[:, None]
            layer.putalpha(Image.fromarray(alpha.astype(np.uint8)))
        result.alpha_composite(layer, position)
    sources = [{"source": source + ext, "sha256": digest(raw)}
               for ext, raw in ((".atlas", atlas), (".sct", texture))]
    return write_converted("Arena", "Textures/room_courtyard.png", png_bytes(result), sources, check,
                           {"method": "spine-atlas-static-layer-composition", "width": 1580, "height": 720,
                            "layers": [{"region": name, "topLeft": xy, "size": size, "bottomFeatherPixels": feather}
                                       for name, xy, size, feather in layers]})



def arena_room_art(root, check):
    portrait_source = "face/c1001_su.png"
    portrait_data = read_source(root, portrait_source)
    portrait_crop = (72, 17, 212, 157)
    portrait = Image.open(__name_paths.read_path(io.BytesIO(portrait_data))).convert("RGBA").crop(portrait_crop)
    portrait = portrait.transpose(Image.Transpose.FLIP_LEFT_RIGHT)
    edge = Image.new("L", (portrait.width * 4, portrait.height * 4))
    ImageDraw.Draw(edge).ellipse((0, 0, edge.width - 1, edge.height - 1), fill=255)
    edge = edge.resize(portrait.size, Image.Resampling.LANCZOS)
    portrait.putalpha(ImageChops.multiply(portrait.getchannel("A"), edge))

    border_source = "img/_box_black_gold.png"
    border_data = read_source(root, border_source)
    border_crop = (31, 31, 85, 85)
    protection_source = "img/_box_black_white.png"
    protection_data = read_source(root, protection_source)
    protection = Image.open(__name_paths.read_path(io.BytesIO(protection_data))).convert("RGBA").crop(border_crop)
    border = Image.open(__name_paths.read_path(io.BytesIO(border_data))).convert("RGBA").crop(border_crop)

    frame_source = "item/border/icon_border_pvp_season20_rank_3.png"
    frame_data = read_source(root, frame_source)
    variants = (
        ("c1001_avatar_room.png", png_bytes(portrait), portrait_source, portrait_data,
         {"method": "original-asset-crop", "cropLtrb": portrait_crop, "mirrorX": True, "mask": "circle", "resizesSource": False}),
        ("emoji_picker_frame.png", png_bytes(border), border_source, border_data,
         {"method": "original-asset-crop", "cropLtrb": border_crop, "scale9InsetsLtrb": [14, 14, 14, 14],
          "sourceLayout": "wnd/chat_emoji_tip.csb"}),
        ("arena_avatar_frame.png", frame_data, frame_source, frame_data, {"method": "original-asset", "compression": "none"}),
        ("room_protection_frame.png", png_bytes(protection), protection_source, protection_data,
         {"method": "original-asset-crop", "cropLtrb": border_crop, "scale9InsetsLtrb": [14, 14, 14, 14],
          "sourceLayout": "wnd/pvplive_safe_guard_setting.csb"}),
    )
    return [write_converted("Arena", "Textures/" + name, data, [{"source": source, "sha256": digest(raw)}], check, conversion)
            for name, data, source, raw, conversion in variants]


def arena_create_dialog_art(root, check):
    source = "img/renew_popup_bg_alpha.png"
    raw = read_source(root, source)
    source_image = Image.open(__name_paths.read_path(io.BytesIO(raw))).convert("RGBA")
    alpha = np.array(source_image.getchannel("A"))
    extra_alpha = np.rint(np.interp(np.arange(source_image.height), [0, 231, 434], [15, 15, 0])).astype(np.uint8)
    # The glass fill is 230 in the source; keep the original frame and edge alpha.
    alpha += (alpha == 230) * extra_alpha[:, None]
    source_image.putalpha(Image.fromarray(alpha))
    return write_converted("Arena", "Textures/arena_create_dialog_bg.png", png_bytes(source_image),
                           [{"source": source, "sha256": digest(raw)}], check,
                           {"method": "source-glass-opacity-adjustment", "sourceLayout": "wnd/pvplive_lounge_creat.csb",
                            "sourceGlassAlpha": 230, "upperGlassAlpha": 245, "lowerGlassAlpha": 230,
                            "scale9InsetsLtrb": [54, 54, 54, 54]})


def arena_directory_art(root, check):
    specs = (
        ("directory_create", "_btn_gold", [14, 12, 124, 33]),
        ("directory_create_pressed", "_btn_gold_p", [14, 12, 124, 33]),
        ("directory_refresh", "_btn_small_black", [14, 12, 8, 6]),
        ("directory_refresh_pressed", "_btn_small_black_p", [14, 12, 8, 6]),
        ("directory_rule", "_bar_2", [32, 4, 34, 2]),
        ("directory_tab", "_select2", [41, 0, 9, 112]),
    )
    entries = []
    for output, source_name, cap in specs:
        source = f"img/{source_name}.png"
        data = read_source(root, source)
        entries.append(write_converted("Arena", f"Textures/{output}.png", data,
                       [{"source": source, "sha256": digest(data)}], check,
                       {"method": "native-scale-nine", "sourceLayout": "wnd/pvplive_base.csb", "capRectXywh": cap}))
    return entries


def arena_draft_art(root, check):
    images = """
        base_pvplive_vs base_pvplive_eff cm_diagonal_red cm_icon_st_banned vignetting2
        _cm_banned_res _cm_safeguard _cm_safeguard_glow _btn_red _btn_red_p _tap_select_blue2
        pvplive_slot3_safeguard pvplive_hero_slot pvplive_win_off pvplive_win_on
        pvplive_progress_bar_blue pvplive_progress_bar_red pvplive_progress_bg
        pvplive_progress_bar_blue2 pvplive_progress_bar_red2 pvplive_progress_bg2
        hero_config_bg hero_config_panelback hero_config_panelleader hero_config_btn_change hero_config_btn_add
        cm_hero_cirbg2 renew_popup_bg renew_popup_bg_2_alpha pvp_rta_ss6_d
        hero_bg_normal hero_bg_selected hero_bg_mask hero_bg_slot hero_bg_slot_select
    """.split()
    images += [f"pvplive_slot{number}{state}" for number in range(1, 6)
               for state in ("", "_blue", "_red", "_select")]
    for folder in (MODULES / "Arena/Res/Textures/Draft", MODULES / "Arena/Res/Textures/Draft/Heroes"):
        if not check:
            __name_paths.write_path(folder).mkdir(parents=True, exist_ok=True)
        metadata(folder, check, "folderAsset: yes\nDefaultImporter:\n  externalObjects: {}\n")
    entries = [draft_png(root, check, f"img/{name}.png", f"{name}.png") for name in images]
    catalog = MODULES / "BattleScene/Configs/battle-catalog.json"
    heroes = json.loads(__name_paths.read_path(catalog).read_text(encoding="utf-8-sig"))["heroes"]
    for hero in heroes:
        hero_id = hero["id"]
        if not re.fullmatch(r"c\d{4}", hero_id):
            raise ValueError(f"Invalid draft roster hero ID: {hero_id}")
        entries.append(draft_png(root, check, f"face/{hero_id}_l.png", f"Heroes/{hero_id}_l.png"))
        illustration = f"face/{hero_id}_fu.png"
        if (__name_paths.read_path(root / illustration)).is_file():
            entries.append(draft_png(root, check, illustration, f"Heroes/{hero_id}_fu.png"))
    entries += draft_digits(root, check)
    entries += draft_slot_glows(root, check)
    entries += draft_preban_effect(root, check)
    return entries


def draft_digits(root, check):
    descriptor, page = ("font/score.fnt", "font/score_0.png")
    data = read_source(root, descriptor)
    glyphs = [int(value) for value in re.findall(r"^char id=(\d+)\s", data.decode("utf-8-sig"), re.M)]
    if sorted(code for code in glyphs if 48 <= code <= 57) != list(range(48, 58)):
        raise ValueError("Native draft timer is missing digit glyphs")
    return [write_converted("Arena", "Textures/Draft/score.fnt.txt", data.replace(b"\r\n", b"\n"),
                            [{"source": descriptor, "sha256": digest(data)}], check,
                            {"method": "original-bitmap-font-layout", "layout": "wnd/pvplive_ready_pre_ben.csb"}),
            draft_png(root, check, page, "score_atlas.png")]


def draft_slot_glows(root, check):
    entries = []
    for index in range(1, 6):
        base = f"effect/ui_livepvp_slot_eff_{index:02}"
        scsp, atlas, sct = (base + suffix for suffix in (".scsp", ".atlas", ".sct"))
        skeleton_data, atlas_data, texture_data = (read_source(root, asset) for asset in (scsp, atlas, sct))
        document, _ = decode_scsp(skeleton_data)
        image, _ = decode_sct(texture_data)
        region = re.search(rf"(?m)^slot{index}_3\r?\n +rotate: false\r?\n +xy: (\d+), (\d+)\r?\n +size: (\d+), (\d+)",
                           atlas_data.decode("utf-8-sig"))
        x, y, w, h = map(int, region.groups())
        mask = np.asarray(image.crop((x, y, x + w, y + h)), dtype=np.float32) / 255
        for side in ("blue", "red"):
            clip = side + "_idle"
            colors = [document["animations"][clip]["slots"][slot]["color"][0]["color"] for slot in ("slot_line", "slot_line2")]
            multiplier = np.sum([np.frombuffer(bytes.fromhex(color), dtype=np.uint8)[:3] for color in colors], axis=0) / 255
            opacity = mask[:, :, 3:4]
            merged = np.clip(np.divide(mask[:, :, :3] * multiplier, opacity,
                                      out=np.zeros_like(mask[:, :, :3]), where=opacity > 0), 0, 1)
            combined = np.concatenate((merged, opacity), axis=2)
            result = Image.fromarray(np.rint(combined * 255).astype(np.uint8), "RGBA")
            # At t=0, native red_idle mirrors the pivot while native blue_idle does not.
            if document["animations"][clip]["bones"]["pivot"]["scale"][0]["x"] < 0:
                result = result.transpose(Image.Transpose.FLIP_LEFT_RIGHT)
            cue = f"effect/ui_livepvp_slot_{side}{index}_idle.cfx"
            sources = [{"source": path, "sha256": digest(raw)} for path, raw in
                       ((scsp, skeleton_data), (atlas, atlas_data), (sct, texture_data), (cue, read_source(root, cue)))]
            entries.append(write_converted("Arena", f"Textures/Draft/pvplive_slot{index}_glow_{side}.png",
                           png_bytes(result), sources, check,
                           {"method": "native-additive-outline-preview", "clip": clip, "time": 0,
                            "atlasRegion": f"slot{index}_3", "colors": colors, "nativePivotMirrorBaked": True}))
    return entries


def draft_preban_effect(root, check):
    base = "effect/preben_effect_spine"
    scsp, atlas, sct = (base + suffix for suffix in (".scsp", ".atlas", ".sct"))
    source_paths = (scsp, atlas, sct, "effect/ui_pre_banned.cfx")
    source_data = [read_source(root, path) for path in source_paths]
    sources = [{"source": path, "sha256": digest(data)} for path, data in zip(source_paths, source_data)]
    document, _ = decode_scsp(source_data[0])
    image, _ = decode_sct(source_data[2])
    layout = source_data[1].decode("utf-8-sig")
    entries = []
    for name in ("banned_icon", "icon_glow", "flash"):
        region = re.search(rf"(?m)^{name}\r?\n +rotate: false\r?\n +xy: (\d+), (\d+)\r?\n +size: (\d+), (\d+)", layout)
        if region is None:
            raise ValueError(f"Missing preban Spine atlas region {name}")
        x, y, width, height = map(int, region.groups())
        premultiplied = np.asarray(image.crop((x, y, x + width, y + height)), dtype=np.float32)
        alpha = premultiplied[:, :, 3:4]
        rgb = np.divide(premultiplied[:, :, :3] * 255, alpha,
                        out=np.zeros_like(premultiplied[:, :, :3]), where=alpha > 0)
        sprite = Image.fromarray(np.rint(np.concatenate((np.clip(rgb, 0, 255), alpha), axis=2)).astype(np.uint8), "RGBA")
        entries.append(write_converted("Arena", f"Textures/Draft/preban_{name}.png", png_bytes(sprite), sources, check,
                       {"method": "native-spine-region-to-straight-alpha", "atlasRegion": name,
                        "crop": [x, y, width, height], "clips": [clip for clip in ("intro", "loop") if clip in document["animations"]]}))
    return entries


def draft_png(root, check, source, output):
    data = read_source(root, source)
    with Image.open(__name_paths.read_path(io.BytesIO(data))) as image:
        if image.format != "PNG" or not image.convert("RGBA").getchannel("A").getbbox():
            raise ValueError(f"Invalid source draft sprite: {source}")
        width, height = image.size
    return write_converted("Arena", f"Textures/Draft/{output}", data,
                           [{"source": source, "sha256": digest(data)}], check,
                           {"method": "original-asset", "compression": "none", "width": width, "height": height})

def manifest(module, entries, layouts, root, check):
    result = {"schemaVersion": 1, "release": "pack-15-r4262", "assets": entries,
              "sourceLayouts": [{"source": path, "sha256": digest(read_source(root, path))} for path in layouts]}
    path = MODULES / module / "Res/Textures/source-manifest.json"
    write(path, (json.dumps(result, ensure_ascii=False, indent=2) + "\n").encode(), check)
    metadata(path, check, "TextScriptImporter:\n  externalObjects: {}\n  userData:\n  assetBundleName:\n  assetBundleVariant:\n")


def draft_team_badges(root, check):
    folder = MODULES / "Arena/Res/Textures/Draft/TeamBadges"
    if not check:
        __name_paths.write_path(folder).mkdir(parents=True, exist_ok=True)
    metadata(folder, check, "folderAsset: yes\nDefaultImporter:\n  externalObjects: {}\n")
    names = ["hero_lv", "cm_icon_star", "cm_icon_star_j"]
    entries = [draft_png(root, check, f"img/{name}.png", f"TeamBadges/{name}.png") for name in names]
    layout = "wnd/pvplive_ready.csb"
    manifest_data = {"schemaVersion": 1, "assets": entries, "sourceLayout": layout,
                     "sourceLayoutSha256": digest(read_source(root, layout))}
    manifest_path = folder / "source-manifest.json"
    write(manifest_path, (json.dumps(manifest_data, ensure_ascii=False, indent=2) + "\n").encode(), check)
    metadata(manifest_path, check, "TextScriptImporter:\n  externalObjects: {}\n")
    return len(entries)

def draft_roster_filters(root, check):
    folder = MODULES / "Arena/Res/Textures/Draft/Filters"
    if not check:
        __name_paths.write_path(folder).mkdir(parents=True, exist_ok=True)
    metadata(folder, check, "folderAsset: yes\nDefaultImporter:\n  externalObjects: {}\n")
    names = ("filter_main_bg", "filter_img_deco", "filter_img_line", "icon_menu_reset", "easy_setting_checkbg",
             "_btn_small_black", "_btn_small_black_p", "cm_icon_profire", "cm_icon_proice", "cm_icon_prowind",
             "cm_icon_prolight", "cm_icon_prodark", "icon_menu_warrior", "icon_menu_roleknight", "icon_menu_roleassassin",
             "icon_menu_ranger", "icon_menu_rolemage", "icon_menu_rolremanauser")
    if not check:
        for name in ("filter_main_bg", "filter_img_deco"):
            meta = folder / f"{name}.png.meta"
            if not __name_paths.read_path(meta).is_file():
                continue
            current = __name_paths.read_path(meta).read_bytes()
            border = ", ".join(f"{axis}: {value}" for axis, value in zip("xyzw", BORDERS[name]))
            corrected, count = re.subn(rb"(?m)^  spriteBorder: [^\r\n]+", f"  spriteBorder: {{{border}}}".encode(), current)
            if count != 1:
                raise ValueError(f"Missing Unity sprite border: {meta}")
            write(meta, corrected, False)
    entries = [draft_png(root, check, f"img/{name}.png", f"Filters/{name}.png") for name in names]
    layouts = ("filter_sector3", "filter_sorting_item", "filter_list_group")
    manifest_data = {"schemaVersion": 1, "assets": entries, "sourceLayouts": [
        {"source": f"wnd/{name}.csb", "sha256": digest(read_source(root, f"wnd/{name}.csb"))} for name in layouts
    ]}
    manifest_path = folder / "source-manifest.json"
    write(manifest_path, (json.dumps(manifest_data, ensure_ascii=False, indent=2) + "\n").encode(), check)
    metadata(manifest_path, check, "TextScriptImporter:\n  externalObjects: {}\n")
    return len(entries)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--source", type=Path, default=None)
    parser.add_argument("--check", action="store_true")
    group = parser.add_mutually_exclusive_group()
    group.add_argument("--team-badges-only", action="store_true", help="Import only native team slot level and star art.")
    group.add_argument("--draft-filters-only", action="store_true", help="Import only native draft roster filter artwork.")
    args = parser.parse_args()
    root = SOURCE_ORIGINS.resolve(SOURCE_ID, args.source.absolute() if args.source is not None else None).resolve(strict=True)
    if REPO.resolve().is_relative_to(root):
        raise ValueError("The project must stay outside the source archive.")
    if args.draft_filters_only:
        count = draft_roster_filters(root, args.check)
        print(f"{'Verified' if args.check else 'Imported'} {count} Arena roster filter assets.")
        return
    badge_count = draft_team_badges(root, args.check)
    if args.team_badges_only:
        print(f"{'Verified' if args.check else 'Imported'} {badge_count} Arena team badge assets.")
        return
    draft_roster_filters(root, args.check)
    arena = source_pngs("Arena", [f"img/{name}.png" for name in ARENA_IMAGES] +
                        ["emblem/icon_pvp_sa_league_place.png"], root, args.check)
    arena.append(courtyard(root, args.check))
    arena += arena_room_art(root, args.check)
    arena.append(arena_create_dialog_art(root, args.check))
    arena += arena_directory_art(root, args.check)
    arena += arena_draft_art(root, args.check)
    home = source_pngs("Home", [f"img/{name}.png" for name in HOME_IMAGES] +
                       ["bgpack/lobby_bg3.png", "face/c5009_s.png", "item/border/icon_border_pvp_season20_rank_3.png"] +
                       [f"item/sticker/ma_sticker_emo{index}.png" for index in (1, 2, 3)], root, args.check)
    home += home_portrait(root, args.check)
    manifest("Arena", arena, [
        "wnd/pvplive_base.csb", "wnd/pvplive_mock_battle_item.csb", "wnd/pvplive_lounge_creat.csb",
        "wnd/pvplive_mod_card.csb", "wnd/pvplive_lounge_pw.csb", "wnd/pvplive_lounge.csb", "wnd/pvplive_spectator_bar.csb", "wnd/chat.csb",
        "wnd/chat_emoji_tip.csb", "wnd/chat_emoji_tip_item.csb",
        "wnd/pvplive_lounge_ban_setting.csb", "wnd/pvplive_safe_guard_setting.csb",
        "wnd/pvplive_ready.csb", "wnd/pvplive_ready_pre_ben.csb", "wnd/pvplive_ready_pre_ben_item.csb",
        "wnd/pvplive_ready_pre_ben_eff.csb", "wnd/pvplive_preban_hero.csb", "wnd/pvplive_preban_hero_item.csb",
        "wnd/pvplive_pick_sel.csb", "wnd/pvplive_ready_formation.csb",
        "wnd/unit_list.csb", "wnd/unit_bar.csb", "wnd/unit_bar_simple.csb",
    ], root, args.check)
    manifest("Home", home, ["wnd/lobby_ui_renew.csb", "wnd/lobby_ui_ver2.csb"], root, args.check)
    print(f"{'Verified' if args.check else 'Imported'} {len(arena)} Arena and {len(home)} Home assets.")


if __name__ == "__main__":
    main()
