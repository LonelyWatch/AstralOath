"""Import the original arena encounter mark and landing dust from the read-only asset dump."""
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
from pathlib import Path
import sys as OriginSys
OriginSys.path.insert(0, str(Path(__file__).resolve().parents[1]))
from SourceOrigins import SourceOrigins
SOURCE_ORIGINS = SourceOrigins()
from ImportHudEffects import MODULE, RAW_DIRECTORY, collect

OUTPUT = MODULE / "Res/Online/AstralOathBattleArrival"
ROOTS = ("effect/encounter_01.cfx", "effect/dust_landing.scsp")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--source", type=Path, default=None)
    parser.add_argument("--check", action="store_true")
    args = parser.parse_args()
    source = SOURCE_ORIGINS.resolve("SevenEpicRaw", args.source.absolute() if args.source is not None else None).resolve(strict=True)
    if OUTPUT.resolve().is_relative_to(source):
        raise ValueError("Cannot write battle arrival assets to the source directory.")
    mismatches = []
    for name, data in collect(source, roots=ROOTS, output=OUTPUT).items():
        target = OUTPUT / name
        if __name_paths.read_path(target).is_file() and __name_paths.read_path(target).read_bytes() == data:
            continue
        if args.check:
            mismatches.append(name)
        else:
            __name_paths.write_path(target.parent).mkdir(parents=True, exist_ok=True)
            __name_paths.write_path(target).write_bytes(data)
    if mismatches:
        parser.exit(1, "Missing or changed battle arrival assets: " + ", ".join(mismatches) + "\n")
    print("Verified battle arrival assets." if args.check else "Imported battle arrival assets.")


if __name__ == "__main__":
    main()
