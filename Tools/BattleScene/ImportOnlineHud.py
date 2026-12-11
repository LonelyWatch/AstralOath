"""Import only the original live-PvP team HUD sprites; never modify source assets."""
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
import json
import re
import sys
from pathlib import Path
import sys as OriginSys
OriginSys.path.insert(0, str(Path(__file__).resolve().parents[1]))
from SourceOrigins import SourceOrigins
SOURCE_ORIGINS = SourceOrigins()

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(__name_paths.read_path(str(ROOT / "Tools/Arena"))))
from PIL import Image
from io import BytesIO
from ImportArenaArt import digest, existing_shared_hud, existing_shared_formation, metadata, read_source, texture_importer, write

OUTPUT = ROOT / "Assets/Game/Modules/BattleScene/Res/Online/AstralOathOnlineHud"
NAMES = ("_battle_pvp_icon_vs", "game_hud_bar_pvplive", "game_hud_bar_hp",
         "game_hud_bar_hp_red", "game_hud_bar_split", "_hero_s_frame_enemy", "_hero_s_bg_ally",
         "time_progress_bg", "time_progress_bar_blue", "time_progress_bar_red", "_grow",
         "cm_ping_bg", "cm_ping_1", "cm_ping_2", "cm_ping_3")
SHARED = {"_grow": "Grow.png", "cm_ping_bg": "CmPingBg.png",
          "cm_ping_1": "CmPing1.png", "cm_ping_2": "CmPing2.png", "cm_ping_3": "CmPing3.png"}


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--source", type=Path, default=None)
    parser.add_argument("--check", action="store_true")
    args = parser.parse_args()
    if args.source is None: args.source = SOURCE_ORIGINS.resolve("SevenEpicRaw")
    source = args.source.resolve(strict=True)
    rows = []
    descriptor = read_source(source, "font/score.fnt")
    page = read_source(source, "font/score_0.png")
    sprites = [(name, "img/" + name + ".png", read_source(source, "img/" + name + ".png")) for name in NAMES]
    score_glyphs = []
    with Image.open(__name_paths.read_path(BytesIO(page))) as atlas:
        text = descriptor.decode("ascii")
        for digit in range(10):
            match = re.search(rf"(?m)^char id={48 + digit}\s+(.*)$", text)
            if not match:
                raise ValueError(f"Native score descriptor lacks digit {digit}.")
            metrics = {key: int(value) for key, value in re.findall(r"(\w+)=(-?\d+)", match[1])}
            x, y, w, h = (metrics[key] for key in ("x", "y", "width", "height"))
            glyph = atlas.crop((x, y, x + w, y + h))
            # Use the visible body, including the dark border but excluding near-transparent fringes.
            bounds = glyph.convert("RGBA").getchannel("A").point(lambda value: 255 if value > 15 else 0).getbbox()
            if not bounds:
                raise ValueError(f"Native score glyph {digit} has no visible pixels.")
            left, top, right, bottom = bounds
            score_glyphs.append(dict(xOffset=metrics["xoffset"], yOffset=metrics["yoffset"],
                                     advance=metrics["xadvance"], left=left, top=top, right=right, bottom=bottom))
    for name, relative, data in sprites:
        if name in {"game_hud_bar_hp", "game_hud_bar_split"}:
            target = existing_shared_formation({"game_hud_bar_hp":"GameHudBarHp.png", "game_hud_bar_split":"GameHudBarSplit.png"}[name], data)
        elif name in SHARED:
            target = existing_shared_hud(SHARED[name], data)
        else:
            target = OUTPUT / (name + ".png")
            write(target, data, args.check)
            importer = texture_importer(target, sprite=True)
            importer = re.sub(r"(?m)^(\s+textureCompression:) \d+$", r"\1 0", importer)
            importer = re.sub(r"(?m)^  userData:.*$", "  userData: AstralOath.ImportOverride", importer)
            metadata(target, args.check, importer)
            actual_meta = __name_paths.read_path(target.with_name(target.name + ".meta")).read_text(encoding="utf-8-sig")
            if any(value != "0" for value in re.findall(r"(?m)^\s+textureCompression: (\d+)$", actual_meta)):
                raise ValueError(f"Online HUD artwork must remain uncompressed: {target.name}")
            if "userData: AstralOath.ImportOverride" not in actual_meta:
                raise ValueError(f"Online HUD import override missing: {target.name}")
        rows.append({"source": relative, "asset": __name_paths.read_path(target).relative_to(ROOT).as_posix(), "sha256": digest(data)})
    layout = "wnd/pvplive_global_hp.csb"
    report = {"sourceRoot": "SevenEpicRaw", "assets": rows, "scoreGlyphs": score_glyphs,
              "scoreSource": {"page": "font/score_0.png", "pageSha256": digest(page),
                              "descriptor": "font/score.fnt", "descriptorSha256": digest(descriptor)},
              "layout": {"source": layout, "sha256": digest(read_source(source, layout))},
              "transfer": "Selected PNGs are byte-identical. ScoreClockDigits uses the original BMFont page; scoreGlyphs retains visible bounds and advances."}
    manifest = OUTPUT / "source.json"
    write(manifest, (json.dumps(report, ensure_ascii=False, indent=2) + "\n").encode("utf-8"), args.check)
    metadata(manifest, args.check, "TextScriptImporter:\n  externalObjects: {}\n")
    metadata(OUTPUT, args.check, "folderAsset: yes\nDefaultImporter:\n  externalObjects: {}\n")
    print("Verified" if args.check else "Imported", len(rows), "native PvP HUD sprites.")


if __name__ == "__main__":
    main()
