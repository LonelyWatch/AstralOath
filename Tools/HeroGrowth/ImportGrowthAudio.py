"""Import the two FMOD events identified in the original hero growth recording."""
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
import re
import sys
import tempfile

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "Tools"))
from SourceOrigins import SourceOrigins
sys.path.insert(0, str(__name_paths.read_path(str(ROOT / "Tools/Common"))))
from ImportInventoryAudio import rendered, trimmed
from ImportArenaArt import metadata, write

EVENTS = {"HeroLevelUp": "ui/hero_grow_02_levelup", "UpgradeEnter": "ui/unit_upgrade/enter"}
OUTPUT = ROOT / "Assets/Game/Modules/Home/Res/Sounds/Growth"


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--raw", type=Path, default=None)
    parser.add_argument("--probe", type=Path, required=True)
    parser.add_argument("--check", action="store_true")
    args = parser.parse_args()
    if args.raw is None:
        args.raw = SourceOrigins(project=ROOT).resolve("SevenEpicRaw")
    index = (__name_paths.read_path(args.raw / "sound/events.yml")).read_text(encoding="utf-8-sig")
    template = (__name_paths.read_path(ROOT / "Assets/Game/Common/Res/Sounds/UiRosterScroll.wav.meta")).read_text()
    importer = "AudioImporter:" + template.split("AudioImporter:", 1)[1].replace("compressionFormat: 1", "compressionFormat: 0")
    importer = re.sub(r"(?m)^  userData:.*$", "  userData: AstralOath.ImportOverride", importer)
    renderer = ROOT / ".tools/dotnet/dotnet.exe", args.probe.resolve(strict=True)
    records = []
    metadata(OUTPUT, args.check, "folderAsset: yes\nDefaultImporter:\n  externalObjects: {}\n")
    with tempfile.TemporaryDirectory(dir=ROOT / ".artifacts") as tmp:
        for name, event in EVENTS.items():
            native = event.replace("/", "\\")
            block = re.search(r"(?m)^" + re.escape(native) + r":\n((?: +[^\n]+\n)+)", index)
            if not block or "Bank Name: ui1" not in block[1]:
                raise ValueError("Unknown bank for " + event)
            event_id = re.search(r"id: '\{([^}]+)\}'", block[1])[1]
            data, frames = trimmed(rendered(renderer, args.raw, Path(tmp), name, native, event_id, 240000))
            path = OUTPUT / (name + ".wav")
            write(path, data, args.check)
            metadata(path, args.check, importer)
            records.append(dict(asset=path.name, event=event, eventId=event_id, frames=frames,
                                sha256=hashlib.sha256(data).hexdigest()))
    write(Path(__file__).with_name("growth-audio.json"),
          (json.dumps(records, indent=2) + "\n").encode(), args.check)


if __name__ == "__main__":
    main()
