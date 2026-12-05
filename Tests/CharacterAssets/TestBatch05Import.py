"""Fixed r4262 B05 character/entrypoint goldens; no runtime artifact dependency."""
import collections
import hashlib
import json
import sys
import unittest
from pathlib import Path
sys.path.insert(0, str(Path(__file__).resolve().parents[2] / "Tools/CharacterAssets"))
import ImportCharacters as importer
from Convert import decode_scsp
SOURCE = Path("D:/sevenepic/原始资源")
MODELS = {'c3041': 'magicbook_fire',
 'c3042': 'magicbook_ice',
 'c3043': 'magicbook_wind',
 'c3044': 'magicbook_light',
 'c3045': 'magicbook_dark',
 'c3051': 'staff_fire',
 'c3052': 'staff_ice',
 'c3053': 'staff_wind',
 'c3054': 'staff_light',
 'c3055': 'staff_dark'}
PRIMARY = {'c3041': {1: 'c_magicbook_fire_skill_01', 2: 'c_magicbook_fire_skill_02', 3: 'c_magicbook_fire_skill_02'},
 'c3042': {1: 'c_magicbook_ice_skill_01', 2: 'c_magicbook_ice_skill_02', 3: 'c_magicbook_ice_skill_03'},
 'c3043': {1: 'c_magicbook_wind_skill_01', 3: 'c_magicbook_wind_skill_03'},
 'c3044': {1: 'c_magicbook_light_skill_01', 2: 'c_magicbook_light_skill_02', 3: 'c_magicbook_light_skill_03'},
 'c3045': {1: 'c_magicbook_dark_skill_01', 3: 'c_magicbook_dark_skill_03'},
 'c3051': {1: 'c_staff_fire_skill_01', 3: 'c_staff_fire_skill_03'},
 'c3052': {1: 'c_staff_ice_skill_01', 2: 'c_staff_ice_skill_02', 3: 'c_staff_ice_skill_03'},
 'c3053': {1: 'c_staff_wind_skill_01', 3: 'c_staff_wind_skill_03'},
 'c3054': {1: 'c_staff_light_skill_01', 2: 'c_staff_light_skill_03', 3: 'c_staff_light_skill_02'},
 'c3055': {1: 'c_staff_dark_skill_01', 3: 'c_staff_dark_skill_03'}}
SOURCE_HASHES = {'model/magicbook_dark.scsp': '08d06466f8ab6112d1c510f63b9e7534defe5d20ad65799f2f626d983b305cfa',
 'model/magicbook_fire.scsp': 'afe2260eb7f6e4f3c0da9d3b4e75d14d5f533b32ee2ac1881ffa7ab87cba4935',
 'model/magicbook_ice.scsp': '6564f087878db784b2043ec3a898dd3a2c00541e2d65087c35872500a49a873a',
 'model/magicbook_light.scsp': '202fe015536f833f12f8a454e4236e47b2fb1a54e04d49c4730648948e201a78',
 'model/magicbook_wind.scsp': '46f57c439d38cdda08b4b2f3e656063521aab81c57e2f546d9cfb3ecc15a4544',
 'model/staff_dark.scsp': '787d04b946167797763f9e84503f95e3d97edc6a336671185c8f0195323ce421',
 'model/staff_fire.scsp': '50613b490e203187cfd81ab7fa09a1c1451ab2d20327b6213414a7ff81d894e3',
 'model/staff_ice.scsp': 'bf407c6f25d9535d96f20ce600ba43739d722f723616ce4da0e9aa831035e643',
 'model/staff_light.scsp': '0e00555c32a13bdeb4980653a5e846ac932196a0bb0f6739b2cfa1bbb2b0fb2d',
 'model/staff_wind.scsp': '1df4a8e9f7a3f7de111aa231258e141afcae43a066d9abb74b17830b70c986b7',
 'portrait/c3041.scsp': '3876e3539f421d5e7c9b4bc29e1201e5d605b5ec787d34335b0076003ed2c9fa',
 'portrait/c3042.scsp': '0df40bd0cfe4a5c0ea903ebe336ae161d30851df231d517a261bb1c309e4b828',
 'portrait/c3043.scsp': '969c1a6a097667ce6d4e8421d087f05abf2242f3fae63e45ef3d2b82759f2e02',
 'portrait/c3044.scsp': '27d2e95c5c27899fb695a17e4276cbf73cdd2042f8b16c1cd63fcd36681d6879',
 'portrait/c3045.scsp': 'a73ce27b5c638926247119cd1a727f07fb03e5b573b0a0d32e28fb256c9660b8',
 'portrait/c3051.scsp': '36c8b7e83c4d49c771c62862a9c5640601c1bda840c4cbae8af6341bce02f0a6',
 'portrait/c3052.scsp': '017a7e6308b3aa8bee406621ee4439983d3f78ac151f756f0f88c40084b920a3',
 'portrait/c3053.scsp': '8e2690a0c3a3a1c674211b91f7eda8b41b6e1e70295f0776acb396c0376186c6',
 'portrait/c3054.scsp': '3c5650337c5223df42e4e1575fb46b90a9b06b57b10bdcb90dcb3c92fdc5b3a1',
 'portrait/c3055.scsp': 'fe3f0264458092486db21825203d4cb746c0649f84ef8b2b68d23057cf9fc65f'}

