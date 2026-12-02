"""Source-data contracts for the original help catalog; never write the source tree."""
import importlib.util
import hashlib
import io
import json
from pathlib import Path
import subprocess
import sys
import tempfile
import unittest

ROOT = Path(__file__).resolve().parents[2]
SCRIPT = ROOT / "Tools/Help/ImportHelp.py"
SOURCE = Path("D:/sevenepic/原始资源")
MODULE = None
if SCRIPT.is_file():
    spec = importlib.util.spec_from_file_location("tested_help_import", SCRIPT)
    MODULE = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(MODULE)


class ImportHelpTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.text = json.loads((ROOT / ".artifacts/roster-data/text.zhs.json").read_text(encoding="utf-8"))

    def importer(self):
        self.assertIsNotNone(MODULE, "The source help importer must exist before catalog generation.")
        return MODULE

    def catalog(self):
        module = self.importer()
        return module.build_catalog(module.read_tables(SOURCE), self.text, SOURCE / "tutorial")

    def test_complete_source_tables_match_declared_rows_and_schema(self):
        rows = self.importer().read_tables(SOURCE)
        self.assertEqual({key: len(value) for key, value in rows.items()},
                         {"groups": 42, "shortcuts": 187, "menus": 92, "categories": 373, "contents": 562})

    def test_scroll_indicator_preserves_the_official_engine_cap_and_body_pixels(self):
        from PIL import Image
        module=self.importer()
        self.assertTrue(callable(getattr(module,"scroll_thumb_png",None)),
                        "The original Cocos indicator must be imported from its embedded images, not redrawn.")
        image=Image.open(io.BytesIO(module.scroll_thumb_png())).convert("RGBA")
        self.assertEqual(image.size,(12,13))
        self.assertEqual(hashlib.sha256(image.tobytes()).hexdigest(),
                         "06693b8cd0ce803399f62be12a37789ff8d79966ecfaaf34d1aff030cb9cac94")

    def test_truncated_table_is_rejected_instead_of_silently_partial(self):
        module = self.importer()
        folder = ROOT / ".artifacts/help-review/Fixture"
        folder.mkdir(parents=True, exist_ok=True)
        with tempfile.TemporaryDirectory(dir=folder) as temporary:
            bad = Path(temporary) / "Truncated.db"
            bad.write_bytes((SOURCE / "db/help_0_group.db").read_bytes()[:-1])
            with self.assertRaises(ValueError):
                module.read_table(bad, module.derive_key(SOURCE / "db/equip_stat.db"))

    def test_default_groups_and_hero_shortcut_keep_original_ids_and_chinese_keys(self):
        result = self.catalog()
        self.assertEqual(len([row for row in result["groups"] if row["type"] == "all"]), 18)
        category = next(row for row in result["categories"] if row["id"] == "infounit1_2")
        self.assertEqual(category["menuId"], "infounit1")
        self.assertEqual(category["nameKey"], "help_infounit1_2_name")
        texts = {row["key"]: row["text"] for row in result["texts"]}
        self.assertEqual(texts[category["nameKey"]], "管理英雄")
        content = next(row for row in result["contents"] if row["id"] == "infounit1_2_1")
        self.assertEqual(content["categoryId"], category["id"])
        self.assertEqual(content["imageId"], "help_infounit1_2_1_image")
        self.assertEqual(content["imageAddress"], "home/help-image/help_infounit1_2_1_image")

    def test_every_source_row_is_retained_and_missing_data_is_explicit(self):
        result = self.catalog()
        self.assertEqual(len(result["contents"]), 562)
        self.assertEqual(len(result["categories"]), 373)
        self.assertEqual(len(result["issues"]["orphanCategories"]), 10)
        self.assertEqual(len(result["issues"]["orphanContents"]), 7)
        self.assertEqual(len(result["issues"]["missingImages"]), 8)
        self.assertEqual(len(result["issues"]["missingTexts"]), 4)
        self.assertEqual(len(result["images"]), 505)

    def test_asset_names_are_readable_stable_pascal_and_bounded(self):
        result = self.catalog()
        names = [row["fileName"] for row in result["images"]]
        self.assertEqual(len(names), len(set(names)))
        for name in names:
            self.assertRegex(Path(name).stem, r"^[A-Z][A-Za-z0-9]{0,19}$")
        hero = next(row for row in result["images"] if row["id"] == "help_infounit1_2_1_image")
        self.assertIn("Hero", hero["fileName"])
        self.assertEqual(names, [row["fileName"] for row in self.catalog()["images"]])

    def test_source_line_breaks_render_as_lines_without_losing_chinese(self):
        module = self.importer()
        self.assertEqual(module.display_text(r"甲\n乙\\n丙"), "甲\n乙\n丙")

    def test_shared_pagination_captions_use_the_original_locale_keys(self):
        texts = {row["key"]: row["text"] for row in self.catalog()["texts"]}
        self.assertEqual(texts["prev_text"], "上一页")
        self.assertEqual(texts["next_text"], "下一页")
        self.assertEqual(texts["page_text"], "#page#页")

    def test_source_image_path_cannot_escape_the_explicit_tutorial_root(self):
        module = self.importer()
        rows = module.read_tables(SOURCE)
        rows["contents"][0]["image"] = "../Outside"
        with self.assertRaises(ValueError):
            module.build_catalog(rows, self.text, SOURCE / "tutorial")

    def test_original_move_links_stay_data_and_are_not_network_fetches(self):
        result = self.catalog()
        links = [row["sourceMove"] for row in result["contents"] if row["sourceMove"]]
        self.assertEqual(len(links), 25)
        self.assertTrue(all(value.startswith("epic7://") for value in links))
        self.assertFalse(any(row["imageAddress"].startswith("http") for row in result["contents"]))

    def test_isolated_import_and_check_leave_the_main_catalog_unchanged(self):
        self.importer()
        folder = ROOT / ".artifacts/help-review/Fixture"
        folder.mkdir(parents=True, exist_ok=True)
        main = ROOT / "Assets/Game/Modules/Home/Configs/HelpCatalog.json"
        before = main.read_bytes()
        with tempfile.TemporaryDirectory(dir=folder) as temporary:
            command = [sys.executable, str(SCRIPT), "--output-root", temporary,
                       "--locale", str(ROOT / ".artifacts/roster-data/text.zhs.json")]
            for tail in ([], ["--check"]):
                run = subprocess.run(command + tail, cwd=ROOT, capture_output=True, text=True, timeout=30)
                self.assertEqual(run.returncode, 0, run.stdout + run.stderr)
            self.assertEqual(main.read_bytes(), before)


if __name__ == "__main__":
    unittest.main()
