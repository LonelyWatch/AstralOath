import sys,tempfile,unittest
from pathlib import Path
sys.path.insert(0,str(Path(__file__).resolve().parents[2]/"Tools"/"CharacterAssets"))
import ImportCharacters as importer

class HeroReleaseAssetTests(unittest.TestCase):
    def test_closure_loads_an_existing_file_through_the_naming_boundary(self):
        with tempfile.TemporaryDirectory() as folder:
            root=Path(folder)
            (root/"image.png").write_bytes(b"png")
            self.assertEqual(importer.Closure(root).direct("image.png"), [])

    def test_approved_release_batch_keeps_native_model_and_graph_names(self):
        roots={"c2022":("ruell_m","ruell_m"),"c2003":("rose_m","rose_m"),
            "c2004":("silk_m","silk_m"),"c2005":("mercedes_m","mercedes_m"),
            "c2006":("kise_m","kise_m"),"c2007":("wildred_m","wilderd_m"),
            "c2008":("arming_m","aming_m"),"c2011":("karin_m","karin_m"),
            "c2012":("corvus_m","corvus_m"),"c2013":("kartua_m","cartuja_m")}
        for cid,(model,stem) in roots.items():
            with self.subTest(cid=cid):
                self.assertEqual(importer.CHARACTERS[cid][0],model)
                expected={i:f"c_{stem}_skill_{i:02}" for i in range(1,4)}
                if cid=="c2012":expected={1:"c_corvus_skill_m_01",3:"c_corvus_m_skill_03"}
                self.assertEqual(importer.primary_graphs(cid),expected)

    def test_batch_cutin_burn_branch_and_japanese_banks_follow_source(self):
        self.assertEqual(importer.ANIMATION_CUTINS["stagept/c_kise_m_skill_03.stg"],
            ("model/kise_m.scsp","skill3_2","cutin","sk_c2006_3"))
        self.assertIn("c_ruell_m_skill_01_2",importer.presentation_ids("c2022"))
        for cid in ("c2022","c2011","c2012","c2013"):
            self.assertEqual(importer.japanese_bank(cid),"sound/ja/voc2.audio_ja.bank")

    def test_release_closure_has_burn_branch_and_only_proven_missing_japanese_takes(self):
        source=Path("D:/sevenepic/原始资源")
        if not source.is_dir():
            self.skipTest("The read-only original character source is unavailable.")
        ids=["c2022","c2003","c2004","c2005","c2006","c2007","c2008","c2011","c2012","c2013"]
        heroes=importer.select_characters(ids)
        closure=importer.Closure(source).build(heroes)
        catalog=importer.build_catalog(closure,heroes,True)
        self.assertEqual(sum(len(hero["skills"]) for hero in catalog["characters"]),30)
        self.assertEqual(catalog["missingJapaneseProgrammerKeys"],["voc_c2004_sk3_3-2","voc_c2005_dead_1"])
        self.assertIn("cut/fhd/sk_c2006_3.webp",closure.dependencies)
        self.assertNotIn("stagept/c_corvus_m_skill_02.stg",closure.dependencies)

if __name__=="__main__":unittest.main()
