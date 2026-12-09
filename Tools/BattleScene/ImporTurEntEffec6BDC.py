"""Import the battle turn's original landing dust and ground focus."""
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
import sys
import uuid
from PIL import Image

REPO = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(__name_paths.read_path(str(REPO / "Tools/CharacterAssets"))))
from Convert import decode_scsp

OUTPUT = REPO / "Assets/Game/Modules/BattleScene/Res/Effects/TurnEntry"
SHARED = "Assets/Game/Modules/CharacterPresentation/Res/Characters/c1003"
ATLAS = SHARED + "/Atlas/effect/effect.atlas.txt"
PAGE = SHARED + "/Textures/effect/effect.png"

def digest(data):
    return sha256(data).hexdigest()

def json_bytes(value, **options):
    return json.dumps(value, ensure_ascii=False, allow_nan=False, **options).encode("utf-8")

def write_asset(path, data, check):
    if check:
        if not __name_paths.read_path(path).is_file() or __name_paths.read_path(path).read_bytes() != data:
            raise ValueError(f"Missing or stale turn-entry asset: {path.relative_to(REPO)}")
        return
    __name_paths.write_path(path).write_bytes(data)
    meta = path.with_name(path.name + ".meta")
    if not __name_paths.read_path(meta).exists():
        if path.suffix == ".png":
            template = REPO / "Assets/Game/Modules/BattleScene/Res/Textures/Hud/Readiness/mob_icon3.png.meta"
            body = __name_paths.read_path(template).read_text(encoding="utf-8").split("TextureImporter:", 1)[1]
            write_meta(path, "TextureImporter:" + body.replace("textureCompression: 1", "textureCompression: 0"))
        else:
            write_meta(path, "TextScriptImporter:\n  externalObjects: {}\n")

def write_meta(path, body):
    guid = uuid.uuid5(uuid.NAMESPACE_URL, "astraloath:" + path.relative_to(REPO).as_posix()).hex
    __name_paths.write_path(path.with_name(path.name + ".meta")).write_text(f"fileFormatVersion: 2\nguid: {guid}\n{body}", encoding="utf-8")

def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--source", type=Path, default=None)
    parser.add_argument("--check", action="store_true")
    args = parser.parse_args()
    source = SOURCE_ORIGINS.resolve("SevenEpicRaw", args.source.absolute() if args.source is not None else None).resolve(strict=True)
    if OUTPUT.resolve().is_relative_to(source):
        raise ValueError("Read-only sources cannot be overwritten")
    effect = source / "effect"
    raw = (__name_paths.read_path(effect / "dust.scsp")).read_bytes()
    alias = (__name_paths.read_path(effect / "dust.atlas")).read_bytes()
    atlas_name = alias.decode("utf-8").strip()
    if atlas_name != "effect.atlas":
        raise ValueError(f"Unexpected turn-entry atlas alias: {atlas_name}")
    original_atlas = (__name_paths.read_path(effect / atlas_name)).read_bytes()
    if "effect.sct" not in original_atlas.decode("utf-8").splitlines():
        raise ValueError("Turn-entry atlas no longer names effect.sct")
    imported_atlas = (__name_paths.read_path(REPO / ATLAS)).read_bytes()
    if imported_atlas.decode("utf-8").splitlines() != original_atlas.decode("utf-8").splitlines():
        raise ValueError("Shared imported atlas no longer matches the original turn-entry atlas")
    document, _ = decode_scsp(raw)
    if "animation" not in document["animations"]:
        raise ValueError("Expected original dust animation is missing")
    skeleton = json_bytes(document, separators=(",", ":"))
    original_focus = (__name_paths.read_path(source / "img/focus.png")).read_bytes()
    with Image.open(__name_paths.read_path(BytesIO(original_focus))) as image:
        focus = image.convert("RGBA")
        # Sprites/Default applies alpha during rendering. Keep the native PMA edge
        # luminance by unpremultiplying its texels once before importing the sprite.
        focus.putdata([(tuple(min(255, round(channel * 255 / alpha)) for channel in rgb) + (alpha,))
                       if alpha else (0, 0, 0, 0) for *rgb, alpha in focus.getdata()])
        encoded = BytesIO()
        focus.save(__name_paths.write_path(encoded), format="PNG")
        focus_png = encoded.getvalue()
    manifest = {
        "schemaVersion": 1,
        "turnFocus": {"source": "SevenEpicRaw/img/focus.png", "sourceSha256": digest(original_focus),
                      "asset": __name_paths.asset_path(OUTPUT, "focus.png"), "assetSha256": digest(focus_png), "alpha": "straight-from-source-pma"},
        "skeleton": {"source": "SevenEpicRaw/effect/dust.scsp", "sourceSha256": digest(raw),
                     "asset": __name_paths.asset_path(OUTPUT, "dust.spine.json"), "assetSha256": digest(skeleton)},
        "atlasAlias": {"source": "SevenEpicRaw/effect/dust.atlas", "sourceSha256": digest(alias)},
        "atlas": {"source": "SevenEpicRaw/effect/" + atlas_name, "sourceSha256": digest(original_atlas),
                  "asset": __name_paths.project_path(ATLAS), "assetSha256": digest(imported_atlas)},
        "page": {"source": "SevenEpicRaw/effect/effect.sct", "sourceSha256": digest((__name_paths.read_path(effect / "effect.sct")).read_bytes()),
                 "asset": __name_paths.project_path(PAGE), "assetSha256": digest((__name_paths.read_path(REPO / PAGE)).read_bytes())},
        "converterSha256": digest((__name_paths.read_path(REPO / "Tools/CharacterAssets/convert.py")).read_bytes()),
    }
    if not args.check:
        __name_paths.write_path(OUTPUT).mkdir(parents=True, exist_ok=True)
        if not __name_paths.read_path(OUTPUT.with_name(OUTPUT.name + ".meta")).exists():
            write_meta(OUTPUT, "folderAsset: yes\nDefaultImporter:\n  externalObjects: {}\n")
    write_asset(OUTPUT / "dust.spine.json", skeleton, args.check)
    write_asset(OUTPUT / "focus.png", focus_png, args.check)
    write_asset(OUTPUT / "source.json", json_bytes(manifest, indent=2) + b"\n", args.check)
    print("Verified turn dust and focus." if args.check else "Imported turn dust and focus.")

if __name__ == "__main__":
    main()
