"""Read-only dungeon catalog validation; standard library only."""
import argparse
import csv
import hashlib
import json
import re
import sys
from pathlib import Path

from EnemyConfig import validate_enemies

ROOT = Path(__file__).resolve().parents[2]
CATALOG = ROOT / "Config/Dungeons/Catalog.json"
SCHEMA = ROOT / "Config/Dungeons/Schema.json"
TYPE_IDS = {"equipment", "accessory", "equipment_stone", "accessory_stone", "gold", "penguin", "spirit_flower", "artifact_stone"}
ARTIFACT_STONES = ("lesserCharm", "greaterCharm", "epicCharm")
SLOTS = {"equipment": {"weapon", "helmet", "armor", "boots"}, "accessory": {"necklace", "ring"}}


def read_json(path):
    return json.loads(Path(path).read_text(encoding="utf-8-sig"))


def digest(value):
    return hashlib.sha256(json.dumps(value, sort_keys=True, separators=(",", ":")).encode()).hexdigest()


def source_digest(path):
    # Match Git's LF representation even after a Windows generator emitted CRLF.
    return hashlib.sha256(path.read_bytes().replace(b"\r\n", b"\n")).hexdigest()


def source_path(root, value):
    """All references are relative to the owning repository; never accept outside sources."""
    path = Path(value)
    if not value.isascii() or "\\" in value or path.is_absolute() or ":" in value or ".." in path.parts:
        raise ValueError("Source path must be ASCII, repository-relative and contained: " + value)
    resolved = (root / path).resolve()
    if not resolved.is_relative_to(root.resolve()):
        raise ValueError("Source path escapes repository: " + value)
    return resolved


def schema_errors(value, rule, schema, at="catalog"):
    """Evaluate the deliberately small JSON-Schema vocabulary used by Schema.json."""
    if "$ref" in rule:
        return schema_errors(value, schema["$defs"][rule["$ref"].split("/")[-1]], schema, at)
    if "anyOf" in rule:
        return [] if any(not schema_errors(value, r, schema, at) for r in rule["anyOf"]) else [at+": invalid nullable value"]
    kinds = {"object":dict, "array":list, "string":str, "integer":int, "null":type(None)}
    kind = rule.get("type")
    if kind and (type(value) is not kinds[kind]):
        return [at+": expected "+kind]
    errors = []
    if "const" in rule and json.dumps(value,sort_keys=True) != json.dumps(rule["const"],sort_keys=True):
        errors.append(at+": constant differs")
    if "enum" in rule and value not in rule["enum"]:
        errors.append(at+": unknown value")
    if type(value) is int and (value < rule.get("minimum", value) or value > rule.get("maximum", value)):
        errors.append(at+": integer outside bounds")
    if isinstance(value, str):
        if len(value) < rule.get("minLength", 0) or len(value) > rule.get("maxLength", len(value)) or ("pattern" in rule and not re.fullmatch(rule["pattern"], value)):
            errors.append(at+": invalid text or ASCII identifier")
    if isinstance(value, dict) and kind == "object":
        props = rule["properties"]
        errors += [at+": missing "+key for key in rule["required"] if key not in value]
        errors += [at+": unknown field "+key for key in value if key not in props]
        for key in value.keys() & props.keys():
            errors += schema_errors(value[key], props[key], schema, at+"."+key)
    if isinstance(value, list) and kind == "array":
        if len(value) < rule.get("minItems", 0) or len(value) > rule.get("maxItems", len(value)):
            errors.append(at+": invalid row count")
        for index, row in enumerate(value):
            errors += schema_errors(row, rule["items"], schema, f"{at}[{index}]")
    return errors


def materials(catalog, root=ROOT):
    path = source_path(root, catalog["references"]["enhancementMaterials"])
    with path.open(encoding="utf-8-sig", newline="") as handle:
        return {r["id"]: {"slots":set(r["slots"].split("|")), "experience":int(r["experience"]),
                          "goldPerUnit":int(r["goldPerUnit"])} for r in csv.DictReader(handle)}


# root 为仓库根路径。返回神器石经验字典、累计经验数组和每点金币，仿真与目录校验共用游戏服数据。
def artifact_costs(root=ROOT):
    source = read_json(source_path(root, "Assets/Game/Modules/Home/Configs/ArtifactCatalog.json"))
    xp, levels, price = source["charmExperience"], source["experienceByLevel"], source["goldPerExperience"]
    if not (len(xp) == len(ARTIFACT_STONES) and len(levels) == 31 and levels[0] == 0
            and type(price) is int and price > 0 and all(type(n) is int for n in xp + levels)
            and all(b > a for a, b in zip([0] + xp, xp)) and all(b > a for a, b in zip(levels, levels[1:]))):
        raise ValueError("Invalid artifact enhancement values")
    registry = read_json(source_path(root, "Config/Mail/Catalog.json"))["resources"]
    if not set(ARTIFACT_STONES).issubset(r["key"] for r in registry if r["kind"] == "material"):
        raise ValueError("Artifact stone is missing from the material registry")
    return dict(zip(ARTIFACT_STONES, xp, strict=True)), levels, price


