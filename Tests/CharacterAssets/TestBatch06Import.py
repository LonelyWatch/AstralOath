"""B06 fixed-source importer contracts. Never calls import_assets or writes product files."""
from pathlib import Path
import importlib.util,json,os,sys,unittest
from types import SimpleNamespace
ROOT=Path(os.environ.get('ASTRAL_HERO_IMPORT_PROJECT',Path(__file__).resolve().parents[2]))
SOURCE_ENV=os.environ.get('ASTRAL_CHARACTER_SOURCE','')
SRC=Path(SOURCE_ENV).expanduser().resolve() if SOURCE_ENV else None
SOURCE_READY=bool(SOURCE_ENV and SRC.is_dir())
SOURCE_UNAVAILABLE='NOT_EXECUTED_SOURCE_UNAVAILABLE: set ASTRAL_CHARACTER_SOURCE to the read-only fixed pack15r4262 source directory.'
requires_source=unittest.skipUnless(SOURCE_READY,SOURCE_UNAVAILABLE)
sys.path.insert(0,str(ROOT/'Tools/CharacterAssets'))
path=Path(os.environ.get('ASTRAL_IMPORTER_UNDER_TEST',ROOT/'Tools/CharacterAssets/ImportCharacters.py'))
spec=importlib.util.spec_from_file_location('batch06_importer_under_test',path);imp=importlib.util.module_from_spec(spec);spec.loader.exec_module(imp)
gold={'ids': ['c3061', 'c3062', 'c3063', 'c3064', 'c3065', 'c3071', 'c3072', 'c3073', 'c3074', 'c3075'], 'characters': {'c3061': ['archer_fire', '尼姆拉斯'], 'c3062': ['archer_ice', '黎玛'], 'c3063': ['archer_wind', '奇丽丝'], 'c3064': ['archer_light', '赛雷斯特'], 'c3065': ['archer_dark', '汪达'], 'c3071': ['banshee_fire', '卡麦萝兹'], 'c3072': ['banshee_ice', '美丝缇彩'], 'c3073': ['banshee_wind', '波萝莱珍'], 'c3074': ['banshee_light', '格鲁美兰'], 'c3075': ['banshee_dark', '雷奎姆洛']}, 'primary': {'c3061': {'1': 'c_bow_fire_skill_01', '2': 'c_bow_fire_skill_02', '3': 'c_bow_fire_skill_03'}, 'c3062': {'1': 'c_bow_ice_skill_01', '2': 'c_bow_ice_skill_02', '3': 'c_bow_ice_skill_03'}, 'c3063': {'1': 'c_bow_wind_skill_01', '2': 'c_bow_wind_skill_02', '3': 'c_bow_wind_skill_03'}, 'c3064': {'1': 'c_bow_light_skill_01', '2': 'c_bow_light_skill_02', '3': 'c_bow_light_skill_03'}, 'c3065': {'1': 'c_bow_dark_skill_01', '3': 'c_bow_dark_skill_02'}, 'c3071': {'1': 'm_banshee_fire_skill_01', '2': 'm_banshee_fire_skill_02', '3': 'm_banshee_fire_skill_03'}, 'c3072': {'1': 'm_banshee_ice_skill_01', '2': 'm_banshee_ice_skill_02', '3': 'm_banshee_ice_skill_03'}, 'c3073': {'1': 'm_banshee_wind_skill_01', '2': 'm_banshee_wind_skill_02', '3': 'm_banshee_wind_skill_03'}, 'c3074': {'1': 'm_banshee_light_skill_01', '3': 'm_banshee_light_skill_03'}, 'c3075': {'1': 'm_banshee_dark_skill_01', '3': 'm_banshee_dark_skill_03'}}, 'inspection': {'c3065': {'c_bow_dark_skill_03': 'character.archer_dark.passive_source'}, 'c3075': {'m_banshee_dark_skill_02': 'character.banshee_dark.passive_source'}}, 'japaneseBank': 'sound/ja/voc2.audio_ja.bank', 'sourceCfxBlocked': 'effect/hit_new_perce_normal.cfx'}
IDS=gold['ids']
class Batch06ImportContracts(unittest.TestCase):
 def approved(self):
  try:return imp.select_characters(IDS)
  except ValueError as e:self.fail('B06 source-proven registry missing: '+str(e))
 def test_registry_exact_model_and_name(self):
  for cid,expected in gold['characters'].items():
   with self.subTest(cid=cid):self.assertEqual(imp.CHARACTERS.get(cid),tuple(expected))
  self.assertEqual(list(imp.CHARACTERS)[-10:],IDS)
 def test_primary_all_30_slots_have_only_27_active_bindings(self):
  self.approved();actual={}
  for cid in IDS:
   actual[cid]={str(k):v for k,v in imp.primary_graphs(cid).items()};self.assertEqual(actual[cid],gold['primary'][cid],cid)
  self.assertEqual(sum(map(len,actual.values())),27)
  self.assertEqual(len({g for rows in actual.values() for g in rows.values()}),27)
 def test_two_residual_passive_graphs_are_inspection_only(self):
  self.approved()
  for cid,rows in gold['inspection'].items():
   self.assertEqual(imp.EXTRA_SKILL_GRAPHS.get(cid),rows,cid)
   self.assertTrue(set(rows).isdisjoint(imp.primary_graphs(cid).values()),cid)
  self.assertEqual(sum(len(imp.EXTRA_SKILL_GRAPHS.get(cid,{})) for cid in IDS),2)
 def test_source_japanese_bank_for_all_ten(self):
  for cid in IDS:
   with self.subTest(cid=cid):self.assertEqual(imp.japanese_bank(cid),gold['japaneseBank'])
 @requires_source
 def test_metadata_export_keeps_explicit_primary_without_inspection(self):
  chars=self.approved();self.assertTrue(all(not imp.STATUS_FORMS.get(cid) for cid in IDS))
  # Metadata-only context: no dependency closure acceptance is implied for missing CFX.
  timelines={f'model/{model}.timeline':[] for model,name in chars.values() if (SRC/f'model/{model}.timeline').is_file()}
  context=SimpleNamespace(root=SRC,dependencies=timelines,owners={})
  catalog=imp.build_catalog(context,chars,True)
  self.assertEqual(catalog['missingJapaneseProgrammerKeys'],[])
  self.assertEqual([r['id'] for r in catalog['characters']],IDS)
  self.assertEqual(sum(len(r['voices']) for r in catalog['characters']),232)
  for row in catalog['characters']:
   self.assertEqual(row.get('publicPrimaryGraphs'),gold['primary'][row['id']])
   self.assertEqual(row['voiceBankAddress'],imp.address(gold['japaneseBank']))
   self.assertEqual(len(row['skills']),len({s['id'] for s in row['skills']}))
 @requires_source
 def test_nine_source_dependency_closures_without_nemunas(self):
  self.approved();ids=IDS[1:];closure=imp.Closure(SRC).build(imp.select_characters(ids),True)
  graphs={Path(p).stem for p in closure.dependencies if p.startswith('stagept/') and p.endswith('.stg')}
  expected={g for cid in ids for g in gold['primary'][cid].values()}|{g for cid in ids for g in gold['inspection'].get(cid,{})}
  self.assertEqual(graphs,expected);self.assertEqual(len(graphs),26)
  expected_info=[{'severity':'info','source':f'model/{imp.CHARACTERS[cid][0]}.timeline','code':'timeline-not-provided','message':'Source uses STG and skeleton events independently.'} for cid in ids if not (SRC/f'model/{imp.CHARACTERS[cid][0]}.timeline').is_file()]
  self.assertEqual(closure.diagnostics,expected_info);self.assertEqual(len(expected_info),5)
 @requires_source
 def test_full_ten_source_closure_uses_approved_exact_correction(self):
  chars=self.approved()
  try:closure=imp.Closure(SRC).build(chars,True)
  except FileNotFoundError as e:self.fail('User-approved exact original CFX correction unresolved: '+str(e))
  graphs={Path(p).stem for p in closure.dependencies if p.startswith('stagept/') and p.endswith('.stg')}
  self.assertEqual(len(graphs),29)
  self.assertIn('effect/hit_new_pierce_normal.cfx',closure.dependencies)
  self.assertNotIn(gold['sourceCfxBlocked'],closure.dependencies)
  self.assertFalse((SRC/gold['sourceCfxBlocked']).exists())
  raw=closure.structures['stagept/c_bow_fire_skill_03.stg']
  self.assertEqual(next(n['effect'] for n in raw['entities'] if n['guid']==18),'hit_new_perce_normal.cfx')
if __name__=='__main__':
 if not SOURCE_READY:
  print(SOURCE_UNAVAILABLE,file=sys.stderr);raise SystemExit(2)
 unittest.main(verbosity=2)

