"""核对神器试炼增量与既有历史迁移的独立性。"""
import copy
import tempfile
import unittest
from pathlib import Path

import BuildSeed as seed
from Validate import CATALOG, ROOT, read_json


class ArtifactSeedTests(unittest.TestCase):
    # 无参数，返回 None。增量需要保留旧的原始迁移校验，不改变之前的正式关卡。
    def test_upgrade_is_reproducible_and_distinct_from_full_seed(self):
        folder = ROOT / ".artifacts" / "DungeonValidation"
        folder.mkdir(parents=True, exist_ok=True)
        with tempfile.TemporaryDirectory(dir=folder) as temp:
            target = Path(temp) / "105ArtifactGold.sql"
            info = seed.write_seed(target, artifact_upgrade=True)
            self.assertTrue(info["artifactUpgrade"])
            installed = ROOT / "Server/Host/Foundation/Migrations" / target.name
            self.assertEqual(installed.read_text("ascii"), target.read_text("ascii"))
            additions, = seed.migration_documents(target.name)
            self.assertEqual([1, 3, 8, 16, 8], [len(additions[key]) for key in
                             ("types", "rewardIdentities", "stages", "templates", "formations")])
            self.assertTrue(all(v["typeId"] == "artifact_stone" for v in additions["stages"]))
            self.assertNotIn("UPDATE inventory", target.read_text("ascii"))
            self.assertNotIn("INSERT INTO mail_", target.read_text("ascii"))
            with self.assertRaises(ValueError):
                seed.write_seed(target, stat_upgrade=True, artifact_upgrade=True)

    # 无参数，返回 None。检查装备熔晶独立迁移只携带二档配置，并可与历史副本迁移分别复建。
    def test_crystal_upgrade_carries_the_two_default_tables_only(self):
        folder = ROOT / ".artifacts" / "DungeonValidation"
        folder.mkdir(parents=True, exist_ok=True)
        with tempfile.TemporaryDirectory(dir=folder) as temp:
            target = Path(temp) / "107ReforgeChance.sql"
            info = seed.write_seed(target, reforge_upgrade=True)
            self.assertTrue(info["reforgeUpgrade"])
            installed = ROOT / "Server/Host/Foundation/Migrations" / target.name
            self.assertEqual(installed.read_text("ascii"), target.read_text("ascii"))
            changes, = seed.migration_documents(target.name)
            stages = {s["id"]: s for s in read_json(CATALOG)["stages"]}
            self.assertEqual([[key, n, [dict(id="reforge_crystal", quantity=qty)], stages[key]["chanceRewards"]]
                              for key, n, qty in [("equipment_50", 6, 4), ("equipment_60", 7, 8)]], changes)
            with self.assertRaises(ValueError):
                seed.write_seed(target, reforge_upgrade=True, artifact_upgrade=True)

    # 无参数，返回 None。超出本次评审范围的来源变更须被拒绝。
    def test_other_existing_changes_do_not_hide_inside_patch(self):
        catalog = read_json(CATALOG)
        enemies = read_json(CATALOG.with_name("Enemies.json"))
        before = copy.deepcopy((catalog, enemies))
        seed.render_artifact_upgrade(catalog, enemies)
        self.assertEqual(before, (catalog, enemies))
        catalog["stages"][0]["energyCost"] += 1
        with self.assertRaises(ValueError):
            seed.render_artifact_upgrade(catalog, enemies)
        catalog = read_json(CATALOG)
        next(s for s in catalog["stages"] if s["typeId"] == "gold")["fixedRewards"][0]["quantity"] += 2
        with self.assertRaises(ValueError):
            seed.render_artifact_upgrade(catalog, enemies)


if __name__ == "__main__":
    unittest.main()
