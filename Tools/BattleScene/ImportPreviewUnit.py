"""Import the explicit slime preview dependency from read-only SevenEpic."""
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
import hashlib
import json
import shutil
import sys
from pathlib import Path
import sys as OriginSys
OriginSys.path.insert(0, str(Path(__file__).resolve().parents[1]))
from SourceOrigins import SourceOrigins
SOURCE_ORIGINS = SourceOrigins()

TOOLS = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(__name_paths.read_path(str(TOOLS / "CharacterAssets"))))
from Convert import convert_scsp, convert_sct

MODULE = TOOLS.parent / "Assets/Game/Modules/BattleScene"
OUTPUT = MODULE / "Res/Units/Slime"


def sha256(path):
    return hashlib.sha256(__name_paths.read_path(path).read_bytes()).hexdigest()


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--source", default=None, type=Path)
    args = parser.parse_args()
    root = SOURCE_ORIGINS.resolve("SevenEpic", args.source.absolute() if args.source is not None else None).resolve(strict=True)
    model = SOURCE_ORIGINS.resolve("SevenEpicRaw/model", root)
    __name_paths.write_path(OUTPUT).mkdir(parents=True, exist_ok=True)
    entries = []
    for name, output, converter in (
        ("slime.scsp", "slime.spine.json", convert_scsp),
        ("slime.sct", "slime.png", convert_sct),
        ("slime.atlas", "slime.atlas.txt", shutil.copyfile),
    ):
        source = model / name
        target = OUTPUT / output
        converter(source, target)
        entries.append({
            "source": SOURCE_ORIGINS.logical(source, root),
            "sourceSha256": sha256(source),
            "asset": __name_paths.read_path(target).relative_to(MODULE).as_posix(),
            "assetSha256": sha256(target),
        })

    converter_path = TOOLS / "CharacterAssets/convert.py"
    manifest = {"converterSha256": sha256(converter_path), "files": entries}
    (__name_paths.write_path(OUTPUT / "source.json")).write_text(json.dumps(manifest, indent=2, ensure_ascii=False) + "\n",
                                      encoding="utf-8", newline="\n")
    skeleton = json.loads((__name_paths.read_path(OUTPUT / "slime.spine.json")).read_text(encoding="utf-8"))
    print("Slime Spine", skeleton["skeleton"]["spine"], "skins", list(skeleton["skins"]),
          "idle", [name for name in skeleton["animations"] if "idle" in name])


if __name__ == "__main__":
    main()
