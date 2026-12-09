"""CSV icon leaves become the same HUD and original skill-file paths; no media writes."""
from pathlib import Path
import importlib.util
import sys
import unittest

sys.dont_write_bytecode = True
ROOT = Path(__file__).resolve().parents[1]
spec = importlib.util.spec_from_file_location("SourceRosterReader", ROOT / "Tools/BattleScene/ImportRosterHud.py")
reader = importlib.util.module_from_spec(spec)
spec.loader.exec_module(reader)


class SourceRosterTests(unittest.TestCase):
    def test_all_three_icon_fields_restore_the_same_skills_prefix(self):
        rows = [{"iconAsset": "sk_c1001_1.png", "speedUpIconAsset": "sk_c1001_2.png",
                 "alternateIconAsset": "sk_c1001_3.png", "target": "one_enemy"}]
        actual = reader.roster_art([], rows, ROOT)
        for name in ("sk_c1001_1.png", "sk_c1001_2.png", "sk_c1001_3.png"):
            self.assertEqual("skill/" + name, actual["Skills/" + name])

    def test_current_csv_references_all_satisfy_the_leaf_contract(self):
        # Passive image discovery is separate; this test exercises the unmodified CSV icon values only.
        rows = [dict(row, target="one_enemy") for row in reader.table("battle_skills")]
        actual = reader.roster_art([], rows, ROOT)
        references = 0
        for row in rows:
            for field in ("iconAsset", "speedUpIconAsset", "alternateIconAsset"):
                if row[field]:
                    references += 1
                    self.assertEqual("skill/" + row[field], actual["Skills/" + row[field]])
        self.assertGreater(references, 0)

    def test_paths_traversal_and_non_pngs_are_rejected(self):
        for leaf in ("Skills/sk_c1001_1.png", "../icon.png", "C:/icon.png", "a\\icon.png", ".png", "icon.jpg"):
            row = {"iconAsset": leaf, "speedUpIconAsset": "", "alternateIconAsset": "", "target": "one_enemy"}
            with self.subTest(leaf=leaf), self.assertRaises(ValueError):
                reader.roster_art([], [row], ROOT)


if __name__ == "__main__":
    unittest.main()
