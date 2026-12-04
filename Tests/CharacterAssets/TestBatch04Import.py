import hashlib, sys, unittest
from pathlib import Path
sys.path.insert(0, str(Path(__file__).resolve().parents[2] / "Tools/CharacterAssets"))
import ImportCharacters as importer

SOURCE = Path("D:/sevenepic/原始资源")
# Fixed pack15-r4262 source goldens, not derived from the importer under test.
# SourceGolden.json SHA256 6ba42db0267716e2aa37a77616e6d699ee04f1c84d87998aa94fc21035656e6f. No runtime artifact dependency.
IDS = ['c3021', 'c3022', 'c3023', 'c3024', 'c3025', 'c3031', 'c3032', 'c3033', 'c3034', 'c3035']
MODELS = {'c3021': 'axe_fire', 'c3022': 'axe_ice', 'c3023': 'axe_wind', 'c3024': 'axe_light', 'c3025': 'axe_dark', 'c3031': 'spear_fire', 'c3032': 'spear_ice', 'c3033': 'spear_wind', 'c3034': 'spear_light', 'c3035': 'spear_dark'}
BATTLE_SKINS = {'c3021': 'fire', 'c3022': 'ice', 'c3023': 'wind', 'c3024': 'light', 'c3025': 'dark', 'c3031': 'default', 'c3032': 'default', 'c3033': 'default', 'c3034': 'default', 'c3035': 'default'}
PORTRAIT_SKINS = {'c3021': 'normal', 'c3022': 'normal', 'c3023': 'normal', 'c3024': 'normal', 'c3025': 'default', 'c3031': 'normal', 'c3032': 'default', 'c3033': 'normal', 'c3034': 'normal', 'c3035': 'normal'}
PRIMARY = {'c3021': {1: 'c_axe_fire_skill_01', 3: 'c_axe_fire_skill_02'}, 'c3022': {1: 'c_axe_ice_skill_01', 2: 'c_axe_ice_skill_02', 3: 'c_axe_ice_skill_03'}, 'c3023': {1: 'c_axe_wind_skill_01', 2: 'c_axe_wind_skill_02', 3: 'c_axe_wind_skill_03'}, 'c3024': {1: 'c_axe_light_skill_01', 3: 'c_axe_light_skill_03'}, 'c3025': {1: 'c_axe_dark_skill_01', 2: 'c_axe_dark_skill_03', 3: 'c_axe_dark_skill_02'}, 'c3031': {1: 'c_spear_fire_skill_01', 2: 'c_spear_fire_skill_02', 3: 'c_spear_fire_skill_03'}, 'c3032': {1: 'c_spear_ice_skill_01', 3: 'c_spear_ice_skill_03'}, 'c3033': {1: 'c_spear_wind_skill_01', 3: 'c_spear_wind_skill_03'}, 'c3034': {1: 'c_spear_light_skill_01', 2: 'c_spear_light_skill_02', 3: 'c_spear_light_skill_03'}, 'c3035': {1: 'c_spear_dark_skill_01', 3: 'c_spear_dark_skill_03'}}
SOURCE_HASHES = {'model/axe_fire.scsp': '27d4681149b1f820ea80afb40c5392b693c93f63b82d8d4269f273bfde4a6efc', 'portrait/c3021.scsp': '0d70d8a5652a739b8b3d2963531a8373ce69482b436dcd93768d851285f59d00', 'model/axe_ice.scsp': '351f1c5f23e143318ebbd7416f82f183fd6805a4d0cbffa6a7afb49aacbfe3ee', 'portrait/c3022.scsp': '9361ca8da182b3a1b7e070ea2ed08de791be377221a247e51271bba939641fc9', 'model/axe_wind.scsp': '51479396e76f4d76e4ac8f5209ebf55c872fb2e423c05ab44e0be5b50e4acce7', 'portrait/c3023.scsp': '48cae91a7958d9b10696ed33bdcb6f9dd5616e85ba3241a2cba2902a32a1d26f', 'model/axe_light.scsp': '91ddd0407ad9f2d58345687fc3d8ec33118ac531ddfe7e47567c93d024c92acd', 'portrait/c3024.scsp': '092020ddefd41d9536f8ee2010bc13de2d92be0c8842ce057067708ae2dbd0e7', 'model/axe_dark.scsp': '3b6e0909cbbfb9392cc47916c6ec6d550c0b2411f9eafa335aded715c159327d', 'portrait/c3025.scsp': '98b257f0a8e16956dabd8cb71c0c4da17e4658cc69aa3d7150d2d4b72c552d10', 'model/spear_fire.scsp': '1757f659a7d6b9f29bc514bba5248693ca60bd0a23e90eca0afbad423b606e1d', 'portrait/c3031.scsp': 'ca4639d3d023ed365cf4567dd167c770952b40ace7098c31c622374a194e251e', 'model/spear_ice.scsp': 'e9f47b32445e0caae183ab6b028658f48d8c5cac6a7250bf4b8e219ad3724910', 'portrait/c3032.scsp': '1bfffd1a52f940f9321c8a7499198f8b4fcd08cedf8c7ce4a2ff7b49788300fa', 'model/spear_wind.scsp': '5c626f99ed0f59c3e1aba12cd86e4d45cbac11010a55cf8f1e371c0bbb918a26', 'portrait/c3033.scsp': 'd435079ec440938f7cb5b4eb22b521a4d8e316b822f7569ea8d4f4e24f86cac5', 'model/spear_light.scsp': 'a6c6c167a40a5af4eabe727abee58d417c1b7f6a3a01d94e27d6249ea5774ae2', 'portrait/c3034.scsp': '66ef90fd9d045ae746e0f19b04d81d3fe1b08a6acc4a3b66df2dd9179eff9351', 'model/spear_dark.scsp': 'ffb2d2caacbd271b24e6b80b0316551427bfef7f29975eeb8e62971d549b8ed7', 'portrait/c3035.scsp': '3fd53e602d6ab71639b684396f1b46b318e408b0b49a3eae3e37ce22c23e360d'}

