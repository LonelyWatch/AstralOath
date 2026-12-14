"""The character ID can differ from the face_id used for its portrait skeleton."""
import os
import sys
import tempfile
import unittest
from pathlib import Path
from unittest.mock import patch

PROJECT = Path(os.environ.get("ASTRAL_HERO_IMPORT_PROJECT", Path(__file__).resolve().parents[2]))
sys.path.insert(0, str(PROJECT / "Tools/CharacterAssets"))
import ImportCharacters as importer


class PortraitSourceTests(unittest.TestCase):
    def test_hero_owner_and_model_stay_separate_from_source_portrait(self):
        heroes = {"c5004": ("mercedes_a01", ""), "c1005": ("mercedes", "")}
        with tempfile.TemporaryDirectory() as folder:
            closure = importer.Closure(folder)
            with patch.object(closure, "include") as capture, patch.object(importer, "presentation_ids", return_value=[]):
                closure.build(heroes, include_banks=False)
        calls = [call.args for call in capture.call_args_list]
        self.assertIn(("portrait/m9194.scsp", "c5004"), calls)
        self.assertNotIn(("portrait/c5004.scsp", "c5004"), calls)
        self.assertIn(("model/mercedes_a01.scsp", "c5004"), calls)
        self.assertIn(("portrait/c1005.scsp", "c1005"), calls)


if __name__ == "__main__":
    unittest.main()
