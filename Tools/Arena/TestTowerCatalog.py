"""竞技场固定关卡离线回归，直接运行本文件即可，无需启动服务或连接数据库。"""
import hashlib
import json
import unittest

import BuildTowerCatalog as tower


class TowerCatalogTests(unittest.TestCase):
    # cls 是测试类，返回 None。只从当前配表生成一次结果，避免检查陈旧的导出物。
    @classmethod
    def setUpClass(cls):
        cls.data = tower.catalog()
        cls.stages = cls.data["stages"]

    # self 是测试上下文，返回 None。保留原阵容完整快照，后续关不得伪造历史对照行或换位重复。
    def test_defense_rosters_and_authorship(self):
        self.assertEqual(list(range(1, 131)), [s["stage"] for s in self.stages])
        original = tower.rows(tower.CONFIG / "Formations.csv")[:100]
        digest = hashlib.sha256(json.dumps(original, sort_keys=True, separators=(",", ":")).encode()).hexdigest()
        self.assertEqual("1bf59c833fc2d9008a574b365ce5c189cbf65cbb1ade4c3f45974c11e0ae2d19", digest)
        self.assertEqual(list(range(1, 101)), sorted(s["sourceRow"] for s in self.stages[:100]))
        self.assertEqual(130, len({tuple(sorted(d["heroId"] for d in s["defenders"])) for s in self.stages}))
        for s in self.stages[100:]:
            self.assertEqual((60, 20, 0, []), (s["level"], s["reward"], s["sourceRow"], s["sourceMembers"]))
            self.assertEqual([1, 2, 3, 4], [d["slot"] for d in s["defenders"]])
            for d in s["defenders"]:
                self.assertEqual((6, 6, 30), (d["stars"], d["awakenings"], d["artifactLevel"]))
                tier = 28 if (s["stage"], d["slot"]) == (118, 4) else 30 + (s["stage"] - 101) // 10
                self.assertEqual(str(tier), d["buildId"].split("-")[-1])

    # self 是测试上下文，返回 None。防止复测关卡退回高平局阵容，核对替换者的职责及实装神器。
    def test_silver_trial_slots_and_class_matched_artifacts(self):
        expected = {
            104: (1, "c2036", "guard", "efk03"), 111: (2, "c1090", "medic", "efh04"),
            116: (2, "c1102", "medic", "efh01"), 117: (2, "c1090", "medic", "efh04"),
            118: (4, "c2009", "bruiser", "efw01"), 119: (1, "c5001", "guard", "efk03"),
            123: (1, "c5001", "guard", "efk03"), 124: (4, "c1103", "duelist", "efa03"),
            129: (4, "c2011", "cleave", "efa07"), 130: (2, "c1090", "medic", "efh04"),
        }
        for stage, (slot, hero, role, artifact) in expected.items():
            d = self.stages[stage - 1]["defenders"][slot - 1]
            self.assertEqual((hero, role, artifact), (d["heroId"], d["role"], d["artifactId"]), stage)

    # self 是测试上下文，返回 None。首通每关 10 分，银 V 和银 IV 的积分与一次性晋升奖励保持一致。
    def test_silver_score_boundaries(self):
        self.assertEqual(1300, len(self.stages) * 10)
        for stage, division, stones in [(100, 5, 360), (119, 5, 360), (120, 4, 480), (130, 4, 480)]:
            unlocked = [r for r in self.data["ranks"] if r["requiredScore"] <= stage * 10]
            self.assertEqual(("silver", division), (unlocked[-1]["rankId"], unlocked[-1]["division"]))
            self.assertEqual(stones, sum(r["skystones"] for r in unlocked))

    # self 是测试上下文，返回 None。相同英雄和职责下验证实际整数词条的变化，避免配置分位不同但装备相同。
    def test_adjustment_preserves_layout_and_reduces_each_existing_high_tier(self):
        current = tower.GearDesigner()
        prior = tower.GearDesigner()
        heroes = tower.indexed(tower.TABLES / "battle_heroes.csv", "id")
        for tier_id, tier in prior.tiers.items():
            tier.update(rollQuantile=tier["allocationQuantile"], lowerRollBp="0")
        seen = set()
        for stage in self.stages[:100]:
            for fighter in stage["defenders"]:
                key = fighter["buildId"]
                if key in seen:
                    continue
                seen.add(key)
                tier_id = key.split("-")[-1]
                args = (heroes[fighter["heroId"]], fighter["role"], tier_id)
                before = prior.build(*args)["equipment"]
                after = current.build(*args)["equipment"]
                if int(tier_id) <= 15:
                    self.assertEqual(before, after)
                    continue
                self.assertNotEqual(before, after, key)
                for left, right in zip(before, after, strict=True):
                    for field in ("slot", "setId", "mainStat"):
                        self.assertEqual(left[field], right[field])
                    for a, b in zip(left["substats"], right["substats"], strict=True):
                        self.assertEqual(a["kind"], b["kind"])
                        self.assertGreaterEqual(a["value"], b["value"], key)
                        self.assertGreater(b["value"], 0)

    # self 是测试上下文，返回 None。核对新增三档按整数预算增长，末档不超过旧百关上限。
    def test_silver_steps_change_real_stats_without_exceeding_old_cap(self):
        designer = tower.GearDesigner()
        heroes = tower.indexed(tower.TABLES / "battle_heroes.csv", "id")
        for hero, role in [("c2042", "guard"), ("c1091", "medic"), ("c1109", "cleave")]:
            values = []
            for tier in ("29", "30", "31", "32"):
                build = designer.build(heroes[hero], role, tier)
                self.assertEqual((85, "epic", 15), (build["itemLevel"], build["grade"], build["enhance"]))
                values.append([s["value"] * (100 if s["kind"] == "speed" else 1)
                               for p in build["equipment"] for s in p["substats"]])
            sums = [sum(v) for v in values]
            self.assertEqual(sorted(set(sums)), sums, hero)
            cap = designer.tiers["32"].copy()
            cap.update(rollQuantile="0.90", lowerRollBp="0")
            designer.tiers["prior"] = cap
            prior = designer.build(heroes[hero], role, "prior")
            limit = [s["value"] * (100 if s["kind"] == "speed" else 1)
                     for p in prior["equipment"] for s in p["substats"]]
            self.assertTrue(all(a <= b for a, b in zip(values[-1], limit, strict=True)))


if __name__ == "__main__":
    unittest.main(verbosity=2)
