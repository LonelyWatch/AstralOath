"""Original-monster rule compilation rejects unsupported source semantics."""
import importlib.util
import copy
import json
import sys
from pathlib import Path
import unittest

HERE=Path(__file__).resolve().parent

class MonsterRuleTests(unittest.TestCase):
    # 参数 self 是测试上下文。返回 None，验证所有副本召唤物共用提升 20% 后的八项属性，等级和零值不变。
    def test_dungeon_summons_use_one_twenty_percent_increase(self):
        root=HERE.parents[1]
        base=[(1,18,180,30,70),(15,100,1300,140,90),(25,250,3500,300,108),
              (35,450,6000,450,120),(45,650,9000,600,132),(55,850,12000,750,144),(60,1100,15000,900,154)]
        fields=['attack','maxHealth','defense','speed','critChanceBp','critDamageBp','effectivenessBp','effectResistanceBp']
        expected=[dict(level=level,**{k:(v*12+5)//10 for k,v in zip(fields,[*stats,0,15000,0,0],strict=True)})
                  for level,*stats in base]
        data=json.loads((root/'Config/Monsters/Catalog.json').read_text(encoding='utf-8'))
        self.assertEqual([dict(id='normal',levelPolicy='clamp',anchors=expected)],data['statProfiles'])
        self.assertEqual({'normal'},{s['statProfileId'] for s in data['summons']})
        self.assertEqual({'skeleton_d_c','skeleton_d_c_mon','skeleton_i_c','skeleton_w_c','skeleton_f_e'},
                         {s['definitionId'] for s in data['summons']})

    # 参数 self 是测试上下文。返回 None，确认无效首领数值、召唤引用和技能身份在生成阶段被拒绝。
    def test_project_spirit_rejects_invalid_sources_and_out_of_range_rules(self):
        sys.path.insert(0,str(HERE))
        try:
            import SpiritBosses as bosses
        finally:
            sys.path.remove(str(HERE))
        proof=bosses.read(bosses.CONFIG/'SourceRules.json')
        spec=bosses.read(bosses.SPEC)
        art={m['id']:m for m in bosses.read(bosses.ART/'MonsterArt.json')['monsters']}
        for index,setting in [(0,{'summon':'spirit_d_b_mon1'}),(0,{'skills':['unknown']}),
                              (1,{'readinessHits':-1}),(1,{'readinessDropBp':10001}),
                              (2,{'attackRateBp':[0.7,10000]}),(3,{'penetrationBp':[5000,15000]})]:
            with self.subTest(setting=setting),self.assertRaises(ValueError):
                invalid=copy.deepcopy(spec)
                invalid['bosses'][index].update(setting)
                bosses.catalog(proof,invalid,art)

    def api(self):
        p=HERE/'CompileMonsters.py'
        self.assertTrue(p.is_file(),'A checked source compiler is required; imported models are not playable rules.')
        s=importlib.util.spec_from_file_location('monster_rules',p);m=importlib.util.module_from_spec(s);s.loader.exec_module(m);return m

    def base(self):
        return {'id':'original.skill','name':'source.name','sk_description':'source.description','target':'12','skillact':'act',
                'deal_damage':'y','att_rate':'0.8','pow':'1','turn_cool':'3'}

    def test_candle_source208_is_hit_chance_down_not_poison(self):
        a=self.api();r=self.base();r.update(sk_add_eff1='CS_ADD',sk_eff_value1='208',sk_eff_turn1='2',sk_add_rate1='0.25',sk_add_con1='ATTACK_HIT',sk_add_target1='12')
        skill,effects=a.compile_skill(r,'undeadcd_d_n_mon1',1,{'act':{'action':'m_undead_candle_skill_01'}},{})
        effect=next(e for e in effects if e['operation']=='apply_status')
        self.assertEqual(('HitChanceDown',5000,2500),tuple(effect[k] for k in ['status','value','chanceBp']))

    def test_source_boss_second_skill_preserves_two_summons_and_speed_removal(self):
        a=self.api();r=self.base();r.update(target='13')
        for i in [1,2]:r.update({f'sk_add_eff{i}':'SUMMON',f'sk_eff_value{i}':'skeleton_d_c_mon',f'sk_add_target{i}':'32',f'sk_add_rate{i}':'1',f'sk_add_con{i}':'ALWAYS'})
        r.update(sk_add_eff3='CS_REMOVE',sk_eff_value3='3075',sk_add_target3='1',sk_add_rate3='1',sk_add_con3='ALWAYS')
        skill,effects=a.compile_skill(r,'spirit_d_b_mon1',2,{'act':{'action':'m_spirit_dark_skill_2'}},{})
        self.assertEqual('all_enemies',skill['target'])
        self.assertEqual(['skeleton_d_c_mon']*2,[e['status'] for e in effects if e['operation']=='monster_summon'])
        self.assertEqual('SpeedMomentum',next(e for e in effects if e['operation']=='remove_status')['status'])

    def test_unsupported_before_effect_is_rejected_instead_of_silently_omitted(self):
        a=self.api();r=self.base();r.update(sk_before_eff='BF_UNKNOWN',sk_before_eff_value='2')
        with self.assertRaisesRegex(ValueError,'before'):a.compile_skill(r,'source.monster',1,{}, {})

    def test_unknown_passive_is_rejected_instead_of_exposed_with_no_rules(self):
        a=self.api();r=self.base();r.update(sk_passive='unimplemented.passive')
        with self.assertRaisesRegex(ValueError,'passive'):a.compile_skill(r,'source.monster',3,{}, {})

    def test_unsupported_active_condition_is_rejected(self):
        a=self.api();r=self.base();r.update(sk_add_eff1='CS_ADD',sk_eff_value1='208',sk_eff_turn1='2',sk_add_rate1='1',sk_add_con1='UNKNOWN',sk_add_target1='12')
        with self.assertRaisesRegex(ValueError,'condition'):a.compile_skill(r,'source.monster',1,{'act':{'action':'s'}},{})

    def test_original_attack_growth_rate_and_stack_cap_are_derived_from_source(self):
        a=self.api();r=self.base();r.update(sk_passive='pa_m9055_3',target='1')
        cs={'pa_m9055_3':{'cs_timing_target':'2','cs_timing':'2','cs_eff1':'CS_ADD','cs_eff_value1':'3031'},
            '3031':{'cs_eff1':'CSP_ATT_UP','cs_eff_value1':'0.2','cs_stackinc1':'0.2','cs_addmax':'10'}}
        _,effects=a.compile_skill(r,'spirit_d_b_mon1',3,{},cs)
        self.assertEqual((2000,10,'turn_start'),tuple(effects[0][k] for k in ['value','turns','phase']))

    def test_innate_immunity_resolves_the_source_skill_and_group_chain(self):
        a=self.api()
        result=a.immune_statuses('ps_boss_res_1406',{'ps_boss_res_1406':{'sk_passive':'pa_boss_res_1406'}},
            {'pa_boss_res_1406':{'cs_eff1':'CSP_DEBUFF_BLOCK','cs_eff_value1':'group'}},
            {'group':{'cs':'205,243,1406'}})
        self.assertEqual(['205','243','1406'],result)

    def test_status_duration_matches_the_runtime_limit_at_sixty(self):
        a=self.api()
        for ignore_resistance in ['', 'y']:
            for turns in [60,61]:
                with self.subTest(turns=turns,ignore_resistance=ignore_resistance):
                    r=self.base();r.update(sk_add_eff1='CS_ADD',sk_eff_value1='203',sk_eff_turn1=str(turns),sk_add_rate1='1',sk_add_con1='ATTACK_HIT',sk_add_target1='12',sk_add_resist_ignore1=ignore_resistance)
                    if turns==60:
                        _,effects=a.compile_skill(r,'source.monster',1,{'act':{'action':'s'}},{})
                        self.assertEqual(60,effects[-1]['turns'])
                    else:
                        with self.assertRaisesRegex(ValueError,'duration'):
                            a.compile_skill(r,'source.monster',1,{'act':{'action':'s'}},{})

if __name__=='__main__':unittest.main()
