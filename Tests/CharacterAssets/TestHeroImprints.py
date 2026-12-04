"""The source imprint format must retain amounts, ranks and formation positions."""
import sys
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "Tools/HeroGrowth"))
from ImportHeroImprints import build_hero, rank_text
import ImportHeroImprints as imprint_import
from types import SimpleNamespace
from unittest.mock import patch


class HeroImprintTests(unittest.TestCase):
    def test_rank_amounts_preserve_fractional_percent_and_hide_zero_grades(self):
        skill = {"id": "ds_acc_g5_s2", "type": "acc", "eff_grade_b": "0.056", "eff_grade_a": "0.084"}
        self.assertEqual(rank_text(skill), "B  +5.6%    A  +8.4%")

    def test_flat_values_and_first_grade_are_not_inferred_from_native_stars(self):
        skill = {"id": "flat", "type": "max_hp", "eff_grade_d": "150", "eff_grade_c": "225", "eff_grade_b": "300"}
        self.assertEqual(rank_text(skill), "D  +150    C  +225    B  +300")

    def test_hero_joins_source_release_focus_and_formation(self):
        hero = {"id": "c2022", "devotion_skill": "team", "devotion_skill_slot": "1;3", "devotion_skill_self": "self"}
        skills = {"team": {"id": "team", "type": "max_hp_rate", "eff_grade_b": "0.05"},
                  "self": {"id": "self", "type": "res", "eff_grade_b": "0.09"}}
        self.assertEqual(build_hero(hero, skills), {"id": "c2022", "direction": "13", "stat": "生命值 %",
                         "release": "B  +5%", "selfStat": "效果抗性", "focus": "B  +9%"})

    def test_unknown_stat_is_rejected(self):
        with self.assertRaisesRegex(ValueError, "Unknown imprint stat"):
            rank_text({"id": "bad", "type": "unknown", "eff_grade_b": "1"})

    def test_duplicate_or_nonformation_slot_is_rejected(self):
        for formation in ("1;1", "0;2", "2;5", ""):
            with self.subTest(formation=formation), self.assertRaisesRegex(ValueError, "formation"):
                build_hero({"id": "c2022", "devotion_skill_slot": formation}, {})


    def source_fixture(self, base, grade3):
        tables = {"character_player.db": base, "character_player_grade3.db": grade3,
                  "devotion_skill.db": [{"id": "team"}]}
        return SimpleNamespace(derive_key=lambda path: b"fixed-key",
                               read_table=lambda path, key: tables[path.name])

    def test_source_rows_merges_native_grade3_without_changing_existing_hero(self):
        existing = {"id": "c2022", "devotion_skill_slot": "1;3"}
        grade3 = {"id": "c3001", "devotion_skill_slot": "2;4"}
        with patch.dict(sys.modules, {"ImportHelp": self.source_fixture([existing], [grade3])}):
            heroes, skills = imprint_import.source_rows(Path("fixed-source"))
        self.assertEqual(heroes, {"c2022": existing, "c3001": grade3})
        self.assertEqual(skills, {"team": {"id": "team"}})

    def test_source_rows_rejects_duplicate_across_native_character_families(self):
        with patch.dict(sys.modules, {"ImportHelp": self.source_fixture([{"id": "c3001"}], [{"id": "c3001"}])}):
            with self.assertRaisesRegex(ValueError, "Duplicate.*hero"):
                imprint_import.source_rows(Path("fixed-source"))

    def test_source_rows_rejects_duplicate_within_native_character_family(self):
        with patch.dict(sys.modules, {"ImportHelp": self.source_fixture([{"id": "c2022"}, {"id": "c2022"}], [])}):
            with self.assertRaisesRegex(ValueError, "Duplicate.*hero"):
                imprint_import.source_rows(Path("fixed-source"))


if __name__ == "__main__":
    unittest.main()
