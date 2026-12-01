"""Actual product entry contracts; source data remains read-only."""
import importlib.util
import json
from pathlib import Path
import sys
import unittest

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "Tools/Arena"))
sys.path.insert(0, str(ROOT / "Tools/CharacterAssets"))


class NonCsProductTests(unittest.TestCase):
    def test_shared_importer_reads_original_metadata_owner_after_physical_asset_move(self):
        spec = importlib.util.spec_from_file_location("tested_arena_importer", ROOT / "Tools/Arena/ImportArenaArt.py")
        module = importlib.util.module_from_spec(spec)
        spec.loader.exec_module(module)
        body = module.texture_importer(ROOT / "Assets/Game/Modules/Arena/Res/Textures/_grow_s.png", True)
        self.assertIn("TextureImporter:", body)
        self.assertIn("textureCompression: 0", body)

    def test_character_provenance_records_physical_path_and_stable_address(self):
        spec = importlib.util.spec_from_file_location("tested_name_paths", ROOT / "Tools/CharacterAssets/NamePaths.py")
        module = importlib.util.module_from_spec(spec)
        spec.loader.exec_module(module)
        self.assertTrue(callable(getattr(module, "project_path", None)), "physical project provenance helper required")
        old = "Assets/Game/Modules/CharacterPresentation/Res/Characters/c1001/Textures/portrait/c1001.png"
        rows = json.loads((ROOT / "Config/NameMap.json").read_text(encoding="utf-8-sig"))["PathMoves"]
        expected = next(row["To"] for row in rows if row["From"] == old)
        self.assertEqual(module.project_path(old), expected)


if __name__ == "__main__":
    unittest.main()
