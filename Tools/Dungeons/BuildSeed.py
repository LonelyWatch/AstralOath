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


# catalog 和 enemies 为当前两个作者字典。返回两个独立副本，只供复算 096 及以前的迁移，保留当时的金币数量和字段顺序。
def legacy_dungeons(catalog, enemies):
    source, roster = copy.deepcopy((catalog, enemies))
    if len(source["stages"]) == 64:
        if (not isinstance(roster, dict) or any(not isinstance(roster.get(key), list) or
                not all(isinstance(row, dict) and isinstance(row.get("id"), str) for row in roster[key])
                for key in ("templates", "formations")) or
                len(roster["templates"]) != 116 or len(roster["formations"]) != 64 or
                any(not row["id"].endswith("_8") for row in roster["templates"][100:]) or
                any(not row["id"].startswith("artifact_stone_") for row in roster["formations"][56:])):
            raise ValueError("Cannot verify the previous economy or monster catalog without the eight artifact stages.")
        del roster["templates"][100:]
        del roster["formations"][56:]
        source["types"] = [t for t in source["types"] if t["id"] != "artifact_stone"]
        source["stages"] = [s for s in source["stages"] if s["typeId"] != "artifact_stone"]
        for stage in source["stages"]:
            if stage["typeId"] == "gold":
                reward, = stage["fixedRewards"]
                if reward["id"] != "gold" or reward["quantity"] % 2:
                    raise ValueError("Unexpected doubled gold reward.")
                reward["quantity"] //= 2
    source["rewardIdentities"] = [r for r in source["rewardIdentities"] if r["family"] not in ("artifact_stone", "reforge")]
    for stage in source["stages"]:
        stage.pop("chanceRewards", None)
        if stage["typeId"] in ("equipment", "accessory") and stage["fixedRewards"] in (
                [{"id": "reforge_crystal", "quantity": 4}], [{"id": "reforge_crystal", "quantity": 8}]):
            stage["fixedRewards"] = []
    return source, roster


def source_monsters(enemies):
    errors=validate_enemies(enemies)
    if errors:raise ValueError('Invalid monster authoring source: '+'; '.join(errors))
    return json.loads((ROOT/'Config'/enemies['monsterCatalog']).read_text(encoding='utf-8-sig'))

# catalog、enemies、monsters 为 dict 副本、敌方及怪物表，historical_sets 为 bool 旧套装校验开关。
# 返回 list[str]，含已验证的三段 SQL JSON 表达式。
def encoded_documents(catalog,enemies,monsters, *, historical_sets=False):
    errors = validate(catalog, enemies=enemies, historical_sets=historical_sets, historical_stages=historical_sets or len(catalog.get("stages", [])) == 49,
                      historical_types=len(catalog.get("stages", [])) == 56)
    errors.extend(validate_enemies(enemies,monster_catalog=monsters))
    if errors:
        raise ValueError("Invalid dungeon sources: " + "; ".join(errors))
    encoded = []
    for document in [catalog, enemies, monsters]:
        compact = json.dumps(document, ensure_ascii=False, sort_keys=True, separators=(",", ":"))
        encoded.append("CAST(CONVERT(0x" + compact.encode("utf-8").hex().upper() + " USING utf8mb4) AS JSON)")
    return encoded

def render_seed(catalog,enemies,monsters=None):
    registry = source_monsters(enemies) if monsters is None else monsters
    encoded=encoded_documents(catalog,enemies,dungeon_registry(registry))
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


# 参数 document 为配置字典。返回 str，按作者文件的 UTF-8、缩进与末尾换行计算历史迁移头使用的摘要。
def document_digest(document):
    return hashlib.sha256((json.dumps(document, ensure_ascii=False, indent=2) + "\n").encode()).hexdigest()


# 无参数。返回二元组 (dict 敌阵, dict 怪物目录)，由已发布迁移恢复 091 时的属性、顺序和注册表，避免对当前数值重复乘倍率。
def before_bosses():
    economy, _, monsters = migration_documents("056DungeonWaves.sql")
    previous, = migration_documents("058DungeonBalance.sql")
    levels = stage_levels(economy, previous)
    for row in previous["templates"]:
        row["level"] = levels[row["id"]]
    _, starter = migration_documents("080DungeonStarter.sql")
    for field, rows in starter.items():
        previous[field].extend(rows)
    # 迁移中的 JSON 对象键按字母排序，重建作者文件时按当时的字段顺序输出，便于复核原摘要。
    keys = ("schema provenance balance presentation waveReference summoning monsterCatalog definitions templates formations "
            "id definitionId nameKey formId presentationId element skillIds level rank stats attack maxHealth defense speed "
            "critChanceBp critDamageBp effectivenessBp effectResistanceBp waves isBoss units slot definitionRef templateRef").split()
    # value 为任意 JSON 节点。返回同结构的字典、数组或原子值，仅调整对象键顺序。
    def ordered(value):
        if isinstance(value, dict):
            return {key: ordered(value[key]) for key in sorted(value, key=keys.index)}
        if isinstance(value, list):
            return [ordered(entry) for entry in value]
        return value
    previous = ordered(previous)
    if document_digest(previous) != "d423134fe183cc1612422054ae8a516768fd223aee20332b1c05678334ff9300":
        raise ValueError("Historical dungeon roster does not match migration 091.")
    return previous, monsters


