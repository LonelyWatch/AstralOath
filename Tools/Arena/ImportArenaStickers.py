"""Import the original static chat sticker art and compare its IDs to the server catalogue."""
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
from pathlib import Path

from PIL import Image

from ImportArenaArt import REPO, metadata, texture_importer, write

import sys
sys.path.insert(0, str(REPO / 'Tools'))
from SourceOrigins import SourceOrigins


CATALOGUE = REPO / "Server/Host/Arena/arena-chat-stickers.txt"
DESTINATION = REPO / "Assets/Game/Modules/Arena/Res/Textures/ChatStickers"


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--source", type=Path, default=None)
    parser.add_argument("--check", action="store_true")
    args = parser.parse_args()
    source = SourceOrigins(project=REPO).resolve('SevenEpicRaw/emoticon_chat', args.source.absolute() if args.source is not None else None).resolve(strict=True)
    files = {item.stem: item for item in __name_paths.logical_glob(source, "*.png", False) if __name_paths.read_path(item).is_file()}
    ids = __name_paths.read_path(CATALOGUE).read_text(encoding="utf-8").split()
    if sorted(files) != sorted(ids) or len(set(ids)) != len(ids):
        raise ValueError("The native chat art and service allowlist differ.")
    entries = []
    for key in ids:
        original = files[key].resolve(strict=True)
        if original.parent != source:
            raise ValueError(f"Art escaped source: {key}")
        with Image.open(__name_paths.read_path(original)) as image:
            if image.format != "PNG" or not image.convert("RGBA").getchannel("A").getbbox():
                raise ValueError(f"Invalid sticker: {key}")
            width, height = image.size
        data = __name_paths.read_path(original).read_bytes()
        dest = DESTINATION / original.name
        write(dest, data, args.check)
        metadata(dest, args.check, texture_importer(dest, sprite=True))
        entries.append({"id": key, "source": f"emoticon_chat/{original.name}",
                        "sha256": hashlib.sha256(data).hexdigest(), "width": width, "height": height})
    manifest = DESTINATION / "source-manifest.json"
    payload = {"assetRevision": "pack-15-r4262", "stickers": entries}
    write(manifest, (json.dumps(payload, indent=2) + "\n").encode(), args.check)
    metadata(manifest, args.check, "TextScriptImporter:\n  externalObjects: {}\n")
    print(f"Verified {len(entries)} native chat stickers.")


if __name__ == "__main__":
    main()
