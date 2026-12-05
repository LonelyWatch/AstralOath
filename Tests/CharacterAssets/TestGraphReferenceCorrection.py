"""User-approved single-graph typo correction; no global spelling fallback."""
from pathlib import Path
import hashlib,importlib.util,json,os,sys,tempfile,unittest
ROOT=Path(os.environ.get('ASTRAL_HERO_IMPORT_PROJECT',Path(__file__).resolve().parents[2]))
SOURCE_ENV=os.environ.get('ASTRAL_CHARACTER_SOURCE','')
SRC=Path(SOURCE_ENV).expanduser().resolve() if SOURCE_ENV else None
SOURCE_READY=bool(SOURCE_ENV and SRC.is_dir())
SOURCE_UNAVAILABLE='NOT_EXECUTED_SOURCE_UNAVAILABLE: set ASTRAL_CHARACTER_SOURCE to the read-only fixed pack15r4262 source directory.'
requires_source=unittest.skipUnless(SOURCE_READY,SOURCE_UNAVAILABLE)
sys.path.insert(0,str(ROOT/'Tools/CharacterAssets'))
path=Path(os.environ.get('ASTRAL_IMPORTER_UNDER_TEST',ROOT/'Tools/CharacterAssets/ImportCharacters.py'))
spec=importlib.util.spec_from_file_location('batch06_correction_under_test',path);imp=importlib.util.module_from_spec(spec);spec.loader.exec_module(imp)
GRAPH='stagept/c_bow_fire_skill_03.stg';RAW='effect/hit_new_perce_normal.cfx';TARGET='effect/hit_new_pierce_normal.cfx'
STG_SHA='8bd378eb5fef029dd04509c0a3253b55495873b608ed113481564b8877f3e67c';CFX_SHA='3f5f0c77b85c485aa6ef5d43bacb5c767e8d351205cbbc4538026a5fc8d3f0d5'
sha=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
@requires_source
class GraphReferenceCorrectionContracts(unittest.TestCase):
 def helper(self):
  f=getattr(imp,'graph_asset_rows',None);self.assertTrue(callable(f),'Missing graph asset alias producer for explicitly approved source reference');return f
 def test_only_original_pack_reference_and_event_payload_remain_intact(self):
  self.assertEqual(sha(SRC/GRAPH),STG_SHA);self.assertEqual(sha(SRC/TARGET),CFX_SHA)
  doc=imp.load_structure(SRC/GRAPH);hit=next(x for x in doc['entities'] if x['guid']==18)
  self.assertEqual(hit['etty'],'HIT');self.assertEqual(hit['effect'],'hit_new_perce_normal.cfx');self.assertFalse((SRC/RAW).exists())
 def test_exact_approved_graph_dependency_resolves_to_real_original(self):
  closure=imp.Closure(SRC);deps=closure.direct(GRAPH)
  self.assertIn(TARGET,deps);self.assertNotIn(RAW,deps)
  self.assertEqual(closure.structures[GRAPH],imp.load_structure(SRC/GRAPH))
 def test_graph_alias_source_maps_to_real_typed_address_without_fake_raw(self):
  fn=self.helper();closure=imp.Closure(SRC)
  try:closure.include(GRAPH,'c3061')
  except FileNotFoundError as e:self.fail('Approved exact source correction still unresolved: '+str(e))
  rows=fn(GRAPH,set(closure.descendants(GRAPH)))
  alias=[x for x in rows if x['source']==RAW]
  self.assertEqual(alias,[{'source':RAW,'address':imp.address(TARGET),'type':'effect'}])
  self.assertTrue(any(x['source']==TARGET and x['address']==imp.address(TARGET) for x in rows))
 def test_other_graph_and_other_spelling_have_no_alias(self):
  fn=self.helper()
  for scope in ['stagept/c_bow_ice_skill_03.stg','stagept/c_bow_fire_skill_01.stg','stagept/c_bow_fire_skill_03_copy.stg']:
   rows=fn(scope,{TARGET});self.assertFalse(any(x['source']==RAW for x in rows),scope)
  self.assertEqual(imp.Closure(SRC).resolve('hit_new_percee_normal.cfx','effect','.cfx'), 'effect/hit_new_percee_normal.cfx')
 def test_alias_requires_real_typed_dependency(self):
  fn=self.helper()
  with self.assertRaises(ValueError):fn(GRAPH,set())
 def test_changed_pack_source_or_target_cannot_use_fixed_alias(self):
  self.helper();tmp=Path(tempfile.gettempdir());tmp.mkdir(parents=True,exist_ok=True)
  for bad in [GRAPH,TARGET]:
   with tempfile.TemporaryDirectory(prefix='AliasGuard-',dir=tmp) as folder:
    root=Path(folder);self.assertTrue(root.resolve().is_relative_to(tmp.resolve()))
    for source in [GRAPH,TARGET]:
     p=root/source;p.parent.mkdir(parents=True,exist_ok=True);p.write_bytes((SRC/source).read_bytes()+(b' ' if source==bad else b''))
    with self.assertRaises(ValueError) as caught:imp.Closure(root).direct(GRAPH)
    self.assertIn('correction guard',str(caught.exception).lower())
if __name__=='__main__':
 if not SOURCE_READY:
  print(SOURCE_UNAVAILABLE,file=sys.stderr);raise SystemExit(2)
 unittest.main(verbosity=2)

