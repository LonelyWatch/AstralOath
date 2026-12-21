"""Import the quick menu's single pressed friend sprite, preserving existing GUIDs."""
import argparse
import hashlib
import json
from pathlib import Path
import re
import struct
import sys
import uuid

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "Tools"))
from SourceOrigins import SourceOrigins

FOLDER = Path("Assets/Game/Modules/Home/Res/Textures/Inventory/More")
SOURCE = "renew_icon_quick_friend_p"
NAME = "QuickFriendPress"
TARGET = FOLDER / (NAME + ".png")


def register(path, section, row, unique, check):
    path = ROOT / path
    text = path.read_text(encoding="utf-8")
    rows = json.loads(text)[section]
    matches = [other for other in rows if any(other[k].casefold() == row[k].casefold() for k in unique)]
    if matches == [row]:
        return
    if matches or check:
        raise ValueError(f"Missing or conflicting sprite provenance in {path}, {section}")
    end = text.index("\n  ]", text.index(f'  "{section}": ['))
    addition = "\n".join("  " + line for line in json.dumps([row], indent=2).splitlines()[1:-1])
    updated = text[:end] + ",\n" + addition + text[end:]
    if json.loads(updated)[section] != rows + [row]:
        raise ValueError("Unexpected sprite table layout")
    path.write_text(updated, encoding="utf-8", newline="\n")


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--check", action="store_true")
    check = parser.parse_args().check
    source = f"img/{SOURCE}.png"
    data = SourceOrigins(project=ROOT).resolve("SevenEpicRaw/" + source).read_bytes()
    if data[:8] != b"\x89PNG\r\n\x1a\n" or struct.unpack(">II", data[16:24]) != (64, 64):
        raise ValueError("Expected a 64x64 quick-menu PNG")
    digest = hashlib.sha256(data).hexdigest()
    target = ROOT / TARGET
    meta = target.with_suffix(".png.meta")
    if not check:
        if not target.exists():
            target.write_bytes(data)
        if not meta.exists():
            template = (target.parent / "RenewIconQuickFriend.png.meta").read_text(encoding="utf-8")
            settings = re.sub(r"(?m)^guid: [a-f0-9]{32}$", "guid: " + uuid.uuid4().hex, template)
            if settings == template:
                raise ValueError("Unexpected friend sprite importer format")
            meta.write_text(settings, encoding="utf-8", newline="\n")
    if meta.exists():
        # Unity preserves a single space after empty scalar keys in TextureImporter.
        text = meta.read_text(encoding="utf-8")
        settings = re.sub(r"(?m)^(    indices:|  (?:mipmapLimitGroupName|userData|assetBundleName|assetBundleVariant):)[ \t]*$", r"\1 ", text)
        if settings != text:
            if check:
                raise ValueError("Non-native empty fields in the pressed sprite importer")
            meta.write_text(settings, encoding="utf-8", newline="\n")
    if target.read_bytes() != data or not meta.is_file():
        raise ValueError("Expected the unmodified pressed sprite and importer")
    alias = {"Name": NAME, "Source": SOURCE}
    register("Config/NameMap.json", "PathMoves",
             {"From": (FOLDER / (SOURCE + ".png")).as_posix(), "To": TARGET.as_posix()}, ("From", "To"), check)
    register("Config/NameMap.json", "SourceNames", alias, ("Name", "Source"), check)
    register("Assets/Game/Common/Resources/SourceKeys.json", "Entries", alias, ("Name", "Source"), check)
    register(FOLDER / "SourceManifest.json", "assets",
             dict(asset=TARGET.as_posix(), source=source, sourceSha256=digest,
                  outputSha256=digest, width=64, height=64), ("asset", "source"), check)
    print(TARGET.as_posix(), digest)


if __name__ == "__main__":
    main()
