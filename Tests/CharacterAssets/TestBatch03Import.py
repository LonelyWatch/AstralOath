import csv, json, sys, unittest
from pathlib import Path
sys.path.insert(0, str(Path(__file__).resolve().parents[2] / "Tools/CharacterAssets"))
import ImportCharacters as importer

IDS = ["c3001", "c3002", "c3003", "c3004", "c3005", "c3011", "c3012", "c3013", "c3014", "c3015"]
SOURCE = Path("D:/sevenepic/原始资源")
MODELS = ["onehanded_fire", "onehanded_ice", "onehanded_wind", "onehanded_light", "onehanded_dark", "doublesword_fire", "doublesword_ice", "doublesword_wind", "doublesword_light", "doublesword_dark"]

# Fixed pack-15-r4262 character_player_grade3.skin golden values.
# Read-only Source.json evidence SHA256: 3875db15e12c83058b4032e57438bd82f1c031bbef159a6a49e85d1704ca456d
# character_player_grade3.db SHA256: 5ad653674376147d3fbcac4db2fd540e216adb192014a1b958b19606afdfa7fb
# No runtime dependency on that evidence file; an empty original skin uses default.
ORIGINAL_BATTLE_SKINS = {
    "c3001": "fire", "c3002": "ice", "c3003": "wind", "c3004": "light", "c3005": "dark",
    "c3011": "", "c3012": "", "c3013": "", "c3014": "", "c3015": "",
}

class Batch03ImportTests(unittest.TestCase):
    def lab_source_rows(self):
        project = Path(__file__).resolve().parents[2]
        path = importer._name_paths.read_path(project / "Config/Tables/characterlab_characters.csv")
        with path.open(encoding="utf-8-sig", newline="") as stream:
            rows = list(csv.DictReader(stream))
        return {row["id"]: row for row in rows if row.get("id")}

    def test_lab_battle_skins_match_fixed_source_selection(self):
        rows = self.lab_source_rows()
        for hero, original in ORIGINAL_BATTLE_SKINS.items():
            with self.subTest(hero=hero):
                self.assertIn(hero, rows)
                self.assertEqual(rows[hero]["battleSkin"], original or "default",
                                 "Use the original body skin, not an empty shadow-only default skin.")

    def test_formal_lab_catalog_preserves_the_authored_battle_skin(self):
        project = Path(__file__).resolve().parents[2]
        path = importer._name_paths.read_path(project / "Assets/Game/Modules/CharacterLab/Configs/Catalog.json")
        catalog = json.loads(path.read_text(encoding="utf-8-sig"))
        records = {hero["id"]: hero for hero in catalog["characters"]}
        source = self.lab_source_rows()
        for hero in ORIGINAL_BATTLE_SKINS:
            with self.subTest(hero=hero):
                self.assertIn(hero, records)
                self.assertEqual(records[hero]["battleSkin"], source[hero]["battleSkin"],
                                 "Formal generation must carry the source skin through to actual model loading.")

    def approved(self):
        try:
            return importer.select_characters(IDS)
        except ValueError as error:
            self.fail("Approved B03 import request was rejected: " + str(error))

    def test_approved_batch_resolves_original_models_and_rejects_specializations(self):
        selected = self.approved()
        self.assertEqual([selected[cid][0] for cid in IDS], MODELS)
        for cid in ("c4001", "c4003", "c4004", "c4012", "c9999"):
            if cid not in importer.CHARACTERS:
                with self.subTest(cid=cid), self.assertRaises(ValueError):
                    importer.select_characters([cid])

    def test_real_closure_includes_original_models_and_sven_followup_without_cutin(self):
        closure = importer.Closure(SOURCE).build(self.approved())
        for model in MODELS:
            self.assertIn("model/" + model + ".scsp", closure.dependencies)
        self.assertIn("stagept/c_doublesword_dark_skill_02.stg", closure.dependencies)
        self.assertNotIn("stagept/c_onehanded_light_skill_03.stg", closure.dependencies)
        self.assertIn("stagept/c_onehanded_ice_skill_02.stg", closure.dependencies)
        self.assertNotIn("c_onehanded_ice_skill_02", importer.primary_graphs("c3002").values())
        self.assertFalse(any(p.startswith("cut/") for p in closure.dependencies))

    def test_catalog_uses_voc2_and_actual_alexa_sven_presentation_graphs(self):
        heroes = self.approved()
        catalog = importer.build_catalog(importer.Closure(SOURCE).build(heroes), heroes, True)
        self.assertEqual(catalog["missingJapaneseProgrammerKeys"], [])
        for hero in catalog["characters"]:
            self.assertEqual(hero["voiceBankAddress"], "characterlab/source/sound/ja/voc2.audio_ja.bank")
        records = {h["id"]: h for h in catalog["characters"]}
        self.assertEqual([s["id"] for s in records["c3012"]["skills"]], ["c_doublesword_ice_skill_01", "c_doublesword_ice_skill_02", "c_doublesword_ice_skill_03"])
        self.assertEqual([s["id"] for s in records["c3013"]["skills"]], ["c_doublesword_wind_skill_01", "c_doublesword_wind_skill_03", "c_doublesword_wind_skill_02"])
        self.assertEqual(records["c3015"]["skills"][-1]["id"], "c_doublesword_dark_skill_02")
        self.assertEqual(records["c3015"]["skills"][-1]["displayNameKey"], "character.doublesword_dark.followup")
        self.assertEqual(records["c3015"]["skills"][-1]["eventPath"], "")
        self.assertEqual(records["c3015"]["skills"][-1]["voiceEventPath"], "")

if __name__ == "__main__":
    unittest.main()
