"""Import the verified battle action, healing, and status gain feedback closures."""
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
from ImportHudEffects import MODULE, RAW_DIRECTORY, collect

OUTPUT = MODULE / "Res/Effects/ActionFeedback"
ROOTS = ("effect/ui_livepvp_soulburn_eff.cfx", "effect/stse_counter.cfx",
         "effect/stse_chain.cfx", "effect/stse_addturn.cfx", "effect/heal_hp_01.cfx",
         "effect/stse_attackpower_up.cfx", "effect/stse_defense_up.cfx", "effect/stse_immune_weak.cfx",
         "effect/stse_speed_up.cfx", "effect/stse_evade.cfx", "effect/stse_immortality.cfx",
         "effect/stse_defense_reflect.cfx", "effect/stse_critup.cfx")

def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--source", type=Path, default=Path("D:/sevenepic"))
    parser.add_argument("--check", action="store_true")
    args = parser.parse_args()
    source = (args.source / RAW_DIRECTORY).resolve(strict=True)
    if OUTPUT.resolve().is_relative_to(source):
        raise ValueError("Feedback assets cannot be written to the read-only source directory")
    mismatches = []
    payloads = collect(source, roots=ROOTS, output=OUTPUT)
    for name, data in payloads.items():
        target = OUTPUT / name
        if __name_paths.read_path(target).is_file() and __name_paths.read_path(target).read_bytes() == data:
            continue
        if args.check:
            mismatches.append(name)
        else:
            __name_paths.write_path(target.parent).mkdir(parents=True, exist_ok=True)
            __name_paths.write_path(target).write_bytes(data)
    if mismatches:
        parser.exit(1, "Missing or changed action feedback assets: " + ", ".join(mismatches) + "\n")
    print(("Verified" if args.check else "Imported") + f" {len(payloads)-1} action feedback assets and provenance manifest.")

if __name__ == "__main__":
    main()