# catalog、enemies 和 monsters 是本期三个配置字典。返回 (dict, dict)，将本期完整敌阵投影回原始版本，仅供历史导出。
def historical_roster(catalog, enemies, monsters):
    if len(catalog["stages"]) == 56 and any(len(row["waves"]) == 3 for row in enemies["formations"]):
        from AuthorWaves import compose
        if enemies != compose(catalog, monsters):
            raise ValueError("Unexpected dungeon changes outside reviewed boss and guard waves.")
        return before_bosses()
    return enemies, monsters


# 只还原副本配置的召唤曲线，保持共享战斗目录和已冻结对局的规则标识不变。
def dungeon_registry(monsters):
    _, original, _, boosted = migration_documents("092DungeonBoss.sql")
    if monsters["statProfiles"] != boosted["statProfiles"]:
        raise ValueError("Unexpected changes in the shared summon profiles.")
    return dict(monsters, statProfiles=original["statProfiles"])


def boosted_roster(catalog, monsters):
    from AuthorWaves import compose
    tuning = json.loads(CATALOG.with_name("BossWaves.json").read_text(encoding="utf-8"))
    return compose(catalog, monsters, dict(tuning, statPercent=120))


# 参数 catalog、enemies 是最新关卡与敌阵字典，monsters 是可选独立怪物目录字典。返回 str，仅原子升级受支持旧配置。
def render_boss_upgrade(catalog, enemies, monsters=None):
    monsters = source_monsters(enemies) if monsters is None else monsters
    old, prior_registry = historical_roster(catalog, enemies, monsters)
    if old == enemies or prior_registry == monsters:
        raise ValueError("No reviewed boss upgrade found.")
    _, updated, registry = encoded_documents(catalog, boosted_roster(catalog, monsters), monsters)
    _, baseline, prior = encoded_documents(catalog, old, prior_registry)
    # 按模板 ID 连接并保留运营人员调过的数值，即使是同一模板内的另一属性也分别判断。
    updates = []
    for field in old["templates"][0]["stats"]:
        path = f"'$.stats.{field}'"
        updates.append(f"{path},IF(JSON_EXTRACT(t.item,{path})=JSON_EXTRACT(o.item,{path}),"
                       f"JSON_EXTRACT(n.item,{path}),JSON_EXTRACT(t.item,{path}))")
    changes = ",\n                      ".join(updates)
    return f"""UPDATE dungeon_config AS dest
JOIN (
    SELECT src.realm_id, src.revision, t.pos, cfg.bosses, cfg.registry,
           COUNT(*) OVER (PARTITION BY src.realm_id) AS matches_found,
           JSON_ARRAYAGG(JSON_SET(t.item,
                      {changes}))
               OVER (PARTITION BY src.realm_id ORDER BY t.pos
                     ROWS BETWEEN UNBOUNDED PRECEDING AND UNBOUNDED FOLLOWING) AS templates
    FROM dungeon_config AS src
    JOIN (SELECT {baseline} AS original, {prior} AS previous_registry,
                 {updated} AS bosses, {registry} AS registry) AS cfg ON TRUE
    JOIN JSON_TABLE(src.enemies,'$.templates[*]' COLUMNS(
        pos FOR ORDINALITY, item JSON PATH '$', name VARCHAR(80) PATH '$.id')) AS t ON TRUE
    JOIN JSON_TABLE(cfg.original,'$.templates[*]' COLUMNS(
        item JSON PATH '$', name VARCHAR(80) PATH '$.id')) AS o ON BINARY t.name=BINARY o.name
    JOIN JSON_TABLE(cfg.bosses,'$.templates[*]' COLUMNS(
        item JSON PATH '$', name VARCHAR(80) PATH '$.id')) AS n ON BINARY t.name=BINARY n.name
    WHERE src.realm_id='undying-memory' AND src.monsters=cfg.previous_registry
      AND JSON_REMOVE(src.enemies,'$.templates')=JSON_REMOVE(cfg.original,'$.templates')
      AND JSON_LENGTH(src.enemies,'$.templates')=JSON_LENGTH(cfg.original,'$.templates')
) AS patch ON dest.realm_id=patch.realm_id AND dest.revision=patch.revision AND patch.pos=1
SET dest.enemies=JSON_SET(patch.bosses,'$.templates',patch.templates),
    dest.monsters=patch.registry, dest.revision=dest.revision+1
WHERE patch.matches_found=JSON_LENGTH(patch.bosses,'$.templates');
"""


