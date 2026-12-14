"""A source-bound skin correction must never affect another skeleton or changed source."""
import json,os,sys,unittest
from pathlib import Path
PROJECT=Path(os.environ.get('ASTRAL_HERO_IMPORT_PROJECT',Path(__file__).resolve().parents[2]))
sys.path.insert(0,str(PROJECT/'Tools/CharacterAssets'))
import ImportCharacters as importer
SOURCE=os.environ.get('ASTRAL_CHARACTER_SOURCE')
@unittest.skipUnless(SOURCE and Path(SOURCE).is_dir(),'Requires fixed source')
class SourceBattleSkinTests(unittest.TestCase):
    def prepare(self,name):
        path=Path(SOURCE)/name
        body,_=importer.decode_scsp(path.read_bytes())
        return list(body['skins']),importer.hash_file(path)
    def test_reviewed_form_requires_exact_raw_identity(self):
        skin,sha=self.prepare('model/axe_dark_c.scsp')
        self.assertEqual(importer.resolve_battle_skin('c4025','model/axe_dark_c.scsp','dark',sha,skin),'default')
        for cid,model,asked,digest,available in [
                ('c4025','model/axe_dark_c.scsp','dark','0'*64,skin),
                ('c9999','model/axe_dark_c.scsp','dark',sha,skin),
                ('c4025','model/axe_dark.scsp','dark',sha,skin),
                ('c4025','model/axe_dark_c.scsp','unknown',sha,skin),
                ('c4025','model/axe_dark_c.scsp','dark',sha,['default','fire'])]:
            with self.subTest(cid=cid,model=model,asked=asked,digest=digest):
                with self.assertRaises(ValueError):importer.resolve_battle_skin(cid,model,asked,digest,available)
    def test_missionary_form_has_its_own_single_skin(self):
        model='model/banshee_fire_c.scsp'
        skins,digest=self.prepare(model)
        self.assertEqual(skins,['default'])
        self.assertEqual(importer.resolve_battle_skin('c4071',model,'fire',digest,skins),'default')
        for args in [('c4071',model,'fire','0'*64,skins),('c4071',model,'other',digest,skins),
                     ('c4071','model/banshee_fire.scsp','fire',digest,skins),('c3071',model,'fire',digest,skins)]:
            with self.subTest(args=args):
                with self.assertRaises(ValueError):importer.resolve_battle_skin(*args)

    def test_original_normal_dark_is_preserved(self):
        skin,sha=self.prepare('model/axe_dark.scsp')
        self.assertEqual(importer.resolve_battle_skin('c3025','model/axe_dark.scsp','dark',sha,skin),'dark')
if __name__=='__main__':unittest.main()

