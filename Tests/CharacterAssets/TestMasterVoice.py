"""Japanese character voices may have events in the master table only."""
import os
import sys
import unittest
from pathlib import Path

PROJECT = Path(os.environ.get("ASTRAL_HERO_IMPORT_PROJECT", Path(__file__).resolve().parents[2]))
sys.path.insert(0, str(PROJECT / "Tools/CharacterAssets"))
import ImportCharacters as importer

SOURCE = os.environ.get("ASTRAL_CHARACTER_SOURCE")


class MasterVoiceTests(unittest.TestCase):
    @unittest.skipUnless(SOURCE and Path(SOURCE).is_dir(), "Requires fixed source")
    def test_fairytale_character_voices_are_resolved_without_changing_skill_events(self):
        characters = importer.select_characters(["c5050"])
        closure = importer.Closure(SOURCE).build(characters)
        entry, = importer.build_catalog(closure, characters, True)["characters"]
        paths = {v["audioTableKey"]: v["eventPath"] for v in entry["voices"]}
        expected = {
            "attacked": ("ani/attacked", 4), "idle": ("ani/b_idle_ready", 4),
            "dead": ("evt/dead", 2), "lose": ("evt/defeat", 1),
            "get": ("evt/get", 1), "lvup": ("evt/lvup", 1),
            "utterance": ("evt/utterance_0", 2), "win": ("evt/win", 1),
        }
        for suffix, (event, takes) in expected.items():
            for take in range(1, takes + 1):
                stem = "event:/voc/character/tenebria_a01/" + event
                self.assertEqual(paths[f"voc_c5050_{suffix}_{take}"], stem + (str(take) if suffix == "utterance" else ""))
        self.assertEqual(paths["voc_c5050_skill1_1"], "event:/voc/skill/c_tenebria_a01_skill_01")

    def test_only_japanese_samples_from_the_exact_character_event_can_fill_gaps(self):
        key = "voc_c5050_idle_1"
        ref = "assets\\voc\\ja_4\\" + key + ".wav"
        path = "event:/voc/character/tenebria_a01/ani/b_idle_ready"
        table = {path: [ref]}
        resolve = importer.master_character_voices
        self.assertEqual(resolve("c5050", "tenebria_a01", [key], table), {key: path})
        self.assertEqual(resolve("c5050", "tenebria", [key], table), {})
        self.assertEqual(resolve("c5004", "tenebria_a01", [key], table), {})
        self.assertEqual(resolve("c5050", "tenebria_a01", [key], {path: [ref.replace("ja_", "en_")]}), {})
        with self.assertRaises(ValueError):
            resolve("c5050", "tenebria_a01", [key], {**table, path + "_other": [ref]})


if __name__ == "__main__":
    unittest.main()
