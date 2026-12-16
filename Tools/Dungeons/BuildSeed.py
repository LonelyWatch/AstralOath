"""Export a deterministic dungeon_config seed or upgrade to an explicitly chosen artifact."""
import argparse
import copy
import hashlib
import json
import os
import re
import sys
import uuid
from pathlib import Path

from Validate import ROOT, CATALOG, source_digest, validate
from EnemyConfig import validate_enemies


def source_monsters(enemies):
    errors=validate_enemies(enemies)
    if errors:raise ValueError('Invalid monster authoring source: '+'; '.join(errors))
    return json.loads((ROOT/'Config'/enemies['monsterCatalog']).read_text(encoding='utf-8-sig'))

def encoded_documents(catalog,enemies,monsters, *, historical_sets=False):
    errors = validate(catalog, enemies=enemies, historical_sets=historical_sets)
    errors.extend(validate_enemies(enemies,monster_catalog=monsters))
    if errors:
        raise ValueError("Invalid dungeon sources: " + "; ".join(errors))
    encoded = []
    for document in [catalog, enemies, monsters]:
        compact = json.dumps(document, ensure_ascii=False, sort_keys=True, separators=(",", ":"))
        encoded.append("CAST(CONVERT(0x" + compact.encode("utf-8").hex().upper() + " USING utf8mb4) AS JSON)")
    return encoded

def render_seed(catalog,enemies,monsters=None):
    encoded=encoded_documents(catalog,enemies,source_monsters(enemies) if monsters is None else monsters)
    return "INSERT INTO dungeon_config(realm_id,revision,catalog,enemies,monsters) VALUES('undying-memory',1,"+','.join(encoded)+");\n"

def render_wave_upgrade(catalog,enemies,monsters=None):
    values=encoded_documents(catalog,enemies,source_monsters(enemies) if monsters is None else monsters,
                             historical_sets=catalog == migration_documents("056DungeonWaves.sql")[0])
    # MySQL DDL is not transactional. Existing rows are initialized before the
    # final NOT NULL constraint. The four authoritative values change together
    # in one atomic UPDATE, without touching another realm's economy document.
    return ("ALTER TABLE dungeon_config ADD COLUMN monsters JSON NULL;\n"
        "UPDATE dungeon_config SET catalog=CASE WHEN realm_id='undying-memory' THEN "+values[0]+" ELSE catalog END,"
        "enemies=CASE WHEN realm_id='undying-memory' THEN "+values[1]+" ELSE enemies END,"
        "monsters="+values[2]+",revision=revision+1;\n"
        "ALTER TABLE dungeon_config MODIFY COLUMN monsters JSON NOT NULL;\n")


def migration_documents(name):
    baseline = ROOT / "Server/Host/Foundation/Migrations" / name
    values = re.findall(r"CONVERT\(0x([0-9A-F]+) USING utf8mb4\)", baseline.read_text(encoding="ascii"))
    return [json.loads(bytes.fromhex(value).decode("utf-8")) for value in values]


def installed_economy(catalog, original):
    if catalog == original:
        return True
    # Historical 058 and 066 also accept the exact economy shipped with 067.
    migration = ROOT / "Server/Host/Foundation/Migrations/067DungeonSets.sql"
    digest = hashlib.sha256((json.dumps(catalog, ensure_ascii=False, indent=2) + "\n").encode()).hexdigest()
    return migration.is_file() and migration.read_text(encoding="ascii").splitlines()[0] == "-- Catalog SHA256 " + digest


def stage_levels(catalog, enemies):
    formations = {row["id"]: row for row in enemies["formations"]}
    levels = {}
    for stage in catalog["stages"]:
        normal = [20, 35, 50, 65, 80, 95, 110][stage["difficulty"] - 1]
        for wave in formations[stage["enemyRef"]]["waves"]:
            for unit in wave["units"]:
                levels[unit["templateRef"]] = normal + (10 if wave["isBoss"] else 0)
    return levels