# 096 只改仍为旧默认值的字段。模板按 ID、召唤物按等级定位，保留运营调整和数组原序。
def render_stat_upgrade(catalog, enemies, monsters=None):
    from EnemyConfig import STAT_BOUNDS
    monsters = source_monsters(enemies) if monsters is None else monsters
    registry = dungeon_registry(monsters)
    encoded_documents(catalog, enemies, registry)
    _, _, before, previous = migration_documents("092DungeonBoss.sql")
    if (document_digest(enemies) != "44bc594632c07d96e3a9d3d48f22a6dda8d6b146903062652510fd736a9b35e8" or
            before != boosted_roster(catalog, monsters) or previous != monsters):
        raise ValueError("Only the original dungeon stat budget can be restored.")
    templates = [[a["id"], a["stats"], b["stats"]]
                 for a, b in zip(before["templates"], enemies["templates"], strict=True)]
    anchors = [[a["level"], a, b] for a, b in zip(previous["statProfiles"][0]["anchors"],
                                                 registry["statProfiles"][0]["anchors"], strict=True)]

    def patch(rows, summons=False):
        data = json.dumps(rows, sort_keys=True, separators=(",", ":")).encode().hex().upper()
        prefix = "$." if summons else "$.stats."
        path = "src.enemies,'$.templates[*]'"
        join = ""
        extra = ""
        key = "id"
        if summons:
            key = "level"
            extra = "p.profile_pos, "
            join = """JOIN JSON_TABLE(src.monsters,'$.statProfiles[*]' COLUMNS(
        profile_pos FOR ORDINALITY, profile_id VARCHAR(80) PATH '$.id', anchors JSON PATH '$.anchors'
    )) AS p ON BINARY p.profile_id=BINARY 'normal'
    """
            path = "p.anchors,'$[*]'"
        updates = []
        for field in STAT_BOUNDS:
            attr = f"'{prefix}{field}'"
            updates.append(f"{attr},IF(JSON_EXTRACT(t.item,{attr})=JSON_EXTRACT(x.old_stats,'$.{field}'),"
                           f"JSON_EXTRACT(x.new_stats,'$.{field}'),JSON_EXTRACT(t.item,{attr}))")
        changes = ",\n                    ".join(updates)
        return f"""SELECT src.realm_id, src.revision, {extra}t.pos,
        JSON_ARRAYAGG(IF(x.lookup_id IS NULL,t.item,JSON_SET(t.item,
                    {changes})))
            OVER (PARTITION BY src.realm_id ORDER BY t.pos
                  ROWS BETWEEN UNBOUNDED PRECEDING AND UNBOUNDED FOLLOWING) AS items
    FROM dungeon_config AS src
    {join}JOIN JSON_TABLE({path} COLUMNS(
        pos FOR ORDINALITY, item JSON PATH '$', lookup_id VARCHAR(128) PATH '$.{key}')) AS t ON TRUE
    LEFT JOIN JSON_TABLE(CAST(CONVERT(0x{data} USING utf8mb4) AS JSON),'$[*]' COLUMNS(
        lookup_id VARCHAR(128) PATH '$[0]', old_stats JSON PATH '$[1]', new_stats JSON PATH '$[2]')) AS x
        ON BINARY t.lookup_id=BINARY x.lookup_id
    WHERE src.realm_id='undying-memory'"""

    return f"""UPDATE dungeon_config AS dest
JOIN (
    {patch(templates)}
) AS e ON dest.realm_id=e.realm_id AND dest.revision=e.revision AND e.pos=1
JOIN (
    {patch(anchors, True)}
) AS a ON dest.realm_id=a.realm_id AND dest.revision=a.revision AND a.pos=1
SET dest.enemies=JSON_SET(dest.enemies,'$.templates',e.items),
    dest.monsters=JSON_SET(dest.monsters,CONCAT('$.statProfiles[',a.profile_pos-1,'].anchors'),a.items),
    dest.revision=dest.revision+1
WHERE JSON_EXTRACT(dest.enemies,'$.templates')<>e.items
   OR JSON_EXTRACT(dest.monsters,CONCAT('$.statProfiles[',a.profile_pos-1,'].anchors'))<>a.items;
"""


# catalog 是当前目录，返回独立的 dict。按关卡恢复 094 之前已发布的材料奖励，其他编辑仍交由历史摘要校验。
def before_rewards(catalog):
    original = {s["id"]: s["fixedRewards"] for s in migration_documents("056DungeonWaves.sql")[0]["stages"]}
    result = copy.deepcopy(catalog)
    for s in result["stages"]:
        last = {"equipment_stone": 4, "accessory_stone": 4, "penguin": 3, "spirit_flower": 2}.get(s["typeId"], 0)
        if 1 <= s["difficulty"] <= last:
            s["fixedRewards"] = original[s["id"]]
    return result


# catalog、enemies 为关卡及敌阵字典，monsters 为可选怪物字典。返回 str，只替换仍用旧默认奖励的材料关。
def render_reward_upgrade(catalog, enemies, monsters=None):
    encoded_documents(catalog, enemies, source_monsters(enemies) if monsters is None else monsters)
    before = before_rewards(catalog)
    baseline = ROOT / "Server/Host/Foundation/Migrations/092DungeonBoss.sql"
    if baseline.read_text(encoding="ascii").splitlines()[0] != "-- Catalog SHA256 " + document_digest(before):
        raise ValueError("Unexpected changes outside initial material rewards.")
    changes = [[s["id"], old["fixedRewards"], s["fixedRewards"]]
               for old, s in zip(before["stages"], catalog["stages"], strict=True)
               if s["fixedRewards"] != old["fixedRewards"]]
    if not changes:
        raise ValueError("No material reward changes.")
    patch = json.dumps(changes, separators=(",", ":")).encode().hex().upper()
    return f"""UPDATE dungeon_config AS dest
JOIN (
    SELECT src.realm_id, src.revision, s.pos,
        COUNT(x.stage_id) OVER (PARTITION BY src.realm_id) AS changed,
        JSON_ARRAYAGG(CASE WHEN x.stage_id IS NULL THEN s.stage
                           ELSE JSON_SET(s.stage,'$.fixedRewards',x.new_rewards) END)
            OVER (PARTITION BY src.realm_id ORDER BY s.pos
                  ROWS BETWEEN UNBOUNDED PRECEDING AND UNBOUNDED FOLLOWING) AS stages
    FROM dungeon_config AS src
    JOIN JSON_TABLE(src.catalog,'$.stages[*]' COLUMNS(
        pos FOR ORDINALITY, stage JSON PATH '$', stage_id VARCHAR(128) PATH '$.id')) AS s ON TRUE
    LEFT JOIN JSON_TABLE(CAST(CONVERT(0x{patch} USING utf8mb4) AS JSON),'$[*]' COLUMNS(
        stage_id VARCHAR(128) PATH '$[0]', old_rewards JSON PATH '$[1]', new_rewards JSON PATH '$[2]')) AS x
        ON CAST(s.stage_id AS BINARY)=CAST(x.stage_id AS BINARY)
           AND JSON_EXTRACT(s.stage,'$.fixedRewards')=x.old_rewards
    WHERE src.realm_id='undying-memory'
) AS patch ON dest.realm_id=patch.realm_id AND dest.revision=patch.revision AND patch.pos=1
SET dest.catalog=JSON_SET(dest.catalog,'$.stages',patch.stages), dest.revision=dest.revision+1
WHERE patch.changed>0;
"""


