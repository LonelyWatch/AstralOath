"""Behavioral regression: editable tuning, semantic contracts and shared budget."""
import copy
import contextlib
import io
import json
import unittest
from unittest.mock import patch

from Validate import ROOT, CATALOG, main as validate_main, read_json, validate
from Simulate import available_stages, enhancement_budget, rank_progress, stage_rows


class CatalogTests(unittest.TestCase):
    def setUp(self):
        self.catalog = read_json(CATALOG)

    def invalid(self, mutate):
        mutate(self.catalog)
        self.assertTrue(validate(self.catalog), "Invalid catalog must be rejected")

    # 验证装备专属判定与饰品保底相互独立。无参数，无返回值。
    def test_crystals_are_rolled_only_in_two_equipment_stages(self):
        rows = {s["id"]: s for s in self.catalog["stages"]}
        self.assertEqual({"equipment_50", "equipment_60"}, {k for k, s in rows.items() if "chanceRewards" in s})
        labels = {s["关卡ID"]: s["该类型实际奖励"] for s in stage_rows(self.catalog)}
        for suffix, quantity, bp, fixed in [("50", 3, 2000, 4), ("60", 4, 3000, 8)]:
            stage = rows["equipment_" + suffix]
            self.assertEqual([], stage["fixedRewards"])
            self.assertEqual([dict(id="reforge_crystal", quantity=quantity, probabilityBp=bp)], stage["chanceRewards"])
            self.assertIn(f"{bp / 100:g}%概率获得星辉熔晶×{quantity}", labels[stage["id"]])
            self.assertEqual([dict(id="reforge_crystal", quantity=fixed)], rows["accessory_" + suffix]["fixedRewards"])

    # 无参数，无返回值。配置拒绝越界、叠发、非装备关和不合法的奖励。
    def test_crystal_chance_rejects_malformed_or_duplicate_rewards(self):
        valid = dict(id="reforge_crystal", quantity=3, probabilityBp=2000)
        for stage_id, rewards, fixed in [
                ("equipment_50", [], []),
                ("equipment_50", [dict(valid, probabilityBp=0)], []),
                ("equipment_50", [dict(valid, probabilityBp=10000)], []),
                ("equipment_50", [dict(valid, quantity=10000001)], []),
                ("equipment_60", [dict(valid, probabilityBp=10001)], []),
                ("equipment_60", [dict(valid, quantity=0)], []),
                ("equipment_60", [dict(valid, id="gold")], []),
                ("equipment_60", [valid, valid], []),
                ("equipment_50", [valid], [dict(id="reforge_crystal", quantity=4)]),
                ("equipment_40", [valid], []), ("accessory_60", [valid], [])]:
            config = copy.deepcopy(self.catalog)
            stage = next(s for s in config["stages"] if s["id"] == stage_id)
            stage.update(chanceRewards=rewards, fixedRewards=fixed)
            self.assertTrue(validate(config), (stage_id, rewards, fixed))

    # self 为目录测试实例，返回 None。验证相同体力下材料关保持入门保底、正式档位收益严格递增。
    def test_material_stages_improve_on_the_starter_without_a_new_tie(self):
        for kind, unit in [
            ("equipment_stone", "ma_est2e"),
            ("accessory_stone", "ma_est2j"),
            ("penguin", "ma_m8011"),
            ("spirit_flower", "ma_elemental_1"),
        ]:
            stages = sorted((s for s in self.catalog["stages"] if s["typeId"] == kind), key=lambda s: s["difficulty"])
            self.assertEqual([8] * 8, [s["energyCost"] for s in stages])
            self.assertEqual([[{"id": unit, "quantity": count}] for count in (1, 2, 3)],
                             [s["fixedRewards"] for s in stages[:3]], kind)
            ids = sorted({r["id"] for s in stages for r in s["fixedRewards"]})
            if kind == "spirit_flower":
                # 花用于不同星级，按高阶到低阶逐级比较，不假设它们能按固定比例兑换。
                rewards = [{r["id"]: r["quantity"] for r in s["fixedRewards"]} for s in stages]
                amounts = [tuple(row.get(key, 0) for key in reversed(ids)) for row in rewards]
            else:
                value = dict(zip(ids, (1, 3, 9), strict=True))
                amounts = [sum(value[r["id"]] * r["quantity"] for r in s["fixedRewards"]) for s in stages]
            self.assertTrue(all(b > a for a, b in zip(amounts, amounts[1:])), (kind, amounts))

    # self 为目录测试实例。返回 None，核对神器石独立关卡和真实库存键，全部档位与现有强化石关使用同一体力及账号经验。
    def test_artifact_stages_are_independent_and_use_real_balances(self):
        self.assertEqual({"id": "artifact_stone", "displayName": "神器强化石", "equipmentSelection": None},
                         self.catalog["types"][-1])
        stones = ("lesserCharm", "greaterCharm", "epicCharm")
        self.assertEqual([{"id": key, "family": "artifact_stone", "tier": tier}
                          for tier, key in enumerate(stones, 1)], self.catalog["rewardIdentities"][-3:])
        compare = sorted((s for s in self.catalog["stages"] if s["typeId"] == "equipment_stone"),
                         key=lambda stage: stage["difficulty"])
        expected = [(1, 0, 0), (2, 0, 0), (3, 0, 0), (1, 1, 0), (2, 1, 0), (0, 2, 0), (2, 2, 0), (1, 0, 1)]
        for stage, source, counts in zip(self.catalog["stages"][-8:], compare, expected, strict=True):
            ident = source["id"].replace("equipment_stone_", "artifact_stone_")
            self.assertEqual(stage, dict(source, id=ident, typeId="artifact_stone", enemyRef=ident,
                             fixedRewards=[{"id": key, "quantity": n} for key, n in zip(stones, counts) if n]))
            self.assertEqual(8, stage["energyCost"])

    # self 为目录测试实例。返回 None，要求八类均有入门及七档正式关卡。
    def test_source_accepts_eight_types_each_with_starter_and_seven_tiers(self):
        self.assertEqual([], validate(self.catalog))
        self.assertEqual(8, len(self.catalog["types"]))
        self.assertEqual(64, len(self.catalog["stages"]))

    # self 为目录测试实例。返回 None，历史 56 关与 49 关只接受对应的迁移标志。
    def test_pre_artifact_catalog_requires_explicit_legacy_mode(self):
        old = copy.deepcopy(self.catalog)
        old["types"] = old["types"][:-1]
        old["rewardIdentities"] = old["rewardIdentities"][:-3]
        old["stages"] = old["stages"][:-8]
        for stage in old["stages"]:
            if stage["typeId"] == "gold":
                stage["fixedRewards"][0]["quantity"] //= 2
        self.assertTrue(validate(old))
        self.assertEqual([], validate(old, historical_types=True))
        # 早期 056 至 096 尚未投放重铸材料，只允许旧版本缺失这一个物品。
        current = copy.deepcopy(self.catalog)
        for sample in (old, current):
            sample["rewardIdentities"] = [r for r in sample["rewardIdentities"] if r["id"] != "reforge_crystal"]
            for stage in sample["stages"]:
                stage.pop("chanceRewards", None)
                stage["fixedRewards"] = [r for r in stage["fixedRewards"] if r["id"] != "reforge_crystal"]
        self.assertTrue(validate(current))
        self.assertEqual([], validate(old, historical_types=True))
        incomplete = copy.deepcopy(old)
        incomplete["rewardIdentities"].pop()
        self.assertTrue(validate(incomplete, historical_types=True))
        self.assertEqual(1584000, enhancement_budget(old)["goldProduced"])
        old["stages"] = [s for s in old["stages"] if s["difficulty"]]
        old["equipmentDropTables"] = [r for r in old["equipmentDropTables"] if r["id"] != "drop_starter"]
        self.assertTrue(validate(old, historical_types=True))
        self.assertEqual([], validate(old, historical_stages=True))
        self.assertEqual(1584000, enhancement_budget(old)["goldProduced"])

    # self 为目录测试实例。返回 None，大小写变体、错发其他家族和复制旧副本敌阵都应拒绝。
    def test_only_registered_artifact_charm_keys_and_own_formations_are_accepted(self):
        for invalid in ("lessercharm", "LesserCharm", "lesserCHARM", "fakeCharm", "ma_est2e"):
            with self.subTest(invalid=invalid):
                candidate = copy.deepcopy(self.catalog)
                candidate["rewardIdentities"][-3]["id"] = invalid
                for stage in candidate["stages"][-8:]:
                    for reward in stage["fixedRewards"]:
                        if reward["id"] == "lesserCharm":
                            reward["id"] = invalid
                self.assertTrue(validate(candidate))
        candidate = copy.deepcopy(self.catalog)
        candidate["stages"][-1]["enemyRef"] = "equipment_stone_60"
        self.assertTrue(validate(candidate))
        self.invalid(lambda c: c["stages"][-1]["fixedRewards"][0].update(id="ma_est2e"))

    # self 为目录测试实例。返回 None，实测每档强化经验与实际喂入计费，满破以已有五次突破为前提。
    def test_artifact_budget_counts_whole_stones_and_overflow_gold(self):
        import Simulate
        model = Simulate.artifact_budget(self.catalog)
        self.assertEqual(360, model["energyBudget"])
        self.assertEqual([1800, 3600, 5400, 7200, 9000, 10800, 14400, 18000],
                         [row["xpPerRun"] for row in model["stages"]])
        normal, capped = model["stages"][-1]["targets"]
        self.assertEqual((15, 36000, 2, 396000, 5, 56), tuple(normal[k] for k in
            ("level", "requiredExperience", "stoneRuns", "goldConsumed", "goldRuns", "energy")))
        self.assertEqual((30, 139500, 140400, 8, 1544400, 17, 200), tuple(capped[k] for k in
            ("level", "requiredExperience", "fedExperience", "stoneRuns", "goldConsumed", "goldRuns", "energy")))
        self.assertEqual(900, capped["wastedExperience"])
        self.assertEqual(37800, model["stages"][5]["targets"][0]["fedExperience"])
        labels = {r["关卡ID"]: r["该类型实际奖励"] for r in stage_rows(self.catalog)}
        self.assertEqual("下级神器强化石×1；传说神器强化石×1", labels["artifact_stone_60"])

    def test_stage_rewards_distinguish_equipment_guarantee_from_accessories(self):
        rewards = {r["关卡ID"]: r["该类型实际奖励"] for r in stage_rows(self.catalog)}
        self.assertIn("2–3件装备", rewards["equipment_1"])
        self.assertIn("速度套", rewards["equipment_60"])
        self.assertIn("1件饰品", rewards["accessory_1"])
        self.assertNotIn("速度套", rewards["accessory_60"])

    def test_unknown_schema_rejected(self):
        self.invalid(lambda c: c.update(schema=2))

    def test_typo_field_rejected(self):
        self.invalid(lambda c: c["stages"][0].update(energyCosts=8))

    def test_missing_difficulty_rejected(self):
        self.invalid(lambda c: c["stages"].pop())

    def test_duplicate_stage_rejected(self):
        self.invalid(lambda c: c["stages"].__setitem__(1, copy.deepcopy(c["stages"][0])))

    def test_unknown_type_rejected(self):
        self.invalid(lambda c: c["stages"][0].update(typeId="unknown"))

    def test_rank_gate_and_difficulty_must_match(self):
        self.invalid(lambda c: c["stages"][1].update(unlockRank=20))

    def test_boolean_not_accepted_as_integer(self):
        self.invalid(lambda c: c["stages"][0].update(energyCost=True))

    def test_boolean_rank_gate_rejected(self):
        self.invalid(lambda c: c["unlocks"].__setitem__(0,True))

    def test_non_object_cli_returns_structured_failure(self):
        real_read = read_json
        def read_candidate(path):
            return [] if path == CATALOG else real_read(path)
        output=io.StringIO()
        with patch("sys.argv",["Validate.py"]), patch("Validate.read_json",side_effect=read_candidate), contextlib.redirect_stdout(output):
            self.assertEqual(1, validate_main())
        self.assertFalse(json.loads(output.getvalue())["valid"])

    def test_relative_cli_catalog_is_resolved_from_the_project_root(self):
        output = io.StringIO()
        with patch("sys.argv", ["Validate.py", "--catalog", "Config/Dungeons/Catalog.json"]), contextlib.redirect_stdout(output):
            self.assertEqual(0, validate_main())
        self.assertTrue(json.loads(output.getvalue())["valid"])

    def test_reward_quantity_positive(self):
        self.invalid(lambda c: c["stages"][-1]["fixedRewards"][0].update(quantity=0))

    def test_unknown_material_rejected(self):
        self.invalid(lambda c: c["stages"][-1]["fixedRewards"][0].update(id="ma_guess"))

    def test_other_family_material_rejected(self):
        self.invalid(lambda c: c["stages"][14]["fixedRewards"][0].update(id="ma_est2j"))

    def test_potion_and_other_unallocated_rewards_rejected(self):
        for ident in ["ma_awakenjump_1", "rune", "catalyst", "mola"]:
            with self.subTest(id=ident):
                catalog = copy.deepcopy(self.catalog)
                catalog["rewardIdentities"].append({"id":ident,"family":"spirit_flower","tier":1})
                catalog["stages"][-1]["fixedRewards"].append({"id":ident,"quantity":1})
                self.assertTrue(validate(catalog))

    def test_operator_can_rebalance_probabilities_without_rewriting_a_source_pin(self):
        self.catalog["equipmentDropTables"][0]["rows"][0]["probabilityBp"] += 1
        self.catalog["equipmentDropTables"][0]["rows"][1]["probabilityBp"] -= 1
        self.assertEqual([], validate(self.catalog))

    def test_operator_can_change_cost_without_renaming_the_stage(self):
        stage = self.catalog["stages"][0]
        stage["energyCost"] = 9
        self.assertEqual("equipment_1", stage["id"])
        self.assertEqual([], validate(self.catalog))

    def test_operator_can_change_gates_without_renaming_stages_or_drop_tables(self):
        self.catalog["unlocks"] = [1, 8, 18, 28, 38, 48, 58]
        for stage in self.catalog["stages"]:
            stage["unlockRank"] = 1 if stage["difficulty"] == 0 else self.catalog["unlocks"][stage["difficulty"] - 1]
        self.assertEqual("equipment_10", self.catalog["stages"][1]["id"])
        self.assertEqual([], validate(self.catalog))

    def test_non_increasing_gates_rejected(self):
        self.invalid(lambda c: c["unlocks"].__setitem__(1, 1))

    def test_each_type_requires_each_difficulty_once(self):
        self.invalid(lambda c: c["stages"][1].update(difficulty=1, unlockRank=1))

    def test_known_enemy_formation_can_be_enabled(self):
        self.catalog["stages"][0]["enemyRef"] = read_json(CATALOG.with_name("Enemies.json"))["formations"][0]["id"]
        self.assertEqual([], validate(self.catalog))

    def test_unknown_enemy_formation_rejected(self):
        self.invalid(lambda c: c["stages"][0].update(enemyRef="guessed_formation"))

    def test_enemy_reference_cannot_be_an_external_path(self):
        self.invalid(lambda c: c["stages"][0].update(enemyRef="../Enemies.json"))

    def test_probability_sum_is_exact(self):
        self.invalid(lambda c: c["equipmentDropTables"][0]["rows"][0].update(probabilityBp=3619))

    def test_unknown_slot_rejected(self):
        self.invalid(lambda c: c["types"][0]["equipmentSelection"]["slots"][0].update(id="ring"))

    def test_all_equipment_sets_are_reachable_in_both_independent_pools(self):
        allowed = read_json(ROOT / "Config/Equipment/EnhanceRules.json")["allowedSets"]
        self.assertEqual(24, len(allowed))
        self.assertEqual(24, len(set(allowed)))
        for kind in ("equipment", "accessory"):
            pool = next(t for t in self.catalog["types"] if t["id"] == kind)["equipmentSelection"]["sets"]
            self.assertEqual(allowed, [r["id"] for r in pool])
            self.assertEqual([417] * 16 + [416] * 8, [r["weightBp"] for r in pool])
            pool[0]["weightBp"] -= 1
            pool[-1]["weightBp"] += 1
            self.assertEqual([], validate(self.catalog))

    def test_legacy_pool_is_not_a_valid_new_configuration(self):
        self.invalid(lambda c: c["types"][1]["equipmentSelection"].update(
            sets=[{"id":"speed","weightBp":5000}, {"id":"critical","weightBp":5000}]))

    def test_unknown_set_rejected(self):
        self.invalid(lambda c: c["types"][0]["equipmentSelection"]["sets"][0].update(id="unsupported"))

    def test_slot_weights_sum_rejected(self):
        self.invalid(lambda c: c["types"][0]["equipmentSelection"]["slots"][0].update(weightBp=2499))

    def test_source_path_escape_rejected(self):
        self.invalid(lambda c: c["references"].update(rankExperience="../Outside.json"))

    def test_historical_source_pin_drift_is_not_a_runtime_tuning_lock(self):
        self.catalog["provenance"]["sourcePins"][0]["sha256"] = "0" * 64
        self.assertEqual([], validate(self.catalog))

    def test_explicit_source_audit_still_rejects_historical_pin_drift(self):
        self.catalog["provenance"]["sourcePins"][0]["sha256"] = "0" * 64
        self.assertTrue(validate(self.catalog, verify_sources=True))

    def test_explicit_source_audit_detects_rebalanced_original_distribution(self):
        self.catalog["equipmentDropTables"][0]["rows"][0]["probabilityBp"] += 1
        self.catalog["equipmentDropTables"][0]["rows"][1]["probabilityBp"] -= 1
        self.assertTrue(validate(self.catalog, verify_sources=True))

    def test_ascii_identifier_rejected(self):
        self.invalid(lambda c: c["types"][0].update(id="装备"))

    def test_each_type_may_tune_its_own_experience(self):
        self.catalog["stages"][7]["accountExperience"] = 1401
        self.assertEqual([], validate(self.catalog))

    def test_each_type_may_tune_its_own_increasing_gate(self):
        self.catalog["stages"][1]["unlockRank"] = 8
        self.assertEqual([], validate(self.catalog))

    def test_simulation_numeric_parameters_are_tunable_not_runtime_contract_constants(self):
        self.catalog["accountModel"].update(initialEnergy=160, recoverSeconds=120, daySeconds=43200)
        self.assertEqual([], validate(self.catalog))


class SimulationTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.catalog = read_json(CATALOG)

    # self 为测试实例，返回 None。校验各档八类副本经验一致、体力不变，模拟开服三天的领体与额外购体。
    def test_launch_energy_and_skystone_purchases(self):
        stages = self.catalog["stages"]
        for difficulty, xp in enumerate([450, 900, 1000, 4200, 11500, 15500, 20000, 25000]):
            self.assertEqual([(8, xp)] * 8, [(s["energyCost"], s["accountExperience"])
                                            for s in stages if s["difficulty"] == difficulty])
        # 开服一次性 888，每日 4 片叶子、免费及友情体力，可再用 120 天空石买四次。
        for daily, expected in [(400, [27, 32, 38]), (640, [28, 37, 43])]:
            for days, rank in enumerate(expected, 1):
                with self.subTest(daily=daily, days=days):
                    catalog = copy.deepcopy(self.catalog)
                    catalog["accountModel"]["initialEnergy"] += 888 + daily * days
                    progress = rank_progress(catalog, days=days, battle_seconds=0)
                    self.assertEqual(rank, progress["snapshots"][-1]["rank"])

    def test_real_24h_half_refund_target_ranks(self):
        result = rank_progress(self.catalog)
        self.assertEqual([18,19,21,25], [s["rank"] for s in result["snapshots"]])

    def test_finite_duration_and_no_future_recovery(self):
        result = rank_progress(self.catalog, battle_seconds=60)
        self.assertEqual([17,19,21,25], [s["rank"] for s in result["snapshots"]])
        self.assertEqual(324, result["snapshots"][0]["naturalReceived"])

    def test_changed_cost_never_spends_unavailable_energy_at_any_duration(self):
        catalog = copy.deepcopy(self.catalog)
        for stage in catalog["stages"]:
            stage["energyCost"] = 9
        for seconds in [0, 30, 60]:
            with self.subTest(seconds=seconds):
                result = rank_progress(catalog, days=1, battle_seconds=seconds)
                self.assertGreaterEqual(result["snapshots"][0]["energyCarry"], 0)

    def test_unreachable_first_gate_reports_no_runs_instead_of_crashing(self):
        catalog = copy.deepcopy(self.catalog)
        for stage in catalog["stages"]:
            stage["unlockRank"] += 1
        result = rank_progress(catalog, days=1)
        self.assertEqual(0, result["snapshots"][0]["runsStarted"])

    def test_cost_above_natural_cap_never_starts_a_battle_or_creates_debt(self):
        catalog = copy.deepcopy(self.catalog)
        for stage in catalog["stages"]:
            stage["energyCost"] = 1000000
        for seconds in [0, 30, 60]:
            with self.subTest(seconds=seconds):
                day = rank_progress(catalog, days=1, battle_seconds=seconds)["snapshots"][0]
                self.assertEqual(0, day["runsStarted"])
                self.assertEqual(0, day["energySpent"])
                self.assertEqual(150, day["energyCarry"])

    def test_budget_uses_actual_day_recovery_and_reports_unspent_energy(self):
        catalog = copy.deepcopy(self.catalog)
        catalog["accountModel"]["recoverSeconds"] = 120
        next(s for s in catalog["stages"] if s["typeId"] == "gold" and s["difficulty"] == 7)["energyCost"] = 9
        result = enhancement_budget(catalog)
        self.assertEqual(720, result.get("energyBudget"))
        self.assertEqual(69, result["goldRuns"])
        self.assertEqual(3, result["energyCarry"])

    def test_unaffordable_stone_target_is_not_reported_as_actual_overspending(self):
        catalog = copy.deepcopy(self.catalog)
        for stage in catalog["stages"]:
            if stage["typeId"].endswith("_stone"):
                stage["energyCost"] = 100
        result = enhancement_budget(catalog)
        self.assertFalse(result["sufficient"])
        self.assertLessEqual(result["energy"], result.get("energyBudget", -1))
        self.assertGreater(result.get("targetStoneEnergy", 0), result.get("energyBudget", 0))

    def test_refund_and_carry_energy_ledger(self):
        result = rank_progress(self.catalog)
        self.assertEqual(86400, result.get("daySeconds"))
        self.assertEqual("1/2", result.get("refundFraction"))
        self.assertTrue(result["snapshots"])
        for day in result["snapshots"]:
            self.assertEqual(150+day["naturalReceived"]+day["rankRefundReceived"]-day["energySpent"], day["energyCarry"])

    def test_old_difficulty_remains_available(self):
        self.assertEqual(["gold_starter","gold_1","gold_10","gold_20"], [s["id"] for s in available_stages(self.catalog,27,"gold")])

    # self 为目录测试实例。返回 None，核对八档金币逐档翻倍，体力、账号经验和材料类型不变。
    def test_gold_stages_double_all_eight_tiers(self):
        rows = sorted((r for r in self.catalog["stages"] if r["typeId"] == "gold"), key=lambda r: r["difficulty"])
        self.assertEqual([8] * 8, [s["energyCost"] for s in rows])
        self.assertEqual([450, 900, 1000, 4200, 11500, 15500, 20000, 25000], [s["accountExperience"] for s in rows])
        old = [3000, 5000, 8000, 12000, 18000, 26000, 36000, 48000]
        self.assertEqual([[{"id": "gold", "quantity": 2 * n}] for n in old], [s["fixedRewards"] for s in rows])

    # self 为 unittest.TestCase 测试用例。核对跨副本体力预算对 85 级传说装备的供给，返回 None。
    def test_combined_360_budget_cross_family_two_85_epic(self):
        result = enhancement_budget(self.catalog)
        self.assertEqual(360, result.get("energy"))
        self.assertEqual(12, result.get("stoneRuns"))
        self.assertEqual(33, result.get("goldRuns"))
        self.assertEqual(3168000, result.get("goldProduced"))
        self.assertEqual(1584000, result.get("goldConsumed"))
        self.assertEqual(15000, result.get("unfedStoneExperience"))
        self.assertEqual([82032,82032], result.get("requiredExperience"))
        self.assertEqual([82500,82500], result.get("fedExperience"))

    def test_budget_does_not_ignore_gold_shortfall(self):
        catalog = copy.deepcopy(self.catalog)
        next(s for s in catalog["stages"] if s["id"]=="gold_60")["fixedRewards"][0]["quantity"] = 47000
        result = enhancement_budget(catalog)
        self.assertFalse(result.get("sufficient", True))
        self.assertEqual(33000, result.get("goldShortfall"))


if __name__ == "__main__":
    unittest.main(verbosity=2)
