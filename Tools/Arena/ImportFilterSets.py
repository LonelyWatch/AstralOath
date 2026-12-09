"""Copy only the 20 CSB-confirmed set icons; retain the two existing imports."""
from pathlib import Path
import argparse
import hashlib
import json
import struct
import sys
import uuid

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / 'Tools'))
from SourceOrigins import SourceOrigins
SOURCE_ORIGINS = SourceOrigins(project=ROOT)
OUT = ROOT / "Assets/Game/Modules/Arena/Res/Textures/Draft/Filters"
SETS = [("att", "SetAttack"), ("def", "SetDefense"), ("max_hp", "SetHealth"),
        ("speed", None), ("cri", None), ("cri_dmg", "SetDestruction"), ("acc", "SetHit"),
        ("res", "SetResistance"), ("vampire", "SetLifesteal"), ("counter", "SetCounter"),
        ("coop", "SetUnity"), ("immune", "SetImmunity"), ("rage", "SetRage"),
        ("penetrate", "SetPenetration"), ("revenge", "SetRevenge"), ("scar", "SetInjury"),
        ("shield", "SetProtection"), ("torrent", "SetTorrent"), ("riposte", "SetRiposte"), ("revenant", "SetRevenant")]

def digest(data):
    return hashlib.sha256(data).hexdigest()

def append_rows(path, key, rows):
    text = path.read_text(encoding="utf-8")
    current = json.loads(text)[key]
    pending = [row for row in rows if row not in current]
    if not pending:
        return
    start = text.index('  "' + key + '": [')
    end = text.index("\n  ]", start)
    addition = "\n".join("  " + line for line in json.dumps(pending, ensure_ascii=False, indent=2).splitlines()[1:-1])
    updated = text[:end] + (",\n" if current else "\n") + addition + text[end:]
    json.loads(updated)
    path.write_text(updated, encoding="utf-8")

def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--check", action="store_true")
    args = parser.parse_args()
    RAW = SOURCE_ORIGINS.resolve('SevenEpicRaw/item')
    table = ROOT / "Config/NameMap.json"
    source_keys = ROOT / "Assets/Game/Common/Resources/SourceKeys.json"
    persisted = json.loads(table.read_text(encoding="utf-8"))
    live = json.loads(source_keys.read_text(encoding="utf-8"))["Entries"]
    moves, aliases, entries = [], [], []
    prepared = []
    for stem, name in SETS:
        source = RAW / ("icon_set_" + stem + ".png")
        data = source.read_bytes()
        if data[:8] != b"\x89PNG\r\n\x1a\n":
            raise ValueError("Expected original PNG: " + str(source))
        target = OUT / (name + ".png") if name else ROOT / ("Assets/Game/Modules/Home/Res/Textures/Inventory/Equipment/IconSet" + ("Speed" if stem == "speed" else "Cri") + ".png")
        alias = {"Name": name, "Source": "icon_set_" + stem} if name else None
        if alias:
            for row in persisted["SourceNames"] + live:
                if (row["Name"].casefold() == name.casefold() or row["Source"] == alias["Source"]) and row != alias:
                    raise ValueError("Conflicting source alias: " + repr(row))
            aliases.append(alias)
            entries.append(alias)
            moves.append({"From": str(OUT.relative_to(ROOT)).replace("\\", "/") + "/icon_set_" + stem + ".png", "To": str(target.relative_to(ROOT)).replace("\\", "/")})
        prepared.append((source, data, target, name))
    for move in moves:
        for row in persisted["PathMoves"]:
            if (row["From"] == move["From"] or row["To"] == move["To"]) and row != move:
                raise ValueError("Conflicting asset path: " + repr(row))
    manifest = []
    for source, data, target, name in prepared:
        if name and not args.check:
            target.parent.mkdir(parents=True, exist_ok=True)
            if target.exists() and target.read_bytes() != data:
                raise ValueError("Refusing to overwrite changed import: " + str(target))
            target.write_bytes(data)
            meta = Path(str(target) + ".meta")
            if not meta.exists():
                meta.write_text("fileFormatVersion: 2\nguid: " + uuid.uuid4().hex + "\nTextureImporter:\n  externalObjects: {}\n  serializedVersion: 12\n  mipmaps:\n    enableMipMap: 0\n    sRGBTexture: 1\n  isReadable: 0\n  textureSettings:\n    filterMode: 1\n    wrapU: 1\n    wrapV: 1\n  textureType: 8\n  spriteMode: 1\n  spritePixelsToUnits: 100\n  alphaIsTransparency: 1\n  textureCompression: 0\n", encoding="utf-8")
        if not target.is_file() or not Path(str(target) + ".meta").is_file():
            raise ValueError("Missing imported icon/meta: " + str(target))
        if name and target.read_bytes() != data:
            raise ValueError("Imported icon differs from the original: " + str(target))
        manifest.append(dict(source=SOURCE_ORIGINS.logical('SevenEpicRaw/item/'+source.name), sourceSha256=digest(data), size=list(struct.unpack(">II", data[16:24])),
                             target=str(target.relative_to(ROOT)).replace("\\", "/"), targetSha256=digest(target.read_bytes()),
                             reused=name is None, metaSha256=digest(Path(str(target) + ".meta").read_bytes())))
    if not args.check:
        append_rows(table, "PathMoves", moves)
        append_rows(table, "SourceNames", aliases)
        append_rows(source_keys, "Entries", entries)
        (OUT / "FilterSetsSource.json").write_text(json.dumps({"sourceLayout": "wnd/sorting_filter_equip_set.csb", "icons": manifest}, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    else:
        for key, rows in (("PathMoves", moves), ("SourceNames", aliases)):
            if any(row not in persisted[key] for row in rows):
                raise ValueError("Missing persisted aliases: " + key)
        if any(row not in live for row in entries):
            raise ValueError("Missing live source aliases")
    print("Verified" if args.check else "Imported", "20 source set icons; 18 new, 2 reused without changes")

if __name__ == "__main__":
    main()