# 参数 catalog 为副本目录字典。返回独立的 dict，还原 056 和 080 时的账号经验与材料奖励，用于重建历史迁移。
def catalog_before_xp(catalog):
    prior = {s["id"]: s["accountExperience"] for name in ("056DungeonWaves.sql", "080DungeonStarter.sql")
             for s in migration_documents(name)[0]["stages"]}
    result = before_rewards(catalog)
    for stage in result["stages"]:
        if stage["id"] not in prior:
            raise ValueError("Unknown stage in the 080 baseline: " + stage["id"])
        stage["accountExperience"] = prior[stage["id"]]
    return result


# catalog、enemies 为当前关卡和敌阵字典，monsters 为可选怪物字典。返回 str，仅按关卡 ID 和旧默认值调整账号经验。
def render_xp_upgrade(catalog, enemies, monsters=None):
    encoded_documents(catalog, enemies, source_monsters(enemies) if monsters is None else monsters)
    before = catalog_before_xp(catalog)
    baseline = ROOT / "Server/Host/Foundation/Migrations/080DungeonStarter.sql"
    digest = document_digest(before)
    if baseline.read_text(encoding="ascii").splitlines()[0] != "-- Catalog SHA256 " + digest:
        raise ValueError("An XP upgrade cannot change other dungeon economy values.")
    changes = [[s["id"], old["accountExperience"], s["accountExperience"]]
               for old, s in zip(before["stages"], catalog["stages"], strict=True)
               if s["accountExperience"] != old["accountExperience"]]
    if not changes:
        raise ValueError("No dungeon account experience changes.")
    patch = json.dumps(changes, separators=(",", ":")).encode().hex().upper()
    # 按运营库中的原顺序聚合，整行一次提交。未命中或重复执行时不改变版本号。
    return f"""UPDATE dungeon_config AS dest
JOIN (
    SELECT src.realm_id, src.revision, s.pos,
        COUNT(x.stage_id) OVER (PARTITION BY src.realm_id) AS changed,
        JSON_ARRAYAGG(CASE WHEN x.stage_id IS NULL THEN s.stage
                           ELSE JSON_SET(s.stage,'$.accountExperience',x.new_xp) END)
            OVER (PARTITION BY src.realm_id ORDER BY s.pos
                  ROWS BETWEEN UNBOUNDED PRECEDING AND UNBOUNDED FOLLOWING) AS stages
    FROM dungeon_config AS src
    JOIN JSON_TABLE(src.catalog,'$.stages[*]' COLUMNS(
        pos FOR ORDINALITY, stage JSON PATH '$', stage_id VARCHAR(128) PATH '$.id',
        old_xp BIGINT PATH '$.accountExperience')) AS s ON TRUE
    LEFT JOIN JSON_TABLE(CAST(CONVERT(0x{patch} USING utf8mb4) AS JSON),'$[*]' COLUMNS(
        stage_id VARCHAR(128) PATH '$[0]', old_xp BIGINT PATH '$[1]', new_xp BIGINT PATH '$[2]')) AS x
        ON CAST(s.stage_id AS BINARY)=CAST(x.stage_id AS BINARY) AND s.old_xp=x.old_xp
    WHERE src.realm_id='undying-memory'
) AS patch ON dest.realm_id=patch.realm_id AND dest.revision=patch.revision AND patch.pos=1
SET dest.catalog=JSON_SET(dest.catalog,'$.stages',patch.stages), dest.revision=dest.revision+1
WHERE patch.changed>0;
"""


# 按 080 发布时的经验，从目录 catalog 和敌人配置 enemies 两个字典中分离出入门增量。
# 返回二元组，分别含旧版、入门版的 (目录字典, 敌人字典)，不修改入参。
def split_starters(catalog, enemies):
    catalog = catalog_before_xp(catalog)
    original, patch = [], []
    for data, keys in ((catalog, ("stages", "equipmentDropTables")), (enemies, ("formations", "templates"))):
        base, added = dict(data), {}
        for key in keys:
            base[key], added[key] = [], []
            for row in data.get(key, []):
                starter = row["id"].startswith("tier_0_") if key == "templates" else row["id"].endswith("_starter")
                (added if starter else base)[key].append(row)
        original.append(base)
        patch.append(added)
    return tuple(original), tuple(patch)


