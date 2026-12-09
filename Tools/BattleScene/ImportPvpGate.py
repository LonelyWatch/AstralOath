"""Import the World Arena gate and entry effects from their original dependency closure."""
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
from pathlib import Path
import sys as OriginSys
OriginSys.path.insert(0, str(Path(__file__).resolve().parents[1]))
from SourceOrigins import SourceOrigins
SOURCE_ORIGINS = SourceOrigins()
import sys

from ImportHudEffects import MODULE, RAW_DIRECTORY, TOOLS, collect, json_bytes

sys.path.insert(0, str(__name_paths.read_path(str(TOOLS / "Arena"))))
from ImportArenaArt import metadata, texture_importer, write

OUTPUT = MODULE / "Res/Effects/PvpGate"
ROOTS = (
    "effect/pvp_battle_ready.cfx",
    "effect/pvp_battle_igni.cfx",
    "effect/eff_pvp_intro.cfx",
    "effect/treff_pd_pvp_battle_close.cfx",
    "effect/treff_pd_pvp_battle_open.cfx",
)
SHARED_PARTICLES = ("Particles/pati_01.png", "Particles/ticle_02.png", "Particles/aura_04.png")
TEXT_IMPORTER = "TextScriptImporter:\n  externalObjects: {}\n  userData:\n  assetBundleName:\n  assetBundleVariant:\n"
FOLDER_IMPORTER = "folderAsset: yes\nDefaultImporter:\n  externalObjects: {}\n"


def import_gate(source, check):
    payloads = collect(source, roots=ROOTS, output=OUTPUT)
    manifest = json.loads(payloads["source.json"])
    for entry in manifest["files"]:
        relative = __name_paths.logical_asset_path(OUTPUT, entry["asset"])
        if relative not in SHARED_PARTICLES:
            continue
        shared = OUTPUT.parent / "Hud" / relative
        write(shared, payloads.pop(relative), check=True)
        entry["asset"] = __name_paths.asset_path(OUTPUT, "../Hud/" + relative)
    for entry in manifest["files"]:
        entry["dependencies"] = [
            __name_paths.asset_path(OUTPUT, "../Hud/" + __name_paths.logical_asset_path(OUTPUT, relative))
            if __name_paths.logical_asset_path(OUTPUT, relative) in SHARED_PARTICLES else relative
            for relative in entry["dependencies"]
        ]
    payloads["source.json"] = json_bytes(manifest)
    for folder in (OUTPUT, OUTPUT / "Particles"):
        if not check:
            __name_paths.write_path(folder).mkdir(parents=True, exist_ok=True)
        metadata(folder, check, FOLDER_IMPORTER)
    for relative, payload in payloads.items():
        path = OUTPUT / relative
        write(path, payload, check)
        importer = texture_importer(path, sprite=False) if path.suffix == ".png" else TEXT_IMPORTER
        metadata(path, check, importer)
    action = "Verified" if check else "Imported"
    print(f"{action} {len(payloads) - 1} gate assets, {len(SHARED_PARTICLES)} shared particle textures and the source manifest.")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--source", type=Path, default=None)
    parser.add_argument("--check", action="store_true", help="Verify generated assets without changing them.")
    args = parser.parse_args()
    source = SOURCE_ORIGINS.resolve("SevenEpicRaw", args.source.absolute() if args.source is not None else None).resolve(strict=True)
    if OUTPUT.resolve().is_relative_to(source):
        raise ValueError("Gate assets must stay outside the read-only source directory.")
    import_gate(source, args.check)


if __name__ == "__main__":
    main()
