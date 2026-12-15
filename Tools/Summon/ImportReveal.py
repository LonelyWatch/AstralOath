"""Fill missing summon hero details from the pinned Chinese text and Japanese voice credits."""
import argparse
import hashlib
import json
from pathlib import Path
import sys


ROOT = Path(__file__).resolve().parents[2]
sys.path[:0] = [str(ROOT / "Tools"), str(ROOT / "Tools/Help")]
from ImportHelp import derive_key, display_text, read_table
from SourceOrigins import SourceOrigins


CATALOG = ROOT / "Server/Host/Summon/SummonBanners.json"
LOCALE = ROOT / "Assets/Game/Modules/Arena/Configs/ArenaZhHans.json"
# Player references and Japanese CV identities used alongside the pack-15-r4262 Chinese text.
TABLES = {
    "character_voice": "84868fb92118ec18a304bb5a6eff519308a53e0e4dfcd9750b1e5952a3bf5c21",
    "character_player": "bcd5fca60a6f5ae4f254739f6b53ffa365dd848ed5b0be7334050a1b8f769512",
    "character_player_grade3": "5ad653674376147d3fbcac4db2fd540e216adb192014a1b958b19606afdfa7fb",
}


def checked_rows(path, sha, key):
    if hashlib.sha256(path.read_bytes()).hexdigest() != sha:
        raise ValueError(f"Source differs from the pinned release: {path.name}")
    return read_table(path, key)


def source_fields(source, text_db, roster):
    pin = json.loads((ROOT / "Config/BattleText/OriginalZhs.json").read_bytes())
    db = source / "db"
    key = derive_key(db / "equip_stat.db")
    tables = {name: {row["id"]: row for row in checked_rows(db / (name + ".db"), sha, key)}
              for name, sha in TABLES.items()}
    players = tables["character_player"] | tables["character_player_grade3"]
    lookups = {}
    for hero in sorted(roster):
        if hero not in players or hero not in tables["character_voice"]:
            raise ValueError(f"No character or Japanese voice reference for {hero}")
        player = players[hero]
        for part, column in (("line", "gacha_get"), ("intro", "2line"), ("story", "story")):
            lookups[f"summon.reveal.{hero}.{part}"] = player[column]
        lookups[f"summon.reveal.{hero}.cv"] = tables["character_voice"][hero]["ja"]
    needed = set(lookups.values())
    text = {row["id"]: display_text(row["text"])
            for row in checked_rows(text_db or source / pin["textPath"], pin["textSha256"], key)
            if row["id"] in needed}
    for field, lookup in lookups.items():
        if not text.get(lookup, "").strip():
            raise ValueError(f"Missing original text for {field} ({lookup})")
    return {field: text[lookup] for field, lookup in lookups.items()}


def supplement(data, expected):
    rows = json.loads(data)["rows"]
    current = {row["key"]: row["text"] for row in rows}
    if len(rows) != len(current):
        raise ValueError("Duplicate client locale keys")
    additions = []
    for field, value in expected.items():
        if field not in current:
            additions.append({"key": field, "text": value})
        elif current[field] != value:
            raise ValueError(f"Existing value differs from original; review {field} before importing")
    if not additions:
        return data, []
    newline = b"\r\n" if b"\r\n" in data else b"\n"
    anchor = b'    {"key": "summon.reveal.element.fire"'
    if data.count(anchor) != 1:
        raise ValueError("Cannot locate the end of the summon hero rows")
    patch = b"".join(b"    " + json.dumps(row, ensure_ascii=False).encode() + b"," + newline for row in additions)
    updated = data.replace(anchor, patch + anchor)
    if len(json.loads(updated)["rows"]) != len(rows) + len(additions):
        raise ValueError("Unexpected number of generated locale keys")
    return updated, additions


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--source", type=Path, help="Configured SevenEpic source root")
    parser.add_argument("--text-db", type=Path, help="Pinned Chinese text.db when supplied as a separate export")
    parser.add_argument("--check", action="store_true")
    args = parser.parse_args()
    source = SourceOrigins(project=ROOT).resolve("SevenEpicRaw", args.source.absolute() if args.source else None)
    roster = json.loads(CATALOG.read_bytes())["heroes"]
    expected = source_fields(source, args.text_db, roster)
    before = LOCALE.read_bytes()
    after, added = supplement(before, expected)
    if added and args.check:
        raise ValueError(f"{len(added)} missing fields starting with {added[0]['key']}")
    if added:
        if LOCALE.read_bytes() != before:
            raise ValueError("Locale changed during the import")
        LOCALE.write_bytes(after)
    print(f"Verified {len(roster)} summon heroes, {len(expected)} original fields, added {len(added)}.")


if __name__ == "__main__":
    main()