# 用 catalog 关卡字典、enemies 阵容字典和 monsters 可选怪物字典生成入门关迁移。返回 str，只追加数据并保留线上调参。
def render_starter_upgrade(catalog, enemies, monsters=None):
    monsters = source_monsters(enemies) if monsters is None else monsters
    encoded_documents(catalog, enemies, monsters)
    enemies, monsters = historical_roster(catalog, enemies, monsters)
    (old_catalog, old_enemies), changes = split_starters(catalog, enemies)
    render_set_upgrade(old_catalog, old_enemies, monsters)
    if [len(rows) for change in changes for rows in change.values()] != [7, 1, 7, 2]:
        raise ValueError("Expected seven starter stages, one drop table, seven formations and two templates.")
    updates = []
    for field, change in zip(("catalog", "enemies"), changes, strict=True):
        compact = json.dumps(change, ensure_ascii=False, sort_keys=True, separators=(",", ":"))
        patch = "CAST(CONVERT(0x" + compact.encode("utf-8").hex().upper() + " USING utf8mb4) AS JSON)"
        updates.append(f"{field}=JSON_MERGE_PRESERVE({field},{patch})")
    return ("UPDATE dungeon_config SET " + ",\n    ".join(updates) + ",revision=revision+1\n"
            "WHERE realm_id='undying-memory'\n"
            "  AND JSON_LENGTH(catalog,'$.stages')=49 AND JSON_LENGTH(catalog,'$.equipmentDropTables')=7\n"
            "  AND JSON_LENGTH(enemies,'$.formations')=49 AND JSON_LENGTH(enemies,'$.templates')=98;\n")


# 参数 catalog 为去掉入门增量的目录字典。返回新 dict，还原 067 发布时、竞技场 88 级扩表前的两个已审计摘要。
def legacy_pins(catalog):
    historical = {
        "8566d20ed7579fb77ba4219ceb48e3a810c0007c066a029df9c03f4861470e91": "ee0c8fe3bbfdc5448ed135ffed92717ef6d4ba4a50e0abc063be3e64f386f3e0",
        "f636180117d30ed95b16cf1ea92f26f5053d7528054e7470e71e6908b5268503": "c5ece3b95e2ae9fc930aed0d935a5ba7ce834c2b980739948916ddd9946a9207"
    }
    result = copy.deepcopy(catalog)
    for pin in result["provenance"]["sourcePins"]:
        pin["sha256"] = historical.get(pin["sha256"], pin["sha256"])
    return result


def installed_economy(catalog, original):
    if catalog == original:
        return True
    # Historical 058 and 066 also accept the exact economy shipped with 067.
    migration = ROOT / "Server/Host/Foundation/Migrations/067DungeonSets.sql"
    digest = document_digest(legacy_pins(catalog))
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
    enemies, monsters = historical_roster(catalog, enemies, monsters)
    (catalog, enemies), _ = split_starters(catalog, enemies)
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


# catalog、enemies 为 dict 副本和敌方表，monsters 为可选 dict 怪物表。返回 str，仅调整历史数值的升级 SQL。
def render_balance_upgrade(catalog, enemies, monsters=None):
    monsters = source_monsters(enemies) if monsters is None else monsters
    economy, previous, registry = migration_documents("056DungeonWaves.sql")
    # 当前版的数值补丁仍要保留神器副本，只有旧经济结构的比较使用历史投影。
    prior = legacy_dungeons(catalog, enemies) if len(catalog["stages"]) == 64 else (catalog, enemies)
    (base_catalog, base_enemies), _ = split_starters(*prior)
    expanded = len(catalog["stages"]) in (56, 64) and monsters != registry
    if not installed_economy(base_catalog, economy) or (expanded and monsters != source_monsters(enemies)) or (not expanded and monsters != registry):
        raise ValueError("A balance upgrade cannot change the dungeon economy or monster catalog.")
    encoded = encoded_documents(catalog, enemies, monsters, historical_sets=catalog == economy)[1]
    if expanded:
        from AuthorWaves import compose
        baseline = compose(catalog, monsters)
        candidate = copy.deepcopy(enemies)
        for obj in (candidate, baseline):
            for row in obj["templates"]:
                row.pop("stats", None)
        if candidate != baseline:
            raise ValueError("A balance upgrade cannot change the installed wave or template layout.")
    else:
        validate_balance_scope(base_catalog, base_enemies, previous)
    # DatabaseMigrator records its checksum after applying SQL. A retry in
    # between must not increment the revision a second time.
    return ("UPDATE dungeon_config JOIN (SELECT " + encoded + " AS next_enemies) AS patch ON TRUE\n"
            "SET enemies=patch.next_enemies,revision=revision+1\n"
            "WHERE realm_id='undying-memory' AND NOT (enemies <=> patch.next_enemies);\n")


def render_set_upgrade(catalog, enemies, monsters=None):
    monsters = source_monsters(enemies) if monsters is None else monsters
    if len(catalog["stages"]) == 49:
        errors = validate(catalog, enemies=enemies, historical_stages=True)
        if errors:
            raise ValueError("Invalid pre-starter catalog: " + "; ".join(errors))
    else:
        encoded_documents(catalog, enemies, monsters)
        enemies, monsters = historical_roster(catalog, enemies, monsters)
        (catalog, enemies), _ = split_starters(catalog, enemies)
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


