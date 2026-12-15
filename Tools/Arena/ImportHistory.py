"""Import the four pinned arena history sprites from the configured read-only source."""
import argparse
import io
import json
from pathlib import Path
import re

from PIL import Image
from ImportArenaArt import MODULES, SOURCE_ID, SOURCE_ORIGINS, digest, metadata, read_source, write
from ImportSummoningArt import DRAW_CAP_RECTS, TEXT_IMPORTER, import_sprite

DEST = MODULES / "Arena/Res/Textures/History"
SPRITES = (
    ("_bg_black_gold_c2", "HistoryRail", "6ef2ef14524825ebcff06f8c64136833d965e75af920fc9f93039825ebd2e0cb"),
    ("cm_ballonsm", "FirstBalloon", "4402c702c60c47d962270871f3ac055c70faf51f3dff25149f79e191495603dc"),
    ("cm_ballonsm_arrow", "FirstArrow", "46d81572440c5e6e35a4d64768bb908bc872a899b557e5ee5229f5d149b1e70a"),
    ("icon_menu_replay", "WatchReplay", "03c6615bf8fdcd639eb4df4fd22b7ddfa2d0b35d580e2a6f03542d6803bc1d71"),
)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--source", type=Path, help="Source root, defaults to ASTRAL_SOURCE_ROOT.")
    parser.add_argument("--check", action="store_true")
    args = parser.parse_args()
    root = SOURCE_ORIGINS.resolve(SOURCE_ID, args.source)
    if DEST.resolve().is_relative_to(root):
        raise ValueError("The original source must remain read-only.")

    # Validate all four palette images and transparency before writing any file.
    for name, _, expected in SPRITES:
        data = read_source(root, f"img/{name}.png")
        if digest(data) != expected:
            raise ValueError(f"Different source revision for {name}.")
        with Image.open(io.BytesIO(data)) as image:
            if image.format != "PNG" or not image.convert("RGBA").getchannel("A").getbbox():
                raise ValueError(f"Invalid replay sprite: {name}")

    metadata(DEST, args.check, "folderAsset: yes\nDefaultImporter:\n  externalObjects: {}\n")
    rows = []
    for name, stem, expected in SPRITES:
        target = DEST / (stem + ".png")
        row = import_sprite(root, f"img/{name}.png", target, args.check)
        if row["outputSha256"] != expected:
            raise ValueError(f"Replay sprite does not match its source: {name}")
        cap = DRAW_CAP_RECTS.get(name)
        if cap:
            x, y, w, h = cap
            row["sourceCapXywh"] = list(cap)
            border = [x, row["height"] - y - h, row["width"] - x - w, y]
        else:
            border = [0, 0, 0, 0]
        row["unityBorderLbrt"] = border
        settings = target.with_suffix(".png.meta").read_text(encoding="utf-8-sig")
        required = ("  spriteMode: 1", "  textureType: 8", "  alphaIsTransparency: 1",
                    "  spriteBorder: {{x: {}, y: {}, z: {}, w: {}}}".format(*border))
        if not set(required).issubset(settings.splitlines()) or set(re.findall(r"textureCompression: (\d+)", settings)) != {"0"}:
            raise ValueError(f"Unexpected sprite settings: {target.name}")
        rows.append(row)
        print(f"{target.name} {row['width']}x{row['height']} border={border}")

    output = DEST / "SourceManifest.json"
    manifest = {"schemaVersion": 1, "release": "pack-15-r4262", "sourceRoot": SOURCE_ID, "assets": rows}
    write(output, (json.dumps(manifest, indent=2) + "\n").encode("utf-8"), args.check)
    metadata(output, args.check, TEXT_IMPORTER)


if __name__ == "__main__":
    main()
