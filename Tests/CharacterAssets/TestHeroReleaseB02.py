"""B02 review-only regression proposal. Move into Tests/CharacterAssets after coordination approval."""
import copy,json,sys,unittest
from pathlib import Path
ROOT=next(p for p in Path(__file__).resolve().parents if (p/'Tools/CharacterAssets/ImportCharacters.py').is_file())
sys.path.insert(0,str(ROOT/'Tools/CharacterAssets'))
import ImportCharacters as importer
MODELS={'c2017': {'model': 'achates_m', 'nameZh': '流星雅卡泰丝'}, 'c2018': {'model': 'aither_m', 'nameZh': '求道者埃德勒'}, 'c2020': {'model': 'schuri_m', 'nameZh': '注视者修里'}, 'c2031': {'model': 'lots_m', 'nameZh': '辅助型拉兹'}, 'c2032': {'model': 'maya_m', 'nameZh': '战斗型玛雅'}, 'c2033': {'model': 'collie_m', 'nameZh': '杀手可丽'}, 'c2035': {'model': 'fuzzies_m', 'nameZh': '大将法济斯'}, 'c2037': {'model': 'dominiel_m', 'nameZh': '挑战者多米妮尔'}, 'c2047': {'model': 'ken_m', 'nameZh': '武斗家肯恩'}, 'c2050': {'model': 'tenebria_m', 'nameZh': '幻影的泰妮布里雅'}}
GRAPHS={'c2017': {'1': 'c_acha_m_skill_01', '2': 'c_acha_m_skill_02', '3': 'c_acha_m_skill_03'}, 'c2018': {'1': 'c_iterre_m_skill_01', '2': 'c_iterre_m_skill_02', '3': 'c_iterre_m_skill_03'}, 'c2020': {'1': 'c_schuri_m_skill_01', '2': 'c_schuri_m_skill_02', '3': 'c_schuri_m_skill_03'}, 'c2031': {'1': 'c_lots_m_skill_01', '2': 'c_lots_m_skill_02', '3': 'c_lots_m_skill_03'}, 'c2032': {'1': 'c_maya_m_skill_01', '2': 'c_maya_m_skill_02', '3': 'c_maya_m_skill_03'}, 'c2033': {'1': 'c_collie_m_skill_01', '2': None, '3': 'c_collie_m_skill_03'}, 'c2035': {'1': 'c_fuzzies_m_skill_01', '2': 'c_fuzzies_m_skill_02', '3': 'c_fuzzies_m_skill_03'}, 'c2037': {'1': 'c_dominiel_m_skill_01', '2': None, '3': 'c_dominiel_m_skill_03'}, 'c2047': {'1': 'c_ken_m_skill_01_01', '2': 'c_ken_m_skill_02', '3': 'c_ken_m_skill_03'}, 'c2050': {'1': 'c_tenebria_m_skill_01', '2': None, '3': 'c_tenebria_m_skill_03'}}
ALIASES=[{'eventPath': 'event:/voc/skill/c_dominiel_m_skill_03', 'requestedKey': 'voc_c2037_skill3_1', 'japaneseSample': 'voc_c2037_skill3_1J', 'sameEventVerified': True, 'sampleInJapaneseBank': True, 'originalJapaneseFiles': ['assets\\voc\\ja_2\\voc_c2037_skill3_1J.wav']}, {'eventPath': 'event:/voc/skill/c_ken_m_skill_01_01', 'requestedKey': 'voc_c2047_skill1_1k', 'japaneseSample': 'voc_c2047_skill1_1', 'sameEventVerified': True, 'sampleInJapaneseBank': True, 'originalJapaneseFiles': ['assets\\voc\\en_2\\voc_c2047_skill1_1.wav', 'assets\\voc\\ja_2\\voc_c2047_skill1_1.wav']}, {'eventPath': 'event:/voc/skill/c_ken_m_skill_01_01', 'requestedKey': 'voc_c2047_skill1_2k', 'japaneseSample': 'voc_c2047_skill1_2', 'sameEventVerified': True, 'sampleInJapaneseBank': True, 'originalJapaneseFiles': ['assets\\voc\\en_2\\voc_c2047_skill1_2.wav', 'assets\\voc\\ja_2\\voc_c2047_skill1_2.wav']}, {'eventPath': 'event:/voc/skill/c_ken_m_skill_01_01', 'requestedKey': 'voc_c2047_skill1_3k', 'japaneseSample': 'voc_c2047_skill1_3', 'sameEventVerified': True, 'sampleInJapaneseBank': True, 'originalJapaneseFiles': ['assets\\voc\\en_2\\voc_c2047_skill1_3.wav', 'assets\\voc\\ja_2\\voc_c2047_skill1_3.wav']}, {'eventPath': 'event:/voc/skill/c_ken_m_skill_01_01', 'requestedKey': 'voc_c2047_skill1_4k', 'japaneseSample': 'voc_c2047_skill1_4', 'sameEventVerified': True, 'sampleInJapaneseBank': True, 'originalJapaneseFiles': ['assets\\voc\\en_2\\voc_c2047_skill1_4.wav', 'assets\\voc\\ja_2\\voc_c2047_skill1_4.wav']}, {'eventPath': 'event:/voc/skill/c_ken_m_skill_02', 'requestedKey': 'voc_c2047_skill2_1', 'japaneseSample': 'voc_c2047_skill2_1J', 'sameEventVerified': True, 'sampleInJapaneseBank': True, 'originalJapaneseFiles': ['assets\\voc\\ja_2\\voc_c2047_skill2_1J.wav']}, {'eventPath': 'event:/voc/skill/c_ken_m_skill_02', 'requestedKey': 'voc_c2047_skill2_2', 'japaneseSample': 'voc_c2047_skill2_2J', 'sameEventVerified': True, 'sampleInJapaneseBank': True, 'originalJapaneseFiles': ['assets\\voc\\ja_2\\voc_c2047_skill2_2J.wav']}, {'eventPath': 'event:/voc/skill/c_ken_m_skill_02', 'requestedKey': 'voc_c2047_skill2_3', 'japaneseSample': 'voc_c2047_skill2_3J', 'sameEventVerified': True, 'sampleInJapaneseBank': True, 'originalJapaneseFiles': ['assets\\voc\\ja_2\\voc_c2047_skill2_3J.wav']}, {'eventPath': 'event:/voc/skill/c_ken_m_skill_02', 'requestedKey': 'voc_c2047_skill2_4', 'japaneseSample': 'voc_c2047_skill2_4J', 'sameEventVerified': True, 'sampleInJapaneseBank': True, 'originalJapaneseFiles': ['assets\\voc\\ja_2\\voc_c2047_skill2_4J.wav']}, {'eventPath': 'event:/voc/skill/c_ken_m_skill_02', 'requestedKey': 'voc_c2047_skill2_5', 'japaneseSample': 'voc_c2047_skill2_5J', 'sameEventVerified': True, 'sampleInJapaneseBank': True, 'originalJapaneseFiles': ['assets\\voc\\ja_2\\voc_c2047_skill2_5J.wav']}, {'eventPath': 'event:/voc/skill/c_ken_m_skill_03', 'requestedKey': 'voc_c2047_skill3_1_1k', 'japaneseSample': 'voc_c2047_skill3_1_1', 'sameEventVerified': True, 'sampleInJapaneseBank': True, 'originalJapaneseFiles': ['assets\\voc\\en_2\\voc_c2047_skill3_1_1.wav', 'assets\\voc\\ja_2\\voc_c2047_skill3_1_1.wav']}, {'eventPath': 'event:/voc/skill/c_ken_m_skill_03', 'requestedKey': 'voc_c2047_skill3_1_2', 'japaneseSample': 'voc_c2047_skill3_1_2J', 'sameEventVerified': True, 'sampleInJapaneseBank': True, 'originalJapaneseFiles': ['assets\\voc\\ja_2\\voc_c2047_skill3_1_2J.wav']}, {'eventPath': 'event:/voc/skill/c_ken_m_skill_03', 'requestedKey': 'voc_c2047_skill3_1_2k', 'japaneseSample': 'voc_c2047_skill3_1_2J', 'sameEventVerified': True, 'sampleInJapaneseBank': True, 'originalJapaneseFiles': ['assets\\voc\\ja_2\\voc_c2047_skill3_1_2J.wav']}, {'eventPath': 'event:/voc/skill/c_ken_m_skill_03', 'requestedKey': 'voc_c2047_skill3_2_1', 'japaneseSample': 'voc_c2047_skill3_2', 'sameEventVerified': True, 'sampleInJapaneseBank': True, 'originalJapaneseFiles': ['assets\\voc\\en_2\\voc_c2047_skill3_2.wav', 'assets\\voc\\ja_2\\voc_c2047_skill3_2.wav']}, {'eventPath': 'event:/voc/skill/c_ken_m_skill_03', 'requestedKey': 'voc_c2047_skill3_2_1k', 'japaneseSample': 'voc_c2047_skill3_2', 'sameEventVerified': True, 'sampleInJapaneseBank': True, 'originalJapaneseFiles': ['assets\\voc\\en_2\\voc_c2047_skill3_2.wav', 'assets\\voc\\ja_2\\voc_c2047_skill3_2.wav']}, {'eventPath': 'event:/voc/skill/c_ken_m_skill_03', 'requestedKey': 'voc_c2047_skill3_2_2', 'japaneseSample': 'voc_c2047_skill3_2', 'sameEventVerified': True, 'sampleInJapaneseBank': True, 'originalJapaneseFiles': ['assets\\voc\\en_2\\voc_c2047_skill3_2.wav', 'assets\\voc\\ja_2\\voc_c2047_skill3_2.wav']}, {'eventPath': 'event:/voc/skill/c_ken_m_skill_03', 'requestedKey': 'voc_c2047_skill3_2_2k', 'japaneseSample': 'voc_c2047_skill3_2', 'sameEventVerified': True, 'sampleInJapaneseBank': True, 'originalJapaneseFiles': ['assets\\voc\\en_2\\voc_c2047_skill3_2.wav', 'assets\\voc\\ja_2\\voc_c2047_skill3_2.wav']}]
IDS=list(MODELS)
SOURCE=Path('D:/sevenepic/原始资源')

