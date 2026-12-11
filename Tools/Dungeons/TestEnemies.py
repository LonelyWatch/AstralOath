"""Enemy-authoring and deterministic seed boundary regressions; no database access."""
import copy
import json
import os
import re
import tempfile
import unittest
from pathlib import Path

from BuildSeed import checked_output, render_seed, write_seed
import BuildSeed
from EnemyConfig import validate_enemies
from Validate import ROOT, CATALOG, read_json, validate

ENEMIES = CATALOG.with_name("Enemies.json")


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
        self.assertEqual(49,len(formations));bosses={}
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
        self.enemies["templates"][0].update(level=10000, rank="Elite")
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
        self.invalid(lambda e: e["templates"][0].update(level=10001))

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

    def test_source_budgets_and_economy_are_unchanged_from_the_first_dungeon_migration(self):
        migration=ROOT/'Server/Host/Foundation/Migrations/054Dungeons.sql'
        values=re.findall(r'CONVERT\(0x([0-9A-F]+) USING utf8mb4\)',migration.read_text(encoding='ascii'))
        original=[json.loads(bytes.fromhex(v).decode('utf-8')) for v in values]
        self.assertEqual(2,len(original))
        current=read_json(CATALOG);old=original[0]
        for stage in current['stages']:stage.pop('enemyRef')
        for stage in old['stages']:stage.pop('enemyRef')
        self.assertEqual(old,current)
        self.assertEqual(original[1]['templates'],self.enemies['templates'])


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
