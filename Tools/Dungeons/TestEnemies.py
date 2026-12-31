"""Enemy-authoring and deterministic seed boundary regressions; no database access."""
import copy
import hashlib
import json
import os
import re
import tempfile
import unittest
from pathlib import Path
from unittest.mock import patch

from BuildSeed import checked_output, render_seed, write_seed
import BuildSeed
from EnemyConfig import validate_enemies
from Validate import ROOT, CATALOG, read_json, validate

ENEMIES = CATALOG.with_name("Enemies.json")
MIGRATIONS = ROOT / "Server/Host/Foundation/Migrations"


def migration_documents(name):
    sql = (MIGRATIONS / name).read_text(encoding="ascii")
    values = re.findall(r"CONVERT\(0x([0-9A-F]+) USING utf8mb4\)", sql)
    return [json.loads(bytes.fromhex(value).decode("utf-8")) for value in values]


class EnemyTests(unittest.TestCase):
    def setUp(self):
        self.enemies = read_json(ENEMIES)

    def invalid(self, mutate):
        mutate(self.enemies)
        self.assertTrue(validate_enemies(self.enemies))

    # self 为 EnemyTests 测试实例，返回 None。新旧模板独立，原 56 阵按上个版本的实际文件摘要逐字节核对。
    def test_artifact_stone_has_eight_independent_budgets_and_preserves_existing_stages(self):
        from AuthorWaves import compose
        catalog = read_json(CATALOG)
        monsters = read_json(ROOT / "Config/Monsters/Catalog.json")
        stages = [s for s in catalog["stages"] if s["typeId"] == "artifact_stone"]
        ids = ["artifact_stone_" + s for s in ("starter", "1", "10", "20", "30", "40", "50", "60")]
        self.assertCountEqual(ids, [s["id"] for s in stages])
        self.assertEqual(116, len(self.enemies["templates"]))
        self.assertEqual(ids, [r["id"] for r in self.enemies["formations"][56:]])
        old = dict(self.enemies, templates=self.enemies["templates"][:100], formations=self.enemies["formations"][:56])
        self.assertEqual("44bc594632c07d96e3a9d3d48f22a6dda8d6b146903062652510fd736a9b35e8",
                         BuildSeed.document_digest(old))
        generated = compose(catalog, monsters)
        self.assertEqual(self.enemies, generated)
        lookup = {t["id"]: t for t in generated["templates"]}
        self.assertEqual(116, len(lookup))
        for tier, formation in enumerate(generated["formations"][56:]):
            self.assertEqual(ids[tier], formation["id"])
            self.assertEqual("spirit_l_b_fri1", formation["waves"][-1]["units"][0]["definitionRef"])
            levels = [1, 20, 35, 50, 65, 80, 95, 110]
            for wave in formation["waves"]:
                rank = "boss" if wave["isBoss"] else "normal"
                key = f"tier_{tier}_{rank}_8"
                self.assertEqual({key}, {u["templateRef"] for u in wave["units"]})
                self.assertEqual(levels[tier] + (10 if tier and rank == "boss" else 0), lookup[key]["level"])
                self.assertEqual(rank.capitalize(), lookup[key]["rank"])
                if tier == 0:
                    self.assertEqual(lookup["tier_0_" + rank]["stats"], lookup[key]["stats"])
        changed = copy.deepcopy(catalog)
        next(s for s in changed["stages"] if s["id"] == ids[5])["unlockRank"] = 39
        adjusted = compose(changed, monsters)
        self.assertEqual(2, len(next(r for r in adjusted["formations"] if r["id"] == ids[5])["waves"]))
        self.assertEqual(old["templates"], adjusted["templates"][:100])
        self.assertEqual(old["formations"], adjusted["formations"][:56])

    # self 为 EnemyTests 测试实例，返回 None。限制独立模板总量，并拒绝将新阵型引用到原关卡。
    def test_artifact_stone_rejects_extra_template_or_reused_reference(self):
        from AuthorWaves import compose
        catalog = read_json(CATALOG)
        monsters = read_json(ROOT / "Config/Monsters/Catalog.json")
        extra = dict(self.enemies["templates"][-1], id="spurious_tier")
        self.enemies["templates"].append(extra)
        self.assertTrue(validate_enemies(self.enemies))
        next(s for s in catalog["stages"] if s["id"] == "artifact_stone_starter")["enemyRef"] = "gold_starter"
        with self.assertRaises(ValueError):
            compose(catalog, monsters)

    def test_project_authored_enemy_catalog_is_valid(self):
        self.assertEqual([], validate_enemies(self.enemies))

    # self 是测试上下文，无其他参数。返回 None，检查关卡自身的开放等级和末波首领身份。
    def test_stages_have_rank_based_waves_and_genuine_spirit_bosses(self):
        self.assertEqual(2,self.enemies['schema'],'One-wave preview Slimes do not implement the supplied original battle flow.')
        self.assertEqual('Monsters/Catalog.json',self.enemies['monsterCatalog'])
        stages=read_json(CATALOG)['stages'];formations={f['id']:f for f in self.enemies['formations']}
        self.assertEqual(64,len(formations));bosses={}
        for stage in stages:
            f=formations[stage['enemyRef']];self.assertEqual(stage['id'],f['id'])
            guards = 2 if stage['unlockRank'] >= 40 else 1
            self.assertEqual([False]*guards+[True],[w['isBoss'] for w in f['waves']],f['id'])
            self.assertEqual([3]*guards+[1],[len(w['units']) for w in f['waves']],f['id'])
            bosses.setdefault(stage['typeId'],set()).add(f['waves'][-1]['units'][0]['definitionRef'])
        self.assertTrue(all(len(v)==1 for v in bosses.values()))
        self.assertEqual({'spirit_d_b_mon1'}, bosses['equipment_stone'])
        self.assertEqual({'spirit_d_b_mon1','spirit_f_b_tue1','spirit_i_b_web1','spirit_w_b_thu1','spirit_l_b_fri1'},
                         set.union(*bosses.values()))
        self.assertEqual(152,sum(len(f['waves']) for f in formations.values()))

    # self 为测试上下文。返回 None，检查关卡 ID 和难度不变时，仅调整解锁门槛即可改变守卫波数。
    def test_boss_author_uses_unlock_rank_not_stage_id_or_difficulty(self):
        from AuthorWaves import compose
        catalog = read_json(CATALOG)
        monsters = read_json(ROOT / 'Config/Monsters/Catalog.json')
        stage = next(s for s in catalog['stages'] if s['id'] == 'equipment_40')
        for rank, count in ((39, 2), (40, 3), (41, 3)):
            stage['unlockRank'] = rank
            enemy = next(f for f in compose(catalog,monsters)['formations'] if f['id'] == stage['id'])
            self.assertEqual(count,len(enemy['waves']))
            self.assertEqual('spirit_f_b_tue1',enemy['waves'][-1]['units'][0]['definitionRef'])

    # self 为测试上下文。返回 None，防止把普通守卫或尚未注册的候选图当作首领导出。
    def test_boss_author_rejects_guard_promoted_by_rank(self):
        from AuthorWaves import compose
        tuning = read_json(CATALOG.with_name('BossWaves.json'))
        catalog = read_json(CATALOG)
        monsters = read_json(ROOT / 'Config/Monsters/Catalog.json')
        tuning['rosters']['equipment']['boss'] = 'skeleton_f_e'
        with self.assertRaisesRegex(ValueError,'boss identity'):
            compose(catalog,monsters,tuning)

    def test_unknown_fields_and_missing_fields_are_rejected(self):
        for key in ["definitions", "templates", "formations"]:
            with self.subTest(section=key):
                data = copy.deepcopy(self.enemies)
                data[key][0]["typo"] = 1
                self.assertTrue(validate_enemies(data))
        self.invalid(lambda e: e["templates"][0]["stats"].pop("speed"))

    def test_non_object_or_wrong_schema_is_rejected(self):
        self.assertTrue(validate_enemies([]))
        self.invalid(lambda e: e.update(schema=True))

    def test_duplicate_ids_in_each_section_are_rejected(self):
        for key in ["definitions", "templates", "formations"]:
            with self.subTest(section=key):
                data = copy.deepcopy(self.enemies)
                data[key].append(copy.deepcopy(data[key][0]))
                self.assertTrue(validate_enemies(data))

    def test_unknown_model_skill_name_form_or_light_cannot_silently_fallback(self):
        for field, value in [("definitionId", "guessed.hero"), ("nameKey", "guessed.name"),
                             ("presentationId", "guessed_model"), ("formId", "default"),
                             ("skillIds", ["guessed.s1"]), ("element", "Light"), ("element", "fire"), ("element", 1)]:
            with self.subTest(field=field, value=value):
                data = copy.deepcopy(self.enemies)
                data["definitions"][0][field] = value
                self.assertTrue(validate_enemies(data))

    def test_identifiers_are_bounded_ascii_keys(self):
        for value in ["史莱姆", "../outside", "slime-1", "a" * 81]:
            with self.subTest(value=value):
                data = copy.deepcopy(self.enemies)
                data["definitions"][0]["id"] = value
                self.assertTrue(validate_enemies(data))

    def test_non_scalar_source_definition_identity_is_rejected_without_crashing(self):
        for value in [[],{},None,True,1]:
            with self.subTest(value=value):
                data=copy.deepcopy(self.enemies);data['definitions'][0]['definitionId']=value
                self.assertTrue(validate_enemies(data))

    def test_operator_may_tune_values_within_shared_bounds(self):
        self.enemies["templates"][0].update(level=120, rank="Elite")
        self.enemies["templates"][0]["stats"].update(attack=0, maxHealth=1000000000, defense=1000000,
            speed=10000, critChanceBp=10000, critDamageBp=0, effectivenessBp=1000000, effectResistanceBp=1000000)
        self.assertEqual([], validate_enemies(self.enemies))

    def test_numeric_bounds_and_booleans_are_rejected(self):
        for field, value in [("attack", -1), ("attack", 1000001), ("maxHealth", 0),
                             ("maxHealth", 1000000001), ("defense", -1), ("speed", 0),
                             ("speed", 10001), ("critChanceBp", 10001), ("critDamageBp", -1),
                             ("effectivenessBp", 1000001), ("effectResistanceBp", True)]:
            with self.subTest(field=field, value=value):
                data = copy.deepcopy(self.enemies)
                data["templates"][0]["stats"][field] = value
                self.assertTrue(validate_enemies(data))
        self.invalid(lambda e: e["templates"][0].update(level=121))

    # self 为测试上下文。返回 None，模板等级与原始预算的变化边界分别由 066 和 092 决定。
    def test_all_templates_use_difficulty_levels_and_boss_bonus(self):
        original, = migration_documents("058DungeonBalance.sql")
        levels = [20, 35, 50, 65, 80, 95, 110]
        templates = {t["id"]: t for t in original["templates"]}
        formations = {f["id"]: f for f in original["formations"]}
        prior, _ = BuildSeed.legacy_dungeons(read_json(CATALOG), self.enemies)
        (catalog, baseline), changes = BuildSeed.split_starters(prior, BuildSeed.before_bosses()[0])
        self.assertEqual([1, 1], [row["level"] for row in changes[1]["templates"]])
        for stage in catalog["stages"]:
            for wave in formations[stage["enemyRef"]]["waves"]:
                for unit in wave["units"]:
                    template = templates[unit["templateRef"]]
                    template["level"] = levels[stage["difficulty"] - 1] + (10 if wave["isBoss"] else 0)
        self.assertEqual(original, baseline)
        old = BuildSeed.before_bosses()[0]
        for prior, current in zip(old['templates'], self.enemies['templates'][:100], strict=True):
            for field in ('id','level','rank'):
                self.assertEqual(prior[field],current[field])

    # self 为测试上下文。返回 None，核对全部模板的八项属性与提档前快照一致，并保留现有跨波编排。
    def test_all_monster_templates_return_to_original_budget(self):
        from AuthorWaves import compose
        from EnemyConfig import STAT_BOUNDS
        tuning = read_json(CATALOG.with_name('BossWaves.json'))
        self.assertEqual(100,tuning.get('statPercent'))
        tuning['statPercent'] = 100
        baseline = compose(read_json(CATALOG), read_json(ROOT / 'Config/Monsters/Catalog.json'), tuning)
        self.assertEqual('44bc594632c07d96e3a9d3d48f22a6dda8d6b146903062652510fd736a9b35e8',
                         BuildSeed.document_digest(dict(baseline, templates=baseline['templates'][:100],
                                                       formations=baseline['formations'][:56])))
        self.assertEqual(116,len(baseline['templates']))
        for old, new in zip(baseline['templates'],self.enemies['templates'],strict=True):
            self.assertEqual(old['id'],new['id'])
            self.assertEqual(set(STAT_BOUNDS),set(new['stats']))
            for key, value in old['stats'].items():
                self.assertEqual(value,new['stats'][key],old['id']+'.'+key)
        self.assertEqual(baseline['formations'],self.enemies['formations'])

    # self 为测试上下文。返回 None，确保非法倍率被拒绝，高倍率受各字段上限约束且不会把零值抬高。
    def test_stat_percent_is_positive_and_respects_field_limits(self):
        from AuthorWaves import compose
        from EnemyConfig import STAT_BOUNDS
        tuning = read_json(CATALOG.with_name('BossWaves.json'))
        catalog = read_json(CATALOG)
        monsters = read_json(ROOT / 'Config/Monsters/Catalog.json')
        for percent in (0, -1, 120.0, True, '120'):
            with self.subTest(percent=percent), self.assertRaisesRegex(ValueError, 'statPercent'):
                compose(catalog, monsters, dict(tuning, statPercent=percent))
        ceiling = max(upper for lower, upper in STAT_BOUNDS.values()) * 100
        capped = compose(catalog, monsters, dict(tuning, statPercent=ceiling))
        for normal, high in zip(self.enemies['templates'], capped['templates'], strict=True):
            for key, value in normal['stats'].items():
                self.assertEqual(STAT_BOUNDS[key][1] if value else 0, high['stats'][key])

    def test_unknown_rank_rejected(self):
        self.invalid(lambda e: e["templates"][0].update(rank="boss"))

    def test_formation_references_must_resolve(self):
        for key in ["definitionRef", "templateRef"]:
            with self.subTest(key=key):
                data = copy.deepcopy(self.enemies)
                data["formations"][0]["waves"][0]["units"][0][key] = "missing"
                self.assertTrue(validate_enemies(data))

    def test_formation_slots_are_an_ordered_one_to_four_sequence(self):
        known=self.enemies['definitions'][0]['id']
        for units in [[], [{"slot": 2, "definitionRef": known, "templateRef": "tier_1_normal"}],
                      [dict(slot=i, definitionRef=known, templateRef="tier_1_normal") for i in range(1, 6)]]:
            with self.subTest(units=units):
                data = copy.deepcopy(self.enemies)
                data["formations"][0]["waves"][0]["units"] = units
                self.assertTrue(validate_enemies(data))
        self.invalid(lambda e: e["formations"][0]["waves"][0]["units"].reverse())

    def test_invalid_unreferenced_templates_are_still_rejected(self):
        unused = copy.deepcopy(self.enemies["templates"][0])
        unused.update(id="unused", level=0)
        self.enemies["templates"].append(unused)
        self.assertTrue(validate_enemies(self.enemies))

    def test_monster_catalog_reference_is_ascii_relative_and_must_resolve(self):
        for value in ['../Outside.json','C:/Config.json','怪物.json','Monsters/Missing.json','/Config.json','Monsters\\Catalog.json']:
            with self.subTest(reference=value):
                data=copy.deepcopy(self.enemies);data['monsterCatalog']=value
                self.assertTrue(validate_enemies(data))

    def test_wave_duplicates_shapes_counts_and_boss_flags_fail_closed(self):
        mutations=[lambda f:f.update(waves=[]),lambda f:f.update(waves=f['waves']*6),
            lambda f:f['waves'][0].update(isBoss=1),lambda f:f['waves'][0].update(isBoss=True),
            lambda f:f['waves'][1].update(id=f['waves'][0]['id']),lambda f:f['waves'][0].update(waveIndex=1),
            lambda f:f['waves'][1].update(isBoss=False)]
        for mutate in mutations:
            with self.subTest(mutate=mutate):
                data=copy.deepcopy(self.enemies);mutate(data['formations'][0]);self.assertTrue(validate_enemies(data))

    def test_schema_one_preview_registry_is_no_longer_a_valid_authoring_source(self):
        self.invalid(lambda e:e.update(schema=1))

    # self 为 EnemyTests 测试实例，返回 None。在历史关卡投影上核对 056 迁移，当前关卡另行校验。
    def test_wave_migration_preserved_first_budgets_and_only_changed_economy_enemy_refs(self):
        old, first = migration_documents("054Dungeons.sql")
        waves, enemies, monsters = migration_documents("056DungeonWaves.sql")
        script = (MIGRATIONS / "056DungeonWaves.sql").read_text(encoding="ascii").split("\n", 3)[3]
        self.assertEqual(script, BuildSeed.render_wave_upgrade(waves, enemies, monsters))
        self.assertEqual(first["templates"], enemies["templates"])
        (current, _), _ = BuildSeed.split_starters(*BuildSeed.legacy_dungeons(read_json(CATALOG), self.enemies))
        upgrades = migration_documents("067DungeonSets.sql")
        for kind, pool in zip(("equipment", "accessory"), upgrades, strict=True):
            live = next(t for t in current["types"] if t["id"] == kind)
            original = next(t for t in waves["types"] if t["id"] == kind)
            self.assertEqual(pool, live["equipmentSelection"]["sets"])
            live["equipmentSelection"]["sets"] = original["equipmentSelection"]["sets"]
        current["references"]["equipmentSets"] = waves["references"]["equipmentSets"]
        current["provenance"]["sourcePins"] = waves["provenance"]["sourcePins"]
        self.assertEqual(waves, current)
        current_monsters = read_json(ROOT / "Config/Monsters/Catalog.json")
        for row in monsters['definitions']:
            self.assertIn(row, current_monsters['definitions'])
        for document in (old, waves):
            for stage in document["stages"]:
                stage.pop("enemyRef")
        self.assertEqual(old, waves)


