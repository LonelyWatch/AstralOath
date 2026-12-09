"""Import only the native replay controls, preserving pixels and existing GUIDs."""
import argparse
import hashlib
import json
from pathlib import Path
import sys as OriginSys
OriginSys.path.insert(0, str(Path(__file__).resolve().parents[1]))
from SourceOrigins import SourceOrigins
SOURCE_ORIGINS = SourceOrigins()
import re
import uuid

ROOT = Path(__file__).resolve().parents[2]
OUTPUT = ROOT / "Assets/Game/Modules/BattleScene/Res/Textures/Replay"
ATLAS = OUTPUT.parent.parent / "Atlas/Replay.spriteatlasv2"
FILES = {
    "ReplayBar.png": "img/replay_bar.png",
    "ReplayIcon.png": "img/icon_menu_replay.png",
    "PauseIcon.png": "img/icon_menu_pause.png",
    "PlayIcon.png": "img/icon_menu_play_music.png",
    "ReplayArrow.png": "img/cm_icon_etcarrow2.png",
    "ReplayBlank.png": "img/_blank.png",
    "ReplayWhite.png": "img/_white.png",
    "ReplayGradient.png": "img/_grow_s.png",
    "ReplayInfo.png": "img/cm_icon_etcinfor.png",
}
REFERENCE = {
    "published": "2022-12-22",
    "layout": ["SevenEpicRaw/wnd/inbattle_replay.csb", "SevenEpicRaw/wnd/replay_bar.csb"],
    "url": "https://d2x8kymwjom7h7.cloudfront.net/live/application_no/96001/default/COMMUNITY/17b70f50f4b844d98e4665419b5c9688/d04108e33855495ab5a1052c9e752503.png",
}


def sync_atlas(check):
    source = ATLAS.read_bytes()
    members = re.search(rb"(?m)^    packables:\r?\n(?:    - [^\r\n]*\r?\n)+(?=  m_IsVariant:)", source)
    if members is None:
        raise ValueError(f"Missing packable list in {ATLAS}")
    newline = "\r\n" if b"\r\n" in members[0] else "\n"
    lines = ["    packables:"]
    meta = OUTPUT.with_name(OUTPUT.name + '.meta')
    guid = re.search(r'(?m)^guid: ([0-9a-f]{32})$', meta.read_text(encoding='utf-8-sig'))
    if guid is None:
        raise ValueError(f'Missing folder GUID in {meta}')
    lines.append(f'    - {{fileID: 102900000, guid: {guid[1]}, type: 3}}')
    replacement = (newline.join(lines) + newline).encode("ascii")
    if replacement == members[0]:
        return True
    if check:
        return False
    ATLAS.write_bytes(source[:members.start()] + replacement + source[members.end():])
    return True


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--source", type=Path, default=None)
    parser.add_argument("--check", action="store_true")
    args = parser.parse_args()
    if args.source is None: args.source = SOURCE_ORIGINS.resolve("SevenEpicRaw")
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
                if name in {"ReplayGradient.png", "ReplayInfo.png"}:
                    text = re.sub(r"(?m)^    filterMode: \d+$", "    filterMode: 1", text)
                meta.write_text(text, encoding="utf-8", newline="\n")
        manifest.append({"source": "SevenEpicRaw/" + source, "asset": str(target.relative_to(ROOT)).replace("\\", "/"), "sha256": hashlib.sha256(data).hexdigest(), "conversion": "None; original PNG bytes"})
    payload = (json.dumps({"reference": REFERENCE, "files": manifest}, ensure_ascii=False, indent=2) + "\n").encode("utf-8")
    manifest_path = OUTPUT / "Source.json"
    if args.check:
        if not manifest_path.exists() or manifest_path.read_bytes() != payload:
            mismatches.append("Source.json")
    else:
        manifest_path.write_bytes(payload)
    if not mismatches and not sync_atlas(args.check):
        mismatches.append(ATLAS.name)
    if mismatches:
        parser.exit(1, "Missing or changed replay assets: " + ", ".join(mismatches) + "\n")
    print(f"{'Verified' if args.check else 'Imported'} {len(FILES)} native replay sprites, atlas membership and provenance manifest.")

if __name__ == "__main__":
    main()