# 参数 catalog、enemies 为最新完整配置，monsters 为可选召唤表。返回 str，仅增补神器关卡并将服内原金币数量翻倍。
def render_artifact_upgrade(catalog, enemies, monsters=None):
    registry = source_monsters(enemies) if monsters is None else monsters
    encoded_documents(catalog, enemies, dungeon_registry(registry))
    old, old_enemies = legacy_dungeons(catalog, enemies)
    pins = (ROOT / "Server/Host/Foundation/Migrations/096DungeonStats.sql").read_text(encoding="ascii").splitlines()
    if (pins[0] != "-- Catalog SHA256 " + document_digest(old) or
            pins[1] != "-- Enemies SHA256 " + document_digest(old_enemies)):
        raise ValueError("Unexpected changes to the existing dungeon economy or roster.")
    patch = {
        "types": [v for v in catalog["types"] if v["id"] == "artifact_stone"],
        "rewardIdentities": [v for v in catalog["rewardIdentities"] if v["family"] == "artifact_stone"],
        "stages": [v for v in catalog["stages"] if v["typeId"] == "artifact_stone"],
        "templates": enemies["templates"][100:], "formations": enemies["formations"][56:]
    }
    if [len(v) for v in patch.values()] != [1, 3, 8, 16, 8]:
        raise ValueError("Incomplete artifact dungeon patch.")
    encoded = json.dumps(patch, ensure_ascii=False, sort_keys=True, separators=(",", ":")).encode().hex().upper()
    # 共用一次多表写入记录新倍率的首个版本。重试只读已安装标记，避免把金额再翻倍。
    return f"""CREATE TABLE IF NOT EXISTS dungeon_gold_rollout (
    realm_id VARCHAR(32) CHARACTER SET ascii COLLATE ascii_bin NOT NULL PRIMARY KEY,
    first_double_revision BIGINT UNSIGNED NOT NULL,
    stage_ids JSON NOT NULL,
    CHECK ((first_double_revision=0 AND JSON_LENGTH(stage_ids)=0)
        OR (first_double_revision>0 AND JSON_LENGTH(stage_ids)=8))
) ENGINE=InnoDB;

INSERT INTO dungeon_gold_rollout(realm_id,first_double_revision,stage_ids)
VALUES('undying-memory',0,JSON_ARRAY())
ON DUPLICATE KEY UPDATE realm_id=dungeon_gold_rollout.realm_id;

UPDATE dungeon_gold_rollout AS rollout
JOIN dungeon_config AS dest ON dest.realm_id=rollout.realm_id
JOIN (SELECT CAST(CONVERT(0x{encoded} USING utf8mb4) AS JSON) AS data) AS additions ON TRUE
JOIN (
    SELECT src.realm_id, src.revision, s.pos,
        JSON_ARRAYAGG(CASE WHEN s.kind='gold' THEN
            JSON_SET(s.stage,'$.fixedRewards[0].quantity',s.qty*2) ELSE s.stage END)
            OVER (PARTITION BY src.realm_id ORDER BY s.pos
                  ROWS BETWEEN UNBOUNDED PRECEDING AND UNBOUNDED FOLLOWING) AS stages
    FROM dungeon_config AS src
    JOIN JSON_TABLE(src.catalog,'$.stages[*]' COLUMNS(
        pos FOR ORDINALITY, stage JSON PATH '$', kind VARCHAR(80) PATH '$.typeId',
        qty BIGINT PATH '$.fixedRewards[0].quantity')) AS s ON TRUE
    WHERE src.realm_id='undying-memory'
) AS patch ON dest.realm_id=patch.realm_id AND dest.revision=patch.revision AND patch.pos=1
LEFT JOIN (
    SELECT src.realm_id, JSON_ARRAYAGG(g.stage_id) AS ids
    FROM dungeon_config AS src
    JOIN JSON_TABLE(src.catalog,'$.stages[*]' COLUMNS(
        stage_id VARCHAR(80) PATH '$.id', kind VARCHAR(80) PATH '$.typeId',
        reward VARCHAR(80) PATH '$.fixedRewards[0].id', qty BIGINT PATH '$.fixedRewards[0].quantity')) AS g ON TRUE
    WHERE src.realm_id='undying-memory' AND g.kind='gold' AND g.reward='gold' AND g.qty BETWEEN 1 AND 500000000
    GROUP BY src.realm_id
) AS gold ON dest.realm_id=gold.realm_id
SET rollout.first_double_revision=patch.revision+1,
    rollout.stage_ids=IF(JSON_LENGTH(dest.catalog,'$.types')=7 AND JSON_LENGTH(dest.catalog,'$.stages')=56
        AND JSON_LENGTH(dest.enemies,'$.templates')=100 AND JSON_LENGTH(dest.enemies,'$.formations')=56
        AND NOT JSON_OVERLAPS(JSON_EXTRACT(dest.catalog,'$.types[*].id'),JSON_ARRAY('artifact_stone'))
        AND NOT JSON_OVERLAPS(JSON_EXTRACT(dest.catalog,'$.stages[*].id'),JSON_EXTRACT(additions.data,'$.stages[*].id'))
        AND NOT JSON_OVERLAPS(JSON_EXTRACT(dest.catalog,'$.rewardIdentities[*].id'),JSON_EXTRACT(additions.data,'$.rewardIdentities[*].id'))
        AND NOT JSON_OVERLAPS(JSON_EXTRACT(dest.enemies,'$.templates[*].id'),JSON_EXTRACT(additions.data,'$.templates[*].id'))
        AND NOT JSON_OVERLAPS(JSON_EXTRACT(dest.enemies,'$.formations[*].id'),JSON_EXTRACT(additions.data,'$.formations[*].id')),
        COALESCE(gold.ids,JSON_ARRAY()),JSON_ARRAY()),
    dest.catalog=JSON_SET(dest.catalog,
        '$.types',JSON_MERGE_PRESERVE(JSON_EXTRACT(dest.catalog,'$.types'),JSON_EXTRACT(additions.data,'$.types')),
        '$.rewardIdentities',JSON_MERGE_PRESERVE(JSON_EXTRACT(dest.catalog,'$.rewardIdentities'),JSON_EXTRACT(additions.data,'$.rewardIdentities')),
        '$.stages',JSON_MERGE_PRESERVE(patch.stages,JSON_EXTRACT(additions.data,'$.stages'))),
    dest.enemies=JSON_SET(dest.enemies,
        '$.templates',JSON_MERGE_PRESERVE(JSON_EXTRACT(dest.enemies,'$.templates'),JSON_EXTRACT(additions.data,'$.templates')),
        '$.formations',JSON_MERGE_PRESERVE(JSON_EXTRACT(dest.enemies,'$.formations'),JSON_EXTRACT(additions.data,'$.formations'))),
    dest.revision=patch.revision+1
WHERE rollout.realm_id='undying-memory' AND rollout.first_double_revision=0;
"""