class SeedTests(unittest.TestCase):
    def setUp(self):
        self.catalog, self.enemies = read_json(CATALOG), read_json(ENEMIES)

    def test_seed_contains_only_one_insert_and_roundtrips_both_json_documents(self):
        self.catalog["types"][0]["displayName"] = "装备'\\测试"
        result = render_seed(self.catalog, self.enemies)
        self.assertTrue(result.startswith("INSERT INTO dungeon_config(realm_id,revision,catalog,enemies,monsters) VALUES('undying-memory',1,"))
        self.assertEqual(1, result.count("INSERT INTO"))
        self.assertNotIn("ON DUPLICATE", result)
        encoded = re.findall(r"CONVERT\(0x([0-9A-F]+) USING utf8mb4\)", result)
        self.assertEqual(3, len(encoded))
        self.assertEqual(self.catalog, json.loads(bytes.fromhex(encoded[0]).decode("utf-8")))
        self.assertEqual(self.enemies, json.loads(bytes.fromhex(encoded[1]).decode("utf-8")))
        registry=read_json(ROOT/'Config/Monsters/Catalog.json')
        registry['statProfiles']=BuildSeed.before_bosses()[1]['statProfiles']
        self.assertEqual(registry,json.loads(bytes.fromhex(encoded[2]).decode('utf-8')))

    # self 为 SeedTests 测试实例，返回 None。096 只包含原有模板，新增模板不混入历史 SQL。
    def test_stat_reset_preserves_rosters_and_reproduces_migration(self):
        self.catalog, self.enemies = BuildSeed.legacy_dungeons(self.catalog, self.enemies)
        with tempfile.TemporaryDirectory(dir=ROOT / ".artifacts") as folder:
            output = Path(folder) / "096DungeonStats.sql"
            write_seed(output, stat_upgrade=True)
            self.assertEqual((MIGRATIONS / output.name).read_text(encoding="ascii"), output.read_text(encoding="ascii"))
        old, summons = migration_documents("096DungeonStats.sql")
        self.assertEqual(100, len(old))
        self.assertEqual(7, len(summons))
        self.assertEqual([t["stats"] for t in self.enemies["templates"][:100]], [r[2] for r in old])
        self.assertEqual(BuildSeed.before_bosses()[1]["statProfiles"][0]["anchors"], [r[2] for r in summons])
        self.enemies["templates"][0]["stats"]["attack"] += 1
        with self.assertRaises(ValueError):
            BuildSeed.render_stat_upgrade(self.catalog, self.enemies)

    def test_seed_is_independent_of_object_key_insertion_order(self):
        reordered = dict(reversed(list(self.catalog.items())))
        self.assertEqual(render_seed(self.catalog, self.enemies), render_seed(reordered, self.enemies))

    def test_wave_upgrade_updates_both_documents_and_revision_in_one_statement(self):
        self.assertTrue(callable(getattr(BuildSeed,'render_wave_upgrade',None)),
            'Schema-two configuration needs a formal atomic upgrade author; do not hand-edit old migrations.')
        sql=BuildSeed.render_wave_upgrade(self.catalog,self.enemies)
        self.assertEqual(1,sql.count('UPDATE dungeon_config'))
        self.assertIn('revision=revision+1',sql)
        self.assertIn("CASE WHEN realm_id='undying-memory'",sql)
        self.assertIn('ALTER TABLE dungeon_config ADD COLUMN monsters JSON NULL',sql)
        self.assertIn('MODIFY COLUMN monsters JSON NOT NULL',sql)
        self.assertNotIn('INSERT',sql)
        values=re.findall(r'CONVERT\(0x([0-9A-F]+) USING utf8mb4\)',sql)
        self.assertEqual([self.catalog,self.enemies,read_json(ROOT/'Config/Monsters/Catalog.json')],[json.loads(bytes.fromhex(v).decode('utf-8')) for v in values])

    def test_balance_upgrade_changes_one_realm_enemies_and_revision_once(self):
        self.enemies["templates"][0]["stats"]["attack"] += 1
        sql = BuildSeed.render_balance_upgrade(self.catalog, self.enemies)
        self.assertTrue(sql.isascii())
        self.assertRegex(sql, r"\AUPDATE dungeon_config JOIN \(SELECT CAST\(CONVERT\(0x[0-9A-F]+ USING utf8mb4\) AS JSON\) "
                         r"AS next_enemies\) AS patch ON TRUE\nSET enemies=patch.next_enemies,revision=revision\+1\n"
                         r"WHERE realm_id='undying-memory' AND NOT \(enemies <=> patch.next_enemies\);\n\Z")
        encoded, = re.findall(r"CONVERT\(0x([0-9A-F]+) USING utf8mb4\)", sql)
        self.assertEqual(self.enemies, json.loads(bytes.fromhex(encoded).decode("utf-8")))
        reordered = dict(reversed(list(self.enemies.items())))
        self.assertEqual(sql, BuildSeed.render_balance_upgrade(self.catalog, reordered))

    def test_balance_upgrade_validates_enemy_data_and_existing_dependencies(self):
        with self.assertRaises(ValueError):
            BuildSeed.render_balance_upgrade(self.catalog, {}, read_json(ROOT / "Config/Monsters/Catalog.json"))
        with self.assertRaises(ValueError):
            BuildSeed.render_balance_upgrade(self.catalog, self.enemies, {"schemaVersion": 1, "definitions": []})
        catalog, enemies, monsters = migration_documents("056DungeonWaves.sql")
        catalog["stages"][0]["energyCost"] += 1
        with self.assertRaisesRegex(ValueError, "economy or monster catalog"):
            BuildSeed.render_balance_upgrade(catalog, enemies, monsters)
        monsters["definitions"].reverse()
        with self.assertRaisesRegex(ValueError, "economy or monster catalog"):
            BuildSeed.render_balance_upgrade(self.catalog, enemies, monsters)
        invalid = copy.deepcopy(self.enemies)
        invalid["templates"][0]["stats"]["speed"] = 0
        with self.assertRaises(ValueError):
            BuildSeed.render_balance_upgrade(self.catalog, invalid)
        self.catalog["stages"][0]["enemyRef"] = "missing"
        with self.assertRaises(ValueError):
            BuildSeed.render_balance_upgrade(self.catalog, self.enemies)

    def test_balance_accepts_only_stats_and_same_tier_template_splits(self):
        catalog, enemies, monsters = migration_documents("056DungeonWaves.sql")
        enemies["provenance"]["balance"] = "Split two legal same-tier templates."
        for wave in enemies["formations"][0]["waves"]:
            unit = wave["units"][0]
            clone = copy.deepcopy(next(t for t in enemies["templates"] if t["id"] == unit["templateRef"]))
            clone["id"] += "_2"
            clone["stats"]["attack"] += 1
            enemies["templates"].append(clone)
            unit["templateRef"] = clone["id"]
        sql = BuildSeed.render_balance_upgrade(catalog, enemies, monsters)
        self.assertIn("SET enemies=patch.next_enemies,revision=revision+1", sql)
        for mutation in [
            lambda e: e["templates"][-1].update(rank="Normal"),
            lambda e: e["templates"][-1].update(level=2),
            lambda e: e["templates"][0].update(level=2),
            lambda e: e["provenance"].update(summoning="changed"),
            lambda e: e["formations"][0]["waves"][0]["units"][0].update(templateRef="tier_2_normal"),
            lambda e: e["formations"][0]["waves"][0]["units"][0].update(templateRef="tier_1_boss"),
            lambda e: e["formations"][0]["waves"][0]["units"][0].update(
                definitionRef=next(row["id"] for row in e["definitions"]
                                   if row["id"] != e["formations"][0]["waves"][0]["units"][0]["definitionRef"])),
        ]:
            changed = copy.deepcopy(enemies)
            mutation(changed)
            self.assertEqual([], validate_enemies(changed))
            with self.assertRaises(ValueError):
                BuildSeed.render_balance_upgrade(catalog, changed, monsters)
        self.assertEqual(sql, BuildSeed.render_balance_upgrade(catalog, enemies, monsters))

    def test_balance_export_and_schema_upgrade_are_mutually_exclusive(self):
        base = ROOT / ".artifacts/DungeonValidation"
        base.mkdir(parents=True, exist_ok=True)
        with tempfile.TemporaryDirectory(prefix="Balance", dir=base) as temporary:
            output = Path(temporary) / "Balance.sql"
            with self.assertRaises(ValueError):
                write_seed(output, wave_upgrade=True, balance_upgrade=True)
            self.assertFalse(output.exists())
            receipt = write_seed(output, balance_upgrade=True)
            self.assertTrue(receipt["balanceUpgrade"])
            self.assertFalse(receipt["waveUpgrade"])
            self.assertTrue(output.read_text(encoding="ascii").endswith(
                BuildSeed.render_balance_upgrade(self.catalog, self.enemies)))

    # self 为 SeedTests 测试实例，返回 None。核对原始关卡的 058 模板预算与历史导出。
    def test_balance_migration_reproduces_historical_sql_and_separates_all_stage_budgets(self):
        installed, = migration_documents("058DungeonBalance.sql")
        # The prior seed was exported on Windows before the current LF checkout.
        old_levels = {t["id"]: t["level"] for t in installed["templates"]}
        prior, _ = BuildSeed.legacy_dungeons(self.catalog, self.enemies)
        (baseline, restored), _ = BuildSeed.split_starters(prior, BuildSeed.before_bosses()[0])
        for template in restored["templates"]:
            template["level"] = old_levels[template["id"]]
        self.assertEqual(installed, restored)
        history = (MIGRATIONS / "058DungeonBalance.sql").read_text(encoding="ascii")
        legacy_bytes = (json.dumps(restored, ensure_ascii=False, indent=2) + "\n").replace("\n","\r\n").encode("utf-8")
        self.assertIn("-- Enemies SHA256 " + hashlib.sha256(legacy_bytes).hexdigest(), history)
        self.assertEqual(history.split("\n", 3)[3], BuildSeed.render_balance_upgrade(baseline, restored, BuildSeed.before_bosses()[1]))
        used = []
        for formation in installed["formations"]:
            for wave in formation["waves"]:
                refs = {unit["templateRef"] for unit in wave["units"]}
                self.assertEqual(1, len(refs), formation["id"])
                used.extend(refs)
        self.assertEqual(98, len(set(used)))
        self.assertCountEqual(used, [row["id"] for row in installed["templates"]])

    # self 为测试实例，无其他参数，返回 None。检查 080 只附加新关卡、掉落表和怪物，并可逐字节重建。
    def test_starter_upgrade_roundtrips_only_the_new_rows(self):
        self.catalog, self.enemies = BuildSeed.legacy_dungeons(self.catalog, self.enemies)
        (catalog, enemies), changes = BuildSeed.split_starters(self.catalog, BuildSeed.before_bosses()[0])
        self.assertEqual(49, len(catalog["stages"]))
        self.assertEqual(98, len(enemies["templates"]))
        self.assertEqual(list(changes), migration_documents("080DungeonStarter.sql"))
        sql = BuildSeed.render_starter_upgrade(self.catalog, self.enemies)
        self.assertEqual(1, sql.count("UPDATE dungeon_config"))
        self.assertEqual(2, sql.count("JSON_MERGE_PRESERVE"))
        self.assertEqual((MIGRATIONS / "080DungeonStarter.sql").read_text(encoding="ascii").split("\n", 3)[3], sql)
        self.catalog["stages"][0]["energyCost"] += 1
        with self.assertRaises(ValueError):
            BuildSeed.render_starter_upgrade(self.catalog, self.enemies)

    # self 为测试实例，返回 None。校验材料迁移仅修改预期低档，旧版与新版均可重建，额外金币修改会被拒绝。
    def test_reward_upgrade_preserves_historical_migrations(self):
        self.catalog, self.enemies = BuildSeed.legacy_dungeons(self.catalog, self.enemies)
        with tempfile.TemporaryDirectory(dir=ROOT / ".artifacts") as folder:
            for filename, mode in [("092DungeonBoss.sql", {"boss_upgrade": True}),
                                   ("094DungeonRewards.sql", {"reward_upgrade": True})]:
                output = Path(folder) / filename
                write_seed(output, **mode)
                self.assertEqual((MIGRATIONS / filename).read_text(encoding="ascii"), output.read_text(encoding="ascii"))
        changes, = migration_documents("094DungeonRewards.sql")
        self.assertEqual(len(changes), 13)
        next(s for s in self.catalog["stages"] if s["id"] == "gold_1")["fixedRewards"][0]["quantity"] += 1
        with self.assertRaises(ValueError):
            BuildSeed.render_reward_upgrade(self.catalog, self.enemies)

    # self 为测试实例，返回 None。核对 080 和 091 可重建，并阻止意外把其他经济参数混入经验调整。
    def test_experience_upgrade_is_reproducible_and_limited_to_account_xp(self):
        self.catalog, self.enemies = BuildSeed.legacy_dungeons(self.catalog, self.enemies)
        base = ROOT / ".artifacts/DungeonValidation"
        base.mkdir(parents=True, exist_ok=True)
        with tempfile.TemporaryDirectory(prefix="Xp", dir=base) as temporary:
            for filename, mode in [("080DungeonStarter.sql", {"starter_upgrade": True}),
                                   ("091DungeonXp.sql", {"xp_upgrade": True})]:
                output = Path(temporary) / filename
                write_seed(output, **mode)
                self.assertEqual((MIGRATIONS / filename).read_text(encoding="ascii"),
                                 output.read_text(encoding="ascii"))
        next(s for s in self.catalog["stages"] if s["id"] == "gold_1")["fixedRewards"][0]["quantity"] += 1
        with self.assertRaises(ValueError):
            BuildSeed.render_xp_upgrade(self.catalog, self.enemies)

    # self 为 unittest.TestCase 测试用例。校验等级迁移只变更预期字段并拒绝额外改动，返回 None。
    def test_level_migration_reproduces_only_level_edits_and_rejects_other_scope(self):
        self.catalog, self.enemies = BuildSeed.legacy_dungeons(self.catalog, self.enemies)
        sql = BuildSeed.render_level_upgrade(self.catalog, self.enemies)
        self.assertEqual(98, sql.count("].level',"))
        self.assertIn("WHERE realm_id='undying-memory'", sql)
        for mutate in [
            lambda e: e["templates"][0]["stats"].update(speed=2),
            lambda e: e["templates"].reverse(),
            lambda e: e["provenance"].update(balance="changed"),
            lambda e: e["formations"].reverse(),
        ]:
            changed = copy.deepcopy(self.enemies)
            mutate(changed)
            with self.assertRaises(ValueError):
                BuildSeed.render_level_upgrade(self.catalog, changed)
        self.catalog["stages"][0]["energyCost"] += 1
        with self.assertRaises(ValueError):
            BuildSeed.render_level_upgrade(self.catalog, self.enemies)
        base = ROOT / ".artifacts/DungeonValidation"
        base.mkdir(parents=True, exist_ok=True)
        with tempfile.TemporaryDirectory(prefix="Levels", dir=base) as temporary:
            output = Path(temporary) / "Levels.sql"
            for mode in [{"balance_upgrade": True}, {"wave_upgrade": True}]:
                with self.assertRaises(ValueError):
                    write_seed(output, level_upgrade=True, **mode)
                self.assertFalse(output.exists())
            receipt = write_seed(output, level_upgrade=True)
            self.assertTrue(receipt["levelUpgrade"])
            old = (MIGRATIONS / "066DungeonLevels.sql").read_text(encoding="ascii").splitlines()
            regenerated = output.read_text(encoding="ascii").splitlines()
            first = (MIGRATIONS / "056DungeonWaves.sql").read_text(encoding="ascii").splitlines()[0]
            self.assertEqual(first, old[0])
            self.assertEqual("-- Catalog SHA256 " + receipt["catalogSha256"], regenerated[0])
            self.assertEqual(old[1:], regenerated[1:])

    # self 为 unittest.TestCase 测试用例。核对套装迁移只影响两个池且可重建，返回 None。
    def test_set_export_changes_only_the_two_pools_and_reproduces_migration(self):
        self.catalog, self.enemies = BuildSeed.legacy_dungeons(self.catalog, self.enemies)
        self.assertTrue(hasattr(BuildSeed, "render_set_upgrade"))
        sql = BuildSeed.render_set_upgrade(self.catalog, self.enemies)
        self.assertEqual(1, sql.count("UPDATE dungeon_config"))
        self.assertIn("realm_id='undying-memory'", sql)
        self.assertIn("JSON_SET(", sql)
        base = ROOT / ".artifacts/DungeonValidation"
        base.mkdir(parents=True, exist_ok=True)
        with tempfile.TemporaryDirectory(prefix="Sets", dir=base) as temporary:
            output = Path(temporary) / "Sets.sql"
            with self.assertRaises(ValueError):
                write_seed(output, set_upgrade=True, level_upgrade=True)
            receipt = write_seed(output, set_upgrade=True)
            self.assertTrue(receipt["setUpgrade"])
            self.assertEqual((MIGRATIONS / "067DungeonSets.sql").read_text(encoding="ascii"),
                             output.read_text(encoding="ascii"))
        self.catalog["stages"][0]["energyCost"] += 1
        with self.assertRaises(ValueError):
            BuildSeed.render_set_upgrade(self.catalog, self.enemies)

    # self 为 unittest.TestCase 测试用例。确保 LF 检出不改变套装迁移及来源核对，返回 None。
    def test_set_source_audit_and_export_survive_git_lf_checkout(self):
        original = Path.read_bytes
        def checkout(path):
            raw = original(path)
            return raw.replace(b"\r\n", b"\n") if path.suffix in (".json", ".csv") else raw
        with patch.object(Path, "read_bytes", checkout):
            self.assertEqual([], validate(self.catalog, verify_sources=True))
            self.assertIn("JSON_SET(", BuildSeed.render_set_upgrade(*BuildSeed.legacy_dungeons(self.catalog, self.enemies)))

    # self 是测试上下文。返回 None，核对新旧快照和单语句升级，可重复构建且禁止插入任意替代首领。
    def test_boss_upgrade_contains_reviewed_plans_only(self):
        from AuthorWaves import compose
        monsters = read_json(ROOT / "Config/Monsters/Catalog.json")
        self.assertEqual(self.enemies,compose(self.catalog,monsters))
        self.catalog, self.enemies = BuildSeed.legacy_dungeons(self.catalog, self.enemies)
        script = BuildSeed.render_boss_upgrade(self.catalog,self.enemies,monsters)
        self.assertEqual((MIGRATIONS / "092DungeonBoss.sql").read_text(encoding="ascii").split("\n",3)[3],script)
        self.assertEqual(1,script.count('UPDATE dungeon_config'))
        self.assertNotIn("SET dest.catalog",script)
        self.enemies["formations"][0]["waves"][-1]["units"][0]["definitionRef"] = "skeleton_f_e"
        with self.assertRaises(ValueError):
            BuildSeed.render_boss_upgrade(self.catalog,self.enemies,monsters)

    def test_invalid_sources_never_produce_a_seed(self):
        self.enemies["definitions"][0]["element"] = "Light"
        with self.assertRaises(ValueError):
            render_seed(self.catalog, self.enemies)

    def test_output_rejects_product_paths_traversal_and_non_ascii(self):
        for path in [ROOT / "Server/Migrations/054Dungeons.sql", Path(".artifacts/../Unsafe.sql"), Path(".artifacts/种子.sql")]:
            with self.subTest(path=path), self.assertRaises(ValueError):
                checked_output(path)

    @unittest.skipUnless(os.name == "nt", "Windows native drive and path-length boundary")
    def test_windows_output_rejects_c_drive_and_native_overlength(self):
        for path in [Path("C:/SyntheticDungeon/Insert.sql"), ROOT / ".artifacts" / ("A" * 230) / "Insert.sql"]:
            with self.subTest(path=path), self.assertRaises(ValueError):
                checked_output(path)

    def test_explicit_artifact_export_records_only_input_hashes_and_sql(self):
        base = ROOT / ".artifacts/DungeonValidation"
        base.mkdir(parents=True, exist_ok=True)
        with tempfile.TemporaryDirectory(prefix="Seed", dir=base) as temporary:
            output = Path(temporary) / "Insert.sql"
            write_seed(output)
            result = output.read_text(encoding="ascii")
            self.assertIn("-- Catalog SHA256 ", result)
            self.assertIn("-- Enemies SHA256 ", result)
            self.assertIn(render_seed(self.catalog, self.enemies), result)
            self.assertNotIn(str(ROOT), result)


if __name__ == "__main__":
    unittest.main(verbosity=2)
