"""Import the RTA victory/defeat emblem, its shared animation, and the level-one heart."""
import argparse
from hashlib import sha256
from io import BytesIO
import json
from pathlib import Path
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
    image = Image.open(BytesIO(source)).convert("RGBA")
    backdrop = 20 / 255
    converted = []
    for r, g, b, a in image.getdata():
        if r == g == b and r > 20 and 0 < a < 230:
            target = backdrop + (r / 255 - backdrop) * a / 255
            a = round(255 * (linear(target) - linear(backdrop)) / (linear(r / 255) - linear(backdrop)))
        converted.append((r, g, b, a))
    image.putdata(converted)
    encoded = BytesIO()
    image.save(encoded, format="PNG")
    return encoded.getvalue()


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--source", type=Path, default=Path("D:/sevenepic"))
    parser.add_argument("--check", action="store_true")
    args = parser.parse_args()
    source_root = (args.source / RAW_DIRECTORY).resolve(strict=True)
    payloads = collect(source_root, ROOTS)
    panel_source = "img/renew_popup_bg_alpha.png"
    panel_name = "result_stat_panel_linear.png"
    source = (source_root / panel_source).read_bytes()
    payloads[panel_name] = panel_for_linear(source)
    manifest = json.loads(payloads["source.json"])
    manifest["files"].append({"source":f"{RAW_DIRECTORY}/{panel_source}","sourceSha256":sha256(source).hexdigest(),
        "asset":panel_name,"assetSha256":sha256(payloads[panel_name]).hexdigest(),"dependencies":[],
        "conversion":"Linear coverage for the translucent silver frame on the recorded dark backdrop."})
    payloads["source.json"] = json_bytes(manifest)
    mismatches = []
    for name, data in payloads.items():
        path = OUTPUT / name
        if path.is_file() and path.read_bytes() == data:
            continue
        if args.check:
            mismatches.append(name)
        else:
            path.parent.mkdir(parents=True, exist_ok=True)
            path.write_bytes(data)
    if mismatches:
        parser.exit(1, "Missing or changed battle result assets: " + ", ".join(mismatches) + "\n")
    print(f"{'Verified' if args.check else 'Imported'} {len(payloads) - 1} battle result assets and provenance manifest.")


if __name__ == "__main__":
    main()
