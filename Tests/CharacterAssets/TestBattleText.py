"""Native battle exports preserve family schemas and reject ambiguous source identities."""
import importlib.util
import json
from pathlib import Path
import tempfile
import unittest
from unittest.mock import patch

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

    def test_passive_percent_parameters_keep_each_native_cs_field(self):
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            columns = {"id": 0, "name": 1, "sk_description": 2, "sk_passive": 3, "soulburn_skill": 4, "sk_icon": 5}
            self.write(root, "skill_player", columns, {})
            self.write(root, "skill_player_grade3", columns, {
                "sk_c3074_2": ["sk_c3074_2", "name", "description", "pa_c3074_2", "", "pa_m_gloomyrain"]})
            status_columns = {"id": 0, "cs_refer": 1, "cs_refer2": 2}
            self.write(root, "cs_player", status_columns, {})
            self.write(root, "cs_player_grade3", status_columns, {
                "pa_c3074_2": ["pa_c3074_2", "0.2", "0.1"]})
            original = "Attack {per(ps_refer)}%, speed {per(ps_refer2)}%."
            (root / "text.zhs.json").write_text(json.dumps({
                "name": "Gloomyrain passive", "description": original,
                "stic_coop_skeffnm": "Dual attack", "stic_coop_de": "A shared attack."}), encoding="utf-8")
            (root / "text.zhs.raw").write_bytes(b"fixed native text fixture")
            (root / "battle_skills.csv").write_text(
                "id,heroId,slot,nameKey,descriptionKey,soulBurnCost,speedUpDescriptionKey,speedUpNameKey\n"
                "c3074.s2,c3074,2,battle.skill.c3074.s2.name,battle.skill.c3074.s2.description,0,,\n", encoding="utf-8")
            (root / "battle_skill_effects.csv").write_text("id,skillId,operation,turns\n", encoding="utf-8")
            statuses = root / "status-assets.json"
            statuses.write_text('{"statuses": []}', encoding="utf-8")
            with patch.object(text_import, "TABLES", root), patch.object(text_import, "STATUS_ASSETS", statuses):
                source = text_import.build_source(root, "fixed-r4262", "0" * 64)
            entry = source["entries"]["battle.skill.c3074.s2.description"]
            self.assertEqual(entry["text"], original)
            self.assertEqual(entry["parameters"], {
                "ps_refer": {"sourceField": "pa_c3074_2.cs_refer", "value": "0.2"},
                "ps_refer2": {"sourceField": "pa_c3074_2.cs_refer2", "value": "0.1"}})
            self.assertEqual(text_import.render(entry), "Attack 20%, speed 10%.")


    def test_revival_tooltip_uses_native_explanation_instead_of_shared_glyph_caption(self):
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            self.write(root, "skill_player", {"id": 0}, {})
            self.write(root, "cs_player", {"id": 0}, {})
            (root / "text.zhs.json").write_text(json.dumps({
                "stic_bless_skeffnm": "再生", "stic_bless_de": "每回合恢复生命值。",
                "stic_revival_skeffnm": "苏醒", "stic_revival_de": "死亡时，以30%的生命值复活。",
                "stic_coop_skeffnm": "夹攻", "stic_coop_de": "一起攻击。"}), encoding="utf-8")
            (root / "text.zhs.raw").write_bytes(b"fixed native status explanation fixture")
            (root / "battle_skills.csv").write_text("id,heroId,slot\n", encoding="utf-8")
            (root / "battle_skill_effects.csv").write_text("id,skillId,operation,turns\n", encoding="utf-8")
            statuses = root / "status-assets.json"
            statuses.write_text(json.dumps({"statuses": [{
                "kind": "ReviveBuff", "asset": "stic_bless.png"}]}), encoding="utf-8")
            with patch.object(text_import, "TABLES", root), patch.object(text_import, "STATUS_ASSETS", statuses):
                entries = text_import.build_source(root, "fixed-r4262", "0" * 64)["entries"]
            name = entries["battle.status.revivebuff.name"]
            description = entries["battle.status.revivebuff.description"]
            self.assertEqual(name["textId"], "stic_revival_skeffnm")
            self.assertEqual(name["text"], "苏醒")
            self.assertEqual(description["textId"], "stic_revival_de")
            self.assertEqual(description["text"], "死亡时，以30%的生命值复活。")
            self.assertEqual(name["sourceId"], "stic_bless")

if __name__ == "__main__":
    unittest.main()
