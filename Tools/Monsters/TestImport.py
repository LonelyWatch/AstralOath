"""Independent monster import identity and reuse contracts."""
import importlib.util
import json
from pathlib import Path
import tempfile
import unittest

HERE=Path(__file__).resolve().parent

class MonsterImportTests(unittest.TestCase):
    def api(self):
        path=HERE/'ImportMonsters.py'
        self.assertTrue(path.is_file(),'Original monsters need an independent selective importer, not hero IDs or renamed Slimes.')
        spec=importlib.util.spec_from_file_location('monster_import',path)
        api=importlib.util.module_from_spec(spec);spec.loader.exec_module(api);return api

    def test_real_source_identity_and_typed_output_are_distinct(self):
        a=self.api();self.assertNotEqual(a.output_name('model/spirit_dark.scsp'),a.output_name('model/spirit_dark.sct'))
        self.assertEqual(a.output_name('model/spirit_dark.scsp'),'SpiritDarkSpine.json')
        self.assertEqual(a.output_name('stagept/m_spirit_dark_skill_1.stg'),'SpiritDarkSkill1.json')

    def test_output_names_are_ascii_readable_and_bounded(self):
        a=self.api()
        for src in ['effect/spirit_dark_eff_sk1_self.scsp','effect/eff_magic_dark_01_pati3.particle','stagept/m_undead_candle_skill_03.stg']:
            name=Path(a.output_name(src));self.assertTrue(name.stem.isascii());self.assertLessEqual(len(name.stem),20)
            self.assertNotIn('_',name.stem);self.assertNotIn('-',name.stem)

    def test_existing_dependency_is_reused_at_its_existing_address_and_path(self):
        a=self.api();old={'effect/hit.cfx':{'path':'Assets/Existing/Hit.json','address':'characterlab/source/effect/hit.cfx'}}
        plan=a.plan_sources(['effect/hit.cfx','model/spirit_dark.scsp'],old)
        reused=next(p for p in plan if p['source']=='effect/hit.cfx')
        self.assertTrue(reused['reused']);self.assertEqual(reused['path'],old['effect/hit.cfx']['path']);self.assertEqual(reused['address'],old['effect/hit.cfx']['address'])

    def test_duplicate_source_only_has_one_output_and_guid(self):
        a=self.api();plan=a.plan_sources(['model/spirit_dark.scsp','model/spirit_dark.scsp'],{})
        self.assertEqual(len(plan),1);self.assertEqual(a.guid(plan[0]['source']),a.guid(plan[0]['source']))

    def test_model_and_effect_atlases_keep_their_source_namespace(self):
        a=self.api()
        try:plan=a.plan_sources(['model/undead_candle.atlas','effect/undead_candle.atlas'],{})
        except ValueError as error:self.fail('Distinct real source namespaces must remain loadable: '+str(error))
        self.assertEqual(len({p['path'] for p in plan}),2)

    def test_source_traversal_or_absolute_path_is_rejected(self):
        a=self.api()
        for source in ['../outside.scsp','C:/outside.scsp','model/../outside.scsp','/outside.scsp','model\\outside.scsp']:
            with self.assertRaises(ValueError,msg=source):a.plan_sources([source],{})

    def test_unknown_source_extension_is_rejected(self):
        a=self.api()
        with self.assertRaises(ValueError):a.plan_sources(['model/actor.exe'],{})

    def test_existing_meta_is_not_recreated(self):
        a=self.api()
        with tempfile.TemporaryDirectory(dir=HERE.parents[1]/'.artifacts/DungeonRedo') as d:
            p=Path(d)/'Body.json.meta';p.write_bytes(b'fileFormatVersion: 2\nguid: preserved\n')
            a.write_meta(p,'model/spirit_dark.scsp');self.assertEqual(p.read_bytes(),b'fileFormatVersion: 2\nguid: preserved\n')

    def test_new_texture_meta_uses_native_empty_field_separator_and_no_compression(self):
        a=self.api()
        with tempfile.TemporaryDirectory(dir=HERE.parents[1]/'.artifacts/DungeonRedo') as d:
            p=Path(d)/'Page.png.meta';a.write_meta(p,'model/spirit_dark.sct',texture=True)
            text=p.read_text();self.assertIn('textureCompression: 0',text);self.assertIn('  userData: \n',text);self.assertIn('  assetBundleName: \n',text)

    def test_folder_meta_is_a_folder_asset_without_replacing_its_guid(self):
        a=self.api()
        with tempfile.TemporaryDirectory(dir=HERE.parents[1]/'.artifacts/DungeonRedo') as d:
            (Path(d)/'Monsters').mkdir();p=Path(d)/'Monsters.meta';a.write_meta(p,'Monsters')
            self.assertIn('folderAsset: yes',p.read_text())

    def test_original_boss_passive_keeps_its_third_visible_icon(self):
        path=HERE.parents[1]/'Assets/Game/Modules/CharacterPresentation/Res/Monsters/MonsterArt.json'
        if not path.is_file():self.skipTest('Run the explicit source import before validating its generated result.')
        boss=next(row for row in json.loads(path.read_text(encoding='utf-8'))['monsters'] if row['id']=='spirit_d_b_mon1')
        self.assertEqual([s['id'] for s in boss['skills']],['sk_m9055_1_1','sk_m9055_2_1','sk_m9055_3'])

    def test_turn_portraits_are_the_original_su_images_for_every_playable_face(self):
        import hashlib
        root=HERE.parents[1]
        data=json.loads((root/'Assets/Game/Modules/CharacterPresentation/Res/Monsters/MonsterArt.json').read_text(encoding='utf-8'))
        assets={row['address']:row for row in data['assets']}
        portraits=set()
        for record in data['monsters']:
            if not record['playable']:continue
            expected='face/'+record['sourceCharacter']['face_id']+'_su.png'
            self.assertEqual(expected,record.get('turnPortrait'),record['id'])
            row=assets[record['turnPortraitAddress']]
            self.assertEqual(expected,row['source'])
            self.assertNotEqual(record['faceAddress'],row['address'])
            self.assertEqual(row['sourceSha256'],hashlib.sha256((root/row['path']).read_bytes()).hexdigest())
            portraits.add(row['path'])
        self.assertEqual(12,len(portraits),'The sixteen playable definitions share twelve source faces.')

    # 参数 self 是测试上下文。返回 None，逐项检验精灵首领的战斗程序、素材地址和中文文案。
    def test_all_spirit_bosses_have_matching_actions_and_display_data(self):
        root=HERE.parents[1]
        art=root/'Assets/Game/Modules/CharacterPresentation/Res/Monsters'
        data=json.loads((art/'MonsterArt.json').read_text(encoding='utf-8'))
        rules=json.loads((root/'Config/Monsters/Catalog.json').read_text(encoding='utf-8'))
        self.assertEqual(rules,json.loads((art/'MonsterRules.json').read_text(encoding='utf-8')))
        texts={e['key']:e['zhCn'] for e in json.loads((art/'MonsterText.json').read_text(encoding='utf-8'))['messages']}
        programs={s['id']:s for s in rules['skills']}
        models={m['id']:m for m in data['monsters'] if m['playable']}
        spirits={d['id']:d for d in rules['definitions'] if d['id'].startswith('spirit_')}
        self.assertEqual({'fire','ice','wind','light','dark'},{d['element'] for d in spirits.values()})
        for key,d in spirits.items():
            m=models[key]
            self.assertEqual(d['presentationId'],m['sourceCharacter']['model_id'])
            self.assertTrue(m['idleEffects'])
            self.assertTrue(texts[d['nameKey']])
            self.assertEqual([False,False,True],[s['passive'] for s in m['skills']])
            self.assertEqual(d['skillIds'],[s['id'] for s in m['skills']])
            self.assertEqual(d['immuneStatusIds'],[s['id'] for s in m['immunities']])
            for s in m['skills']:
                p=programs[s['id']]
                self.assertEqual((key,s['slot'],s['presentationId']),(p['heroId'],p['slot'],p['presentationId']))
                self.assertTrue(texts[s['nameKey']] and texts[s['descriptionKey']])
                self.assertTrue(any(e['skillId']==s['id'] for e in rules['effects']))

    def test_original_boss_keeps_its_opt_material_and_four_idle_effect_sources(self):
        root=HERE.parents[1];path=root/'Assets/Game/Modules/CharacterPresentation/Res/Monsters/MonsterArt.json'
        self.assertTrue(path.is_file(),'Use the actual selectively imported index, not a fake body fixture.')
        data=json.loads(path.read_text(encoding='utf-8'));boss=next(m for m in data['monsters'] if m['id']=='spirit_d_b_mon1')
        self.assertIn('bodyMaterial',boss,'The white weapon region needs its original dreamer_base shader and two source textures.')
        profile=boss['bodyMaterial'];self.assertEqual('dreamer_base',profile['shader'])
        self.assertEqual('model/spirit_dark.opt',profile['source']);self.assertEqual('model/spirit_dark_am.sct',profile['mask'])
        self.assertEqual('model/spirit_dark_bg.png',profile['texture']);self.assertEqual(['idle'],boss['idleAnimations'])
        effects=boss['idleEffects'];self.assertEqual(4,len(effects))
        self.assertEqual(['eff_pos1','eff_pos2','horse_neck','horse_head'],[e['bone'] for e in effects])
        self.assertEqual([.8,1,.6,.4],[e['scale'] for e in effects]);self.assertEqual([0,0,30,30],[e['sortingOrder'] for e in effects])
        assets={a['source']:a for a in data['assets'] if not a.get('derivedJson')}
        for source in [profile['source'],profile['mask'],profile['texture'],profile['shaderSource'],*[e['source'] for e in effects]]:
            self.assertIn(source,assets);self.assertEqual(64,len(assets[source]['sourceSha256']))
        self.assertIn('/Textures/',assets[profile['texture']]['path'],'A whole starfield must not enter the UI small-icon atlas.')

    def test_imported_skeleton_address_points_to_the_runtime_descriptor_not_raw_spine_json(self):
        root=HERE.parents[1]
        path=root/'Assets/Game/Modules/CharacterPresentation/Res/Monsters/MonsterArt.json'
        if not path.is_file():self.skipTest('Run explicit import first.')
        data=json.loads(path.read_text(encoding='utf-8'))
        boss=next(r for r in data['monsters'] if r['id']=='spirit_d_b_mon1')
        asset=next(a for a in data['assets'] if a['address']==boss['modelAddress'])
        descriptor=json.loads((root/asset['path']).read_text(encoding='utf-8'))
        self.assertTrue('jsonAddress' in descriptor,'BattleRosterPolicy.Skeleton reads a descriptor; raw Spine JSON cannot be substituted.')
        self.assertEqual(1,len(descriptor['pages']))

    def test_related_skill_statuses_have_original_status_records_icons_and_text_keys(self):
        root=HERE.parents[1];path=root/'Assets/Game/Modules/CharacterPresentation/Res/Monsters/MonsterArt.json'
        if not path.is_file():self.skipTest('Run explicit import first.')
        data=json.loads(path.read_text(encoding='utf-8'))
        required={s for m in data['monsters'] if m.get('playable') for k in m['skills'] for s in k['relatedStatusIds']}
        registry={r['id']:r for r in data.get('statuses',[])}
        self.assertEqual(required,set(registry),'Related status IDs must not be guessed into names or icons by the detail binder.')
        addresses={a['address'] for a in data['assets']}
        messages={m['key'] for m in json.loads((root/'Assets/Game/Modules/CharacterPresentation/Res/Monsters/MonsterText.json').read_text(encoding='utf-8'))['messages']}
        for row in registry.values():
            self.assertTrue(row['debuff']);self.assertIn(row['iconAddress'],addresses)
            self.assertIn(row['nameKey'],messages);self.assertIn(row['descriptionKey'],messages)

    def test_imported_atlas_aliases_contain_the_resolved_real_page_regions(self):
        root=HERE.parents[1];path=root/'Assets/Game/Modules/CharacterPresentation/Res/Monsters/MonsterArt.json'
        if not path.is_file():self.skipTest('Run explicit import first.')
        assets={r['source']:r for r in json.loads(path.read_text(encoding='utf-8'))['assets']}
        for alias,target in [('effect/undead_candle_eff.atlas','effect/undead_candle.atlas'),
                             ('effect/eff_magic_dark_01_bot.atlas','effect/eff_magic_dark_01.atlas')]:
            with self.subTest(source=alias):
                output=(root/assets[alias]['path']).read_bytes()
                expected=(root/assets[target]['path']).read_bytes()
                self.assertEqual(output,expected,'A source .atlas alias is not an Atlas page header and cannot enter the Spine runtime.')
                self.assertIn(b'format: RGBA8888',output)
                self.assertIn(b'index: -1',output)

    def test_original_idle_heal_glow_uses_its_full_precision_pma_alpha(self):
        from PIL import Image
        root=HERE.parents[1];data=json.loads((root/'Assets/Game/Modules/CharacterPresentation/Res/Monsters/MonsterArt.json').read_text())
        page=next(a for a in data['assets'] if a['source']=='effect/spirit_dark_eff_idle.sct')
        image=Image.open(root/page['path']).convert('RGBA');region=image.crop((317,2,584,296))
        difference=max(abs(channel-pixel[3]) for pixel in region.getdata() for channel in pixel[:3])
        self.assertEqual(0,difference,'The reviewed neutral heal_glow must reuse source A8 precision rather than show RGB565 contour rings.')

if __name__=='__main__':unittest.main()
