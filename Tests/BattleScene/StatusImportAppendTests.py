"""Real Python I/O tests for additive resource generator behavior; no Unity/SDK."""
from pathlib import Path
import hashlib,importlib.util,json,os,sys,tempfile,unittest
P=Path(os.environ.get('ASTRAL_HERO_IMPORT_PROJECT',Path(__file__).resolve().parents[2]))
O=P/'.artifacts/PathReview/AppendFixture'
sys.dont_write_bytecode=True
sys.path[:0]=[str(P/'Tools/BattleScene'),str(P/'Tools/CharacterAssets')]
def load(name,rel):
 p=P/rel;sp=importlib.util.spec_from_file_location(name,p);m=importlib.util.module_from_spec(sp);sys.modules[name]=m;sp.loader.exec_module(m)
 m.__name_paths._default=m.__name_paths.NamePaths(P,mapping=json.loads((P/'Config/NameMap.json').read_text(encoding='utf-8-sig')))
 return m
status=load('b06_status_append_tool','Tools/BattleScene/ImportStatusHud.py')
feedback=load('b06_feedback_append_tool','Tools/BattleScene/ImportActionFeedback.py')
sha=lambda b:hashlib.sha256(b).hexdigest()
class AppendOnlyGeneratorTests(unittest.TestCase):
 def test_manifest_uses_mapped_filenames_for_shared_and_new_glyphs(self):
  rows={row['kind']:row for row in status.status_rows()}
  self.assertEqual(rows['Indomitable']['asset'],'SticIndomitable.png')
  self.assertEqual(rows['Lifesteal'],{'kind':'Lifesteal','group':'Buff','asset':'SticSuck.png'})
  self.assertEqual(rows['BloodAura'],{'kind':'BloodAura','group':'Buff','asset':'SticBloodauraKeep.png'})
  self.assertTrue(rows['WarGod']['hideTurns'])
  self.assertEqual(rows['Fear'],{'kind':'Fear','group':'Debuff','asset':'SticFear.png'})
  self.assertEqual(rows['RedirectedProvoke'],{'kind':'RedirectedProvoke','group':'Debuff','asset':'SticProvokeHp.png'})
  self.assertEqual(rows['Seal'],{'kind':'Seal','group':'Debuff','asset':'SticDizzy.png'})
  self.assertEqual(rows['HitChanceUp'],{'kind':'HitChanceUp','group':'Buff','asset':'SticIncreaseHit.png'})
  self.assertEqual(rows['Torrent'],{'kind':'Torrent','group':'Buff','asset':'SticTorrentKeep.png','hideTurns':True})
  self.assertEqual(list(rows.values()), json.loads((P/'Assets/Game/Modules/BattleScene/Res/Textures/Hud/Statuses/Source.json').read_text(encoding='utf-8'))['statuses'])
 def test_status_new_icon_after_old_digits_preserves_entire_old_prefix(self):
  self.assertTrue(callable(getattr(status,'append_manifest',None)),'Missing append-only status manifest merge')
  old={'schemaVersion':2,'fixed':'keep','statuses':[{'kind':'AttackUp'}],'files':[{'source':'old-glyph','hash':'a'},{'source':'digit0','hash':'b'}]}
  new={'schemaVersion':2,'fixed':'keep','statuses':[{'kind':'AttackUp'},{'kind':'ReviveBuff'}],'files':[{'source':'old-glyph','hash':'a'},{'source':'new-glyph','hash':'c'},{'source':'digit0','hash':'b'}]}
  actual=status.append_manifest(old,new)
  self.assertEqual(actual['files'][:2],old['files']);self.assertEqual(actual['files'][-1]['source'],'new-glyph')
  self.assertEqual(actual['statuses'][:1],old['statuses'])
 def test_status_old_data_or_metadata_drift_is_rejected(self):
  self.assertTrue(callable(getattr(status,'append_manifest',None)),'Missing append-only status manifest merge')
  old={'schemaVersion':2,'fixed':'keep','statuses':[],'files':[{'source':'old','hash':'a'}]}
  for new in [{'schemaVersion':2,'fixed':'keep','statuses':[],'files':[{'source':'old','hash':'changed'}]},{'schemaVersion':2,'fixed':'changed','statuses':[],'files':[{'source':'old','hash':'a'}]}]:
   with self.assertRaises(ValueError):status.append_manifest(old,new)
 def fixture(self):
  tmp=O;tmp.mkdir(parents=True,exist_ok=True);ctx=tempfile.TemporaryDirectory(prefix='Append',dir=tmp);root=Path(ctx.name);self.assertTrue(root.resolve().is_relative_to(tmp.resolve()))
  source=root/'source';output=root/'output';(source/'effect').mkdir(parents=True);output.mkdir()
  for name in ['old','new']:(source/f'effect/{name}.cfx').write_bytes(b'{}')
  oldpayload=b'{"converted":"historical-decoder"}';(output/'old.cfx.json').write_bytes(oldpayload)
  old={'schemaVersion':1,'converterSha256':'historical-converter-kept','roots':['effect/old.cfx'],'files':[{'source':'SevenEpicRaw/effect/old.cfx','sourceSha256':sha(b'{}'),'asset':'old.cfx.json','dependencies':[],'assetSha256':sha(oldpayload)}]}
  (output/'source.json').write_text(json.dumps(old),encoding='utf-8')
  return ctx,source,output,old,oldpayload
 def test_feedback_only_converts_new_root_and_keeps_old_decoder_bytes_and_metadata(self):
  self.assertTrue(callable(getattr(feedback,'collect_incremental',None)),'Missing incremental feedback collect')
  ctx,source,output,old,oldpayload=self.fixture()
  try:
   payloads=feedback.collect_incremental(source,roots=('effect/old.cfx','effect/new.cfx'),output=output)
   doc=json.loads(payloads['source.json']);self.assertEqual(doc['files'][:1],old['files']);self.assertEqual(doc['converterSha256'],old['converterSha256'])
   self.assertNotIn('old.cfx.json',payloads);self.assertEqual((output/'old.cfx.json').read_bytes(),oldpayload)
   self.assertEqual(doc['files'][-1]['source'],'SevenEpicRaw/effect/new.cfx');self.assertIn('converterSha256',doc['files'][-1])
   for rel,data in payloads.items():(output/rel).write_bytes(data)
   self.assertEqual(feedback.collect_incremental(source,roots=('effect/old.cfx','effect/new.cfx'),output=output),{})
  finally:ctx.cleanup()
 def test_feedback_protects_existing_output_hash_before_new_import(self):
  self.assertTrue(callable(getattr(feedback,'collect_incremental',None)),'Missing incremental feedback collect')
  ctx,source,output,old,oldpayload=self.fixture()
  try:
   (output/'old.cfx.json').write_bytes(b'tampered')
   with self.assertRaises(ValueError):feedback.collect_incremental(source,roots=('effect/old.cfx','effect/new.cfx'),output=output)
  finally:ctx.cleanup()
if __name__=='__main__':unittest.main(verbosity=2)

