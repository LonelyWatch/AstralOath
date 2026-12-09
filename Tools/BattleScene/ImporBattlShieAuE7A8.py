"""Import the complete original persistent barrier effect into BattleScene."""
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
import plistlib
import re
import sys
import uuid

REPO = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(__name_paths.read_path(str(REPO / "Tools/CharacterAssets"))))
from Convert import decode_scsp, decode_sct
from UnityMeta import native_texture_meta

OUTPUT = REPO / "Assets/Game/Modules/BattleScene/Res/Effects/Shield"
STEM = "stse_protect"
TEXTURE_META = REPO / "Assets/Game/Modules/BattleScene/Res/Effects/Hud/Particles/ticle_02.png.meta"


def json_bytes(value):
    return (json.dumps(value, ensure_ascii=False, indent=2, allow_nan=False) + "\n").encode("utf-8")


def guid(path):
    return uuid.uuid5(uuid.NAMESPACE_URL, "astraloath:" + path.relative_to(REPO).as_posix()).hex


def make_payloads(raw):
    cfx = plistlib.loads(raw[".cfx"])
    primitives = cfx["primitive"]
    if len(primitives) != 1 or primitives[0] != {
        "source": STEM, "y": "20", "z": "1", "scale": "1.5", "format": "spine", "loop": True,
    }:
        raise ValueError("Review the changed source CFX before updating the shield presentation.")

    document, skeleton_report = decode_scsp(raw[".scsp"])
    slots = [slot["name"] for slot in document["slots"]]
    if slots != ["shield", "edge", "shield_f", "g1", "g2", "glow"] or tuple(document["animations"]) != ("animation",):
        raise ValueError("Review the changed native shield layers or animation before importing.")
    atlas = raw[".atlas"].decode("utf-8-sig")
    image, texture_report = decode_sct(raw[".sct"])
    if atlas.lstrip().splitlines()[0] != STEM + ".sct" or "\nsiheld_edge\n" not in atlas.replace("\r\n", "\n"):
        raise ValueError("Shield source atlas or edge region changed.")
    if image.size != (466, 446):
        raise ValueError("Shield source texture dimensions changed.")
    png = BytesIO()
    image.save(__name_paths.write_path(png), format="PNG")

    payloads = {
        STEM + ".cfx.json": json_bytes(cfx),
        STEM + ".json": json_bytes(document),
        STEM + ".atlas.txt": atlas.replace("\r\n", "\n").encode("utf-8"),
        STEM + ".png": png.getvalue(),
    }
    mapping = {
        ".cfx": STEM + ".cfx.json",
        ".scsp": STEM + ".json",
        ".atlas": STEM + ".atlas.txt",
        ".sct": STEM + ".png",
    }
    manifest = {
        "schemaVersion": 2,
        "source": "SevenEpicRaw/effect/" + STEM,
        "sourceMapping": {
            "table": "SevenEpicRaw/db/cs_player.db",
            "tableSha256": "c031c39f2a96af49d1b4240be6c60c37091289e5794300f7b6229369b06b026f",
            "record": "shield_caster_maxhp",
            "cs_icon": "stic_protect",
            "cs_effect": "stse_protect.cfx",
            "cs_eff_bone": "shadow",
        },
        "transfer": "Decode all original Spine slots, animations, blends and colors without stripping or recoloring.",
        "premultipliedAlpha": True,
        "spineVersion": skeleton_report["spineVersion"],
        "animations": skeleton_report["animations"],
        "texture": texture_report,
        "converterSha256": sha256((__name_paths.read_path(REPO / "Tools/CharacterAssets/convert.py")).read_bytes()).hexdigest(),
        "files": [
            {
                "source": "SevenEpicRaw/effect/" + STEM + extension,
                "sourceSha256": sha256(raw[extension]).hexdigest(),
                "asset": __name_paths.asset_path(OUTPUT, name),
                "assetSha256": sha256(payloads[name]).hexdigest(),
            }
            for extension, name in mapping.items()
        ],
    }
    payloads["source.json"] = json_bytes(manifest)
    return payloads


def write_meta(path, template):
    meta = Path(str(path) + ".meta")
    if __name_paths.read_path(meta).exists():
        return
    header = "fileFormatVersion: 2\nguid: " + guid(path) + "\n"
    if path == OUTPUT:
        content = header + "folderAsset: yes\nDefaultImporter:\n  externalObjects: {}\n"
    elif path.suffix == ".png":
        content = native_texture_meta(re.sub(r"guid: [a-f0-9]+", "guid: " + guid(path), template, count=1))
    else:
        content = header + "TextScriptImporter:\n  externalObjects: {}\n"
    __name_paths.write_path(meta).write_text(content, encoding="utf-8", newline="\n" if path.suffix == ".png" else None)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--source", type=Path, default=None)
    parser.add_argument("--check", action="store_true")
    args = parser.parse_args()
    source = SOURCE_ORIGINS.resolve("SevenEpicRaw", args.source.absolute() if args.source is not None else None).resolve(strict=True)
    if OUTPUT.resolve().is_relative_to(source):
        raise ValueError("Read-only sources cannot be overwritten.")
    raw = {
        extension: (__name_paths.read_path(source / "effect" / (STEM + extension))).read_bytes()
        for extension in (".cfx", ".scsp", ".atlas", ".sct")
    }
    payloads = make_payloads(raw)
    if args.check:
        changed = [
            name for name, content in payloads.items()
            if not (__name_paths.read_path(OUTPUT / name)).exists() or (__name_paths.read_path(OUTPUT / name)).read_bytes() != content
        ]
        if changed:
            parser.exit(1, "Missing or changed shield assets: " + ", ".join(changed) + "\n")
    else:
        __name_paths.write_path(OUTPUT).mkdir(parents=True, exist_ok=True)
        template = __name_paths.read_path(TEXTURE_META).read_text(encoding="utf-8-sig")
        for name, content in payloads.items():
            path = OUTPUT / name
            if not __name_paths.read_path(path).exists() or __name_paths.read_path(path).read_bytes() != content:
                __name_paths.write_path(path).write_bytes(content)
            write_meta(path, template)
        write_meta(OUTPUT, template)
    print(("Verified" if args.check else "Imported") + " the shield aura dependency closure.")


if __name__ == "__main__":
    main()
