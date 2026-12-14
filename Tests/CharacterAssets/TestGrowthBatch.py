"""Growth release migrations append selected heroes without rewriting the initial seed."""
import json
from pathlib import Path
import re
import sys
import unittest

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "Tools/HeroGrowth"))
from BuildSeed import compile_seed


class GrowthBatchTests(unittest.TestCase):
    def setUp(self):
        self.source = json.loads((ROOT / "Tools/HeroGrowth/GrowthObservations.json").read_text(encoding="utf-8"))

    def test_initial_seed_stays_reproducible_after_roster_expansion(self):
        initial = (ROOT / "Server/Host/Foundation/Migrations/032_hero_growth_seed.sql").read_text(encoding="utf-8")
        self.assertEqual(compile_seed(self.source), initial)
        self.assertEqual(len(self.source["seedHeroIds"]), 70)

    def test_release_seed_contains_only_selected_hero_costs_and_awakenings(self):
        selected = {"c2022", "c2006", "c2007"}
        sql = compile_seed(self.source, selected)
        self.assertEqual(set(re.findall(r"\('(?P<hero>c\d{4})(?:\.s[1-3])?',", sql)), selected)
        self.assertEqual(sql.count("INSERT INTO"), 2)
        self.assertNotIn("hero_growth_item_config", sql)
        self.assertEqual(sql.count("ON DUPLICATE KEY UPDATE"), 2)

    def test_hidden_action_sharing_awakened_text_never_claims_third_slot(self):
        sql = compile_seed(self.source, {"c2039"})
        self.assertEqual(sql.count("('c2039',3,'c2039.s1',"), 1)
        self.assertNotIn("c2039.s4", sql)

    def test_unknown_or_empty_release_is_rejected(self):
        for selected in (set(), {"c9999"}):
            with self.subTest(selected=selected), self.assertRaisesRegex(ValueError, "known battle heroes"):
                compile_seed(self.source, selected)


if __name__ == "__main__":
    unittest.main()