class Batch04ImportTests(unittest.TestCase):
    def approved(self):
        try:
            return importer.select_characters(IDS)
        except ValueError as error:
            self.fail("Approved B04 request rejected: " + str(error))

    def test_approved_batch_has_exact_original_models_without_count_lock(self):
        selected = self.approved()
        self.assertEqual({hero: row[0] for hero, row in selected.items()}, MODELS)
        with self.assertRaises(ValueError):
            importer.select_characters(["c9999"])

    def test_primary_and_inspection_graphs_are_distinct_source_roles(self):
        self.approved()
        for hero in IDS:
            with self.subTest(hero=hero):
                self.assertEqual(importer.primary_graphs(hero), PRIMARY[hero])
        self.assertEqual(importer.EXTRA_SKILL_GRAPHS.get("c3032"),
                         {"c_spear_ice_skill_02": "character.spear_ice.passive_source"})
        self.assertNotIn(2, importer.primary_graphs("c3032"))
        self.assertNotIn("c_chou_m_skill_02", importer.presentation_ids("c3025"))

    def test_default_japanese_bank_is_the_actual_voc2(self):
        for hero in IDS:
            with self.subTest(hero=hero):
                self.assertEqual(importer.japanese_bank(hero), "sound/ja/voc2.audio_ja.bank")

    def source_document(self, source):
        from Convert import decode_scsp
        raw = (SOURCE / source).read_bytes()
        self.assertEqual(hashlib.sha256(raw).hexdigest(), SOURCE_HASHES[source])
        document, audit = decode_scsp(raw)
        self.assertEqual(audit["binaryBytes"], audit["consumedBytes"])
        return document

    @staticmethod
    def body_count(document, skin):
        return sum(attachment.get("type", "region") != "boundingbox" and
                   "shadow" not in (attachment.get("path") or attachment.get("name") or name).lower()
                   for entries in document["skins"][skin].values()
                   for name, attachment in entries.items())

    def test_original_battle_skin_goldens_have_body_attachments(self):
        for hero in IDS:
            with self.subTest(hero=hero):
                document = self.source_document("model/" + MODELS[hero] + ".scsp")
                self.assertGreater(self.body_count(document, BATTLE_SKINS[hero]), 0)
                if hero.startswith("c302"):
                    self.assertNotEqual(BATTLE_SKINS[hero], "default")
                    self.assertEqual(self.body_count(document, "default"), 0,
                                     "Axe default only supplies the shadow and bounds; it cannot show the body.")
                else:
                    self.assertEqual(BATTLE_SKINS[hero], "default")

    def test_portrait_skin_goldens_include_both_default_only_originals(self):
        for hero in IDS:
            with self.subTest(hero=hero):
                document = self.source_document("portrait/" + hero + ".scsp")
                self.assertGreater(self.body_count(document, PORTRAIT_SKINS[hero]), 0)
                if hero in ("c3025", "c3032"):
                    self.assertEqual(set(document["skins"]), {"default"})
                    self.assertEqual(PORTRAIT_SKINS[hero], "default")
                else:
                    self.assertEqual(PORTRAIT_SKINS[hero], "normal")

    def test_real_closure_keeps_inspection_but_rejects_cross_hero_action(self):
        heroes = self.approved()
        closure = importer.Closure(SOURCE).build(heroes)
        graphs = {Path(path).stem for path in closure.dependencies
                  if path.startswith("stagept/") and path.endswith(".stg")}
        expected = {graph for slots in PRIMARY.values() for graph in slots.values()}
        expected.add("c_spear_ice_skill_02")
        self.assertEqual(graphs, expected)
        self.assertNotIn("stagept/c_chou_m_skill_02.stg", closure.dependencies)
        self.assertFalse(any(path.startswith("cut/") for path in closure.dependencies))
        catalog = importer.build_catalog(closure, heroes, False)
        self.assertEqual(catalog["missingJapaneseProgrammerKeys"], [])

if __name__ == "__main__":
    unittest.main()
