"""Bounded original Damed source, atlas-alias and authored layer contracts."""
from pathlib import Path
import importlib.util,json,sys,unittest,uuid
ROOT=Path(__file__).resolve().parents[2]
sys.path.insert(0,str(ROOT/'Tools'))
from SourceOrigins import SourceOrigins

class DungeonStageTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.source=SourceOrigins(ROOT).resolve('SevenEpicRaw')
    def api(self):
        path=ROOT/'Tools/BattleScene/ImportDungeonStage.py'
        self.assertTrue(path.is_file(),'The original layered scene needs a formal selective importer.')
        spec=importlib.util.spec_from_file_location('dungeon_stage',path);module=importlib.util.module_from_spec(spec);spec.loader.exec_module(module);return module
    # self 为 DungeonStageTests 测试实例，返回 dict。神器强化石使用饰品的同档背景，不单独导出贴图。
    def config(self):
        stages=json.loads((ROOT/'Config/Dungeons/Catalog.json').read_text(encoding='utf-8'))['stages']
        stages=[r for r in stages if r['typeId']!='artifact_stone']
        return dict(schemaVersion=1,presentations=[dict(id='damed',address='battle/dungeon-stage/damed',asset='Damed/DamedStageArt.asset',sourcePixel=.01,projectionScale=1.942,combatBrightness=.5,sourceProjections=[],anchorMode='SetupBounds',viewportFillLayers=[1],cameraOrigin=dict(x=0,y=430),cameraOffset=dict(x=0,y=0),referenceFrame=dict(x=0,y=0,width=1,height=1),designSize=dict(x=1280,y=720),runDistance=160,scrollScale=1)],stages=[dict(stageId=r['id'],presentationId='damed' if r['typeId']=='equipment' else r['typeId']) for r in stages])
    def test_exact_original_stage_identity_and_all_twenty_five_layers(self):
        source=self.api().read_stage(self.source)
        self.assertEqual('damed',source['id']);self.assertEqual(list(range(1,26)),[int(x['layer']) for x in source['layers']])
        self.assertEqual('EBEEF1',source['ambient']);self.assertEqual('land',source['layers'][17]['type'])
        self.assertEqual(('damed0.png','y','y'),tuple(source['layers'][17][k] for k in ['spr','main_land','main_ground']))
        self.assertTrue(all(row['image']=='damed' for row in source['levelRows']))
    def test_alias_is_exported_as_resolved_atlas_and_real_page(self):
        api=self.api();body,resolved=api.atlas_payload(self.source,'effect/undead_candle_eff.atlas')
        self.assertEqual('effect/undead_candle.atlas',resolved)
        self.assertEqual((self.source/resolved).read_bytes(),body)
        self.assertIn(b'size:',body);self.assertIn(b'rotate:',body)
    def test_actual_spines_keep_shared_atlas_override_pages_and_source_identity(self):
        api=self.api();payload,source=api.build(self.source,self.config())
        models=[x for x in source['assets'] if x['kind']=='spine'];self.assertEqual(17,len(models))
        bgs=[x for x in models if x['source'].startswith('bg/')];self.assertEqual(11,len(bgs))
        for row in bgs:
            self.assertEqual('2.1.27',row['spineVersion']);self.assertEqual('DamedAtlas.txt',row['atlasFile'])
            self.assertEqual(['damed.sct'],row['pageNames']);self.assertEqual(['DamedPage.png'],row['pageFiles'])
            self.assertIn('idle',row['animations']);self.assertEqual([],row['missingAtlasRegions'])
        self.assertEqual(3,sum(x['kind']=='cfx' for x in source['assets']))
        self.assertEqual(1,sum(x['kind']=='provenance' for x in source['sources']))
        self.assertEqual(35,len(source['sources']));self.assertNotIn('Damed.sca',payload)
        for name in payload:self.assertRegex(Path(name).stem,r'^[A-Z][A-Za-z0-9]{0,19}$')
        self.assertTrue(all(x['sourceId'].startswith('SevenEpicRaw/') for x in source['sources']))
    # self 为 DungeonStageTests 测试实例，返回 None。验证 56 条显式绑定和 8 条已知别名，拒绝缺档、重复与越界。
    def test_all_current_stages_map_explicitly_and_unsafe_paths_are_rejected(self):
        api=self.api();config=self.config();api.validate_config(config)
        catalog=json.loads((ROOT/'Config/Dungeons/Catalog.json').read_text(encoding='utf-8'))
        aliases=[s['id'] for s in catalog['stages'] if s['typeId']=='artifact_stone']
        self.assertEqual(8,len(aliases))
        self.assertEqual({r['stageId'] for r in config['stages'] if r['presentationId']=='accessory'},
                         {v.replace('artifact_stone_', 'accessory_', 1) for v in aliases})
        bad=self.config();bad['stages'].append(dict(stageId=aliases[0], presentationId='accessory'))
        with self.assertRaises(ValueError):api.validate_config(bad)
        bad=self.config();next(r for r in bad['stages'] if r['stageId']=='accessory_60')['presentationId']='gold'
        with self.assertRaises(ValueError):api.validate_config(bad)
        self.assertEqual(56,len(config['stages']));self.assertEqual(7,len({x['presentationId'] for x in config['stages']}))
        self.assertEqual(8,sum(x['presentationId']=='damed' for x in config['stages']))
        for asset in ['../Bad.asset','Damed/中文.asset','C:/Private/Stage.asset']:
            bad=self.config();bad['presentations'][0]['asset']=asset
            with self.subTest(asset=asset),self.assertRaises(ValueError):api.validate_config(bad)
        bad=self.config();bad['stages'][0]['presentationId']='missing'
        with self.assertRaises(ValueError):api.validate_config(bad)
        bad=self.config();del bad['presentations'][0]['cameraOrigin']
        with self.assertRaises(ValueError):api.validate_config(bad)
        bad=self.config();bad['presentations'][0]['cameraOrigin']['y']=float('nan')
        with self.assertRaises(ValueError):api.validate_config(bad)
        bad=self.config();bad['presentations'][0]['anchorMode']='IgnoreSourceAnchor'
        with self.assertRaises(ValueError):api.validate_config(bad)
        for value in [[18],[True],[]]:
            bad=self.config();bad['presentations'][0]['viewportFillLayers']=value
            with self.subTest(value=value),self.assertRaises(ValueError):api.validate_config(bad)
    def test_existing_metadata_bytes_and_guid_are_preserved(self):
        api=self.api();folder=ROOT/'.artifacts/DungeonRedo/StageTests'/uuid.uuid4().hex
        self.assertTrue(folder.resolve().is_relative_to((ROOT/'.artifacts').resolve()));folder.mkdir(parents=True)
        asset=folder/'DamedPage.png';meta=asset.with_name(asset.name+'.meta');original=b'fileFormatVersion: 2\nguid: 0123456789abcdef0123456789abcdef\nTextureImporter:\n  externalObjects: {}\n'
        meta.write_bytes(original);self.assertEqual(original,api.metadata(asset,'DamedPage.png'))
    def test_projection_and_per_source_origins_reject_unbounded_or_ambiguous_overrides(self):
        api=self.api();config=self.config();row=config['presentations'][0]
        row['projectionScale']=1.942
        row['sourceProjections']=[dict(sources=['bg/fog.scsp'],anchorMode='SourceOrigin',cameraOriginY=0)]
        api.validate_config(config)
        for value in [float('nan'),0,20,True]:
            bad=json.loads(json.dumps(config));bad['presentations'][0]['projectionScale']=value
            with self.subTest(scale=value),self.assertRaises(ValueError):api.validate_config(bad)
        for profile in [dict(sources=['bg/unknown.scsp'],anchorMode='SourceOrigin',cameraOriginY=0),
                        dict(sources=['bg/fog.scsp'],anchorMode='SourceOrigin',cameraOriginY=float('inf')),
                        dict(sources=['bg/fog.scsp'],anchorMode='DiscardSource',cameraOriginY=0)]:
            bad=json.loads(json.dumps(config));bad['presentations'][0]['sourceProjections']=[profile]
            with self.subTest(profile=profile),self.assertRaises(ValueError):api.validate_config(bad)
        bad=json.loads(json.dumps(config));bad['presentations'][0]['sourceProjections']*=2
        with self.assertRaises(ValueError):api.validate_config(bad)
    def test_combat_brightness_is_required_finite_srgb_calibration_in_zero_to_one(self):
        api=self.api();valid=self.config();valid['presentations'][0]['combatBrightness']=.5
        api.validate_config(valid)
        for value in [-.01,1.01,float('nan'),float('inf'),True,'0.5',None]:
            bad=json.loads(json.dumps(valid));bad['presentations'][0]['combatBrightness']=value
            with self.subTest(value=value),self.assertRaises(ValueError):api.validate_config(bad)
        bad=json.loads(json.dumps(valid));del bad['presentations'][0]['combatBrightness']
        with self.assertRaises(ValueError):api.validate_config(bad)
        for value in [0,1]:
            boundary=json.loads(json.dumps(valid));boundary['presentations'][0]['combatBrightness']=value
            api.validate_config(boundary)

if __name__=='__main__':unittest.main()