# catalog 是当前目录字典。返回 105 的作者目录，保留当时的固定熔晶数量以复核文件摘要。
def before_reforge_chance(catalog):
    previous = copy.deepcopy(catalog)
    for stage in previous["stages"]:
        if stage.pop("chanceRewards", None):
            stage["fixedRewards"] = [{"id": "reforge_crystal", "quantity": {6: 4, 7: 8}[stage["difficulty"]]}]
    return previous


# catalog、enemies、monsters 为完整副本及怪物字典。返回 str，仅改目标关卡的默认奖励，已经开场的奖励保留原值。
def render_reforge_upgrade(catalog, enemies, monsters):
    encoded_documents(catalog, enemies, dungeon_registry(monsters))
    old = before_reforge_chance(catalog)
    if document_digest(old) != (ROOT / "Server/Host/Foundation/Migrations/105ArtifactGold.sql").read_text("ascii").splitlines()[0].split()[-1]:
        raise ValueError("Unexpected changes beyond the two equipment reward tables.")
    changes = [[s["id"], s["difficulty"], prev["fixedRewards"], s["chanceRewards"]]
               for s, prev in zip(catalog["stages"], old["stages"], strict=True) if s.get("chanceRewards")]
    if len(changes) != 2:
        raise ValueError("Expected two equipment chance rewards.")
    encoded = json.dumps(changes, sort_keys=True, separators=(",", ":")).encode().hex().upper()
    return f"""UPDATE dungeon_config AS dest
JOIN (
    SELECT src.realm_id, src.revision, s.pos,
        COUNT(p.stage_id) OVER (PARTITION BY src.realm_id) AS changed,
        JSON_ARRAYAGG(CASE WHEN p.stage_id IS NULL THEN s.stage ELSE
            JSON_SET(s.stage,'$.fixedRewards',JSON_ARRAY(),'$.chanceRewards',p.bonus) END)
            OVER (PARTITION BY src.realm_id ORDER BY s.pos
                  ROWS BETWEEN UNBOUNDED PRECEDING AND UNBOUNDED FOLLOWING) AS stages
    FROM dungeon_config AS src
    JOIN JSON_TABLE(src.catalog,'$.stages[*]' COLUMNS(
        pos FOR ORDINALITY, stage JSON PATH '$', stage_id VARCHAR(80) PATH '$.id',
        kind VARCHAR(80) PATH '$.typeId', difficulty INT PATH '$.difficulty',
        rewards JSON PATH '$.fixedRewards')) AS s ON TRUE
    LEFT JOIN JSON_TABLE(CAST(CONVERT(0x{encoded} USING utf8mb4) AS JSON),'$[*]' COLUMNS(
        stage_id VARCHAR(80) PATH '$[0]', difficulty INT PATH '$[1]',
        old_fixed JSON PATH '$[2]', bonus JSON PATH '$[3]')) AS p
        ON BINARY s.stage_id=BINARY p.stage_id AND BINARY s.kind='equipment' AND s.difficulty=p.difficulty
        AND (s.rewards=JSON_ARRAY() OR s.rewards=p.old_fixed)
        AND JSON_CONTAINS_PATH(s.stage,'one','$.chanceRewards')=0
    WHERE src.realm_id='undying-memory'
) AS patch ON dest.realm_id=patch.realm_id AND dest.revision=patch.revision AND patch.pos=1
SET dest.catalog=JSON_SET(dest.catalog,'$.stages',patch.stages,
    '$.rewardIdentities',IF(JSON_CONTAINS(dest.catalog,JSON_OBJECT('id','reforge_crystal'),'$.rewardIdentities'),
        JSON_EXTRACT(dest.catalog,'$.rewardIdentities'),
        JSON_ARRAY_APPEND(JSON_EXTRACT(dest.catalog,'$.rewardIdentities'),'$',
            JSON_OBJECT('id','reforge_crystal','family','reforge','tier',NULL)))),
    dest.revision=patch.revision+1
WHERE patch.changed>0;
"""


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


