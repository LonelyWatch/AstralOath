"""Import the RTA victory/defeat emblem, its shared animation, and the level-one heart."""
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
from hashlib import sha256
from io import BytesIO
import json
from pathlib import Path
import sys as OriginSys
OriginSys.path.insert(0, str(Path(__file__).resolve().parents[1]))
from SourceOrigins import SourceOrigins
SOURCE_ORIGINS = SourceOrigins()
from PIL import Image
from ImportHudEffects import MODULE, RAW_DIRECTORY, collect, json_bytes

ROOTS = ("effect/eff_pvp_outro_victory.cfx", "effect/eff_pvp_outro_defeat.cfx",
         "img/hero_love_icon_1.png", "img/_dim.png", "img/_gradient.png", "img/_bar_6.png",
         "img/_progress_bar2.png", "img/cm_icon_etctime3.png",
         *("img/_battle_pvp_%dkill.png" % count for count in range(1, 7)),
         *("img/battle_pvp_icon_" + name + ".png" for name in
           ("win_plus", "def_plus", "damage", "taken", "recovery", "weak", "strengthen", "rebirth")))
OUTPUT = MODULE / "Res/Online/AstralOathBattleResult"

def linear(value):
    return value / 12.92 if value <= .04045 else ((value + .055) / 1.055) ** 2.4


def panel_for_linear(source):
    # The original feathered silver edge blends in sRGB over a darkened screen.
    # Preserve its coverage on the recorded backdrop while leaving the blue panel unchanged.
    image = Image.open(__name_paths.read_path(BytesIO(source))).convert("RGBA")
    backdrop = 20 / 255
    converted = []
    for r, g, b, a in image.getdata():
        if r == g == b and r > 20 and 0 < a < 230:
            target = backdrop + (r / 255 - backdrop) * a / 255
            a = round(255 * (linear(target) - linear(backdrop)) / (linear(r / 255) - linear(backdrop)))
        converted.append((r, g, b, a))
    image.putdata(converted)
    encoded = BytesIO()
    image.save(__name_paths.write_path(encoded), format="PNG")
    return encoded.getvalue()


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--source", type=Path, default=None)
    parser.add_argument("--check", action="store_true")
    args = parser.parse_args()
    source_root = SOURCE_ORIGINS.resolve("SevenEpicRaw", args.source.absolute() if args.source is not None else None).resolve(strict=True)
    payloads = collect(source_root, ROOTS, output=OUTPUT)
    panel_source = "img/renew_popup_bg_alpha.png"
    panel_name = "result_stat_panel_linear.png"
    source = (__name_paths.read_path(source_root / panel_source)).read_bytes()
    payloads[panel_name] = panel_for_linear(source)
    manifest = json.loads(payloads["source.json"])
    manifest["files"].append({"source":f"SevenEpicRaw/{panel_source}","sourceSha256":sha256(source).hexdigest(),
        "asset":__name_paths.asset_path(OUTPUT, panel_name),"assetSha256":sha256(payloads[panel_name]).hexdigest(),"dependencies":[],
        "conversion":"Linear coverage for the translucent silver frame on the recorded dark backdrop."})
    payloads["source.json"] = json_bytes(manifest)
    mismatches = []
    for name, data in payloads.items():
        path = OUTPUT / name
        if __name_paths.read_path(path).is_file() and __name_paths.read_path(path).read_bytes() == data:
            continue
        if args.check:
            mismatches.append(name)
        else:
            __name_paths.write_path(path.parent).mkdir(parents=True, exist_ok=True)
            __name_paths.write_path(path).write_bytes(data)
    if mismatches:
        parser.exit(1, "Missing or changed battle result assets: " + ", ".join(mismatches) + "\n")
    print(f"{'Verified' if args.check else 'Imported'} {len(payloads) - 1} battle result assets and provenance manifest.")


if __name__ == "__main__":
    main()