def render_level_upgrade(catalog, enemies, monsters=None):
    monsters = source_monsters(enemies) if monsters is None else monsters
    economy, _, registry = migration_documents("056DungeonWaves.sql")
    encoded_documents(catalog, enemies, monsters, historical_sets=catalog == economy)
    previous, = migration_documents("058DungeonBalance.sql")
    if not installed_economy(catalog, economy) or monsters != registry:
        raise ValueError("A level upgrade cannot change the economy or monster catalog.")
    levels = stage_levels(catalog, previous)
    for template in previous["templates"]:
        template["level"] = levels[template["id"]]
    if enemies != previous:
        raise ValueError("Only the reviewed per-stage template levels may change since 058.")

    # Match the ordered template IDs before using array offsets. JSON_SET preserves
    # the live realm's operator-tuned stats, wave data and all non-level fields.
    rows = enemies["templates"]
    edits = ",\n    ".join(f"'$.templates[{i}].level',{t['level']}" for i, t in enumerate(rows))
    ids = ",".join("'" + t["id"] + "'" for t in rows)
    target = ",".join(str(t["level"]) for t in rows)
    return ("UPDATE dungeon_config SET enemies=JSON_SET(enemies,\n    " + edits + "),revision=revision+1\n"
            "WHERE realm_id='undying-memory'\n"
            "  AND JSON_LENGTH(enemies,'$.templates')=" + str(len(rows)) + "\n"
            "  AND JSON_EXTRACT(enemies,'$.templates[*].id')=JSON_ARRAY(" + ids + ")\n"
            "  AND NOT (JSON_EXTRACT(enemies,'$.templates[*].level') <=> JSON_ARRAY(" + target + "));\n")


def validate_balance_scope(catalog, enemies, previous):
    """Support historical 056 tier splits and subsequent stats-only updates after 066."""
    balance = enemies["provenance"].get("balance")
    if not isinstance(balance, str) or not balance.strip():
        raise ValueError("The balance upgrade needs a nonempty provenance.balance.")
    installed, = migration_documents("058DungeonBalance.sql")
    levels = stage_levels(catalog, installed)
    if {t["id"]: t["level"] for t in enemies["templates"]} == levels:
        candidate = copy.deepcopy(enemies)
        candidate["provenance"]["balance"] = installed["provenance"]["balance"]
        for document in (candidate, installed):
            for template in document["templates"]:
                del template["stats"], template["level"]
        if candidate != installed:
            raise ValueError("A balance upgrade cannot change the installed wave or template layout.")
        return
    original = {row["id"]: row for row in previous["templates"]}
    if not original.keys() <= {row["id"] for row in enemies["templates"]}:
        raise ValueError("The balance upgrade cannot remove an original tier template.")

    # A category can split off its own budget for the same level and rank.
    # Map only those copies back before comparing all wave, unit and identity data.
    candidate = copy.deepcopy(enemies)
    for row in candidate["templates"]:
        source = original.get(re.sub(r"_[2-7]$", "", row["id"]))
        if not source or row["level"] != source["level"] or row["rank"] != source["rank"]:
            raise ValueError("Unknown or mismatched tier template: " + row["id"])
    candidate["templates"] = previous["templates"]
    candidate["provenance"]["balance"] = previous["provenance"]["balance"]
    for formation in candidate["formations"]:
        for wave in formation["waves"]:
            for unit in wave["units"]:
                unit["templateRef"] = re.sub(r"_[2-7]$", "", unit["templateRef"])
    if candidate != previous:
        raise ValueError("A balance upgrade cannot change waves, enemies or template tiers.")


def render_balance_upgrade(catalog, enemies, monsters=None):
    monsters = source_monsters(enemies) if monsters is None else monsters
    economy, previous, registry = migration_documents("056DungeonWaves.sql")
    if not installed_economy(catalog, economy) or monsters != registry:
        raise ValueError("A balance upgrade cannot change the dungeon economy or monster catalog.")
    encoded = encoded_documents(catalog, enemies, monsters, historical_sets=catalog == economy)[1]
    validate_balance_scope(catalog, enemies, previous)
    # DatabaseMigrator records its checksum after applying SQL. A retry in
    # between must not increment the revision a second time.
    return ("UPDATE dungeon_config JOIN (SELECT " + encoded + " AS next_enemies) AS patch ON TRUE\n"
            "SET enemies=patch.next_enemies,revision=revision+1\n"
            "WHERE realm_id='undying-memory' AND NOT (enemies <=> patch.next_enemies);\n")


