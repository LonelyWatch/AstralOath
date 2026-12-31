"""Original whole-image backdrop identity, bounded import and presentation bindings."""
from pathlib import Path
import copy,hashlib,importlib.util,json,sys,unittest,uuid
ROOT=Path(__file__).resolve().parents[2]
sys.path.insert(0,str(ROOT/'Tools'))
from SourceOrigins import SourceOrigins


class DungeonBgTests(unittest.TestCase):
    def api(self):
        path=ROOT/'Tools/BattleScene/ImportDungeonBg.py'
        self.assertTrue(path.is_file(),'Seven fixed original backgrounds need their bounded formal importer.')
        spec=importlib.util.spec_from_file_location('dungeon_bg',path)
        module=importlib.util.module_from_spec(spec);spec.loader.exec_module(module);return module

    def configuration(self):
        return json.loads((ROOT/'Config/Dungeons/Backdrops.json').read_text(encoding='utf-8'))

    def test_seven_whole_original_backgrounds_keep_exact_source_png_bytes(self):
        api=self.api();config=self.configuration();source=SourceOrigins(ROOT).resolve('SevenEpicRaw')
        payload,manifest=api.build(source,config)
        self.assertEqual(7,len(manifest['entries']));self.assertEqual(7,len({r['sourceSha256'] for r in manifest['entries']}))
        for row in manifest['entries']:
            original=source/config['sourcePrefix']/next(x['source'] for x in config['entries'] if x['id']==row['id'])
            self.assertEqual(original.read_bytes(),payload[row['file']],'Whole backgrounds are copied losslessly, never cropped or composited.')
            self.assertEqual(hashlib.sha256(original.read_bytes()).hexdigest(),row['outputSha256'])
            self.assertGreater(row['width'],row['height'])
            self.assertEqual('SevenEpicRaw',manifest['sourceDirectory'])
            self.assertEqual('story/bg',manifest['sourcePrefix'])
            self.assertNotIn('/',row['source'])
            self.assertRegex(Path(row['file']).stem,r'^[A-Z][A-Za-z0-9]{0,19}$')
        self.assertEqual(8,len(payload))
        self.assertEqual(payload,api.build(source,config)[0])

    def test_configuration_rejects_repeated_id_sha_name_and_unsafe_or_portrait_source(self):
        api=self.api();config=self.configuration();api.validate_config(config)
        changes=[('source','../bad.png'),('source','C:/Private.png'),('source','中文.png'),('name','too_long_or_bad'),
                 ('width',400),('width',True),('height',float('inf')),('sha256','0'*63),('menu',False),('battle',True)]
        for key,value in changes:
            bad=copy.deepcopy(config);bad['entries'][0][key]=value
            with self.subTest(key=key,value=value),self.assertRaises(ValueError):api.validate_config(bad)
        for key in ['id','sha256','name']:
            bad=copy.deepcopy(config);bad['entries'][1][key]=bad['entries'][0][key]
            with self.subTest(duplicate=key),self.assertRaises(ValueError):api.validate_config(bad)
        bad=copy.deepcopy(config);bad['sourcePrefix']='../story/bg'
        with self.assertRaises(ValueError):api.validate_config(bad)

    def test_largest_original_is_not_downsampled_and_existing_metadata_is_preserved(self):
        api=self.api();folder=ROOT/'.artifacts/DungeonRedo/BackdropTests'/uuid.uuid4().hex
        folder.mkdir(parents=True);asset=folder/'FrozenLake.png'
        meta=api.metadata(asset,2370,1080)
        for value in [b'sRGBTexture: 1',b'enableMipMap: 0',b'textureType: 8',b'spriteMode: 1',b'alphaIsTransparency: 0',b'maxTextureSize: 4096',b'textureCompression: 0',b'userData: AstralOath.ImportOverride']:
            self.assertIn(value,meta)
        old=b'fileFormatVersion: 2\nguid: 0123456789abcdef0123456789abcdef\nTextureImporter:\n  externalObjects: {}\n'
        Path(str(asset)+'.meta').write_bytes(old)
        self.assertEqual(old,api.metadata(asset,2370,1080))

    # self 为 DungeonBgTests 测试实例，返回 None。核对神器强化石使用饰品遗迹的稳定地址，不重复分配背景。
    def test_presentation_validator_accepts_declared_static_ids_but_never_unknown_or_duplicate_binding(self):
        spec=importlib.util.spec_from_file_location('dungeon_stage',ROOT/'Tools/BattleScene/ImportDungeonStage.py')
        stage=importlib.util.module_from_spec(spec);spec.loader.exec_module(stage)
        value=json.loads((ROOT/'Config/Dungeons/Presentation.json').read_text(encoding='utf-8'))
        catalog=json.loads((ROOT/'Config/Dungeons/Catalog.json').read_text(encoding='utf-8'))
        types={r['id']:r['typeId'] for r in catalog['stages']}
        self.assertEqual({r['stageId'] for r in value['stages']}, {k for k,v in types.items() if v!='artifact_stone'})
        self.assertEqual('AncientRuins', next(row['name'] for row in self.configuration()['entries'] if row['id']=='accessory'))
        bad=self.configuration();bad['entries'].append(dict(bad['entries'][0],id='artifact_stone'))
        with self.assertRaises(ValueError):self.api().validate_config(bad)
        stage.validate_config(value)
        self.assertEqual(8,sum(row['presentationId']=='damed' for row in value['stages']))
        for mutation in ['unknown','duplicate','missing']:
            bad=copy.deepcopy(value)
            if mutation=='unknown':bad['stages'][0]['presentationId']='unknown'
            elif mutation=='duplicate':bad['stages'][1]=dict(bad['stages'][0])
            else:bad['stages'].pop()
            with self.subTest(mutation=mutation),self.assertRaises(ValueError):stage.validate_config(bad)

    def test_battle_framing_is_explicit_bounded_and_rejects_non_numeric_or_crop_gap_values(self):
        api=self.api();config=self.configuration()
        for row in config['entries']:row.update(battleScale=1.4 if row['id']=='accessory_stone' else 1,battleAnchorY=0 if row['id']=='accessory_stone' else .5)
        api.validate_config(config)
        for key,values in [('battleScale',[0,.99,2.01,float('nan'),float('inf'),True,'1.4',None]),('battleAnchorY',[-.01,1.01,float('nan'),float('inf'),True,'0',None])]:
            for value in values:
                bad=copy.deepcopy(config);bad['entries'][0][key]=value
                with self.subTest(key=key,value=value),self.assertRaises(ValueError):api.validate_config(bad)
            bad=copy.deepcopy(config);del bad['entries'][0][key]
            with self.subTest(missing=key),self.assertRaises(ValueError):api.validate_config(bad)


if __name__=='__main__':unittest.main()
