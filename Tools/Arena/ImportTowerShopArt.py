"""Import the specific arena and shop sprites used by the 2026-11-28 reference."""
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
import argparse
import json

__names_sys.path.insert(0,str(Path(__file__).resolve().parents[1]))
from SourceOrigins import SourceOrigins
from ImportArenaArt import MODULES, BORDERS, UNCOMPRESSED_UI, metadata, read_source, texture_importer, write
from ImportDraftFeedback import collect, json_bytes, texture_metadata, FOLDER, TEXT_ASSET


ARENA = ["img/base_pvp", "img/pvp_slot_select", "img/_box_r_w2", "img/cm_icon_etcnpc_b", "img/icon_menu_pvplog",
         "item/token_pvpkey", "img/icon_menu_name_set", "img/hero_dedi_p_1", "img/hero_config_btn_detail",
         "img/hero_config_btn_add2", "img/hero_config_btn_remove", "img/_tap_select_blue3",
         "img/icon_menu_store", "img/battle_pvp_hud_bar_bg", "img/game_hud_bar_none",
         "img/_btn_white", "img/icon_filter_knight"] + [
             "img/game_hud_bar_" + element for element in ("fire","ice","wind","dark","light")] + [
             "emblem/icon_pvp_sa_league_" + rank for rank in
             ("bronze", "silver", "gold", "master", "challenger", "champion", "emperor", "legend")]
SHOP = ["img/renew_shop_bg", "img/renew_box_shop_short", "item/token_pvpgold", "img/_btn_small_white",
        "shop/shop_product_muragora_b", "shop/shop_product_stamina_b"] + [
            "shop/shop_product_" + key + "_b" for key in ("est2e", "est4e", "est2j", "est4j")] + [
            "shop/sp_selectbox_pvp_b_" + suffix for suffix in
            ("immune","counter","att","res","cri_dmg","max_hp","speed","penetrate","scar","acc","cri")]
SHOP += ["img/" + name for name in ("_tap_select_blue3", "icon_menu_seasonalpackage", "icon_menu_package",
         "icon_menu_heavenlystone", "icon_menu_normal", "icon_menu_skin", "icon_menu_event_shop",
         "icon_menu_info_2", "renew_shop_bg_clipping")]
SHOP += [f"img/shop_icon_sale{percent}_s" for percent in range(10, 80, 10)]

def import_season_directory(root, check):
    # Config/Shop/Arena.json stores the eleven offers in display order, not chronology.
    directory = MODULES / "Shop/Res/Textures/Arena"
    for index, season in enumerate((17, 18, 21, 22, 24, 25, 26, 27, 19, 20, 23)):
        for slot in ("weapon", "helm", "armor", "neck", "ring", "boot"):
            source = "helmet" if slot == "helm" and 24 <= season <= 26 else slot
            icon = f"item/icon_eq_{source}_arena{season:03}.png"
            path = directory / f"Season{index}{slot.title()}.png"
            UNCOMPRESSED_UI.add(path.stem)
            write(path, read_source(root, icon), check)
            metadata(path, check, texture_importer(path, True))

def import_formation_feedback(root, check):
    cues = tuple(f"effect/ui_hero_config_buff{action}_{layer}.cfx"
                 for action in ("pos", "set") for layer in ("back", "front"))
    output = MODULES / "Arena/Res/Animations/Formation"
    for directory in (output, output / "Particles"):
        metadata(directory, check, FOLDER)
    payloads = collect(root, cues)
    particle = "Particles/pati_01.png"
    shared = "../DraftFeedback/" + particle
    if (__name_paths.read_path(output.parent / "DraftFeedback" / particle)).read_bytes() != payloads.pop(particle):
        raise ValueError(f"Shared particle texture differs from the source: {shared}")
    manifest = json.loads(payloads["source.json"])
    origins = SourceOrigins(project=Path(__file__).resolve().parents[2])
    for entry in manifest["files"]:
        entry["source"] = origins.logical(entry["source"])
        if entry["asset"] == particle:
            entry["asset"] = shared
        entry["dependencies"] = [shared if ref == particle else ref for ref in entry["dependencies"]]
    payloads["source.json"] = json_bytes(manifest)
    for relative, content in payloads.items():
        target = output / relative
        write(target, content, check)
        if target.suffix == ".png":
            texture_metadata(target, check)
        else:
            metadata(target, check, TEXT_ASSET)

def main():
    args = argparse.ArgumentParser()
    args.add_argument("--source", type=Path, default=None)
    args.add_argument("--check", action="store_true")
    args.add_argument("--season-directory-only", action="store_true")
    options = args.parse_args()
    root = (options.source if options.source is not None else SourceOrigins(project=Path(__file__).resolve().parents[2]).resolve('SevenEpicRaw')).resolve(strict=True)
    import_season_directory(root, options.check)
    if options.season_directory_only:
        return
    import_formation_feedback(root, options.check)
    power_icon = MODULES.parent / "Common/Res/Textures/Hud/CmIconEtcbp.png"
    write(power_icon, read_source(root, "img/cm_icon_etcbp.png"), True)
    UNCOMPRESSED_UI.add(power_icon.stem)
    metadata(power_icon, True, texture_importer(power_icon, True))
    BORDERS.update({"_box_r_w2": (14, 14, 14, 14), "pvp_slot_select": (77, 8, 77, 8), "_btn_white": (10, 10, 10, 10)})
    roster=["hero_bg_normal","hero_bg_selected","hero_bg_mask","cm_icon_check_b","cm_icon_st_banned","cm_icon_star_j",
            "cm_icon_star"]
    for name in roster:
        path=MODULES.parent/"Common/Res/Textures/HeroRoster"/(name+".png")
        UNCOMPRESSED_UI.add(name)
        write(path,read_source(root,"img/"+name+".png"),options.check)
        metadata(path,options.check,texture_importer(path,True))
    for module, folder, images in [("Arena", "Tower", ARENA), ("Shop", "Arena", SHOP)]:
        for key in images:
            path = MODULES / module / "Res/Textures" / folder / (Path(key).name + ".png")
            UNCOMPRESSED_UI.add(path.stem)
            write(path, read_source(root, key + ".png"), options.check)
            metadata(path, options.check, texture_importer(path, True))

if __name__ == "__main__":
    main()