class Batch05ImportTests(unittest.TestCase):
    def test_approved_original_models_and_public_entrypoints(self):
        selected = importer.select_characters(list(MODELS))
        self.assertEqual({key: row[0] for key, row in selected.items()}, MODELS)
        for hero, expected in PRIMARY.items():
            with self.subTest(hero=hero):
                self.assertEqual(importer.primary_graphs(hero), expected)
        with self.assertRaises(ValueError):
            importer.select_characters(["c9999"])

    def test_carrot_inspection_is_not_a_public_entrypoint(self):
        self.assertEqual(importer.EXTRA_SKILL_GRAPHS["c3051"],
                         {"c_staff_fire_skill_02": "character.staff_fire.passive_source"})
        self.assertNotIn("c_staff_fire_skill_02", importer.primary_graphs("c3051").values())
        self.assertEqual(PRIMARY["c3041"][2], PRIMARY["c3041"][3])
        self.assertEqual(24, len({graph for mapping in PRIMARY.values() for graph in mapping.values()}))

    def test_native_default_battle_and_normal_portrait_have_visible_body(self):
        for source, expected_hash in SOURCE_HASHES.items():
            with self.subTest(source=source):
                raw = (SOURCE / source).read_bytes()
                self.assertEqual(hashlib.sha256(raw).hexdigest(), expected_hash)
                document, audit = decode_scsp(raw)
                self.assertEqual(audit["binaryBytes"], audit["consumedBytes"])
                skin = "default" if source.startswith("model/") else "normal"
                body = [attachment for entries in document["skins"][skin].values()
                        for name, attachment in entries.items()
                        if attachment.get("type", "region") != "boundingbox" and
                        "shadow" not in (attachment.get("path") or attachment.get("name") or name).lower()]
                self.assertGreater(len(body), 0)

    def test_original_japanese_bank_is_voc2(self):
        for hero in MODELS:
            with self.subTest(hero=hero):
                self.assertEqual(importer.japanese_bank(hero), "sound/ja/voc2.audio_ja.bank")

    def test_catalog_serializes_exact_native_public_slot_bindings(self):
        class ReadOnlyClosure:
            root = SOURCE
            owners = collections.defaultdict(set)
            dependencies = {}
        catalog = importer.build_catalog(ReadOnlyClosure(), importer.select_characters(list(MODELS)), False)
        self.assertEqual(set(MODELS), {row["id"] for row in catalog["characters"]})
        for row in catalog["characters"]:
            expected = {str(slot): graph for slot, graph in PRIMARY[row["id"]].items()}
            self.assertEqual(expected, row["publicPrimaryGraphs"])
            self.assertTrue(set(expected.values()) <= {skill["id"] for skill in row["skills"]})

if __name__ == "__main__":
    unittest.main()
