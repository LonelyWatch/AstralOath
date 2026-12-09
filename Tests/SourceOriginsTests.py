"""Contracts for portable, ASCII external-source identities."""
from pathlib import Path
import json
import unittest


ROOT = Path(__file__).resolve().parents[1]


class SourceOriginsTests(unittest.TestCase):
    def test_frenzy_source_directory_is_a_logical_origin(self):
        data = json.loads((ROOT / "Config/BattleFrenzy/Art.json").read_text(encoding="utf-8-sig"))
        self.assertEqual("SevenEpicRaw/img", data["sourceDirectory"])

    def test_garden_source_directory_is_a_logical_origin(self):
        data = json.loads((ROOT / "Config/BattleScene/GardenStage.json").read_text(encoding="utf-8-sig"))
        self.assertEqual("SevenEpicRaw", data["sourceDirectory"])


if __name__ == "__main__":
    unittest.main()
