"""Import the small source connection quality indicator used by the draft header."""
from __future__ import annotations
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
import struct
from pathlib import Path

from ImportArenaArt import MODULES, REPO, SOURCE_FOLDER, digest, existing_shared_hud, metadata, read_source, write


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--source", type=Path, default=Path("D:/sevenepic"))
    parser.add_argument("--check", action="store_true")
    args = parser.parse_args()
    root = (args.source / SOURCE_FOLDER).resolve(strict=True)
    if REPO.resolve().is_relative_to(root):
        raise ValueError("The project must stay outside the source archive.")
    folder = MODULES / "Arena/Res/Textures/Draft/Header"
    if not args.check:
        __name_paths.write_path(folder).mkdir(parents=True, exist_ok=True)
    metadata(folder, args.check, "folderAsset: yes\nDefaultImporter:\n  externalObjects: {}\n")
    files = {"cm_ping_bg": "CmPingBg", "cm_ping_1": "CmPing1", "cm_ping_2": "CmPing2", "cm_ping_3": "CmPing3"}
    entries = []
    for src, physical in files.items():
        relative = f"img/{src}.png"
        data = read_source(root, relative)
        target = existing_shared_hud(physical + ".png", data)
        width, height = struct.unpack(">II", data[16:24])
        checksum = digest(data)
        entries.append({"asset": target.relative_to(REPO).as_posix(), "sources": [{"source": relative, "sha256": checksum}],
                        "outputSha256": checksum, "conversion": {"method": "original-asset", "compression": "none",
                                                                 "width": width, "height": height}})
    layout = "wnd/pvplive_ready.csb"
    manifest = {"schemaVersion": 1, "assets": entries, "sourceLayout": layout,
                "sourceLayoutSha256": digest(read_source(root, layout))}
    path = folder / "source-manifest.json"
    write(path, (json.dumps(manifest, ensure_ascii=False, indent=2) + "\n").encode(), args.check)
    metadata(path, args.check, "TextScriptImporter:\n  externalObjects: {}\n")
    print(f"{'Verified' if args.check else 'Imported'} {len(entries)} native draft header indicators.")


if __name__ == "__main__":
    main()
