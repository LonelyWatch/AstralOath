"""Regression checks for the project-only Japanese level voice import."""
import json
from pathlib import Path
import unittest

ROOT = Path(__file__).resolve().parents[2]
GAME = ROOT / "Assets/Game"
AUDIO = GAME / "Modules/Home/Res/Sounds/LevelVoices"


class LevelVoices(unittest.TestCase):
    def test_every_hero_has_its_own_japanese_level_voice(self):
        catalog = json.loads((GAME / "Modules/CharacterLab/Configs/Catalog.json").read_bytes())
        expected = {"LevelJa" + row["id"].capitalize() for row in catalog["characters"]}
        self.assertTrue({"LevelJaC1001", "LevelJaC1095"} <= expected)
        self.assertEqual(expected, {p.stem for p in AUDIO.glob("*.ogg")})
        for name in expected:
            path = AUDIO / (name + ".ogg")
            self.assertTrue(path.read_bytes().startswith(b"OggS"))
            self.assertIn("AudioImporter:", path.with_suffix(".ogg.meta").read_text())

    def test_resolve_event_not_audio_table_naming(self):
        from ImportLevelVoices import level_rows
        rows = {row["hero"]: row for row in level_rows()}
        self.assertEqual("voc_c1001_lv_1", rows["c1001"]["key"])
        self.assertEqual("voc_c1095_lvup_1", rows["c1095"]["key"])
        self.assertEqual("voc_c1009_lv_1", rows["c1009"]["key"])
        for row in rows.values():
            self.assertTrue(row["event"].endswith("/evt/lvup"))
            self.assertTrue(row["key"].startswith("voc_" + row["hero"] + "_"))

    def test_voice_address_is_collectible_and_injected(self):
        self.assertIn(AUDIO.relative_to(ROOT).as_posix(), (GAME / "Editor/UiAudioCollector.cs").read_text())
        self.assertIn("LevelVoiceAssets = assets", (GAME / "Modules/FoundationDemo/Scripts/StartupNavigation.cs").read_text())


if __name__ == "__main__":
    unittest.main()
