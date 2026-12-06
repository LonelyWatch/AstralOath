"""Import only the native replay controls, preserving pixels and existing GUIDs."""
import argparse
import hashlib
import json
from pathlib import Path
import re
import uuid

ROOT = Path(__file__).resolve().parents[2]
OUTPUT = ROOT / "Assets/Game/Modules/BattleScene/Res/Textures/Replay"
FILES = {
    "ReplayBar.png": "img/replay_bar.png",
    "ReplayIcon.png": "img/icon_menu_replay.png",
    "PauseIcon.png": "img/icon_menu_pause.png",
    "PlayIcon.png": "img/icon_menu_play_music.png",
    "ReplayArrow.png": "img/cm_icon_etcarrow2.png",
}

def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--source", type=Path, default=Path("D:/sevenepic/原始资源"))
    parser.add_argument("--check", action="store_true")
    args = parser.parse_args()
    mismatches, manifest = [], []
    template = (ROOT / "Assets/Game/Common/Res/Textures/Popup/SourceMessageBox.png.meta").read_text(encoding="utf-8")
    for name, source in FILES.items():
        data = (args.source / source).read_bytes()
        target = OUTPUT / name
        if not target.exists() or target.read_bytes() != data:
            if args.check:
                mismatches.append(name)
            else:
                target.parent.mkdir(parents=True, exist_ok=True)
                target.write_bytes(data)
        meta = target.with_suffix(".png.meta")
        if not meta.exists():
            if args.check:
                mismatches.append(name + ".meta")
            else:
                text = re.sub(r"guid: [0-9a-f]{32}", "guid: " + uuid.uuid4().hex, template, count=1)
                text = re.sub(r"spriteBorder: \{[^\n]+\}", "spriteBorder: {x: 0, y: 0, z: 0, w: 0}", text)
                meta.write_text(text, encoding="utf-8", newline="\n")
        manifest.append({"source": "原始资源/" + source, "asset": str(target.relative_to(ROOT)).replace("\\", "/"), "sha256": hashlib.sha256(data).hexdigest(), "conversion": "None; original PNG bytes"})
    payload = (json.dumps({"files": manifest}, ensure_ascii=False, indent=2) + "\n").encode("utf-8")
    manifest_path = OUTPUT / "Source.json"
    if args.check:
        if not manifest_path.exists() or manifest_path.read_bytes() != payload:
            mismatches.append("Source.json")
    else:
        manifest_path.write_bytes(payload)
    if mismatches:
        parser.exit(1, "Missing or changed replay assets: " + ", ".join(mismatches) + "\n")
    print(("Verified" if args.check else "Imported") + " 5 native replay sprites and provenance manifest.")

if __name__ == "__main__":
    main()