# 校验目录。catalog 为关卡字典，root 和 catalog_path 指定仓库及配置路径，verify_sources 检查素材摘要。
# enemies 为可选阵容字典。historical_sets 还原旧套装，historical_stages 和 historical_types 分别回放 49 和 56 关。
# 返回 list[str] 错误列表。普通校验固定要求现行八类全部 64 关。
def validate(catalog, root=ROOT, *, catalog_path=CATALOG, verify_sources=False, enemies=None,
             historical_sets=False, historical_stages=False, historical_types=False):
    schema = read_json(SCHEMA)
    legacy = historical_stages or historical_types
    required_types = TYPE_IDS - {"artifact_stone"} if legacy else TYPE_IDS
    if legacy:
        for key, count in (("types", 7), ("stages", 49 if historical_stages else 56),
                           ("equipmentDropTables", 7 if historical_stages else 8)):
            schema["properties"][key].update(minItems=count, maxItems=count)
    errors = schema_errors(catalog, schema, schema)
    if errors:
        return errors
    def require(condition, message):
        if not condition:
            errors.append(message)
    def index(rows, label):
        mapping = {r["id"]:r for r in rows}
        require(len(mapping)==len(rows), label+": duplicate id")
        return mapping
    try:
        pins = catalog["provenance"]["sourcePins"]
        require(len({p["path"] for p in pins})==len(pins), "sourcePins: duplicate path")
        pin_paths = {p["path"] for p in pins}
        for pin in pins:
            path = source_path(root, pin["path"])
            if verify_sources:
                require(path.is_file() and source_digest(path)==pin["sha256"], "Source pin differs: "+pin["path"])
        for path in catalog["references"].values():
            require(source_path(root, path).is_file(), "Missing source: "+path)
            if verify_sources:
                require(path in pin_paths, "Unpinned source: "+path)
        if verify_sources:
            require(catalog["provenance"]["equipmentSpec"]["sha256"]==schema["x-sourceSpecificationSha256"], "Original source identity differs")
            require(digest([t for t in catalog["equipmentDropTables"] if t["id"] != "drop_starter"])==schema["x-originalEquipmentDropSha256"], "Original level-grade probabilities differ")
        known_materials = materials(catalog, root)
        seed = source_path(root, catalog["references"]["heroMaterials"]).read_text(encoding="utf-8-sig")
        known = {"gold": ("currency", None), "reforge_crystal": ("reforge", None)}
        for family, suffix in [("equipment_stone", "e"), ("accessory_stone", "j")]:
            for tier, code in enumerate([2,4,6], 1):
                ident = f"ma_est{code}{suffix}"
                require(ident in known_materials and known_materials[ident]["slots"]==SLOTS[family.removesuffix("_stone")], "Stone family source differs: "+ident)
                known[ident] = (family, tier)
        for family, ids, category in [("penguin", ["ma_m8011","ma_m8021","ma_m8031"], "level"),
                                      ("spirit_flower", ["ma_elemental_1","ma_elemental_2","ma_elemental_3"], "promote")]:
            for tier, ident in enumerate(ids, 1):
                require(f"('{ident}','material','{category}'" in seed, "Unknown source material: "+ident)
                known[ident] = (family,tier)
        if not legacy:
            xp, _, _ = artifact_costs(root)
            for tier, key in enumerate(xp, 1):
                known[key] = ("artifact_stone", tier)
        identities = index(catalog["rewardIdentities"], "rewardIdentities")
        # 056～096 迁移内嵌目录早于装备重铸。缺失的材料仍不能在关卡中引用。
        if legacy and "reforge_crystal" not in identities:
            del known["reforge_crystal"]
        require({k:(v["family"],v["tier"]) for k,v in identities.items()}==known, "Reward identity mapping differs; unknown or unallocated materials are forbidden")
        if historical_sets:
            allowed = {"speed", "critical"}  # Only for replaying the original migrations.
        else:
            rules = catalog["references"]["equipmentSets"]
            if rules != "Config/Equipment/EnhanceRules.json":
                raise ValueError("The equipment set registry must use the enhancement source")
            ids = read_json(source_path(root, rules))["allowedSets"]
            allowed = set(ids)
            require(allowed and len(allowed) == len(ids), "Invalid equipment set registry")
            require(all(re.fullmatch("[a-z][a-z0-9_]{0,20}", key) for key in ids), "Set key exceeds the dungeon template limit")
        types = index(catalog["types"], "types")
        require(set(types) == required_types, "Missing or unexpected dungeon types")
        for ident, typ in types.items():
            selection = typ["equipmentSelection"]
            if ident not in SLOTS:
                require(selection is None, "Non-equipment type has an equipment selection: "+ident)
                continue
            require(selection is not None, "Equipment selection missing: "+ident)
            if selection is None:
                continue
            for key, expected in [("slots", SLOTS[ident]), ("sets", allowed)]:
                rows = selection[key]
                require(len({r["id"] for r in rows})==len(rows) and {r["id"] for r in rows}==expected, "Unknown or missing "+key+": "+ident)
                require(sum(r["weightBp"] for r in rows)==10000, "Selection weights must total 10000: "+ident+"."+key)
        tables = index(catalog["equipmentDropTables"], "equipmentDropTables")
        for ident, table in tables.items():
            require(sum(r["probabilityBp"] for r in table["rows"])==10000, "Drop probabilities must total 10000: "+ident)
            require(len({(r["itemLevel"],r["grade"]) for r in table["rows"]})==len(table["rows"]), "Duplicate level-grade row: "+ident)
        stages = index(catalog["stages"], "stages")
        require(all(a < b for a, b in zip(catalog["unlocks"], catalog["unlocks"][1:])), "Unlock metadata must be strictly increasing")
        for typ in required_types:
            ordered = sorted((s for s in stages.values() if s["typeId"] == typ), key=lambda s: s["difficulty"])
            if not historical_stages and ordered:
                starter, *ordered = ordered
                require(starter["difficulty"] == 0 and starter["unlockRank"] == 1 and starter["id"] == typ+"_starter",
                        "Rank-one starter missing or renamed: " + typ)
            require([s["difficulty"] for s in ordered] == list(range(1, 8)), "Every type must retain all seven difficulties: " + typ)
            require(all(a["unlockRank"] < b["unlockRank"] for a, b in zip(ordered, ordered[1:])), "Rank gates must increase by difficulty: " + typ)
        owner = Path(catalog_path)
        owner = owner if owner.is_absolute() else root / owner
        enemy_path = owner.resolve().with_name("Enemies.json")
        if enemies is None and (enemy_path.is_file() or any(s["enemyRef"] is not None for s in stages.values())):
            if not str(enemy_path).isascii() or enemy_path.resolve().parent != enemy_path.parent:
                raise ValueError("Enemy source must be an ASCII sibling file, not an external link")
            enemies = read_json(enemy_path)
        enemy_formations = set()
        if enemies is not None:
            enemy_errors = validate_enemies(enemies,root=root)
            errors.extend(enemy_errors)
            if not enemy_errors:
                enemy_formations = {f["id"] for f in enemies["formations"]}
        for ident, stage in stages.items():
            typ, rank = stage["typeId"], stage["unlockRank"]
            require(typ in types, "Unknown type: "+ident)
            rewards = stage["fixedRewards"]
            chance = stage.get("chanceRewards")
            if chance:
                require(typ == "equipment" and (ident, stage["difficulty"]) in (("equipment_50", 6), ("equipment_60", 7))
                        and not rewards and "reforge_crystal" in identities,
                        "Chance rewards require a high equipment stage without fixed materials: " + ident)
            require(len({r["id"] for r in rewards})==len(rewards), "Duplicate fixed reward: "+ident)
            for reward in rewards:
                item = identities.get(reward["id"])
                require(item is not None and item["family"]==("currency" if typ=="gold" else "reforge" if typ in SLOTS else typ), "Unknown or wrong-family fixed reward: "+ident)
            if typ in SLOTS:
                require(stage["equipmentDropTableId"] in tables, "Equipment reward/table differs: "+ident)
                rows = tables[stage["equipmentDropTableId"]]["rows"]
                require(not (rewards or chance) or any(row["itemLevel"] == 85 and row["probabilityBp"] > 0 for row in rows),
                        "Reforge material requires a level 85 drop: "+ident)
            else:
                require(1 <= len(rewards) <= 3 and stage["equipmentDropTableId"] is None, "Fixed reward missing or unexpected equipment table: "+ident)
            if typ == "artifact_stone":
                require(stage["enemyRef"] == ident, "Artifact stone requires its own formation: "+ident)
            require(stage["enemyRef"] is None or stage["enemyRef"] in enemy_formations, "Unresolved enemy formation: "+ident)
    except (ValueError, OSError, KeyError, TypeError) as exc:
        errors.append(str(exc))
    return errors


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--catalog", type=Path, default=CATALOG)
    parser.add_argument("--verify-sources", action="store_true", help="Audit historical source hashes and original distribution; not a runtime tuning gate")
    args = parser.parse_args()
    try:
        path = args.catalog if args.catalog.is_absolute() else ROOT / args.catalog
        if not str(path.resolve()).isascii():
            raise ValueError("Catalog source path must be ASCII")
        catalog = read_json(path)
        errors = validate(catalog, catalog_path=path, verify_sources=args.verify_sources)
        document = catalog if isinstance(catalog,dict) else {}
        result = {"valid":not errors,"errors":errors,"schema":document.get("schema"),
                  "types":len(document.get("types",[])) if isinstance(document.get("types",[]),list) else 0,
                  "stages":len(document.get("stages",[])) if isinstance(document.get("stages",[]),list) else 0,
                  "catalogSha256":hashlib.sha256(path.read_bytes()).hexdigest(),
                  "serverIntegrated":False,"battleIntegrated":False}
    except (OSError, ValueError) as exc:
        result = {"valid":False,"errors":[str(exc)]}
    print(json.dumps(result,ensure_ascii=False,indent=2))
    return 0 if result["valid"] else 1


if __name__ == "__main__":
    sys.exit(main())
