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

    def test_project_authored_enemy_catalog_is_valid(self):
        self.assertEqual([], validate_enemies(self.enemies))

    def test_all_resource_stages_have_two_waves_and_seven_distinct_original_bosses(self):
        self.assertEqual(2,self.enemies['schema'],'One-wave preview Slimes do not implement the supplied original battle flow.')
        self.assertEqual('Monsters/Catalog.json',self.enemies['monsterCatalog'])
        stages=read_json(CATALOG)['stages'];formations={f['id']:f for f in self.enemies['formations']}
        self.assertEqual(56,len(formations));bosses={}
        for stage in stages:
            f=formations[stage['enemyRef']];self.assertEqual(stage['id'],f['id'])
            self.assertEqual([False,True],[w['isBoss'] for w in f['waves']])
            self.assertEqual([3,1],[len(w['units']) for w in f['waves']])
            bosses.setdefault(stage['typeId'],set()).add(f['waves'][1]['units'][0]['definitionRef'])
        self.assertTrue(all(len(v)==1 for v in bosses.values()))
        self.assertEqual(7,len({next(iter(v)) for v in bosses.values()}))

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

    def test_all_templates_use_difficulty_levels_and_boss_bonus_without_changing_budgets(self):
        original, = migration_documents("058DungeonBalance.sql")
        levels = [20, 35, 50, 65, 80, 95, 110]
        templates = {t["id"]: t for t in original["templates"]}
        formations = {f["id"]: f for f in original["formations"]}
        (catalog, baseline), changes = BuildSeed.split_starters(read_json(CATALOG), self.enemies)
        self.assertEqual([1, 1], [row["level"] for row in changes[1]["templates"]])
        for stage in catalog["stages"]:
            for wave in formations[stage["enemyRef"]]["waves"]:
                for unit in wave["units"]:
                    template = templates[unit["templateRef"]]
                    template["level"] = levels[stage["difficulty"] - 1] + (10 if wave["isBoss"] else 0)
        self.assertEqual(original, baseline)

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

    def test_wave_migration_preserved_first_budgets_and_only_changed_economy_enemy_refs(self):
        old, first = migration_documents("054Dungeons.sql")
        waves, enemies, monsters = migration_documents("056DungeonWaves.sql")
        script = (MIGRATIONS / "056DungeonWaves.sql").read_text(encoding="ascii").split("\n", 3)[3]
        self.assertEqual(script, BuildSeed.render_wave_upgrade(waves, enemies, monsters))
        self.assertEqual(first["templates"], enemies["templates"])
        (current, _), _ = BuildSeed.split_starters(read_json(CATALOG), self.enemies)
        upgrades = migration_documents("067DungeonSets.sql")
        for kind, pool in zip(("equipment", "accessory"), upgrades, strict=True):
            live = next(t for t in current["types"] if t["id"] == kind)
            original = next(t for t in waves["types"] if t["id"] == kind)
            self.assertEqual(pool, live["equipmentSelection"]["sets"])
            live["equipmentSelection"]["sets"] = original["equipmentSelection"]["sets"]
        current["references"]["equipmentSets"] = waves["references"]["equipmentSets"]
        current["provenance"]["sourcePins"] = waves["provenance"]["sourcePins"]
        self.assertEqual(waves, current)
        self.assertEqual(monsters, read_json(ROOT / "Config/Monsters/Catalog.json"))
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
        self.assertEqual(read_json(ROOT/'Config/Monsters/Catalog.json'),json.loads(bytes.fromhex(encoded[2]).decode('utf-8')))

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

    def test_balance_migration_reproduces_historical_sql_and_separates_all_stage_budgets(self):
        installed, = migration_documents("058DungeonBalance.sql")
        # The prior seed was exported on Windows before the current LF checkout.
        old_levels = {t["id"]: t["level"] for t in installed["templates"]}
        (baseline, restored), _ = BuildSeed.split_starters(self.catalog, copy.deepcopy(self.enemies))
        for template in restored["templates"]:
            template["level"] = old_levels[template["id"]]
        self.assertEqual(installed, restored)
        history = (MIGRATIONS / "058DungeonBalance.sql").read_text(encoding="ascii")
        legacy_bytes = (json.dumps(restored, ensure_ascii=False, indent=2) + "\n").replace("\n","\r\n").encode("utf-8")
        self.assertIn("-- Enemies SHA256 " + hashlib.sha256(legacy_bytes).hexdigest(), history)
        self.assertEqual(history.split("\n", 3)[3], BuildSeed.render_balance_upgrade(baseline, restored))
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
        (catalog, enemies), changes = BuildSeed.split_starters(self.catalog, self.enemies)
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

    # self 为测试实例，返回 None。核对 080 和 091 可重建，并阻止意外把其他经济参数混入经验调整。
    def test_experience_upgrade_is_reproducible_and_limited_to_account_xp(self):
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

    def test_level_migration_reproduces_only_level_edits_and_rejects_other_scope(self):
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

    def test_set_export_changes_only_the_two_pools_and_reproduces_migration(self):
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

    def test_set_source_audit_and_export_survive_git_lf_checkout(self):
        original = Path.read_bytes
        def checkout(path):
            raw = original(path)
            return raw.replace(b"\r\n", b"\n") if path.suffix in (".json", ".csv") else raw
        with patch.object(Path, "read_bytes", checkout):
            self.assertEqual([], validate(self.catalog, verify_sources=True))
            self.assertIn("JSON_SET(", BuildSeed.render_set_upgrade(self.catalog, self.enemies))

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
