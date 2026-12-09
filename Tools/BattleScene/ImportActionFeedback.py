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
import json
from pathlib import Path
import sys as OriginSys
OriginSys.path.insert(0, str(Path(__file__).resolve().parents[1]))
from SourceOrigins import SourceOrigins
SOURCE_ORIGINS = SourceOrigins()
from ImportHudEffects import MODULE, RAW_DIRECTORY, collect, asset_path, hash_file, safe_source

OUTPUT = MODULE / "Res/Effects/ActionFeedback"
ROOTS = ("effect/ui_livepvp_soulburn_eff.cfx", "effect/stse_counter.cfx",
         "effect/stse_chain.cfx", "effect/stse_addturn.cfx", "effect/heal_hp_01.cfx",
         "effect/stse_attackpower_up.cfx", "effect/stse_defense_up.cfx", "effect/stse_immune_weak.cfx",
         "effect/stse_speed_up.cfx", "effect/stse_evade.cfx", "effect/stse_immortality.cfx",
         "effect/stse_defense_reflect.cfx", "effect/stse_critup.cfx", "effect/stse_revive.cfx")

def collect_incremental(root, roots=ROOTS, *, output=OUTPUT):
    """Keep historical bytes/converter metadata and convert only newly added roots."""
    document = __name_paths.read_path(output / "source.json")
    if not document.is_file():
        return collect(root, roots=roots, output=output)
    previous = json.loads(document.read_text(encoding="utf-8-sig"))
    if list(roots)[:len(previous["roots"])] != previous["roots"]:
        raise ValueError("Existing feedback roots changed; explicit migration required")
    by_source = {row["source"]: row for row in previous["files"]}
    if len(by_source) != len(previous["files"]):
        raise ValueError("Duplicate historical feedback source")
    output_root = __name_paths.read_path(output).resolve()
    for row in previous["files"]:
        if not row["source"].startswith("SevenEpicRaw/"):
            raise ValueError("Feedback source prefix differs")
        original = SOURCE_ORIGINS.relative(row["source"], "SevenEpicRaw")
        target = __name_paths.read_path(output / row["asset"]).resolve()
        if not target.is_relative_to(output_root):
            raise ValueError("Feedback asset escaped its output root")
        if hash_file(safe_source(root, original)) != row["sourceSha256"] or hash_file(target) != row["assetSha256"]:
            raise ValueError("Existing feedback source/output hash differs: " + original)
    pending = [item for item in roots if item not in previous["roots"]]
    if not pending:
        return {}
    payloads = collect(root, roots=pending, output=output)
    added = json.loads(payloads["source.json"])
    aliases = {row["asset"]: by_source[row["source"]]["asset"]
               for row in added["files"] if row["source"] in by_source}
    files = list(previous["files"])
    result = {}
    for row in added["files"]:
        if row["source"] in by_source:
            if row["sourceSha256"] != by_source[row["source"]]["sourceSha256"]:
                raise ValueError("Existing shared feedback source changed")
            continue
        fresh = dict(row)
        fresh["dependencies"] = [aliases.get(item, item) for item in row["dependencies"]]
        if "pages" in row:
            fresh["pages"] = [{**page, "asset": aliases.get(page["asset"], page["asset"])} for page in row["pages"]]
        fresh["converterSha256"] = added["converterSha256"]
        files.append(fresh)
        original = SOURCE_ORIGINS.relative(row["source"], "SevenEpicRaw")
        name = asset_path(original)
        result[name] = payloads[name]
    merged = {**previous, "roots": [*previous["roots"], *pending], "files": files}
    result["source.json"] = (json.dumps(merged, ensure_ascii=False, indent=2) + "\n").encode("utf-8")
    return result


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--source", type=Path, default=None)
    parser.add_argument("--check", action="store_true")
    args = parser.parse_args()
    source = SOURCE_ORIGINS.resolve("SevenEpicRaw", args.source.absolute() if args.source is not None else None).resolve(strict=True)
    if OUTPUT.resolve().is_relative_to(source):
        raise ValueError("Feedback assets cannot be written to the read-only source directory")
    mismatches = []
    payloads = collect_incremental(source, roots=ROOTS, output=OUTPUT)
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
    count = sum(name != "source.json" for name in payloads)
    print(("Verified" if args.check else "Imported") + f" {count} new action feedback assets; historical files verified.")

if __name__ == "__main__":
    main()
