"""Import only assets missing from the welcome calendar and verify shared sources.

Set ASTRAL_SOURCE_ROOT and pass --video pointing to the supplied 2026-12-10
21-55-49 recording. The embedded lettering in the base picture is localized
with a separate, static banner strip. Neither the calendar nor its rewards
are rendered from a recording. Unity importer metadata belongs to the UI author.
"""
import argparse
import json
from pathlib import Path
import subprocess
import sys

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "Tools"))
from SourceOrigins import SourceOrigins

HOME = Path("Assets/Game/Modules/Home/Res")
COMMON = Path("Assets/Game/Common/Res")
ROOKIE = HOME / "Textures/Rookie"
INVENTORY = HOME / "Textures/Inventory"
IMPORT = {
    "banner/calendar_newbie14cal_bg": "RookieBackground",
    "img/_box_big_gold": "BoxBigGold",
    "img/_box_r_w": "BoxRW",
    "img/_bar_12": "Bar12",
    "img/_bar_14": "Bar14",
    "img/_bar_15": "Bar15",
    "img/frame_deco": "FrameDeco",
    "img/_item_bg": "ItemBg",
    "item/token_ticket_rare_2": "TicketRare2",
    "item/sp_promotion_5starbox": "StarBox",
}
SHARED = {
    "img/_bar_2": COMMON / "Textures/Formation/Controls/Bar2.png",
    "img/_bar_4": COMMON / "Textures/Formation/Controls/Bar4.png",
    "img/_dim": HOME / "Help/UI/HelpDim.png",
    "img/cm_icon_check_b": COMMON / "Textures/HeroRoster/CmIconCheckB.png",
    "img/hero_rank": HOME / "Textures/Header/HeroRank.png",
    "img/_btn_blue": COMMON / "Textures/InventoryButtons/BtnBlue.png",
    "img/_btn_blue_p": COMMON / "Textures/InventoryButtons/BtnBlueP.png",
    "item/icon_ma_m8021": INVENTORY / "Growth/IconMaM8021.png",
    "item/icon_ma_m8031": INVENTORY / "Growth/IconMaM8031.png",
    "item/icon_ma_gradejump_1": INVENTORY / "Growth/IconMaGradejump1.png",
    "item/icon_ma_awakenjump_1": INVENTORY / "Growth/IconMaAwakenjump1.png",
    "item/ma_moragora1": COMMON / "Textures/ItemIcon/MaMoragora1.png",
    "item/token_ticket_rare": COMMON / "Textures/ItemIcon/TokenTicketRare.png",
    "item/token_gold": COMMON / "Textures/ItemIcon/TokenGold.png",
    "item/token_crystal": COMMON / "Textures/ItemIcon/TokenCrystal.png",
    "item/icon_eq_stone_equip_2": INVENTORY / "EquipmentEnhancement/IconEqStoneEquip2.png",
    "item/token_light": COMMON / "Textures/ItemIcon/TokenLight.png",
    "img/_itembg_stuff_1": INVENTORY / "EquipmentEnhancement/ItembgStuff1.png",
    **{f"img/_itembg_stuff_{i}": COMMON / f"Textures/ItemCard/ItembgStuff{i}.png"
       for i in range(2, 6)},
}


def title_strip(video):
    # 2348 x 1320. [151, 1667) x [184, 494) ends above both the labels
    # and the animated milestone regions. Convert before the odd x crop.
    tags = json.loads(subprocess.check_output([
        "ffprobe", "-v", "error", "-select_streams", "v:0", "-show_entries",
        "stream=width,height,color_range,color_space,color_transfer,color_primaries",
        "-of", "json", video,
    ]))["streams"][0]
    if tags != dict(width=2348, height=1320, color_range="tv", color_space="bt709",
                    color_transfer="bt709", color_primaries="bt709"):
        raise ValueError("Unexpected calendar recording geometry or display tags.")
    return subprocess.check_output([
        "ffmpeg", "-v", "error", "-ss", "850", "-i", video, "-frames:v", "1",
        "-vf", "scale=in_range=tv:out_range=full:in_color_matrix=bt709,"
               "format=rgb24,crop=1516:310:151:184",
        "-f", "image2pipe", "-c:v", "png", "-",
    ])


def main():
    cli = argparse.ArgumentParser(description=__doc__)
    cli.add_argument("--video", type=Path, required=True)
    cli.add_argument("--check", action="store_true")
    cli.add_argument("--paths", type=Path, help="Optional local verification map under .artifacts")
    args = cli.parse_args()
    origins = SourceOrigins(project=ROOT)
    paths = dict(SHARED)
    for key, value in IMPORT.items():
        folder = ROOKIE if key.startswith("banner/") else ROOKIE / "Icons"
        paths[key] = folder / (value + ".png")
    data = {key: origins.resolve("SevenEpicRaw/" + key + ".png").read_bytes() for key in paths}
    paths["calendar_newbie14cal_title"] = ROOKIE / "RookieTitle.png"
    data["calendar_newbie14cal_title"] = title_strip(args.video.resolve(strict=True))
    for key, path in paths.items():
        dest = ROOT / path
        if not args.check and key not in SHARED and not dest.exists():
            dest.parent.mkdir(parents=True, exist_ok=True)
            dest.write_bytes(data[key])
        if dest.read_bytes() != data[key]:
            raise ValueError(f"Original differs from existing project texture {path}")
    if args.paths:
        output = args.paths.resolve()
        if not output.is_relative_to((ROOT / ".artifacts").resolve()) or output.suffix != ".json":
            raise ValueError("Verification map must be a JSON file in .artifacts")
        mapped = {Path(k).name: v.as_posix() for k, v in paths.items()}
        output.parent.mkdir(parents=True, exist_ok=True)
        output.write_text(json.dumps(mapped, indent=2) + "\n", encoding="utf-8")
    print(f"Verified {len(SHARED)} shared textures and {len(paths) - len(SHARED)} calendar assets.")


if __name__ == "__main__":
    main()