# output 为制品输出路径，互斥的 *_upgrade 布尔参数指定增量，默认生成完整种子。返回 dict，含路径、模式和摘要。
def write_seed(output, *, wave_upgrade=False, balance_upgrade=False, level_upgrade=False, set_upgrade=False, starter_upgrade=False, xp_upgrade=False, boss_upgrade=False, reward_upgrade=False, stat_upgrade=False, artifact_upgrade=False, reforge_upgrade=False):
    if sum((wave_upgrade, balance_upgrade, level_upgrade, set_upgrade, starter_upgrade, xp_upgrade, boss_upgrade, reward_upgrade, stat_upgrade, artifact_upgrade, reforge_upgrade)) > 1:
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
    if level_upgrade or set_upgrade or starter_upgrade or xp_upgrade or boss_upgrade or reward_upgrade or stat_upgrade:
        documents = list(legacy_dungeons(*documents))
        pins = list(map(document_digest, documents))
    if len(documents[0]["stages"]) == 56 and (xp_upgrade or boss_upgrade):
        documents[0] = before_rewards(documents[0])
        pins[0] = document_digest(documents[0])
    if boss_upgrade or reward_upgrade:
        pins[1] = document_digest(boosted_roster(documents[0], monsters))
    if artifact_upgrade:
        documents[0] = before_reforge_chance(documents[0])
        pins[0] = document_digest(documents[0])
    render = (render_reforge_upgrade if reforge_upgrade else render_artifact_upgrade if artifact_upgrade else render_stat_upgrade if stat_upgrade else render_reward_upgrade if reward_upgrade else render_boss_upgrade if boss_upgrade else render_xp_upgrade if xp_upgrade else render_starter_upgrade if starter_upgrade else render_set_upgrade if set_upgrade else render_level_upgrade if level_upgrade else render_balance_upgrade if balance_upgrade
              else render_wave_upgrade if wave_upgrade else render_seed)
    if level_upgrade or set_upgrade or starter_upgrade or xp_upgrade:
        documents[1], monsters = historical_roster(*documents, monsters)
        pins[1] = document_digest(documents[1])
        monster_hash = (ROOT/'Server/Host/Foundation/Migrations/056DungeonWaves.sql').read_text(encoding='ascii').splitlines()[2].split()[-1]
    if starter_upgrade:
        pins[0] = document_digest(catalog_before_xp(documents[0]))
    if level_upgrade or set_upgrade:
        (base_catalog, base_enemies), _ = split_starters(*documents)
        pins = [document_digest(legacy_pins(base_catalog)), document_digest(base_enemies)]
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
            "monsterCatalogSha256":monster_hash,"waveUpgrade":wave_upgrade,"balanceUpgrade":balance_upgrade,"levelUpgrade":level_upgrade,"setUpgrade":set_upgrade,"starterUpgrade":starter_upgrade,"xpUpgrade":xp_upgrade,
            "bossUpgrade":boss_upgrade, "rewardUpgrade":reward_upgrade, "statUpgrade":stat_upgrade, "artifactUpgrade":artifact_upgrade, "reforgeUpgrade":reforge_upgrade, "bytes": len(sql), "sqlSha256": hashlib.sha256(sql.encode("ascii")).hexdigest()}


# 无参数，解析命令行指定的导出目标和迁移模式。返回 int，0 为成功，1 为配置或输出异常。
def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--output", required=True, type=Path, help="Explicit ASCII .artifacts or absolute D-drive output; never a product migration")
    mode = parser.add_mutually_exclusive_group()
    mode.add_argument('--reforge-upgrade', action='store_true', help='Replace only the two default equipment crystal rewards.')
    mode.add_argument('--artifact-upgrade', action='store_true', help='Append artifact charm stages and double gold in one guarded upgrade.')
    mode.add_argument('--stat-upgrade', action='store_true', help='Restore default dungeon stats and summon anchors without changing overrides.')
    mode.add_argument('--reward-upgrade',action='store_true',help='Update low-tier material stages still granting original rewards.')
    mode.add_argument('--boss-upgrade',action='store_true',help='Install genuine Spirit bosses and extra guard waves at rank 40 or higher.')
    mode.add_argument('--wave-upgrade',action='store_true',help='Export schema-two atomic configuration upgrade and its new monster column.')
    mode.add_argument('--balance-upgrade',action='store_true',help='Export only the reviewed enemy balance changes since 056 for undying-memory.')
    mode.add_argument('--level-upgrade',action='store_true',help='Export only the 98 reviewed enemy template level changes since 058.')
    mode.add_argument('--set-upgrade',action='store_true',help='Replace the two legacy equipment set pools, preserving other dungeon tuning.')
    mode.add_argument('--xp-upgrade',action='store_true',help='Update only stage account XP still at pre-091 defaults.')
    mode.add_argument('--starter-upgrade',action='store_true',help='Append the seven starter stages without replacing the original tiers.')
    args = parser.parse_args()
    try:
        result = write_seed(args.output, wave_upgrade=args.wave_upgrade, balance_upgrade=args.balance_upgrade, level_upgrade=args.level_upgrade, set_upgrade=args.set_upgrade, starter_upgrade=args.starter_upgrade, xp_upgrade=args.xp_upgrade, boss_upgrade=args.boss_upgrade, reward_upgrade=args.reward_upgrade, stat_upgrade=args.stat_upgrade, artifact_upgrade=args.artifact_upgrade, reforge_upgrade=args.reforge_upgrade)
        print(json.dumps({"valid": True, **result}, ensure_ascii=True, indent=2))
        return 0
    except (ValueError, OSError) as error:
        print(json.dumps({"valid": False, "errors": [str(error)]}, ensure_ascii=True, indent=2))
        return 1


if __name__ == "__main__":
    sys.exit(main())
