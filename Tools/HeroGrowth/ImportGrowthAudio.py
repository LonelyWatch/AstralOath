"""Import the two FMOD events identified in the original hero growth recording."""
import argparse
import hashlib
import json
from pathlib import Path
import re
import sys
import tempfile

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "Tools/Common"))
from ImportInventoryAudio import rendered, trimmed
from ImportArenaArt import metadata, write

EVENTS = {"HeroLevelUp": "ui/hero_grow_02_levelup", "UpgradeEnter": "ui/unit_upgrade/enter"}
OUTPUT = ROOT / "Assets/Game/Modules/Home/Res/Sounds/Growth"


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--raw", type=Path, default=Path("D:/sevenepic/原始资源"))
    parser.add_argument("--probe", type=Path, required=True)
    parser.add_argument("--check", action="store_true")
    args = parser.parse_args()
    index = (args.raw / "sound/events.yml").read_text(encoding="utf-8-sig")
    template = (ROOT / "Assets/Game/Common/Res/Sounds/UiRosterScroll.wav.meta").read_text()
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