def render_set_upgrade(catalog, enemies, monsters=None):
    monsters = source_monsters(enemies) if monsters is None else monsters
    encoded_documents(catalog, enemies, monsters)
    original, _, _ = migration_documents("056DungeonWaves.sql")
    render_level_upgrade(original, enemies, monsters)
    # The only permitted changes are the two pools and their authoring references.
    expected = copy.deepcopy(original)
    refs = expected["references"]
    refs["equipmentSets"] = catalog["references"]["equipmentSets"]
    for pin in expected["provenance"]["sourcePins"]:
        if pin["path"] == original["references"]["equipmentSets"]:
            pin["path"] = refs["equipmentSets"]
        path = ROOT / pin["path"]
        if pin["path"] not in (refs["equipmentSets"], refs["enhancementProfiles"]):
            # Other references must still match the historical bytes except for line endings.
            raw = path.read_bytes().replace(b"\r\n", b"\n")
            if pin["sha256"] not in (hashlib.sha256(raw).hexdigest(), hashlib.sha256(raw.replace(b"\n", b"\r\n")).hexdigest()):
                raise ValueError("Unexpected change to a non-equipment source: " + pin["path"])
        pin["sha256"] = source_digest(path)
    pools = {}
    for row in expected["types"]:
        kind = row["id"]
        if kind not in ("equipment", "accessory"):
            continue
        pool = next(t for t in catalog["types"] if t["id"] == kind)["equipmentSelection"]["sets"]
        row["equipmentSelection"]["sets"] = pool
        compact = json.dumps(pool, sort_keys=True, separators=(",", ":"))
        pools[kind] = "CAST(CONVERT(0x" + compact.encode().hex().upper() + " USING utf8mb4) AS JSON)"
    if expected != catalog:
        raise ValueError("A set upgrade cannot change any other dungeon economy values.")

    # Lookup by type even if the live realm reordered the rows. Never reset a tuned, expanded pool on retry.
    joins, edits, guards = [], [], []
    for kind in ("equipment", "accessory"):
        joins.append("JOIN JSON_TABLE(catalog,'$.types[*]' COLUMNS(pos FOR ORDINALITY,kind VARCHAR(32) PATH '$.id')) "
                     f"AS {kind} ON {kind}.kind='{kind}'")
        path = f"CONCAT('$.types[',{kind}.pos-1,'].equipmentSelection.sets')"
        edits.append(path + "," + pools[kind])
        guards.append(f"JSON_LENGTH(catalog,{path})=2")
        guards.append(f"JSON_CONTAINS(JSON_EXTRACT(catalog,CONCAT({path},'[*].id')),JSON_ARRAY('speed','critical'))")
    return ("UPDATE dungeon_config\n" + "\n".join(joins) + "\nSET catalog=JSON_SET(catalog,\n    "
            + ",\n    ".join(edits) + "),revision=revision+1\nWHERE realm_id='undying-memory'\n  AND "
            + "\n  AND ".join(guards) + ";\n")


def checked_output(path):
    """Only repository artifacts, or an explicit absolute D-drive output on Windows."""
    path = Path(path)
    if not str(path).isascii() or ".." in path.parts:
        raise ValueError("Output must use an ASCII path without parent traversal")
    lexical = Path(os.path.abspath(path if path.is_absolute() else ROOT / path))
    resolved = lexical.resolve()
    artifacts = ROOT / ".artifacts"
    if resolved.is_relative_to(ROOT) and not resolved.is_relative_to(artifacts.resolve()):
        raise ValueError("Resolved output must not target a product file")
    if lexical.is_relative_to(ROOT):
        if not lexical.is_relative_to(artifacts) or not resolved.is_relative_to(artifacts.resolve()):
            raise ValueError("Repository outputs must stay within .artifacts")
    elif not path.is_absolute() or os.name != "nt" or resolved.drive.upper() != "D:":
        raise ValueError("External outputs require an explicitly selected absolute D-drive path on Windows")
    if not str(resolved).isascii():
        raise ValueError("Resolved output path must remain ASCII")
    if os.name == "nt":
        if max(len(str(resolved)), len(str(resolved.parent / ("SeedTmp" + "0" * 12 + ".sql")))) >= 260:
            raise ValueError("Output or its temporary file exceeds the native Windows path limit")
        if any(":" in part for part in resolved.parts[1:]):
            raise ValueError("Alternate-stream output paths are forbidden")
    if any(len(part) > 255 for part in resolved.parts[1:]):
        raise ValueError("Output component exceeds the native file-name limit")
    return resolved


