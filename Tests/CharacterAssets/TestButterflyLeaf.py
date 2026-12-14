"""The missing standalone butterfly wrapper is an orphan in this specific stage only."""
from copy import deepcopy
import hashlib
from pathlib import Path
import sys
import tempfile
import unittest
from unittest.mock import patch

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "Tools/CharacterAssets"))
import ImportCharacters as importer

STAGE = "stagept/c_violetto_m_skill_03.stg"
PARENT = "effect/violetto_m_skill_03-2.cfx"
PARTICLE = "effect/violetto_m_skill_03_butterfly_p.particle"
ABSENT = "effect/violetto_m_skill_03-2_butterfly_p.cfx"


class ButterflyLeafTests(unittest.TestCase):
    def setUp(self):
        sandbox = tempfile.TemporaryDirectory()
        self.addCleanup(sandbox.cleanup)
        self.root = Path(sandbox.name)
        self.paths = {}
        for source in (STAGE, PARENT, PARTICLE):
            path = self.root / source
            path.parent.mkdir(parents=True, exist_ok=True)
            path.write_bytes(source.encode())
            self.paths[source] = hashlib.sha256(path.read_bytes()).hexdigest()
        self.doc = {
            "entities": [
                {"guid": 8, "etty": "EFFECT", "source": "violetto_m_skill_03-2.cfx"},
                {"guid": 52, "etty": "EFFECT", "source": "violetto_m_skill_03-2_butterfly_p.cfx",
                 "id": "butterfly_particle", "scale": 1.0},
                {"guid": 23, "etty": "IDLE"},
            ],
            "connections": [{"from": 8, "to": 23}, {"from": 8, "to": 52, "when": 1}],
        }
        self.cfx = {"primitive": [{"source": "violetto_m_skill_03_butterfly_p",
                                   "format": "particle", "delay": "2564", "scale": "1.2"}]}

    def convert(self, graph=STAGE):
        with patch.object(importer, "BUTTERFLY_SOURCE_HASHES", self.paths), \
             patch.object(importer, "load_structure", return_value=self.cfx):
            return importer.reviewed_stage(self.root, graph, self.doc)

    def test_only_leaf_and_its_single_edge_are_pruned_from_a_copy(self):
        saved = deepcopy(self.doc)
        out = self.convert()
        self.assertEqual(saved, self.doc)
        self.assertEqual([saved["entities"][0], saved["entities"][2]], out["entities"])
        self.assertEqual([saved["connections"][0]], out["connections"])
        self.assertIs(self.convert("stagept/other.stg"), self.doc)

    def test_all_three_file_identities_are_mandatory(self):
        for key in self.paths:
            with self.subTest(key=key):
                p = self.root / key
                source = p.read_bytes()
                p.write_bytes(source + b"!")

                with self.assertRaises(ValueError):
                    self.convert()
                p.write_bytes(source)

    def test_reject_ambiguous_leaf_or_timing(self):
        saved = deepcopy(self.doc)
        for delta in ({"to": 52, "from": 23}, {"from": 52, "to": 23}):
            self.doc = deepcopy(saved)
            self.doc["connections"].append(delta)
            with self.assertRaises(ValueError):
                self.convert()
        for field, value in (("when", 0), ("delay", 250), ("from", 23)):
            self.doc = deepcopy(saved)
            self.doc["connections"][-1][field] = value
            with self.assertRaises(ValueError):
                self.convert()
        self.doc = deepcopy(saved)
        self.doc["entities"].append({"guid": 24, "targetId": "butterfly_particle", "etty": "STOP"})
        with self.assertRaises(ValueError):
            self.convert()

    def test_refuse_an_updated_pack_or_a_different_embedded_primitive(self):
        leaf = self.root / ABSENT
        leaf.write_bytes(b"available")
        with self.assertRaises(ValueError):
            self.convert()
        leaf.unlink()
        self.cfx["primitive"][0]["delay"] = "50"
        with self.assertRaises(ValueError):
            self.convert()
        self.cfx["primitive"].clear()
        with self.assertRaises(ValueError):
            self.convert()


if __name__ == "__main__":
    unittest.main()
