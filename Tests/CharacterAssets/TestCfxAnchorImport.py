"""Fixed pack and renamed-rig controls for CFX attachment parents with empty atlases."""
import json
import os
from pathlib import Path
import tempfile
import unittest
from unittest.mock import patch
import sys

PROJECT = Path(os.environ.get('ASTRAL_HERO_IMPORT_PROJECT', Path(__file__).resolve().parents[2]))
sys.path.insert(0, str(PROJECT/'Tools/CharacterAssets'))
import ImportCharacters as importer

source = os.environ.get('ASTRAL_CHARACTER_SOURCE')
@unittest.skipUnless(source and Path(source).is_dir(), 'Requires pack-15-r4262 via ASTRAL_CHARACTER_SOURCE')
class CfxAnchorImportTests(unittest.TestCase):
    def setUp(self):
        self.source = Path(source)
        self.tmp = tempfile.TemporaryDirectory()
        self.addCleanup(self.tmp.cleanup)
        self.root = Path(self.tmp.name)
        effects = self.root/'effect'
        effects.mkdir()
        self.rig = effects/'custom.scsp'
        self.rig.write_bytes((self.source/'effect/magicbook_fire_c_fighting_one.scsp').read_bytes())
        self.atlas = self.rig.with_suffix('.atlas')
        self.atlas.write_bytes(b'')
        self.file = effects/'formation.cfx'
        self.parts = [
            {'source':'custom','ani':'intro,loop','loop':1,'format':'spine'},
            {'source':'child','format':'spine','attach':'custom/one_1'}]
        (effects/'child.scsp').write_bytes(self.rig.read_bytes())
        (effects/'child.atlas').write_text('child.sct\nsize: 1,1\n',encoding='utf8')
        (effects/'child.sct').write_bytes(b'texture closure fixture')
    def collect(self):
        self.file.write_text(json.dumps({'primitive':self.parts}),encoding='utf8')
        closure = importer.Closure(self.root)
        closure.include('effect/formation.cfx','fixture')
        return closure
    def test_real_hazel_closure(self):
        cx = importer.Closure(self.source)
        cx.include('effect/magicbook_fire_c_skill03_fighting.cfx','c4041')
        for rig in ('one','two','front'):
            self.assertEqual(cx.dependencies[f'effect/magicbook_fire_c_fighting_{rig}.scsp'],[])
    def test_generic_renamed_anchor_and_reuse_boundary(self):
        cx = self.collect()
        self.assertEqual(cx.dependencies['effect/custom.scsp'],[])
        with self.assertRaises((ValueError,FileNotFoundError)):
            cx.include('effect/custom.scsp','other')
    def test_renderable_rig_cannot_drop_its_atlas(self):
        self.rig.write_bytes((self.source/'model/magicbook_fire_c.scsp').read_bytes())
        self.assertGreater(importer.decode_scsp(self.rig.read_bytes())[1]['renderAttachments'],0)
        with self.assertRaisesRegex(ValueError,'render|skin'):self.collect()
    def test_unknown_format_is_rejected(self):
        self.rig.write_bytes(b'not an SCSP')
        with self.assertRaises((ValueError,RuntimeError)):self.collect()
    def test_missing_bone_is_rejected(self):
        self.parts[1]['attach']='custom/absent'
        with self.assertRaisesRegex(ValueError,'bone'):self.collect()
    def test_orphan_parent_is_rejected(self):
        del self.parts[1]['attach']
        with self.assertRaisesRegex(ValueError,'attach'):self.collect()
    def test_missing_parent_is_rejected(self):
        self.parts[1]['attach']='absent/one_1'
        with self.assertRaisesRegex(ValueError,'parent'):self.collect()
    def test_missing_parent_clock_is_rejected(self):
        self.parts[0]['ani']='intro,unknown'
        with self.assertRaisesRegex(ValueError,'clock|animation'):self.collect()
    def test_missing_atlas_file_is_distinct_from_authored_empty_atlas(self):
        self.atlas.unlink()
        with self.assertRaises(FileNotFoundError):self.collect()
    def test_hazel_dingo_registration_and_banks(self):
        self.assertEqual(importer.select_characters(['c4041','c2021']),
                         {'c4041':('magicbook_fire_c','吉祥物海兹'),'c2021':('dinggo_m','烈火汀果')})
        for cid,bank in [('c4041',2),('c2021',3)]:
            self.assertEqual(importer.japanese_bank(cid),f'sound/ja/voc{bank}.audio_ja.bank')
            self.assertEqual(set(importer.primary_graphs(cid)),{1,2,3})

if __name__=='__main__':unittest.main()