def write_seed(output, *, wave_upgrade=False, balance_upgrade=False, level_upgrade=False, set_upgrade=False):
    if sum((wave_upgrade, balance_upgrade, level_upgrade, set_upgrade)) > 1:
        raise ValueError("Choose only one upgrade mode.")
    output = checked_output(output)
    documents, pins = [], []
    for source in [CATALOG, CATALOG.with_name("Enemies.json")]:
        resolved = source.resolve()
        if not str(resolved).isascii() or not resolved.is_relative_to(ROOT):
            raise ValueError("Authoring sources must remain ASCII paths within the repository")
        raw = resolved.read_bytes()
        documents.append(json.loads(raw.decode("utf-8-sig")))
        pins.append(hashlib.sha256(raw).hexdigest())
    monster_path=(ROOT/'Config'/documents[1]['monsterCatalog']).resolve()
    if not str(monster_path).isascii() or not monster_path.is_relative_to((ROOT/'Config').resolve()):raise ValueError('Unsafe monster source path')
    monster_raw=monster_path.read_bytes();monsters=json.loads(monster_raw.decode('utf-8-sig'));monster_hash=hashlib.sha256(monster_raw).hexdigest()
    render = (render_set_upgrade if set_upgrade else render_level_upgrade if level_upgrade else render_balance_upgrade if balance_upgrade
              else render_wave_upgrade if wave_upgrade else render_seed)
    sql = "-- Catalog SHA256 " + pins[0] + "\n-- Enemies SHA256 " + pins[1] + "\n-- Monsters SHA256 "+monster_hash+"\n" + render(*documents,monsters)
    output.parent.mkdir(parents=True, exist_ok=True)
    temporary = output.with_name("SeedTmp" + uuid.uuid4().hex[:12] + ".sql")
    created = False
    try:
        with temporary.open("xb") as handle:
            created = True
            handle.write(sql.encode("ascii"))
            handle.flush()
            os.fsync(handle.fileno())
        os.replace(temporary, output)
    finally:
        if created:
            temporary.unlink(missing_ok=True)
    return {"output": str(output), "catalogSha256": pins[0], "enemiesSha256": pins[1],
            "monsterCatalogSha256":monster_hash,"waveUpgrade":wave_upgrade,"balanceUpgrade":balance_upgrade,"levelUpgrade":level_upgrade,"setUpgrade":set_upgrade,
            "bytes": len(sql), "sqlSha256": hashlib.sha256(sql.encode("ascii")).hexdigest()}


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--output", required=True, type=Path, help="Explicit ASCII .artifacts or absolute D-drive output; never a product migration")
    mode = parser.add_mutually_exclusive_group()
    mode.add_argument('--wave-upgrade',action='store_true',help='Export schema-two atomic configuration upgrade and its new monster column.')
    mode.add_argument('--balance-upgrade',action='store_true',help='Export only the reviewed enemy balance changes since 056 for undying-memory.')
    mode.add_argument('--level-upgrade',action='store_true',help='Export only the 98 reviewed enemy template level changes since 058.')
    mode.add_argument('--set-upgrade',action='store_true',help='Replace the two legacy equipment set pools, preserving other dungeon tuning.')
    args = parser.parse_args()
    try:
        result = write_seed(args.output, wave_upgrade=args.wave_upgrade, balance_upgrade=args.balance_upgrade, level_upgrade=args.level_upgrade, set_upgrade=args.set_upgrade)
        print(json.dumps({"valid": True, **result}, ensure_ascii=True, indent=2))
        return 0
    except (ValueError, OSError) as error:
        print(json.dumps({"valid": False, "errors": [str(error)]}, ensure_ascii=True, indent=2))
        return 1


if __name__ == "__main__":
    sys.exit(main())
