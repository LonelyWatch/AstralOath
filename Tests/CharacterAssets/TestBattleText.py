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
                "stic_coop_skeffnm": "Dual attack", "stic_coop_de": "A shared attack.",
                "stic_piercing_skeffnm": "穿透", "stic_piercing_de": "无视防御力造成伤害。",
                "stic_addturn_skeffnm": "Extra turn", "stic_addturn_de": "Another turn."}), encoding="utf-8")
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


    def test_piercing_source_identity_and_body_are_required(self):
        entries = text_import.read_json(text_import.SOURCE)["entries"]
        prefix = "battle.inspect.piercing."
        for field, suffix, expected in (("name", "_skeffnm", "穿透"), ("description", "_de", "无视防御力造成伤害。")):
            key = prefix + field
            self.assertIn(key, entries)
            self.assertEqual(entries[key]["sourceId"], "stic_piercing")
            self.assertEqual(entries[key]["textId"], "stic_piercing" + suffix)
            self.assertEqual(text_import.render(entries[key]), expected)
            with self.assertRaisesRegex(ValueError, key):
                text_import.validate_coverage({k: v for k, v in entries.items() if k != key})

    def test_revival_tooltip_uses_native_explanation_instead_of_shared_glyph_caption(self):
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            self.write(root, "skill_player", {"id": 0}, {})
            self.write(root, "cs_player", {"id": 0}, {})
            (root / "text.zhs.json").write_text(json.dumps({
                "stic_bless_skeffnm": "再生", "stic_bless_de": "每回合恢复生命值。",
                "stic_revival_skeffnm": "苏醒", "stic_revival_de": "死亡时，以30%的生命值复活。",
                "stic_coop_skeffnm": "夹攻", "stic_coop_de": "一起攻击。",
                "stic_piercing_skeffnm": "穿透", "stic_piercing_de": "无视防御力造成伤害。",
                "stic_addturn_skeffnm": "额外回合", "stic_addturn_de": "再行动一回合。"}), encoding="utf-8")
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


    def test_hidden_description_alias_uses_real_parent_source(self):
        hidden = {"id": "sk_c2048_4", "sk_description": "sk_c2048_4_de"}
        parent = {"id": "sk_c2048_1", "sk_description": "sk_c2048_1_de"}
        selected = text_import.description_source(hidden, {parent["id"]: parent}, {parent["sk_description"]: "Real parent text"})
        self.assertIs(selected, parent)

    def test_hidden_description_alias_prefers_real_own_text(self):
        hidden = {"id": "sk_c2048_4", "sk_description": "sk_c2048_4_de"}
        self.assertIs(text_import.description_source(hidden, {}, {hidden["sk_description"]: "Own native text"}), hidden)

    def test_missing_other_description_is_rejected(self):
        other = {"id": "sk_other_4", "sk_description": "missing"}
        with self.assertRaisesRegex(ValueError, "Missing original description"):
            text_import.description_source(other, {"sk_c2048_1": {}}, {})

    def test_missing_alias_target_is_rejected(self):
        hidden = {"id": "sk_c2048_4", "sk_description": "sk_c2048_4_de"}
        with self.assertRaisesRegex(ValueError, "Missing reviewed description source"):
            text_import.description_source(hidden, {}, {})

    def test_hidden_description_import_repeats_parent_text_and_parameters(self):
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            columns = {"id": 0, "name": 1, "sk_description": 2, "sk_passive": 3,
                       "soulburn_skill": 4, "sk_icon": 5, "sk_add_rate1": 6}
            self.write(root, "skill_player", columns, {
                "sk_c2048_1": ["sk_c2048_1", "parent_name", "sk_c2048_1_de", "", "", "sk_c2048_1", "0.65"],
                "sk_c2048_4": ["sk_c2048_4", "hidden_name", "sk_c2048_4_de", "", "", "sk_c2048_1", "0.60"]})
            self.write(root, "cs_player", {"id": 0}, {})
            (root / "text.zhs.json").write_text(json.dumps({
                "hidden_name": "Hidden follow-up", "sk_c2048_1_de": "Real parent {per(sk_add_rate1)}%.",
                "stic_coop_skeffnm": "Dual attack", "stic_coop_de": "A shared attack.",
                "stic_piercing_skeffnm": "穿透", "stic_piercing_de": "无视防御力造成伤害。",
                "stic_addturn_skeffnm": "Extra turn", "stic_addturn_de": "Another turn."}), encoding="utf-8")
            (root / "text.zhs.raw").write_bytes(b"fixed native hidden description fixture")
            (root / "battle_skills.csv").write_text(
                "id,heroId,slot,nameKey,descriptionKey,soulBurnCost,speedUpDescriptionKey,speedUpNameKey\n"
                "c2048.s4,c2048,4,battle.skill.c2048.s4.name,battle.skill.c2048.s4.description,0,,\n", encoding="utf-8")
            (root / "battle_skill_effects.csv").write_text("id,skillId,operation,turns\n", encoding="utf-8")
            statuses = root / "status-assets.json"; statuses.write_text('{"statuses": []}', encoding="utf-8")
            with patch.object(text_import, "TABLES", root), patch.object(text_import, "STATUS_ASSETS", statuses):
                one = text_import.build_source(root, "fixed-r4262", "0" * 64)
                two = text_import.build_source(root, "fixed-r4262", "0" * 64)
            self.assertEqual(one, two)
            entry = one["entries"]["battle.skill.c2048.s4.description"]
            self.assertEqual((entry["sourceId"], entry["textId"]), ("sk_c2048_1", "sk_c2048_1_de"))
            self.assertEqual(entry["parameters"], {"sk_add_rate1": {"sourceField": "sk_c2048_1.sk_add_rate1", "value": "0.65"}})
            self.assertEqual(text_import.render(entry), "Real parent 65%.")
            self.assertEqual(one["entries"]["battle.skill.c2048.s4.name"]["sourceId"], "sk_c2048_4")

    def test_hidden_shared_description_preserves_action_and_uses_exact_passive(self):
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            columns = {"id": 0, "name": 1, "sk_description": 2, "sk_passive": 3, "soulburn_skill": 4, "sk_icon": 5}
            self.write(root, "skill_player", columns, {
                "sk_c1091_2": ["sk_c1091_2", "name", "sk_c1091_2_de", "pa_c1091_2", "", "sk_c1091_2"],
                "sk_c1091_4": ["sk_c1091_4", "hidden", "sk_c1091_2_de", "", "", "sk_c1091_2"]})
            self.write(root, "cs_player", {"id": 0, "cs_refer": 1}, {"pa_c1091_2": ["pa_c1091_2", "0.25"]})
            (root / "text.zhs.json").write_text(json.dumps({
                "hidden": "Follow-up", "sk_c1091_2_de": "Reduction {per_s(ps_refer)}%.",
                "stic_coop_skeffnm": "Dual attack", "stic_coop_de": "A shared attack.",
                "stic_piercing_skeffnm": "穿透", "stic_piercing_de": "无视防御力造成伤害。",
                "stic_addturn_skeffnm": "Extra turn", "stic_addturn_de": "Another turn."}), encoding="utf-8")
            (root / "text.zhs.raw").write_bytes(b"fixed source fixture")
            (root / "battle_skills.csv").write_text(
                "id,heroId,slot,nameKey,descriptionKey,soulBurnCost,speedUpDescriptionKey\n"
                "c1091.s4,c1091,4,battle.skill.c1091.s4.name,battle.skill.c1091.s4.description,0,\n", encoding="utf-8")
            (root / "battle_skill_effects.csv").write_text("id,skillId,operation,turns\n", encoding="utf-8")
            statuses = root / "status-assets.json"
            statuses.write_text('{"statuses": []}', encoding="utf-8")
            with patch.object(text_import, "TABLES", root), patch.object(text_import, "STATUS_ASSETS", statuses):
                entry = text_import.build_source(root, "fixed-r4262", "0" * 64)["entries"]["battle.skill.c1091.s4.description"]
                self.assertEqual((entry["sourceId"], entry["textId"]), ("sk_c1091_4", "sk_c1091_2_de"))
                self.assertEqual(entry["parameters"]["ps_refer"]["sourceField"], "pa_c1091_2.cs_refer")
                self.assertEqual(text_import.render(entry), "Reduction 25%.")
                self.write(root, "skill_player", columns, {
                    "sk_c1091_2": ["sk_c1091_2", "name", "different", "pa_c1091_2", "", "sk_c1091_2"],
                    "sk_c1091_4": ["sk_c1091_4", "hidden", "sk_c1091_2_de", "", "", "sk_c1091_2"]})
                with self.assertRaisesRegex(ValueError, "passive parameter"):
                    text_import.build_source(root, "fixed-r4262", "0" * 64)

    def test_alternate_attack_does_not_require_an_idol_section(self):
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            columns = {"id": 0, "name": 1, "sk_description": 2, "sk_icon": 3, "skillset": 4, "soulburn_skill": 5}
            self.write(root, "skill_player", columns, {
                "sk_c3093_1": ["sk_c3093_1", "base", "normal", "sk_c3093_1", "first,second", ""],
                "second": ["second", "other", "second_de", "sk_c3093_1", "", ""]})
            self.write(root, "skillset_player", {"id": 0}, {"second": ["second"]})
            self.write(root, "cs_player", {"id": 0}, {})
            (root / "text.zhs.json").write_text(json.dumps({
                "base": "Basic", "normal": "Basic attack", "other": "Variant", "second_de": "Guaranteed on hit.",
                "stic_coop_skeffnm": "Dual attack", "stic_coop_de": "A shared attack.",
                "stic_piercing_skeffnm": "穿透", "stic_piercing_de": "无视防御力造成伤害。",
                "stic_addturn_skeffnm": "Extra turn", "stic_addturn_de": "Another turn."}), encoding="utf-8")
            (root / "text.zhs.raw").write_bytes(b"fixed source fixture")
            (root / "battle_skills.csv").write_text(
                "id,heroId,slot,nameKey,descriptionKey,soulBurnCost,speedUpDescriptionKey,alternateNameKey,alternateDescriptionKey,alternatePresentationStatus\n"
                "c3093.s1,c3093,1,name,desc,0,,variant.name,variant.desc,\n", encoding="utf-8")
            (root / "battle_skill_effects.csv").write_text("id,skillId,operation,turns\n", encoding="utf-8")
            statuses = root / "status-assets.json"
            statuses.write_text('{"statuses": []}', encoding="utf-8")
            with patch.object(text_import, "TABLES", root), patch.object(text_import, "STATUS_ASSETS", statuses):
                entry = text_import.build_source(root, "fixed-r4262", "0" * 64)["entries"]["variant.desc"]
            self.assertNotIn("sectionPrefix", entry)
            self.assertEqual(text_import.render(entry), "Guaranteed on hit.")

    def test_random_critical_branch_requires_its_own_title_and_parent_section(self):
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            columns = {"id": 0, "name": 1, "sk_description": 2, "sk_icon": 3, "skillset": 4,
                       "soulburn_skill": 5, "parent_skill": 6}
            second = "sk_c3093_1_ss_2"
            self.write(root, "skill_player", columns, {
                "sk_c3093_1": ["sk_c3093_1", "base", "normal", "sk_c3093_1", "first," + second, "", ""],
                second: [second, "base", "missing", "sk_c3093_1", "", "", "sk_c3093_1"]})
            self.write(root, "skillset_player", {"id": 0}, {second: [second]})
            self.write(root, "cs_player", {"id": 0}, {})
            terms = {
                "base": "Basic", "normal": r"Basic attack\nCritical：Guaranteed on hit.", second + "_sknm": "Critical",
                "stic_coop_skeffnm": "Dual attack", "stic_coop_de": "A shared attack.",
                "stic_piercing_skeffnm": "穿透", "stic_piercing_de": "无视防御力造成伤害。",
                "stic_addturn_skeffnm": "Extra turn", "stic_addturn_de": "Another turn."}
            (root / "text.zhs.json").write_text(json.dumps(terms), encoding="utf-8")
            (root / "text.zhs.raw").write_bytes(b"fixed source fixture")
            (root / "battle_skills.csv").write_text(
                "id,heroId,slot,nameKey,descriptionKey,soulBurnCost,speedUpDescriptionKey,alternateNameKey,alternateDescriptionKey,alternatePresentationStatus\n"
                "c3093.s1,c3093,1,name,desc,0,,variant.name,variant.desc,\n", encoding="utf-8")
            (root / "battle_skill_effects.csv").write_text("id,skillId,operation,turns\n", encoding="utf-8")
            statuses = root / "status-assets.json"
            statuses.write_text('{"statuses": []}', encoding="utf-8")
            with patch.object(text_import, "TABLES", root), patch.object(text_import, "STATUS_ASSETS", statuses):
                entries = text_import.build_source(root, "fixed-r4262", "0" * 64)["entries"]
                self.assertEqual(text_import.render(entries["variant.name"]), "Critical")
                self.assertEqual(entries["variant.desc"]["sourceId"], "sk_c3093_1")
                self.assertEqual(text_import.render(entries["variant.desc"]), "Guaranteed on hit.")
                terms[second + "_sknm"] = "Wrong name"
                (root / "text.zhs.json").write_text(json.dumps(terms), encoding="utf-8")
                with self.assertRaisesRegex(ValueError, "unique original section"):
                    text_import.render(text_import.build_source(root, "fixed-r4262", "0" * 64)["entries"]["variant.desc"])

    def test_reviewed_owners_for_hidden_actions(self):
        for child, parent in [("sk_c3095_4", "sk_c3095_1"), ("sk_c2043_4", "sk_c2043_1"), ("sk_c1100_4", "sk_c1100_2")]:
            with self.subTest(child=child):
                hidden = {"id": child, "sk_description": child + "_de"}
                owner = {"id": parent, "sk_description": parent + "_de"}
                actual = text_import.description_source(hidden, {parent: owner}, {parent + "_de": "Owner text"})
                self.assertIs(actual, owner)

if __name__ == "__main__":
    unittest.main()
