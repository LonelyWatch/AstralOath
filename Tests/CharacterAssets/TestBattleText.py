"""Native battle exports preserve family schemas and reject ambiguous source identities."""
import importlib.util
import json
from pathlib import Path
import tempfile
import unittest

ROOT = Path(__file__).resolve().parents[2]
spec = importlib.util.spec_from_file_location("battle_text_import", ROOT / "Tools/Config/ImpoBatDescriptiC64F.py")
text_import = importlib.util.module_from_spec(spec)
spec.loader.exec_module(text_import)

class BattleTextExportTests(unittest.TestCase):
    def write(self, root, name, columns, rows):
        (root / (name + ".columns.json")).write_text(json.dumps(columns), encoding="utf-8")
        (root / (name + ".source.json")).write_text(json.dumps(rows), encoding="utf-8")

    def test_grade3_uses_its_own_schema_and_preserves_base_rows(self):
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            self.write(root, "skill_player", {"id": 0, "value": 1}, {"sk_old": ["sk_old", "old"]})
            self.write(root, "skill_player_grade3", {"id": 0, "extra": 1, "value": 2}, {"sk_new": ["sk_new", "native", "new"]})
            self.assertEqual(text_import.records(root, "skill_player"), {
                "sk_old": {"id": "sk_old", "value": "old"},
                "sk_new": {"id": "sk_new", "extra": "native", "value": "new"}})

    def test_duplicate_identity_across_families_is_rejected(self):
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            for name in ("cs_player", "cs_player_grade3"):
                self.write(root, name, {"id": 0}, {"same": ["same"]})
            with self.assertRaisesRegex(ValueError, "Duplicate original"):
                text_import.records(root, "cs_player")

    def test_partial_optional_export_is_rejected(self):
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            self.write(root, "skill_player", {"id": 0}, {"base": ["base"]})
            (root / "skill_player_grade3.source.json").write_text("{}", encoding="utf-8")
            with self.assertRaisesRegex(ValueError, "Incomplete original"):
                text_import.records(root, "skill_player")

    def test_extra_row_values_are_not_silently_ignored(self):
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            self.write(root, "skill_player", {"id": 0}, {"bad": ["bad", "unknown-field"]})
            with self.assertRaisesRegex(ValueError, "column count"):
                text_import.records(root, "skill_player")

    def test_native_single_trailing_empty_delimiter_is_accepted(self):
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            self.write(root, "skill_player", {"id": 0}, {"native": ["native", ""]})
            self.assertEqual(text_import.records(root, "skill_player"), {"native": {"id": "native"}})

    def test_two_unknown_trailing_empty_values_are_rejected(self):
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            self.write(root, "skill_player", {"id": 0}, {"bad": ["bad", "", ""]})
            with self.assertRaisesRegex(ValueError, "column count"):
                text_import.records(root, "skill_player")

if __name__ == "__main__":
    unittest.main()
