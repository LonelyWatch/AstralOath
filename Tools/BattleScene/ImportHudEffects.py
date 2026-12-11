"""Import only the source dependency closure for the battle HUD effects."""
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
from pathlib import Path, PurePosixPath
import sys as OriginSys
OriginSys.path.insert(0, str(Path(__file__).resolve().parents[1]))
from SourceOrigins import SourceOrigins
SOURCE_ORIGINS = SourceOrigins()
import sys

TOOLS = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(__name_paths.read_path(str(TOOLS / "CharacterAssets"))))
from Convert import decode_scsp, decode_sct, restore_white_pma_regions
from ImportCharacters import Closure, atlas_pages, hash_file, resolve_atlas, safe_source, load_white_pma_regions

MODULE = TOOLS.parent / "Assets/Game/Modules/BattleScene"
OUTPUT = MODULE / "Res/Effects/Hud"
RAW_ID = "SevenEpicRaw"
RAW_DIRECTORY = SOURCE_ORIGINS.origins[RAW_ID]
ROOTS = (
    "effect/soul_burn_bt.scsp",
    "effect/soul_01.cfx",
    "effect/soul_drop.cfx",
    "effect/soul_gain.cfx",
    "effect/hud_soul_consume.cfx",
    "effect/hud_skill_select_nomal.cfx",
    "effect/hud_skill_select_burn.cfx",
    "effect/ui_soul_burn_use.cfx",
    "img/game_hud_btn_burnc_d.png",
    "img/game_hud_btn_burnc_p.png",
)


def json_bytes(document, *, compact=False):
    if compact:
        return json.dumps(document, ensure_ascii=False, separators=(",", ":"), allow_nan=False).encode("utf-8")
    return (json.dumps(document, ensure_ascii=False, indent=2, allow_nan=False) + "\n").encode("utf-8")


def asset_path(source):
    path = PurePosixPath(source)
    suffixes = {
        ".scsp": ".spine.json",
        ".atlas": ".atlas.txt",
        ".sct": ".png",
        ".sct2": ".png",
        ".cfx": ".cfx.json",
        ".particle": ".particle.json",
        ".png": ".png",
    }
    if path.suffix not in suffixes:
        raise ValueError(f"Unsupported battle HUD dependency: {source}")
    name = path.stem + suffixes[path.suffix]
    return "Particles/" + name if path.parent.name == "particle" or path.suffix == ".particle" else name


def collect(root, roots=ROOTS, *, output=OUTPUT, white_pma=False):
    if type(white_pma) is not bool:raise ValueError("The explicit white PMA collection option must be boolean.")
    closure = Closure(root)
    for source in roots:
        closure.include(source, "battle-hud")
    white_regions=load_white_pma_regions(root,closure.dependencies) if white_pma else {}

    paths = {source: asset_path(source) for source in closure.dependencies}
    if len(set(paths.values())) != len(paths):
        raise ValueError("Duplicate battle HUD output paths")

    payloads = {}
    files = []
    for source, target in sorted(paths.items()):
        source_path = safe_source(root, source)
        entry = {
            "source": f"{RAW_ID}/{source}",
            "sourceSha256": hash_file(source_path),
            "asset": __name_paths.asset_path(output, target),
            "dependencies": [__name_paths.asset_path(output, paths[dependency]) for dependency in closure.dependencies[source]],
        }
        suffix = source_path.suffix
        if suffix == ".scsp":
            skeleton, report = decode_scsp(__name_paths.read_path(source_path).read_bytes())
            atlas = str(PurePosixPath(source).with_suffix(".atlas"))
            entry["spineVersion"] = report["spineVersion"]
            entry["animations"] = report["animations"]
            entry["pages"] = [
                {"pageName": page["name"], "asset": __name_paths.asset_path(output, paths[page["source"]])}
                for page in atlas_pages(root, atlas)
            ]
            content = json_bytes(skeleton, compact=True)
        elif suffix == ".png":
            content = __name_paths.read_path(source_path).read_bytes()
        elif suffix == ".atlas":
            atlas = resolve_atlas(root, source)
            content = __name_paths.read_path(safe_source(root, atlas)).read_bytes()
        elif suffix in (".sct", ".sct2"):
            image, texture = decode_sct(__name_paths.read_path(source_path).read_bytes())
            if source in white_regions:
                if texture["encoding"]!="SCT1:RGB565+A8":raise ValueError("Audited neutral white repair requires the original RGB565+A8 source: "+source)
                restore_white_pma_regions(image,white_regions[source].values())
                texture["whitePmaRegions"]=list(white_regions[source])
            encoded = BytesIO()
            image.save(__name_paths.write_path(encoded), format="PNG")
            content = encoded.getvalue()
            entry["texture"] = texture
        else:
            content = json_bytes(closure.structures[source])

        entry["assetSha256"] = sha256(content).hexdigest()
        payloads[target] = content
        files.append(entry)

    payloads["source.json"] = json_bytes({
        "schemaVersion": 1,
        "converterSha256": hash_file(TOOLS / "CharacterAssets/convert.py"),
        "roots": list(roots),
        "files": files,
    })
    return payloads


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--source", type=Path, default=None)
    parser.add_argument("--check", action="store_true", help="Check generated bytes without writing assets.")
    args = parser.parse_args()

    source = SOURCE_ORIGINS.resolve("SevenEpicRaw", args.source.absolute() if args.source is not None else None).resolve(strict=True)
    if OUTPUT.resolve().is_relative_to(source):
        raise ValueError("Battle HUD assets cannot be written to the source directory.")
    payloads = collect(source)
    mismatches = []
    for relative, content in payloads.items():
        target = OUTPUT / relative
        if __name_paths.read_path(target).is_file() and __name_paths.read_path(target).read_bytes() == content:
            continue
        if args.check:
            mismatches.append(relative)
        else:
            __name_paths.write_path(target.parent).mkdir(parents=True, exist_ok=True)
            __name_paths.write_path(target).write_bytes(content)
    if mismatches:
        parser.exit(1, "Missing or changed battle HUD assets:\n" + "\n".join(mismatches) + "\n")
    action = "Verified" if args.check else "Imported"
    print(f"{action} {len(payloads) - 1} battle HUD assets and their source manifest.")


if __name__ == "__main__":
    main()