class SecondReleaseBatchTests(unittest.TestCase):
    def require_batch(self):
        self.assertTrue(set(IDS)<=set(importer.CHARACTERS), 'The explicitly reviewed second batch is not registered.')

    def test_native_models_and_chinese_names_are_registered(self):
        self.require_batch()
        for cid,row in MODELS.items():
            self.assertEqual(importer.CHARACTERS[cid],(row['model'],row['nameZh']))

    def test_live_graph_roots_follow_fixed_skillact_instead_of_unreferenced_new_names(self):
        self.require_batch()
        for cid,expected in GRAPHS.items():
            self.assertEqual(importer.primary_graphs(cid),{int(k):v for k,v in expected.items() if v})
        self.assertEqual(sum(len(importer.primary_graphs(cid)) for cid in IDS),27)
        self.assertNotIn('c_ken_m_skill_01_02',importer.presentation_ids('c2047'))
        self.assertNotIn('c_ken_m_skill_01_03',importer.presentation_ids('c2047'))
        self.assertNotIn('c_maya_skill_01',importer.presentation_ids('c2032'))

    def test_default_japanese_bank_does_not_select_s01_skin_bank(self):
        self.require_batch()
        for cid in IDS:self.assertEqual(importer.japanese_bank(cid),'sound/ja/voc2.audio_ja.bank')

    def test_aither_first_slot_materializes_index_without_rewriting_native_graph(self):
        source='stagept/c_iterre_m_skill_01.stg'
        self.assertEqual(importer.GRAPH_ANIMATION_INDEX.get(source),1)
        if not SOURCE.is_dir():self.skipTest('Read-only original source is unavailable.')
        original=importer.load_structure(SOURCE/source);graph={'source':copy.deepcopy(original)}
        importer.apply_graph_animation_index(source,graph)
        self.assertEqual(graph['animationIndex'],1)
        self.assertEqual(graph['source'],original)
        self.assertIn('skill{idx}',[n.get('ani') for n in original['entities']])

    def test_japanese_aliases_are_exact_same_event_provenance(self):
        for item in ALIASES:
            self.assertIn((item['requestedKey'],item['japaneseSample']),importer.JAPANESE_PROGRAMMER_ALIASES.get(item['eventPath'],()))

    def test_original_closure_keeps_all_ten_explicit_s3_cuts_and_only_real_missing_takes(self):
        self.require_batch()
        if not SOURCE.is_dir():self.skipTest('Read-only original source is unavailable.')
        heroes=importer.select_characters(IDS);closure=importer.Closure(SOURCE).build(heroes)
        catalog=importer.build_catalog(closure,heroes,True)
        self.assertEqual(sum(len(h['skills']) for h in catalog['characters']),27)
        self.assertEqual(catalog['missingJapaneseProgrammerKeys'],['voc_c2018_dead_3','voc_c2018_skill2_2'])
        self.assertEqual(len(catalog['japaneseProgrammerAliases']),17)
        for cid in IDS:self.assertIn('cut/fhd/sk_'+cid+'_3.webp',closure.dependencies)
        self.assertNotIn('stagept/c_collie_m_skill_02.stg',closure.dependencies)
        self.assertNotIn('stagept/c_dominiel_m_skill_02.stg',closure.dependencies)
        self.assertNotIn('stagept/c_tenebria_m_skill_02.stg',closure.dependencies)
        tenebria=next(h for h in catalog['characters'] if h['id']=='c2050')
        self.assertTrue(all('_s01_' not in v['id'] for v in tenebria['voices']))

if __name__=='__main__':unittest.main()
