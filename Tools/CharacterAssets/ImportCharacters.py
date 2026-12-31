"""Import the explicitly approved character dependency closure.
The external source is read-only. Output paths are deterministic and existing
Unity .meta files are untouched. Missing dependencies abort before conversion.
"""
from __future__ import annotations
# AstralOath naming I/O boundary
import importlib.util as __names_import
import pathlib as __names_pathlib
import sys as __names_sys
__names_file = (__names_pathlib.Path(__file__).resolve().parent / 'NamePaths.py').resolve()
_name_paths = __names_sys.modules.get('astraloath_name_paths')
if _name_paths is None or __names_pathlib.Path(_name_paths.__file__).resolve() != __names_file:
    __names_spec = __names_import.spec_from_file_location('astraloath_name_paths', __names_file)
    _name_paths = __names_import.module_from_spec(__names_spec)
    __names_sys.modules['astraloath_name_paths'] = _name_paths
    __names_spec.loader.exec_module(_name_paths)
_name_paths.install_modules()
import argparse
import math
from collections import Counter,defaultdict
import hashlib,io,json,plistlib,re,shutil
from pathlib import Path,PurePosixPath
__names_sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
from SourceOrigins import SourceOrigins
from PIL import Image
from Convert import convert_scsp,convert_sct,decode_scsp

CHARACTERS={
    "c1001":("ras","拉斯"),
    "c1002":("cecilia","赛西莉亚"),
    "c1003":("rose","萝季"),
    "c1004":("silk","席可"),
    "c1005":("mercedes","梅赛德丝"),
    "c1006":("kise","绮世"),
    "c1007":("wildred","维德瑞"),
    "c1008":("arming","亚敏"),
    "c1009":("charlotte","夏绿蒂"),
    "c1010":("zerato","杰拉图"),
    "c1011":("karin","卡琳"),
    "c1012":("corvus","科尔布思"),
    "c1013":("kartua","卡尔图哈"),
    "c1014":("cedars","席德"),
    "c1015":("baal_sezan","巴尔＆塞尚"),
    "c1016":("yupine","优芬妮"),
    "c1017":("achates","雅卡泰丝"),
    "c1018":("aither","埃德勒"),
    "c1019":("ravi","萝菲"),
    "c1020":("schuri","修里"),
    "c1021":("dinggo","汀果"),
    "c1022":("ruell","光之瑞儿"),
    "c1023":("kylon","凯隆"),
    "c1024":("iseria","伊赛丽亚"),
    "c1027":("charles","查尔斯"),
    "c1028":("clarisa","克莱莉莎"),
    "c1029":("leo","雷欧"),
    "c1030":("yuna","尤娜"),
    "c1031":("lots","拉兹"),
    "c1032":("maya","玛雅"),
    "c1033":("collie","可丽"),
    "c1034":("strage","史瑞杰思"),
    "c1035":("fuzzies","法济斯"),
    "c1036":("crozet","克罗泽"),
    "c1037":("dominiel","多米妮尔"),
    "c1038":("sez_gaien","赛兹"),
    "c1039":("haste","海斯特"),
    "c1040":("serilla","塞丽拉"),
    "c1042":("tywin","泰温"),
    "c1043":("roman","洛曼"),
    "c1044":("mui","缪伊"),
    "c1046":("lidica","丽迪卡"),
    "c1047":("ken","肯恩"),
    "c1048":("araminta","雅拉敏塔"),
    "c1049":("chloe","克萝爱"),
    "c1050":("tenebria","泰妮布里雅"),
    "c1053":("basar","巴萨尔"),
    "c1054":("ring","铃儿"),
    "c1055":("jenua","济纽亚"),
    "c1060":("schniel","修尼尔"),
    "c1062":("angelica","安洁莉卡"),
    "c1065":("surin","苏琳"),
    "c1066":("lunabianca","露娜"),
    "c1067":("tamarinne","塔玛林尔"),
    "c1069":("ludwig","鲁特比"),
    "c1070":("krau","克劳乌"),
    "c1071":("bellona","维尔萝娜"),
    "c1072":("secrete","赛珂兰特"),
    "c1073":("kaweric","卡威利"),
    "c1074":("violetto","菲奥雷托"),
    "c1076":("diene","迪埃妮"),
    "c1079":("chermia","洁若米亚"),
    "c1080":("pavel","帕贝尔"),
    "c1081":("ceris","赛瑞丝"),
    "c1082":("luluka","璐璐卡"),
    "c1083":("zeno","杰诺"),
    "c1085":("kawazu","卡瓦朱"),
    "c1086":("kawana","卡瓦娜"),
    "c1087":("furious","尤贝乌斯"),
    "c1088":("vivian","薇薇安"),
    "c2003":("rose_m","暗影萝季"),
    "c2004":("silk_m","流浪者席可"),
    "c2005":("mercedes_m","外太空的玫勒赛德丝"),
    "c2006":("kise_m","审判者绮世"),
    "c2007":("wildred_m","执行官维德瑞"),
    "c2008":("arming_m","红焰亚敏"),
    "c2011":("karin_m","血剑卡琳"),
    "c2012":("corvus_m","黑暗的科尔布思"),
    "c2013":("kartua_m","杀手卡尔图哈"),
    "c2017":("achates_m","流星雅卡泰丝"),
    "c2018":("aither_m","求道者埃德勒"),
    "c2020":("schuri_m","注视者修里"),
    "c2022":("ruell_m","戴丝蒂娜"),
    "c2031":("lots_m","辅助型拉兹"),
    "c2032":("maya_m","战斗型玛雅"),
    "c2033":("collie_m","杀手可丽"),
    "c2035":("fuzzies_m","大将法济斯"),
    "c2037":("dominiel_m","挑战者多米妮尔"),
    "c2047":("ken_m","武斗家肯恩"),
    "c2050":("tenebria_m","幻影的泰妮布里雅"),
    'c3001':('onehanded_fire','屠杀部队员'),
    'c3002':('onehanded_ice','塔拉诺尔王宫士兵'),
    'c3003':('onehanded_wind','可露莉'),
    'c3004':('onehanded_light','雅洛薇'),
    'c3005':('onehanded_dark','费莉丝'),
    'c3011':('doublesword_fire','茱迪丝'),
    'c3012':('doublesword_ice','雅莉莎'),
    'c3013':('doublesword_wind','鲁兹德'),
    'c3014':('doublesword_light','米勒莎'),
    'c3015':('doublesword_dark','史宾'),
    'c3021':('axe_fire','黛莉亚'),
    'c3022':('axe_ice','艾诺特'),
    'c3023':('axe_wind','赫尔嘉'),
    'c3024':('axe_light','坤特'),
    'c3025':('axe_dark','伊利欧斯教斧兵'),
    'c3031':('spear_fire','亚洁理亚'),
    'c3032':('spear_ice','塔拉诺尔禁卫队员'),
    'c3033':('spear_wind','穆卡察'),
    'c3034':('spear_light','里科黎司'),
    'c3035':('spear_dark','萝里娜'),
    'c3041':('magicbook_fire','海兹'),
    'c3042':('magicbook_ice','蒙茉朗西'),
    'c3043':('magicbook_wind','亚迪赖'),
    'c3044':('magicbook_light','朵莉思'),
    'c3045':('magicbook_dark','奥缇莉尔'),
    'c3051':('staff_fire','卡萝'),
    'c3052':('staff_ice','捷娜'),
    'c3053':('staff_wind','杰克托'),
    'c3054':('staff_light','艾尔森'),
    'c3055':('staff_dark','修拉杜'),
    'c3061':('archer_fire', '尼姆拉斯'),
    'c3062':('archer_ice', '黎玛'),
    'c3063':('archer_wind', '奇丽丝'),
    'c3064':('archer_light', '赛雷斯特'),
    'c3065':('archer_dark', '汪达'),
    'c3071':('banshee_fire', '卡麦萝兹'),
    'c3072':('banshee_ice', '美丝缇彩'),
    'c3073':('banshee_wind', '波萝莱珍'),
    'c3074':('banshee_light', '格鲁美兰'),
    'c3075':('banshee_dark', '雷奎姆洛'),
}
# Keep source identifiers verbatim even where the model and STG stems differ.
SKILL_STEMS={"c2017":"c_acha_m_skill","c2018":"c_iterre_m_skill","c1002":"c_cecilia_skill_new","c1007":"c_wilderd_skill","c1008":"c_aming_skill","c1010":"c_jerato_skill","c1013":"c_cartuja_skill","c1015":"c_baal_skill","c1017":"c_acha_skill","c1018":"c_iterre_skill", "c2007":"c_wilderd_m_skill", "c2008":"c_aming_m_skill", "c2013":"c_cartuja_m_skill"}
SKILL_STEMS.update({'c3061': 'c_bow_fire_skill', 'c3062': 'c_bow_ice_skill', 'c3063': 'c_bow_wind_skill', 'c3064': 'c_bow_light_skill', 'c3065': 'c_bow_dark_skill', 'c3071': 'm_banshee_fire_skill', 'c3072': 'm_banshee_ice_skill', 'c3073': 'm_banshee_wind_skill', 'c3074': 'm_banshee_light_skill', 'c3075': 'm_banshee_dark_skill'})
SKILL_VARIANTS={("c3041",3):"c_magicbook_fire_skill_02",
                **{(cid,2):None for cid in ("c3043","c3045","c3051","c3053","c3055")},
                ("c3054",2):"c_staff_light_skill_03",("c3054",3):"c_staff_light_skill_02",
                **{(cid,2):None for cid in ("c3021","c3024","c3032","c3033","c3035")},
                ("c3021",3):"c_axe_fire_skill_02",
                ("c3025",2):"c_axe_dark_skill_03",("c3025",3):"c_axe_dark_skill_02",
                **{(cid,2):None for cid in ("c3001","c3002","c3003","c3004","c3005","c3011","c3014","c3015")},
                **{(cid,3):f"c_{CHARACTERS[cid][0]}_skill_02" for cid in ("c3004","c3005","c3011","c3014")},
                ("c3013",2):"c_doublesword_wind_skill_03",("c3013",3):"c_doublesword_wind_skill_02",
                ("c2033",2):None,("c2037",2):None,("c2050",2):None,
                ("c2047",1):"c_ken_m_skill_01_01",("c2012",1):"c_corvus_skill_m_01", ("c2012",2):None,
                ("c1055",2):"c_jenua_skill_03", ("c1055",3):"c_jenua_skill_02",
                ("c1066",1):"c_lunabianca_skill_01_1", ("c1066",2):None, ("c1083",2):None,
                ("c1047",1):"c_ken_skill_01_02",
                ("c1009",3):"c_charlotte_skill_03_05",
                **{("c1014",index):f"c_cedars_skill_{index:02}_new" for index in range(1,4)}}
SKILL_VARIANTS.update({('c3065', 2): None, ('c3074', 2): None, ('c3075', 2): None, ('c3065', 3): 'c_bow_dark_skill_02'})
SKILL_VARIANTS.update({('c4003', 2): None, ('c4035', 2): None, ('c2014', 2): None, ('c2049', 2): None})
# Retain the three primary slots first; each additional graph names its own action.
EXTRA_SKILL_GRAPHS = {
    "c3051": {"c_staff_fire_skill_02": "character.staff_fire.passive_source"},
    "c3032": {"c_spear_ice_skill_02": "character.spear_ice.passive_source"},
    "c3002": {"c_onehanded_ice_skill_02": "character.onehanded_ice.passive_source"},
    "c3015": {"c_doublesword_dark_skill_02": "character.doublesword_dark.followup"},
    "c2022": {"c_ruell_m_skill_01_2": "battle.inspect.burn_header"},
    "c1066": {"c_lunabianca_skill_01_2": "character.lunabianca.medium", "c_lunabianca_skill_01_3": "character.lunabianca.strong"},
    "c1067": {"c_tamarinne_skill_01_1": "character.tamarinne.idol1", "c_tamarinne_skill_02_2": "character.tamarinne.idol2"},
    "c1070": {"c_krau_skill_03_2": "battle.inspect.burn_header"},
    "c1047": {"c_ken_skill_01_01": "character.ken.vigor"},
    "c1022": {"c_ruell_skill_01_2": "battle.inspect.burn_header"},
    "c1024": {"c_iseria_skill_01_2": "battle.inspect.burn_header"},
    "c1035": {"c_fuzzies_skill_03_2": "character.fuzzies.counter"},
}
EXTRA_SKILL_GRAPHS.update({'c3065': {'c_bow_dark_skill_03': 'character.archer_dark.passive_source'}, 'c3075': {'m_banshee_dark_skill_02': 'character.banshee_dark.passive_source'}})
EXTRA_SKILL_GRAPHS.update({'c2014': {'c_cedars_m_skill_02': 'character.cedars_m.passive_source'}, 'c2049': {'c_chloe_m_skill_02': 'character.chloe_m.passive_source'}})
# Real MODEL_BODY state and the skills the original skill set selects in that state.
STATUS_FORMS = {"c1067": {"Idol": ("tamarinne_t", ("c_tamarinne_skill_01_1","c_tamarinne_skill_02_2"))}}
# Base S1 has an explicit skill1 listener and matching model timeline event.
GRAPH_ANIMATION_INDEX = {"stagept/c_iterre_m_skill_01.stg": 1, "stagept/c_iterre_skill_01.stg": 1,
                         "stagept/c_rose_m_skill_01.stg": 1}
# Base STG omits this cue; the base skeleton marker and skin STG corroborate its timing.
ANIMATION_CUTINS={
    "stagept/c_kise_m_skill_03.stg": ("model/kise_m.scsp", "skill3_2", "cutin", "sk_c2006_3"),
    "stagept/c_rose_skill_03.stg": ("model/rose.scsp", "skill3", "cutin", "sk_c1003_3"),
    "stagept/c_silk_skill_03.stg": ("model/silk.scsp", "skill3", "cutin", "sk_c1004_3"),
    "stagept/c_mercedes_skill_03.stg": ("model/mercedes.scsp", "skill3", "cutin", "sk_c1005_3"),
    "stagept/c_wilderd_skill_03.stg": ("model/wildred.scsp", "skill3", "cutin", "sk_c1007_3"),
    "stagept/c_aming_skill_03.stg": ("model/arming.scsp", "skill3", "cutin", "sk_c1008_3"),
    "stagept/c_jerato_skill_03.stg": ("model/zerato.scsp", "skill3", "cutin", "sk_c1010_3"),
    "stagept/c_karin_skill_03.stg": ("model/karin.scsp", "skill3_2", "cutin", "sk_c1011_3"),
    "stagept/c_cartuja_skill_03.stg": ("model/kartua.scsp", "skill3", "cutin", "sk_c1013_3"),
    "stagept/c_baal_skill_03.stg": ("model/baal_sezan.scsp", "skill3", "cutin", "sk_c1015_3"),
    "stagept/c_iterre_skill_03.stg": ("model/aither.scsp", "skill3", "cutin", "sk_c1018_3"),
    "stagept/c_ravi_skill_03.stg": ("model/ravi.scsp", "skill3_1", "cutin", "sk_c1019_3"),
    "stagept/c_clarisa_skill_03.stg": ("model/clarisa.scsp", "skill3", "cutin", "sk_c1028_3"),
}


SOURCE_VISUALS_BY_CHARACTER = {
    'c4041': ('effect/stse_dizzy.cfx', 'effect/stse_attackpower_up.cfx', 'effect/heal_hp_01.cfx'),
    'c2021': ('effect/stse_defense_down.cfx', 'effect/stse_invincible.cfx', 'effect/stse_attackpower_up.cfx'),

    'c4003': ('effect/taunt_angry.cfx',),
    'c2014': ('effect/stse_attackpower_up.cfx', 'effect/stse_defense_down.cfx', 'effect/stse_evade.cfx', 'effect/stse_silence.cfx'),
    'c2049': ('effect/stse_revive.cfx', 'effect/stse_stun.cfx'),
    'c4013': ('effect/stse_attackpower_down.cfx', 'effect/stse_attackpower_up.cfx', 'effect/stse_speed_down.cfx'),
    'c2038': ('effect/stse_attackpower_up.cfx', 'effect/stse_stun.cfx'),
    'c2028': ('effect/stse_dizzy.cfx', 'effect/stse_immune_weak.cfx'),
}
REVIEWED_CHARACTER_MODELS = {
    'c4041': ('magicbook_fire_c', '吉祥物海兹'),
    'c2021': ('dinggo_m', '烈火汀果'),

    'c4003': ('onehanded_wind_c', '鹰猎人可露莉'),
    'c4035': ('spear_dark_c', '指挥官萝里娜'),
    'c2014': ('cedars_m', '杀手席德'),
    'c2049': ('chloe_m', '仆人克萝爱'),
    'c4025': ('axe_dark_c', '混沌教巨斧大将军'),
    'c4013': ('doublesword_wind_c', '义贼鲁兹德'),
    'c2038': ('sez_gaien_m', '实验体赛兹'),
    'c2028': ('clarisa_m', '猫咪克莱莉莎'),
}
CHARACTERS.update(REVIEWED_CHARACTER_MODELS)

# B08 ordinary forms and native graph pointers traced from fixed pack-15-r4262.
REVIEWED_CHARACTER_MODELS.update({'c2048': ('araminta_m', '白银刀刃的雅拉敏塔'), 'c4034': ('spear_light_c', '先锋队长里科黎司'), 'c1092': ('sol', '索尔'), 'c1093': ('baiken', '梅喧'), 'c2015': ('baal_sezan_m', '贤者巴尔＆塞尚'), 'c2054': ('ring_m', '新月舞姬铃儿'), 'c1094': ('dizzy', '蒂姬'), 'c4042': ('magicbook_ice_c', '守护天使蒙茉朗西'), 'c2002': ('cecilia_m', '堕落的赛西莉亚'), 'c2010': ('zerato_m', '终结者杰拉图')})
CHARACTERS.update(REVIEWED_CHARACTER_MODELS)
SKILL_VARIANTS.update({('c2048', 1): 'c_araminta_m_skill_01', ('c2048', 2): None, ('c2048', 3): 'c_araminta_m_skill_03', ('c4034', 1): 'c_spear_light_c_skill_01', ('c4034', 2): 'c_spear_light_c_skill_02', ('c4034', 3): 'c_spear_light_c_skill_03', ('c1092', 1): 'c_sol_skill_01', ('c1092', 2): None, ('c1092', 3): 'c_sol_skill_03', ('c1093', 1): 'c_baiken_skill_01', ('c1093', 2): 'c_baiken_skill_02', ('c1093', 3): 'c_baiken_skill_03', ('c2015', 1): 'c_baal_m_skill_01', ('c2015', 2): 'c_baal_m_skill_02', ('c2015', 3): 'c_baal_m_skill_03', ('c2054', 1): 'c_ring_m_skill_01', ('c2054', 2): 'c_ring_m_skill_02', ('c2054', 3): 'c_ring_m_skill_03', ('c1094', 1): 'c_dizzy_skill_01', ('c1094', 2): 'c_dizzy_skill_02', ('c1094', 3): 'c_dizzy_skill_03', ('c4042', 1): 'c_magicbook_ice_c_skill_01', ('c4042', 2): 'c_magicbook_ice_c_skill_02', ('c4042', 3): 'c_magicbook_ice_c_skill_03', ('c2002', 1): 'c_cecilia_m_01', ('c2002', 2): None, ('c2002', 3): 'c_cecilia_m_03', ('c2010', 1): 'c_jerato_m_skill_01', ('c2010', 2): None, ('c2010', 3): 'c_jerato_m_skill_03'})
EXTRA_SKILL_GRAPHS.update({'c2048': {'c_araminta_m_skill_02': 'character.araminta_m.passive_source'}, 'c1092': {'c_sol_skill_02': 'character.sol.passive_source'}, 'c2002': {'c_cecilia_m_02': 'character.cecilia_m.passive_source'}})
SOURCE_VISUALS_BY_CHARACTER.update({'c2048': ('effect/stse_burn.cfx', 'effect/stse_stun.cfx'), 'c4034': ('effect/stse_attackpower_up.cfx', 'effect/stse_defense_down.cfx', 'effect/stse_speed_down.cfx', 'effect/stse_speed_up.cfx'), 'c1092': ('effect/stse_silence.cfx', 'effect/stse_weak.cfx'), 'c1093': ('effect/stse_bleed.cfx',), 'c2015': ('effect/stse_sleep.cfx',), 'c2054': ('effect/stse_rage.cfx', 'effect/stse_stun.cfx'), 'c1094': ('effect/stse_attackpower_down.cfx', 'effect/stse_blind.cfx', 'effect/stse_speed_down.cfx', 'effect/stse_stun.cfx'), 'c4042': ('effect/heal_hp_01.cfx', 'effect/stse_immune_weak.cfx', 'effect/stse_sleep.cfx'), 'c2002': ('effect/stse_defense_up.cfx', 'effect/taunt_angry.cfx'), 'c2010': ('effect/stse_attackpower_down.cfx', 'effect/stse_blind.cfx', 'effect/stse_defense_down.cfx', 'effect/stse_defense_up.cfx', 'effect/stse_sleep.cfx', 'effect/stse_stun.cfx')})

# B09 ordinary forms and native graph pointers traced from fixed pack-15-r4262.
REVIEWED_CHARACTER_MODELS.update({'c1095': ('lilivett', '莉莉贝'), 'c4001': ('onehanded_fire_c', '混沌教屠杀追击者'), 'c5071': ('bellona_a01', '海边的维尔萝娜'), 'c2019': ('ravi_m', '末日萝菲'), 'c2029': ('leo_m', '流浪勇士雷欧'), 'c4051': ('staff_fire_c', '研究者卡萝'), 'c1089': ('lilias', '莉莉亚斯'), 'c2053': ('basar_m', '沙漠宝石巴萨尔'), 'c3091': ('haatan', '哈坦'), 'c3092': ('lena', '雷娜')})
CHARACTERS.update(REVIEWED_CHARACTER_MODELS)
SKILL_VARIANTS.update({('c1095', 1): 'c_lilivett_skill_01', ('c1095', 2): 'c_lilivett_skill_02', ('c1095', 3): 'c_lilivett_skill_03', ('c4001', 1): 'c_onehanded_fire_c_skill_01', ('c4001', 2): None, ('c4001', 3): 'c_onehanded_fire_c_skill_03', ('c5071', 1): 'c_bellona_a01_skill_01', ('c5071', 2): None, ('c5071', 3): 'c_bellona_a01_skill_03', ('c2019', 1): 'c_ravi_m_skill_01', ('c2019', 2): None, ('c2019', 3): 'c_ravi_m_skill_03', ('c2029', 1): 'c_leo_m_skill_01', ('c2029', 2): 'c_leo_m_skill_02', ('c2029', 3): 'c_leo_m_skill_03', ('c4051', 1): 'c_staff_fire_c_skill_01', ('c4051', 2): None, ('c4051', 3): 'c_staff_fire_c_skill_03', ('c1089', 1): 'c_lilias_skill_01', ('c1089', 2): None, ('c1089', 3): 'c_lilias_skill_03', ('c2053', 1): 'c_basar_m_skill_01', ('c2053', 2): None, ('c2053', 3): 'c_basar_m_skill_03', ('c3091', 1): 'c_haatan_skill_01', ('c3091', 2): 'c_haatan_skill_02', ('c3091', 3): 'c_haatan_skill_03', ('c3092', 1): 'c_lena_skill_01', ('c3092', 2): None, ('c3092', 3): 'c_lena_skill_03'})
EXTRA_SKILL_GRAPHS.update({'c5071': {'c_bellona_a01_skill_02': 'character.bellona_a01.passive_source'}, 'c2019': {'c_ravi_m_skill_02': 'character.ravi_m.passive_source'}, 'c1089': {'c_lilias_skill_02': 'character.lilias.passive_source'}, 'c2053': {'c_basar_m_skill_02': 'character.basar_m.passive_source'}, 'c3092': {'c_lena_skill_02': 'character.lena.passive_source'}})
SOURCE_VISUALS_BY_CHARACTER.update({'c1095': ('effect/stse_defense_up.cfx',), 'c4001': (), 'c5071': ('effect/stse_defense_down.cfx', 'effect/stse_dizzy.cfx', 'effect/stse_marktarget.cfx', 'effect/stse_weak.cfx'), 'c2019': (), 'c2029': ('effect/stse_attackpower_down.cfx', 'effect/stse_bomb.cfx', 'effect/stse_defense_down.cfx', 'effect/stse_defense_up.cfx', 'effect/stse_speed_down.cfx', 'effect/stse_stun.cfx'), 'c4051': ('effect/heal_hp_01.cfx', 'effect/stse_attackpower_up.cfx', 'effect/stse_burn.cfx'), 'c1089': ('effect/stse_immune_weak.cfx', 'effect/taunt_angry.cfx'), 'c2053': ('effect/stse_immune_weak.cfx', 'effect/stse_stun.cfx'), 'c3091': ('effect/stse_attackpower_up.cfx', 'effect/stse_blind.cfx', 'effect/stse_speed_up.cfx'), 'c3092': ('effect/stse_attackpower_up.cfx',)})

# B10 fixed-source ordinary/independent form identities; no guessed action fallback.
REVIEWED_CHARACTER_MODELS.update({'c3093': ('ains', '艾因兹'), 'c3094': ('eaton', '伊顿'), 'c3095': ('batters', '巴托斯'), 'c2036': ('crozet_m', '不法之徒克罗泽'), 'c1096': ('melissa', '梅丽莎'), 'c2046': ('lidica_m', '无神论者丽迪卡'), 'c1091': ('elena', '艾蕾娜'), 'c4065': ('archer_dark_c', '疑难杂症专家汪达'), 'c2043': ('roman_m', '仁慈的洛曼'), 'c1100': ('alensia', '艾莲西雅')})
CHARACTERS.update(REVIEWED_CHARACTER_MODELS)
SKILL_VARIANTS.update({('c3093', 1): 'c_ains_skill_01', ('c3093', 2): None, ('c3093', 3): 'c_ains_skill_03', ('c3094', 1): 'c_eaton_skill_01', ('c3094', 2): None, ('c3094', 3): 'c_eaton_skill_02', ('c3095', 1): 'c_batters_skill_01', ('c3095', 2): None, ('c3095', 3): 'c_batters_skill_03', ('c2036', 1): 'c_crozet_m_skill_01', ('c2036', 2): None, ('c2036', 3): 'c_crozet_m_skill_03', ('c1096', 1): 'c_melissa_skill_01', ('c1096', 2): 'c_melissa_skill_02', ('c1096', 3): 'c_melissa_skill_03', ('c2046', 1): 'c_lidica_m_skill_01', ('c2046', 2): 'c_lidica_m_skill_02', ('c2046', 3): 'c_lidica_m_skill_03', ('c1091', 1): 'c_elena_skill_01', ('c1091', 2): None, ('c1091', 3): 'c_elena_skill_03', ('c4065', 1): 'c_bow_dark_c_skill_01', ('c4065', 2): None, ('c4065', 3): 'c_bow_dark_c_skill_02', ('c2043', 1): 'c_roman_m_skill_01', ('c2043', 2): None, ('c2043', 3): 'c_roman_m_skill_03', ('c1100', 1): 'c_alensia_skill_01', ('c1100', 2): None, ('c1100', 3): 'c_alensia_skill_03'})
EXTRA_SKILL_GRAPHS.update({'c3093': {'c_ains_skill_02': 'character.ains.passive_source'}, 'c3094': {'c_eaton_skill_03': 'character.eaton.passive_source'}, 'c3095': {'c_batters_skill_02': 'character.batters.passive_source'}, 'c2036': {'c_crozet_m_skill_02': 'character.crozet_m.passive_source'}, 'c1091': {'c_elena_skill_02': 'character.elena.passive_source'}, 'c2043': {'c_roman_m_skill_02': 'character.roman_m.passive_source'}, 'c1100': {'c_alensia_skill_02': 'character.alensia.passive_source'}})
SOURCE_VISUALS_BY_CHARACTER.update({'c3093': ('effect/stse_stun.cfx',), 'c3094': ('effect/stse_immune_weak.cfx', 'effect/taunt_angry.cfx'), 'c3095': ('effect/stse_attackpower_down.cfx', 'effect/stse_defense_down.cfx'), 'c2036': ('effect/stse_defense_up.cfx', 'effect/stse_stun.cfx'), 'c1096': ('effect/stse_attackpower_up.cfx', 'effect/stse_bleed.cfx', 'effect/stse_dizzy.cfx', 'effect/stse_immortality.cfx', 'effect/stse_immune_weak.cfx'), 'c2046': ('effect/stse_defense_down.cfx', 'effect/stse_defense_up.cfx', 'effect/stse_hide.cfx'), 'c1091': ('effect/stse_defense_up.cfx', 'effect/stse_fear.cfx', 'effect/stse_invincible.cfx', 'effect/stse_sleep.cfx', 'effect/stse_stun.cfx'), 'c4065': ('effect/stse_hide.cfx', 'effect/stse_marktarget.cfx', 'effect/stse_speed_down.cfx', 'effect/stse_speed_up.cfx', 'effect/stse_stun.cfx'), 'c2043': ('effect/stse_defense_down.cfx', 'effect/stse_silence.cfx'), 'c1100': ('effect/stse_defense_down.cfx', 'effect/stse_defense_up.cfx')})

# B11 fixed-source ordinary/independent form identities; no guessed action fallback.
REVIEWED_CHARACTER_MODELS.update({'c2042': ('tywin_m', '野心分子泰温'), 'c2065': ('surin_m', '风云苏琳'), 'c4023': ('axe_wind_c', '自由自在的佣兵赫尔嘉'), 'c2009': ('charlotte_m', '年轻的女王夏绿蒂'), 'c1102': ('roenna', '罗安纳'), 'c2062': ('angelica_m', '罪戾的安洁莉卡'), 'c5001': ('ras_c', '冒险家拉斯'), 'c1105': ('elphelt', '爱尔菲特'), 'c2039': ('haste_m', '赤月贵族海斯特'), 'c1090': ('ray', '雷伊')})
CHARACTERS.update(REVIEWED_CHARACTER_MODELS)
SKILL_VARIANTS.update({('c2042', 1): 'c_tywin_m_skill_01', ('c2042', 2): None, ('c2042', 3): 'c_tywin_m_skill_03', ('c2065', 1): 'c_surin_m_skill_01', ('c2065', 2): None, ('c2065', 3): 'c_surin_m_skill_03', ('c4023', 1): 'c_axe_wind_c_skill_01', ('c4023', 2): 'c_axe_wind_c_skill_02', ('c4023', 3): 'c_axe_wind_c_skill_03', ('c2009', 1): 'c_charlotte_m_skill_01', ('c2009', 2): None, ('c2009', 3): 'c_charlotte_m_skill_03', ('c1102', 1): 'c_roenna_skill_01', ('c1102', 2): None, ('c1102', 3): 'c_roenna_skill_03', ('c2062', 1): 'c_angelica_m_skill_01', ('c2062', 2): None, ('c2062', 3): 'c_angelica_m_skill_03', ('c5001', 1): 'c_ras_c_skill_01', ('c5001', 2): 'c_ras_c_skill_02', ('c5001', 3): 'c_ras_c_skill_03', ('c1105', 1): 'c_elphelt_skill_01', ('c1105', 2): 'c_elphelt_skill_02', ('c1105', 3): 'c_elphelt_skill_03', ('c2039', 1): 'c_haste_m_skill_01', ('c2039', 2): None, ('c2039', 3): 'c_haste_m_skill_03', ('c1090', 1): 'c_ray_skill_01', ('c1090', 2): 'c_ray_skill_02', ('c1090', 3): 'c_ray_skill_03'})
EXTRA_SKILL_GRAPHS.update({'c2042': {'c_tywin_m_skill_02': 'character.tywin_m.passive_source'}, 'c2065': {'c_surin_m_skill_02': 'character.surin_m.passive_source'}, 'c2062': {'c_angelica_m_skill_02': 'character.angelica_m.passive_source'}, 'c2039': {'c_haste_m_skill_02': 'character.haste_m.passive_source'}})
SOURCE_VISUALS_BY_CHARACTER.update({'c2042': ('effect/stse_defense_down.cfx', 'effect/stse_stun.cfx', 'effect/taunt_angry.cfx'), 'c2065': ('effect/stse_bleed.cfx', 'effect/stse_hide.cfx', 'effect/stse_silence.cfx', 'effect/stse_weak.cfx'), 'c4023': ('effect/stse_attackpower_up.cfx', 'effect/stse_critup.cfx', 'effect/stse_defense_down.cfx', 'effect/stse_defense_up.cfx'), 'c2009': ('effect/stse_immune_weak.cfx',), 'c1102': ('effect/stse_revive.cfx',), 'c2062': ('effect/stse_attackpower_up.cfx', 'effect/stse_defense_down.cfx', 'effect/stse_defense_up.cfx', 'effect/stse_immortality.cfx', 'effect/stse_speed_up.cfx'), 'c5001': ('effect/stse_defense_down.cfx', 'effect/stse_defense_up.cfx', 'effect/stse_immune_weak.cfx'), 'c1105': ('effect/stse_attackpower_up.cfx', 'effect/stse_defense_down.cfx', 'effect/stse_sleep.cfx', 'effect/stse_weak.cfx'), 'c2039': ('effect/stse_immune_weak.cfx',), 'c1090': ('effect/stse_defense_up.cfx', 'effect/stse_immune_weak.cfx')})

# B12 fixed-source ordinary/independent form identities; no guessed action fallback.
REVIEWED_CHARACTER_MODELS.update({'c1107': ('kizunaai', '绊爱'), 'c3026': ('axe_fire_m', '永恒不变的黛莉亚'), 'c1103': ('celine', '瑟琳'), 'c2074': ('violetto_m', '残影的菲奥雷托'), 'c5016': ('yupine_a01', '度假风优芬妮'), 'c2024': ('iseria_m', '灰光森林的伊赛丽亚'), 'c4073': ('banshee_wind_c', '制偶师波萝莱珍'), 'c1101': ('chou', '小泡芙'), 'c2070': ('krau_m', '最后的骑士克劳乌'), 'c1109': ('landy', '兰蒂')})
CHARACTERS.update(REVIEWED_CHARACTER_MODELS)
SKILL_VARIANTS.update({('c1107', 1): 'c_kizunaai_skill_01', ('c1107', 2): None, ('c1107', 3): 'c_kizunaai_skill_03', ('c3026', 1): 'c_axe_fire_m_skill_01', ('c3026', 2): 'c_axe_fire_m_skill_02', ('c3026', 3): 'c_axe_fire_m_skill_03', ('c1103', 1): 'c_celine_skill_01', ('c1103', 2): None, ('c1103', 3): 'c_celine_skill_03', ('c2074', 1): 'c_violetto_m_skill_01', ('c2074', 2): None, ('c2074', 3): 'c_violetto_m_skill_03', ('c5016', 1): 'c_yupine_a01_skill_01', ('c5016', 2): 'c_yupine_a01_skill_02', ('c5016', 3): 'c_yupine_a01_skill_03', ('c2024', 1): 'c_iseria_m_skill_01', ('c2024', 2): None, ('c2024', 3): 'c_iseria_m_skill_03', ('c4073', 1): 'c_banshee_wind_c_skill_01', ('c4073', 2): 'c_banshee_wind_c_skill_02', ('c4073', 3): 'c_banshee_wind_c_skill_03', ('c1101', 1): 'c_chou_skill_01', ('c1101', 2): 'c_chou_skill_02', ('c1101', 3): 'c_chou_skill_03', ('c2070', 1): 'c_krau_m_skill_01', ('c2070', 2): None, ('c2070', 3): 'c_krau_m_skill_03', ('c1109', 1): 'c_landy_skill_01', ('c1109', 2): 'c_landy_skill_02', ('c1109', 3): 'c_landy_skill_03'})
EXTRA_SKILL_GRAPHS.update({'c1103': {'c_celine_skill_02': 'character.celine.passive_source'}})
SOURCE_VISUALS_BY_CHARACTER.update({'c1107': ('effect/stse_attackpower_up.cfx', 'effect/stse_speed_up.cfx'), 'c3026': ('effect/stse_attackpower_down.cfx', 'effect/stse_defense_down.cfx', 'effect/stse_immune_weak.cfx'), 'c1103': ('effect/stse_evade.cfx', 'effect/stse_hide.cfx', 'effect/stse_stun.cfx'), 'c2074': ('effect/stse_attackpower_up.cfx', 'effect/stse_blind.cfx'), 'c5016': ('effect/stse_attackpower_up.cfx', 'effect/stse_burn.cfx'), 'c2024': ('effect/stse_defense_down.cfx', 'effect/stse_immortality.cfx', 'effect/stse_weak.cfx'), 'c4073': ('effect/stse_blind.cfx', 'effect/stse_defense_down.cfx', 'effect/stse_sleep.cfx', 'effect/stse_speed_down.cfx', 'effect/stse_stun.cfx'), 'c1101': ('effect/stse_defense_up.cfx', 'effect/stse_immune_weak.cfx'), 'c2070': ('effect/stse_immune_weak.cfx', 'effect/stse_speed_up.cfx'), 'c1109': ('effect/stse_hide.cfx',)})

# B13 fixed-source ordinary/independent form identities; no guessed action fallback.
REVIEWED_CHARACTER_MODELS.update({'c3101': ('cyborg_fire', '教母'), 'c3102': ('cyborg_ice', '伊安'), 'c3103': ('cyborg_wind', '格伦'), 'c3104': ('cyborg_light', '苏尼娅'), 'c3105': ('cyborg_dark', '艾诺斯'), 'c1108': ('ervalen', '艾尔巴伦'), 'c2082': ('luluka_m', '最强模特璐璐卡'), 'c4044': ('magicbook_light_c', '魔法学者朵莉思'), 'c1110': ('flan', '芙兰'), 'c2072': ('secrete_m', '操作员赛珂兰特')})
CHARACTERS.update(REVIEWED_CHARACTER_MODELS)
SKILL_VARIANTS.update({('c3101', 1): 'c_cyborg_fire_skill_01', ('c3101', 2): 'c_cyborg_fire_skill_02', ('c3101', 3): 'c_cyborg_fire_skill_03', ('c3102', 1): 'c_cyborg_ice_skill_01', ('c3102', 2): 'c_cyborg_ice_skill_02', ('c3102', 3): 'c_cyborg_ice_skill_03', ('c3103', 1): 'c_cyborg_wind_skill_01', ('c3103', 2): 'c_cyborg_wind_skill_02', ('c3103', 3): 'c_cyborg_wind_skill_03', ('c3104', 1): 'c_cyborg_light_skill_01', ('c3104', 2): 'c_cyborg_light_skill_02', ('c3104', 3): 'c_cyborg_light_skill_03', ('c3105', 1): 'c_cyborg_dark_skill_01', ('c3105', 2): None, ('c3105', 3): 'c_cyborg_dark_skill_03', ('c1108', 1): 'c_ervalen_skill_01', ('c1108', 2): 'c_ervalen_skill_02', ('c1108', 3): 'c_ervalen_skill_03', ('c2082', 1): 'c_luluka_m_skill_01', ('c2082', 2): 'c_luluka_m_skill_02', ('c2082', 3): 'c_luluka_m_skill_03', ('c4044', 1): 'c_magicbook_light_c_skill_01', ('c4044', 2): 'c_magicbook_light_c_skill_02', ('c4044', 3): 'c_magicbook_light_c_skill_03', ('c1110', 1): 'c_flan_skill_01', ('c1110', 2): 'c_flan_skill_02', ('c1110', 3): 'c_flan_skill_03', ('c2072', 1): 'c_secrete_m_skill_01', ('c2072', 2): 'c_secrete_m_skill_02', ('c2072', 3): 'c_secrete_m_skill_03'})
EXTRA_SKILL_GRAPHS.update({'c3105': {'c_cyborg_dark_skill_02': 'character.cyborg_dark.passive_source'}})
SOURCE_VISUALS_BY_CHARACTER.update({'c3101': ('effect/stse_attackpower_down.cfx', 'effect/stse_blind.cfx', 'effect/stse_defense_up.cfx', 'effect/stse_marktarget.cfx', 'effect/stse_speed_up.cfx'), 'c3102': ('effect/stse_attackpower_up.cfx', 'effect/stse_blind.cfx', 'effect/stse_defense_up.cfx'), 'c3103': ('effect/stse_accuracy_up.cfx', 'effect/stse_attackpower_up.cfx', 'effect/stse_defense_down.cfx'), 'c3104': ('effect/stse_immune_weak.cfx',), 'c3105': ('effect/stse_attackpower_up.cfx', 'effect/stse_defense_down.cfx', 'effect/stse_speed_up.cfx'), 'c1108': ('effect/stse_counter.cfx', 'effect/stse_defense_down.cfx', 'effect/stse_immune_weak.cfx'), 'c2082': ('effect/stse_attackpower_up.cfx', 'effect/stse_hide.cfx', 'effect/stse_speed_up.cfx'), 'c4044': ('effect/heal_hp_01.cfx', 'effect/stse_blind.cfx', 'effect/stse_defense_up.cfx'), 'c1110': ('effect/stse_attackpower_up.cfx', 'effect/stse_defense_down.cfx', 'effect/stse_rage.cfx'), 'c2072': ('effect/stse_attackpower_up.cfx',)})

# B14 fixed-source ordinary/independent form identities; no guessed action fallback.
REVIEWED_CHARACTER_MODELS.update({'c1104': ('mort', '魔勒'), 'c5050': ('tenebria_a01', '童话泰妮布里雅'), 'c4071': ('banshee_fire_c', '传道者卡麦萝兹'), 'c5004': ('mercedes_a01', '魔神的暗影'), 'c1112': ('politis', '佛里蒂丝')})
CHARACTERS.update(REVIEWED_CHARACTER_MODELS)
SKILL_VARIANTS.update({('c1104', 1): 'c_mort_skill_01', ('c1104', 2): None, ('c1104', 3): 'c_mort_skill_03', ('c5050', 1): 'c_tenebria_a01_skill_01', ('c5050', 2): None, ('c5050', 3): 'c_tenebria_a01_skill_03', ('c4071', 1): 'c_banshee_fire_c_skill_01', ('c4071', 2): 'c_banshee_fire_c_skill_02', ('c4071', 3): 'c_banshee_fire_c_skill_03', ('c5004', 1): 'c_mercedes_a01_skill_01', ('c5004', 2): None, ('c5004', 3): 'c_mercedes_a01_skill_03', ('c1112', 1): 'c_politis_skill_01', ('c1112', 2): None, ('c1112', 3): 'c_politis_skill_03'})
EXTRA_SKILL_GRAPHS.update({'c1104': {'c_mort_skill_02': 'character.mort.passive_source'}, 'c5050': {'c_tenebria_a01_skill_02': 'character.tenebria_a01.passive_source'}, 'c5004': {'c_mercedes_a01_skill_02': 'character.mercedes_a01.passive_source'}, 'c1112': {'c_politis_skill_02': 'character.politis.passive_source'}})
SOURCE_VISUALS_BY_CHARACTER.update({'c1104': ('effect/stse_defense_down.cfx', 'effect/stse_del_buff.cfx', 'effect/stse_fear.cfx', 'effect/stse_speed_up.cfx'), 'c5050': ('effect/stse_defense_down.cfx', 'effect/stse_silence.cfx', 'effect/stse_speed_down.cfx', 'effect/stse_weak.cfx', 'effect/taunt_angry.cfx'), 'c4071': ('effect/stse_attackpower_up.cfx', 'effect/stse_defense_up.cfx', 'effect/stse_dizzy.cfx', 'effect/stse_speed_down.cfx', 'effect/stse_speed_up.cfx', 'effect/stse_weak.cfx'), 'c5004': ('effect/stse_attackpower_up.cfx', 'effect/stse_burn.cfx', 'effect/stse_defense_down.cfx', 'effect/stse_dizzy.cfx'), 'c1112': ('effect/stse_blind.cfx', 'effect/stse_stun.cfx', 'effect/stse_weak.cfx')})

def primary_graphs(cid):
    stem=SKILL_STEMS.get(cid, f"c_{CHARACTERS[cid][0]}_skill")
    graphs={slot:SKILL_VARIANTS.get((cid,slot),f"{stem}_{slot:02}") for slot in range(1,4)}
    return {slot:graph for slot,graph in graphs.items() if graph is not None}

def skill_ids(cid):
    return list(primary_graphs(cid).values())

def presentation_ids(cid):
    return [*skill_ids(cid), *EXTRA_SKILL_GRAPHS.get(cid, ())]

def graph_actor_model(cid, action):
    for model,actions in STATUS_FORMS.get(cid,{}).values():
        if action in actions:return model
    return CHARACTERS[cid][0]


BANKS = (
    "sound/master.bank", "sound/master.strings.bank", "sound/sfx1.bank", "sound/voc.event.bank",
    "sound/gerneal.bank",
)
DEFAULT_JAPANESE_BANK = "sound/ja/voc1.audio_ja.bank"
JAPANESE_BANK_BY_CHARACTER = {
    **{cid:"sound/ja/voc2.audio_ja.bank" for cid in ('c3061', 'c3062', 'c3063', 'c3064', 'c3065', 'c3071', 'c3072', 'c3073', 'c3074', 'c3075')},
    **{cid:"sound/ja/voc2.audio_ja.bank" for cid in ("c3041","c3042","c3043","c3044","c3045","c3051","c3052","c3053","c3054","c3055")},
    **{cid:"sound/ja/voc2.audio_ja.bank" for cid in ("c3021","c3022","c3023","c3024","c3025","c3031","c3032","c3033","c3034","c3035")},
    **{cid:"sound/ja/voc2.audio_ja.bank" for cid in ("c3001","c3002","c3003","c3004","c3005","c3011","c3012","c3013","c3014","c3015")},
    "c2017": "sound/ja/voc2.audio_ja.bank",
    "c2018": "sound/ja/voc2.audio_ja.bank",
    "c2020": "sound/ja/voc2.audio_ja.bank",
    "c2031": "sound/ja/voc2.audio_ja.bank",
    "c2032": "sound/ja/voc2.audio_ja.bank",
    "c2033": "sound/ja/voc2.audio_ja.bank",
    "c2035": "sound/ja/voc2.audio_ja.bank",
    "c2037": "sound/ja/voc2.audio_ja.bank",
    "c2047": "sound/ja/voc2.audio_ja.bank",
    "c2050": "sound/ja/voc2.audio_ja.bank",

    **{cid: "sound/ja/voc2.audio_ja.bank" for cid in ("c2022", "c2011", "c2012", "c2013")},
    "c1076": "sound/ja/voc3.audio_ja.bank",
    "c1079": "sound/ja/voc3.audio_ja.bank",
    "c1080": "sound/ja/voc3.audio_ja.bank",
    "c1081": "sound/ja/voc3.audio_ja.bank",
    "c1082": "sound/ja/voc3.audio_ja.bank",
    "c1088": "sound/ja/voc3.audio_ja.bank",
    "c1060": "sound/ja/voc5.audio_ja.bank", "c1066": "sound/ja/voc3.audio_ja.bank",
    "c1067": "sound/ja/voc3.audio_ja.bank", "c1073": "sound/ja/voc3.audio_ja.bank",
    "c1019": "sound/ja/voc3.audio_ja.bank", "c1044": "sound/ja/voc3.audio_ja.bank",
    "c1046": "sound/ja/voc3.audio_ja.bank", "c1055": "sound/ja/voc5.audio_ja.bank",
}


JAPANESE_BANK_BY_CHARACTER.update({
    'c4041': 'sound/ja/voc2.audio_ja.bank',
    'c2021': 'sound/ja/voc3.audio_ja.bank',

    'c4003': 'sound/ja/voc2.audio_ja.bank',
    'c4035': 'sound/ja/voc2.audio_ja.bank',
    'c2014': 'sound/ja/voc3.audio_ja.bank',
    'c2049': 'sound/ja/voc4.audio_ja.bank',
    'c4025': 'sound/ja/voc2.audio_ja.bank',
    'c4013': 'sound/ja/voc2.audio_ja.bank',
    'c2038': 'sound/ja/voc3.audio_ja.bank',
    'c2028': 'sound/ja/voc3.audio_ja.bank',
})

JAPANESE_BANK_BY_CHARACTER.update({'c2048': 'sound/ja/voc4.audio_ja.bank', 'c4034': 'sound/ja/voc2.audio_ja.bank', 'c1092': 'sound/ja/voc3.audio_ja.bank', 'c1093': 'sound/ja/voc3.audio_ja.bank', 'c2015': 'sound/ja/voc3.audio_ja.bank', 'c2054': 'sound/ja/voc4.audio_ja.bank', 'c1094': 'sound/ja/voc3.audio_ja.bank', 'c4042': 'sound/ja/voc2.audio_ja.bank', 'c2002': 'sound/ja/voc3.audio_ja.bank', 'c2010': 'sound/ja/voc3.audio_ja.bank'})

JAPANESE_BANK_BY_CHARACTER.update({'c1095': 'sound/ja/voc3.audio_ja.bank', 'c4001': 'sound/ja/voc2.audio_ja.bank', 'c5071': 'sound/ja/voc4.audio_ja.bank', 'c2019': 'sound/ja/voc3.audio_ja.bank', 'c2029': 'sound/ja/voc3.audio_ja.bank', 'c4051': 'sound/ja/voc2.audio_ja.bank', 'c1089': 'sound/ja/voc3.audio_ja.bank', 'c2053': 'sound/ja/voc4.audio_ja.bank', 'c3091': 'sound/ja/voc2.audio_ja.bank', 'c3092': 'sound/ja/voc2.audio_ja.bank'})

JAPANESE_BANK_BY_CHARACTER.update({'c3093': 'sound/ja/voc2.audio_ja.bank', 'c3094': 'sound/ja/voc2.audio_ja.bank', 'c3095': 'sound/ja/voc2.audio_ja.bank', 'c2036': 'sound/ja/voc3.audio_ja.bank', 'c1096': 'sound/ja/voc3.audio_ja.bank', 'c2046': 'sound/ja/voc4.audio_ja.bank', 'c1091': 'sound/ja/voc3.audio_ja.bank', 'c4065': 'sound/ja/voc2.audio_ja.bank', 'c2043': 'sound/ja/voc4.audio_ja.bank', 'c1100': 'sound/ja/voc3.audio_ja.bank'})

JAPANESE_BANK_BY_CHARACTER.update({'c2042': 'sound/ja/voc4.audio_ja.bank', 'c2065': 'sound/ja/voc4.audio_ja.bank', 'c4023': 'sound/ja/voc2.audio_ja.bank', 'c2009': 'sound/ja/voc3.audio_ja.bank', 'c1102': 'sound/ja/voc3.audio_ja.bank', 'c2062': 'sound/ja/voc4.audio_ja.bank', 'c5001': 'sound/ja/voc4.audio_ja.bank', 'c1105': 'sound/ja/voc3.audio_ja.bank', 'c2039': 'sound/ja/voc3.audio_ja.bank', 'c1090': 'sound/ja/voc3.audio_ja.bank'})

JAPANESE_BANK_BY_CHARACTER.update({'c1107': 'sound/ja/voc3.audio_ja.bank', 'c3026': 'sound/ja/voc4.audio_ja.bank', 'c1103': 'sound/ja/voc3.audio_ja.bank', 'c2074': 'sound/ja/voc4.audio_ja.bank', 'c5016': 'sound/ja/voc4.audio_ja.bank', 'c2024': 'sound/ja/voc3.audio_ja.bank', 'c4073': 'sound/ja/voc4.audio_ja.bank', 'c1101': 'sound/ja/voc3.audio_ja.bank', 'c2070': 'sound/ja/voc4.audio_ja.bank', 'c1109': 'sound/ja/voc3.audio_ja.bank'})

JAPANESE_BANK_BY_CHARACTER.update({'c3101': 'sound/ja/voc4.audio_ja.bank', 'c3102': 'sound/ja/voc4.audio_ja.bank', 'c3103': 'sound/ja/voc4.audio_ja.bank', 'c3104': 'sound/ja/voc4.audio_ja.bank', 'c3105': 'sound/ja/voc4.audio_ja.bank', 'c1108': 'sound/ja/voc3.audio_ja.bank', 'c2082': 'sound/ja/voc4.audio_ja.bank', 'c4044': 'sound/ja/voc4.audio_ja.bank', 'c1110': 'sound/ja/voc3.audio_ja.bank', 'c2072': 'sound/ja/voc4.audio_ja.bank'})

JAPANESE_BANK_BY_CHARACTER.update({'c1104': 'sound/ja/voc3.audio_ja.bank', 'c5050': 'sound/ja/voc4.audio_ja.bank', 'c4071': 'sound/ja/voc4.audio_ja.bank', 'c5004': 'sound/ja/voc4.audio_ja.bank', 'c1112': 'sound/ja/voc3.audio_ja.bank'})

def japanese_bank(character_id):
    return JAPANESE_BANK_BY_CHARACTER.get(character_id, DEFAULT_JAPANESE_BANK)


def selected_banks(character_ids):
    # Preserve the established order of existing bank references.
    japanese_banks = {japanese_bank(cid) for cid in character_ids}
    return (*BANKS[:-1], *sorted(japanese_banks), BANKS[-1])

RES=Path("Assets/Game/Modules/CharacterPresentation/Res")
MANIFEST=Path("Assets/Game/Modules/CharacterPresentation/Configs/import-manifest.json")
WHITE_PMA_REGIONS=Path(__file__).with_name("white-pma-regions.json")
EXTENSIONS={".scsp",".atlas",".sct",".sct2",".png",".jpg",".jpeg",".webp",".cfx",".particle",".stg",".timeline",".bank"}


def select_characters(ids):
    if not ids or len(ids)!=len(set(ids)) or any(i not in CHARACTERS for i in ids):
        raise ValueError("Only approved character IDs may be imported, once each")
    return {i:CHARACTERS[i] for i in sorted(ids)}


def safe_source(root:Path,relative:str)->Path:
    if not relative or "\\" in relative or ":" in relative or relative.startswith("/"):
        raise ValueError(f"Invalid source path {relative!r}")
    path=PurePosixPath(relative)
    if any(p in ("..","") for p in path.parts): raise ValueError(f"Path traversal {relative!r}")
    target=(root/Path(*path.parts)).resolve()
    if not target.is_relative_to(root.resolve()): raise ValueError(f"Source escaped root: {relative}")
    return target


def address(source): return "characterlab/source/"+source


def resolve_atlas(root,source,seen=()):
    if source in seen:raise ValueError("Atlas alias cycle")
    text=_name_paths.read_path(safe_source(root,source)).read_text(encoding="utf-8-sig").strip()
    if "\n" not in text and text.endswith(".atlas"):
        if "/" in text or "\\" in text or ":" in text:raise ValueError("Unsafe atlas alias")
        target=str(PurePosixPath(source).parent/text)
        return resolve_atlas(root,target,seen+(source,))
    return source


def atlas_pages(root,source):
    source=resolve_atlas(root,source)
    path=safe_source(root,source)
    lines=_name_paths.read_path(path).read_text(encoding="utf-8-sig").splitlines()
    names=[]
    for index,line in enumerate(lines):
        if line and not line[0].isspace() and ":" not in line and (index==0 or not lines[index-1].strip()):
            names.append(line.strip())
    if not names: raise ValueError(f"Atlas has no pages: {source}")
    pages=[]
    for name in names:
        if "/" in name or "\\" in name or ":" in name or name in (".",".."):
            raise ValueError(f"Unsafe atlas page name: {name}")
        relative=(PurePosixPath(source).parent/name).as_posix()
        if not _name_paths.read_path(safe_source(root,relative)).is_file():raise FileNotFoundError(f"Atlas page missing: {source} -> {name}")
        resolved=relative
        pages.append({"name":name,"source":resolved})
    return pages


def load_white_pma_regions(root, sources):
    atlas_rules = json.loads(_name_paths.read_path(WHITE_PMA_REGIONS).read_text(encoding="utf-8"))
    result = {}
    for atlas, region_names in atlas_rules.items():
        if atlas not in sources:
            continue
        pages = atlas_pages(root, atlas)
        if len(pages) != 1:
            raise ValueError(f"White PMA restoration requires one atlas page: {atlas}")
        regions = {}
        lines = _name_paths.read_path(safe_source(root, atlas)).read_text(encoding="utf-8-sig").splitlines()
        for name in region_names:
            indices = [index for index, line in enumerate(lines) if line == name]
            if len(indices) != 1:
                raise ValueError(f"Expected one white PMA atlas region: {atlas} -> {name}")
            fields = {}
            for line in lines[indices[0] + 1:]:
                if not line or not line[0].isspace():
                    break
                key, value = line.strip().split(":", 1)
                fields[key] = value.strip()
            x, y = map(int, fields["xy"].split(","))
            width, height = map(int, fields["size"].split(","))
            rotation = fields["rotate"]
            if rotation in ("true", "90"):
                width, height = height, width
            elif rotation not in ("false", "0"):
                raise ValueError(f"Unsupported white PMA region rotation: {atlas} -> {name}")
            regions[name] = (x, y, width, height)
        page = pages[0]["source"]
        if page in result:
            raise ValueError(f"Duplicate white PMA rules for atlas page: {page}")
        result[page] = regions
    return result


def category(source):
    suffix=PurePosixPath(source).suffix.lower()
    if suffix==".bank": return "Sounds"
    if suffix==".atlas": return "Atlas"
    if suffix in (".sct",".sct2",".png",".jpg",".jpeg"):return "Textures"
    if suffix==".scsp":return "Animations"
    if suffix in (".cfx",".particle",".webp"):return "Effects"
    return "Configs"


def asset_type(source):
    suffix=PurePosixPath(source).suffix.lower()
    return {".scsp":"skeleton",".atlas":"atlas",".cfx":"effect",".particle":"particle",".webp":"cutin",".timeline":"timeline",".stg":"graph",".bank":"bank"}.get(suffix,"texture")


def output_owner_path(source,owners,existing_owners=None):
    ids=owners[source]
    owner=(existing_owners or {}).get(source)
    if owner is None:
        owner=Path("Shared") if len(ids)>1 or PurePosixPath(source).suffix == ".bank" else Path("Characters")/next(iter(ids))
    return RES/owner/category(source)/Path(*PurePosixPath(source).parts)


def load_structure(path):
    data=_name_paths.read_path(path).read_bytes()
    return plistlib.loads(data) if data.lstrip().startswith(b"<?xml") else json.loads(data.decode("utf-8-sig"))


def walk(value):
    if isinstance(value,dict):
        yield value
        for child in value.values(): yield from walk(child)
    elif isinstance(value,list):
        for child in value: yield from walk(child)


# User-approved fixed-pack correction for this literal graph reference only.
# Keep the original STG/HIT payload unchanged; bind its missing name to the real CFX.
GRAPH_REFERENCE_CORRECTIONS = {
    "stagept/c_bow_fire_skill_03.stg": {
        "effect/hit_new_perce_normal.cfx": "effect/hit_new_pierce_normal.cfx",
    },
}
GRAPH_REFERENCE_CORRECTION_HASHES = {
    "stagept/c_bow_fire_skill_03.stg": "8bd378eb5fef029dd04509c0a3253b55495873b608ed113481564b8877f3e67c",
    "effect/hit_new_pierce_normal.cfx": "3f5f0c77b85c485aa6ef5d43bacb5c767e8d351205cbbc4538026a5fc8d3f0d5",
}


# pack15r4262 embeds the butterfly emitter in scene 2. Its same-start child
# points to an absent wrapper. Never replay the parent or invent a second burst.
BUTTERFLY_SOURCE_HASHES = {
    "stagept/c_violetto_m_skill_03.stg": "4969984bba2f30d316911e910ba79360c643bee60b4b8450037adc9841fbc3c5",
    "effect/violetto_m_skill_03-2.cfx": "7c730205d8057cc1d96c22ca87af050197a157614ac6ed5a6089b3b212d12549",
    "effect/violetto_m_skill_03_butterfly_p.particle": "155af025f2ff9dc91915ce1d438d49aeee9af8d88d60976150688c457d632ea1",
}


def reviewed_stage(root, source, graph):
    if source != "stagept/c_violetto_m_skill_03.stg":
        return graph
    wrapper = "violetto_m_skill_03-2_butterfly_p.cfx"
    if safe_source(root, "effect/" + wrapper).exists():
        raise ValueError("Review restored butterfly wrapper before importing " + source)
    for key, digest in BUTTERFLY_SOURCE_HASHES.items():
        if hash_file(safe_source(root, key)) != digest:
            raise ValueError("Unreviewed butterfly source: " + key)

    entities, links = graph["entities"], graph["connections"]
    leaf = [item for item in entities if item["guid"] == 52]
    scene = [item for item in entities if item["guid"] == 8]
    incoming = [edge for edge in links if edge["to"] == 52]
    if (len(scene) != 1 or scene[0].get("etty") != "EFFECT" or
            scene[0].get("source") != "violetto_m_skill_03-2.cfx" or
            leaf != [{"guid": 52, "etty": "EFFECT", "source": wrapper, "id": "butterfly_particle", "scale": 1.0}] or
            len(incoming) != 1 or incoming[0]["from"] != 8 or incoming[0].get("when") != 1 or
            incoming[0].get("delay", 0) != 0 or any(edge["from"] == 52 for edge in links) or
            any(node.get("targetId") == "butterfly_particle" for node in entities)):
        raise ValueError("Butterfly wrapper is not an independent leaf: " + source)
    effect = load_structure(safe_source(root, "effect/" + scene[0]["source"]))
    emitters = [part for part in effect["primitive"] if part.get("source") == "violetto_m_skill_03_butterfly_p"]
    if (len(emitters) != 1 or emitters[0].get("format") != "particle" or
            emitters[0].get("delay") != "2564" or emitters[0].get("scale") != "1.2"):
        raise ValueError("Missing reviewed butterfly emitter: " + source)
    return {**graph, "entities": [item for item in entities if item["guid"] != 52],
            "connections": [edge for edge in links if edge["to"] != 52]}


def corrected_graph_reference(root, graph_source, reference):
    target = GRAPH_REFERENCE_CORRECTIONS.get(graph_source, {}).get(reference, reference)
    if target == reference:
        return reference
    for source in (graph_source, target):
        if hash_file(safe_source(root, source)) != GRAPH_REFERENCE_CORRECTION_HASHES[source]:
            raise ValueError("Fixed source correction guard failed: " + source)
    return target


def graph_asset_rows(graph_source, dependencies):
    rows = [{"source": dep, "address": address(dep), "type": asset_type(dep)} for dep in sorted(dependencies)]
    for reference, target in GRAPH_REFERENCE_CORRECTIONS.get(graph_source, {}).items():
        if target not in dependencies:
            raise ValueError("Corrected graph dependency is missing: " + target)
        rows.append({"source": reference, "address": address(target), "type": asset_type(target)})
    return rows


# The fixed character table uses face_id=m9194 for c5004. HUD icons still use the hero ID.
PORTRAIT_FACE_IDS = {"c5004": "m9194"}


def portrait_source(cid):
    return f"portrait/{PORTRAIT_FACE_IDS.get(cid, cid)}.scsp"


class Closure:
    def __init__(self,root):
        self.root=Path(root);self.dependencies={};self.structures={};self.owners=defaultdict(set);self.diagnostics=[]
        self.graph_additions={}
        self.atlasless_parents = defaultdict(set)

    def resolve(self,name,folder,suffix,graph_source=None):
        relative=name if "/" in name else folder+"/"+name
        if not PurePosixPath(relative).suffix:relative+=suffix
        relative=corrected_graph_reference(self.root,graph_source,relative)
        safe_source(self.root,relative)
        return relative

    def animation_cutin(self,source,entities):
        spec=ANIMATION_CUTINS.get(source)
        if spec is None or any(node.get("etty")=="CUTIN" for node in entities):
            return None
        model,animation,event,clip=spec
        if not any(node.get("etty")=="ANI" and node.get("ani")==animation for node in entities):
            raise ValueError(f"Missing cut-in animation node: {source}/{animation}")
        skeleton,_=decode_scsp(_name_paths.read_path(safe_source(self.root,model)).read_bytes())
        frames=skeleton["animations"].get(animation,{}).get("events",[])
        if not any(frame.get("name")==event for frame in frames):
            raise ValueError(f"Missing cut-in animation marker: {model}/{animation}/{event}")
        listener=max(node["guid"] for node in entities)+1
        self.graph_additions[source]={
            "entities":[
                {"guid":listener,"etty":"ONEVENT","ani":animation,"name":event},
                {"guid":listener+1,"etty":"CUTIN","args":clip,"curtain_color":"0,0,0,255"},
            ],
            "connections":[{"from":listener,"to":listener+1}],
        }
        return self.resolve(clip,"cut/fhd",".webp")

    def register_attachment_parents(self, source, document):
        parts = document.get("primitive", [])
        spine = [p for p in parts if p.get("format") == "spine" and p.get("source")]
        rig_paths = {p["source"]: self.resolve(p["source"], "effect", ".scsp") for p in spine}
        empty = set()
        for name, path in rig_paths.items():
            atlas = _name_paths.read_path(safe_source(self.root, str(PurePosixPath(path).with_suffix(".atlas"))))
            if atlas.is_file() and atlas.stat().st_size == 0:
                empty.add(name)
        if not empty:
            return

        parents = {}
        used = set()
        for part in parts:
            if not part.get("attach"):
                continue
            parent, separator, bone = part["attach"].rpartition("/")
            if not separator or parent not in rig_paths or sum(p["source"] == parent for p in spine) != 1:
                raise ValueError(f"Missing or ambiguous CFX attachment parent: {source}/{part['attach']}")
            if parent not in parents:
                path = _name_paths.read_path(safe_source(self.root, rig_paths[parent]))
                model, audit = decode_scsp(path.read_bytes())
                bones = {b["name"] for b in model["bones"]}
                if not bones or len(bones) != len(model["bones"]):
                    raise ValueError(f"Invalid CFX parent bones: {source}/{parent}")
                if parent in empty:
                    if audit["consumedBytes"] != audit["binaryBytes"] or audit["renderAttachments"]:
                        raise ValueError(f"Incomplete or renderable atlasless CFX parent: {source}/{parent}")
                    skins = model["skins"]
                    layers = skins.values() if isinstance(skins, dict) else (s.get("attachments", {}) for s in skins)
                    if any(layers):
                        raise ValueError(f"Nonempty skin on atlasless CFX parent: {source}/{parent}")
                    spec = next(p for p in spine if p["source"] == parent)
                    clock = {a["name"]: a["duration"] for a in audit["animations"]}
                    clips = spec.get("ani", "").split(",")
                    if any(c not in clock or not math.isfinite(clock[c]) or clock[c] <= 0 for c in clips):
                        raise ValueError(f"Invalid atlasless CFX animation clock: {source}/{parent}")
                parents[parent] = bones
            if bone not in parents[parent]:
                raise ValueError(f"Unknown CFX attachment bone: {source}/{part['attach']}")
            used.add(parent)
        if not empty.issubset(used):
            raise ValueError(f"Atlasless CFX spine without an attachment: {source}/{sorted(empty - used)}")
        for parent in empty:
            self.atlasless_parents[rig_paths[parent]].add(source)

    def direct(self,source):
        path=safe_source(self.root,source)
        if not _name_paths.read_path(path).is_file():raise FileNotFoundError(f"Missing dependency: {source}")
        suffix=path.suffix.lower()
        if suffix not in EXTENSIONS:raise ValueError(f"Dependency type outside allowlist: {source}")
        deps=set()
        if suffix==".scsp":
            atlas=str(PurePosixPath(source).with_suffix(".atlas"))
            if _name_paths.read_path(safe_source(self.root,atlas)).is_file() and _name_paths.read_path(safe_source(self.root,atlas)).stat().st_size>0:deps.add(atlas)
            elif not source.startswith(("camera/","spani/")):raise FileNotFoundError(f"Skeleton atlas missing: {source}")
        elif suffix==".atlas":
            resolved=resolve_atlas(self.root,source)
            if resolved!=source:deps.add(resolved)
            deps.update(p["source"] for p in atlas_pages(self.root,source))
        elif suffix in (".stg",".cfx",".particle",".timeline"):
            document=load_structure(path)
            if suffix==".stg":
                document=reviewed_stage(self.root,source,document)
            self.structures[source]=document
            if suffix==".stg":
                for entity in document["entities"]:
                    kind=entity.get("etty");name=entity.get("source")
                    if kind=="CUTIN" and entity.get("args"):deps.add(self.resolve(entity["args"],"cut/fhd",".webp"))
                    if kind=="MODEL_BODY" and entity.get("model_id"):
                        model=entity["model_id"]
                        deps.add(self.resolve(model,"model",".scsp"))
                        timeline=self.resolve(model,"model",".timeline")
                        if _name_paths.read_path(safe_source(self.root,timeline)).is_file():deps.add(timeline)
                    if kind=="SHAKE" and name:deps.add(self.resolve(name,"camera",".scsp"))
                    elif kind=="NODE_ANI" and name:deps.add(self.resolve(name,"spani",".scsp"))
                    elif name:deps.add(self.resolve(name,"effect",".cfx",source))
                    if entity.get("effect"):deps.add(self.resolve(entity["effect"],"effect",".cfx",source))
                cutin=self.animation_cutin(source,document["entities"])
                if cutin:deps.add(cutin)
            elif suffix==".cfx":
                self.register_attachment_parents(source, document)
                for item in walk(document):
                    if not item.get("source"):continue
                    fmt=item.get("format")
                    extensions={"spine":".scsp","particle":".particle","cfx":".cfx","sprite":".sct","image":".png"}
                    if fmt not in extensions:raise ValueError(f"Unsupported CFX primitive format {fmt}: {source}")
                    deps.add(self.resolve(item["source"],"effect",extensions[fmt]))
            elif suffix==".particle":
                for item in walk(document):
                    if item.get("textureFileName"):deps.add(self.resolve(item["textureFileName"],"particle",".sct"))
            elif suffix==".timeline":
                animations=None
                for skin,clips in document["timeline"].items():
                    for clip,timeline in clips.items():
                        for frame in timeline.get("frames",[]):
                            name=frame.get("param",{}).get("source")
                            if not name:continue
                            function=frame.get("func")
                            if function=="shake":
                                deps.add(self.resolve(name,"camera",".scsp"))
                                continue
                            if function!="effect":continue
                            effect=self.resolve(name,"effect",".cfx")
                            if not _name_paths.read_path(safe_source(self.root,effect)).is_file():
                                if animations is None:
                                    model=safe_source(self.root,str(PurePosixPath(source).with_suffix(".scsp")))
                                    animations=decode_scsp(_name_paths.read_path(model).read_bytes())[0]["animations"]
                                if clip not in animations:
                                    diagnostic={"severity":"info","source":source,
                                        "code":"unused-timeline-dependency-missing",
                                        "message":f"{skin}/{clip} cannot play on the source model: missing {effect}"}
                                    if diagnostic not in self.diagnostics:self.diagnostics.append(diagnostic)
                                    continue
                            deps.add(effect)
        return sorted(deps)

    def include(self,source,character,trail=()):
        if source in trail:raise ValueError("Cyclic dependency: "+" -> ".join(trail+(source,)))
        parents = self.atlasless_parents.get(source)
        if parents:
            if not trail or trail[-1] not in parents:
                raise ValueError(f"Atlasless skeleton requires its verified CFX parent context: {source}")
            self.dependencies.setdefault(source, [])
        if character in self.owners[source]:return
        if source not in self.dependencies:self.dependencies[source]=self.direct(source)
        self.owners[source].add(character)
        for dependency in self.dependencies[source]:self.include(dependency,character,trail+(source,))

    def descendants(self,source):
        result=set()
        def collect(path):
            for child in self.dependencies[path]:
                if child not in result:result.add(child);collect(child)
        collect(source);return sorted(result)

    def build(self,characters,include_banks=True):
        for cid,(hero,_) in characters.items():
            roots=[f"model/{hero}.scsp",portrait_source(cid)]
            roots += [f"stagept/{skill}.stg" for skill in presentation_ids(cid)]
            timeline=f"model/{hero}.timeline"
            if _name_paths.read_path(safe_source(self.root,timeline)).is_file():roots.append(timeline)
            else:self.diagnostics.append({"severity":"info","source":timeline,"code":"timeline-not-provided","message":"Source uses STG and skeleton events independently."})
            roots.extend(SOURCE_VISUALS_BY_CHARACTER.get(cid, ()))
            if include_banks:roots+=selected_banks([cid])
            for source in roots:self.include(source,cid)
        return self


def hash_file(path):
    digest=hashlib.sha256()
    with _name_paths.read_path(path).open("rb") as stream:
        for chunk in iter(lambda:stream.read(1024*1024),b""):digest.update(chunk)
    return digest.hexdigest()


def json_write(path,data):
    _name_paths.write_path(path.parent).mkdir(parents=True,exist_ok=True)
    text=json.dumps(data,ensure_ascii=False,indent=2,allow_nan=False)+"\n"
    if not _name_paths.read_path(path).exists() or _name_paths.read_path(path).read_text(encoding="utf-8")!=text:_name_paths.write_path(path).write_text(text,encoding="utf-8")


def apply_graph_animation_index(source, graph):
    index = GRAPH_ANIMATION_INDEX.get(source)
    if index is None:
        return
    nodes = graph["source"]["entities"]
    if not any(node.get("etty") == "ANI" and "{idx}" in node.get("ani", "") for node in nodes):
        raise ValueError(f"No animation index token in reviewed graph: {source}")
    graph["animationIndex"] = index


def import_assets(source_root,project,ids,include_banks=True):
    characters=select_characters(ids);project=Path(project).resolve();_name_paths.configure_project(project);closure=Closure(source_root).build(characters,include_banks)
    entries=[];conversion_reports={};source_hashes={}
    # Expanding the roster can make an existing dependency shared. Keep its Unity
    # path/address (and GUID) until an explicit migration is performed.
    existing_owners={}
    if (_name_paths.read_path(project/MANIFEST)).is_file():
        for item in json.loads((_name_paths.read_path(project/MANIFEST)).read_text(encoding="utf-8"))["entries"]:
            parts=Path(_name_paths.original_path(project/item["path"])).relative_to(project/RES).parts
            if parts[0]=="Shared":
                owner=Path("Shared")
            elif len(parts)>2 and parts[0]=="Characters" and parts[1] in CHARACTERS:
                owner=Path(*parts[:2])
            else:
                raise ValueError("Invalid existing output owner: " + item["path"])
            if item["source"] in existing_owners and owner!=existing_owners[item["source"]]:
                raise ValueError("Inconsistent existing ownership for " + item["source"])
            existing_owners[item["source"]]=owner
    def entry(source,relative,asset_address,kind,deps,conversion):
        if source not in source_hashes:source_hashes[source]=hash_file(safe_source(closure.root,source))
        source_hash=source_hashes[source]
        entries.append({"source":source,"sourceSha256":source_hash,"path":_name_paths.project_path(project/relative),"address":asset_address,"type":kind,"dependencies":deps,"outputSha256":hash_file(project/relative),"conversion":conversion})
    white_pma = load_white_pma_regions(closure.root, closure.dependencies)
    for source in sorted(closure.dependencies):
        source_path=safe_source(closure.root,source);relative=output_owner_path(source,closure.owners,existing_owners);suffix=source_path.suffix.lower()
        deps=[address(s) for s in closure.dependencies[source]];out=project/relative
        report={"status":"converted"}
        if suffix==".scsp":
            json_relative=relative.with_suffix(".spine.json");summary=convert_scsp(source_path,project/json_relative)
            conversion_reports[source]=summary
            conversion={"status":"converted",**{key:summary[key] for key in (
                "spineVersion","animationCount","binaryBytes","consumedBytes",
                "converterVersion","boneFlipTimelines","curveTimelines")}}
            if summary["spineVersion"]=="2.1.27": conversion["curveSemantics"]="scsp-v2-sentinel/1"
            entry(source,json_relative,address(source)+"/json","spine-json",[],conversion)
            atlas=next((p for p in closure.dependencies[source] if p.endswith(".atlas")),None)
            if not atlas and summary["renderAttachments"]:raise ValueError(f"Bone-only skeleton has render slots without atlas: {source}")
            pages=atlas_pages(closure.root,atlas) if atlas else []
            descriptor={"version":summary["spineVersion"],"jsonAddress":address(source)+"/json","atlasAddress":address(atlas) if atlas else "","pages":[{"name":p["name"],"address":address(p["source"])} for p in pages],"premultipliedAlpha":True,"scale":.01}
            relative=relative.with_suffix(".skeleton.json");json_write(project/relative,descriptor);deps=[address(source)+"/json"]+deps+[address(p["source"]) for p in pages]
            report.update(spineVersion=summary["spineVersion"],animationCount=summary["animationCount"])
        elif suffix==".atlas":
            relative=relative.with_suffix(".atlas.txt");_name_paths.write_path((project/relative).parent).mkdir(parents=True,exist_ok=True)
            resolved=resolve_atlas(closure.root,source);shutil.copyfile(_name_paths.read_path(safe_source(closure.root,resolved)),_name_paths.write_path(project/relative))
            if resolved!=source:report["resolvedAtlas"]=resolved
        elif suffix in (".sct",".sct2"):
            relative=relative.with_suffix(".png");report.update(convert_sct(source_path,project/relative,white_pma_regions=white_pma.get(source)))
        elif suffix in (".cfx",".particle",".timeline"):
            relative=relative.with_suffix(suffix+".json");json_write(project/relative,closure.structures[source])
        elif suffix==".stg":
            relative=relative.with_suffix(".graph.json")
            document=closure.structures[source]
            graph_sources=set(closure.descendants(source))
            for cid in closure.owners[source]:
                model=graph_actor_model(cid,PurePosixPath(source).stem)
                timeline=f"model/{model}.timeline"
                if timeline in closure.dependencies:
                    graph_sources.add(timeline);graph_sources.update(closure.descendants(timeline))
            deps=sorted(set(deps)|{address(p) for p in graph_sources})
            graph={"id":PurePosixPath(source).stem,"sourceFormat":"e7-stg","source":document,"assets":graph_asset_rows(source,graph_sources),"diagnostics":[]}
            if source in GRAPH_REFERENCE_CORRECTIONS:
                graph["sourceReferenceCorrections"]=[{"source":reference,"resolvedSource":target,
                    "graphSourceSha256":GRAPH_REFERENCE_CORRECTION_HASHES[source],
                    "resolvedSourceSha256":GRAPH_REFERENCE_CORRECTION_HASHES[target]}
                    for reference,target in GRAPH_REFERENCE_CORRECTIONS[source].items()]
            if source in closure.graph_additions:graph["additions"]=closure.graph_additions[source]
            apply_graph_animation_index(source, graph)
            json_write(project/relative,graph)
        elif suffix==".webp":
            frames=[]
            with Image.open(_name_paths.read_path(source_path)) as image:
                width,height=image.size
                for i in range(image.n_frames):
                    image.seek(i);frame_relative=relative.parent/(relative.stem+"_frames")/f"{i:04}.png"
                    frame_path=project/frame_relative;_name_paths.write_path(frame_path.parent).mkdir(parents=True,exist_ok=True)
                    # Pillow returns the fully composited frame at seek(), including
                    # the WebP blend/dispose semantics and exact millisecond duration.
                    encoded = io.BytesIO()
                    image.convert("RGBA").save(encoded, format="PNG")
                    frame_bytes = encoded.getvalue()
                    target = _name_paths.write_path(frame_path)
                    if not target.is_file() or target.read_bytes() != frame_bytes:
                        target.write_bytes(frame_bytes)
                    frame_address=address(source)+f"/frame/{i:04}";duration=image.info.get("duration")
                    if duration is None or duration<=0:raise ValueError(f"Invalid WebP duration {source} frame {i}")
                    frames.append({"address":frame_address,"durationSeconds":duration/1000})
                    entry(source,frame_relative,frame_address,"texture",[],{"status":"decoded-frame","frame":i})
            relative=relative.with_suffix(".cutin.json");json_write(project/relative,{"width":width,"height":height,"frames":frames});deps=[f["address"] for f in frames]
            report.update(frameCount=len(frames),durationSeconds=sum(f["durationSeconds"] for f in frames))
        else:
            if suffix==".bank":relative=relative.with_suffix(".bank.bytes")
            _name_paths.write_path((project/relative).parent).mkdir(parents=True,exist_ok=True)
            if not (_name_paths.read_path(project/relative)).exists() or hash_file(source_path)!=hash_file(project/relative):shutil.copyfile(_name_paths.read_path(source_path),_name_paths.write_path(project/relative))
            report={"status":"copied"}
        entry(source,relative,address(source),asset_type(source),deps,report)
        print(f"Imported {source}",flush=True)
    manifest={"schemaVersion":1,"sourceRoot":"SevenEpicRaw","characters":list(characters),"entries":entries,"diagnostics":closure.diagnostics}
    json_write(project/MANIFEST,manifest)
    artifacts=project/".artifacts/character-import"
    json_write(artifacts/"conversion-reports.json",conversion_reports)
    catalog = build_catalog(closure,characters,include_banks)
    json_write(artifacts/"catalog.json",catalog)
    json_write(project/"Config/CharacterAssets/catalog.generated.json",catalog)
    verify_manifest(project,manifest,source_root=closure.root)
    return manifest


def audio_events(document):
    events={}
    section=False
    event=None
    for line in document.splitlines():
        if line=="Events:":
            section=True
            continue
        if not section:continue
        if line and not line[0].isspace():break
        match=re.match(r"^    ([^ ].*?):(?: \[\])?$",line)
        if match:
            event="event:/"+match.group(1).replace("\\","/")
            events[event]=[]
        match=re.match(r"^        - (\S+)\s*$",line)
        if match and event:events[event].append(match.group(1))
    return events


def voice_keys(text):
    return set(re.findall(r"\\(voc_[^\\\s]+)\.wav",text))


def canonical_programmer_key(key):
    return re.sub(r"\((zhs|en|kr|ja|zht|zl)\)$", "", key)


# Explicit source provenance. A spelling match cannot authorize substitution between events.
JAPANESE_PROGRAMMER_ALIASES = {
    'event:/voc/skill/c_dominiel_m_skill_03': (('voc_c2037_skill3_1', 'voc_c2037_skill3_1J'),),
    'event:/voc/skill/c_ken_m_skill_01_01': (('voc_c2047_skill1_1k', 'voc_c2047_skill1_1'), ('voc_c2047_skill1_2k', 'voc_c2047_skill1_2'), ('voc_c2047_skill1_3k', 'voc_c2047_skill1_3'), ('voc_c2047_skill1_4k', 'voc_c2047_skill1_4')),
    'event:/voc/skill/c_ken_m_skill_02': (('voc_c2047_skill2_1', 'voc_c2047_skill2_1J'), ('voc_c2047_skill2_2', 'voc_c2047_skill2_2J'), ('voc_c2047_skill2_3', 'voc_c2047_skill2_3J'), ('voc_c2047_skill2_4', 'voc_c2047_skill2_4J'), ('voc_c2047_skill2_5', 'voc_c2047_skill2_5J')),
    'event:/voc/skill/c_ken_m_skill_03': (('voc_c2047_skill3_1_1k', 'voc_c2047_skill3_1_1'), ('voc_c2047_skill3_1_2', 'voc_c2047_skill3_1_2J'), ('voc_c2047_skill3_1_2k', 'voc_c2047_skill3_1_2J'), ('voc_c2047_skill3_2_1', 'voc_c2047_skill3_2'), ('voc_c2047_skill3_2_1k', 'voc_c2047_skill3_2'), ('voc_c2047_skill3_2_2', 'voc_c2047_skill3_2'), ('voc_c2047_skill3_2_2k', 'voc_c2047_skill3_2')),

    "event:/voc/skill/c_magicbook_fire_c_skill_03": tuple(
        (key, key+"(J)") for key in (f"voc_c4041_skill3_{take}" for take in range(1, 4))),
    "event:/voc/skill/c_pavel_skill_02": (("voc_c1080_skill2_3", "voc_c1080_skill2_3(J)"),),
    "event:/voc/skill/c_luluka_skill_03": tuple(
        (key, key+"(J)") for key in (f"voc_c1082_skill3_{take}" for take in range(1, 4))),
    **{f"event:/voc/skill/c_{model}_skill_03": tuple(
        (f"voc_{cid}_skill3_{take}", f"voc_{cid}_skill3_{take}_1(J)") for take in range(1, 4))
       for model, cid in (("kawana", "c1086"), ("furious", "c1087"))},
    "event:/voc/skill/c_zeno_skill_03": (("voc_c1083_skill3_4_2k", "voc_c1083_skill3_4_2"),),
    "event:/voc/skill/c_schniel_skill_03": tuple(
        (key, key+"(jp)") for key in (f"voc_c1060_skill3_{phase}_{take}" for phase in range(1,4) for take in (1,2))),
    **{f"event:/voc/skill/c_schniel_skill_03_ex{phase}": tuple(
        (key,key+"(jp)") for key in (f"voc_c1060_skill3_s_{phase}_{take}" for take in (1,2))) for phase in range(1,4)},
    "event:/voc/skill/c_tamarinne_skill_02_2": (("voc_c1067_skill3_3_2","voc_c1067_skill3_3_2(J)"),),
    "event:/voc/skill/c_mui_skill_03": tuple(
        (f"voc_c1044_skill3_{phase}_2", f"voc_c1044_skill3_{phase}_1") for phase in range(1, 4)),
    "event:/voc/skill/c_ken_skill_03": tuple(
        (f"voc_c1047_skill3_1_{take}", "voc_c1047_skill3_1") for take in range(1, 4)),
    "event:/voc/skill/c_yupine_skill_02": tuple(
        (f"voc_c1016_skill2_{take}", f"voc_c1016_skill2_{take}_j") for take in range(1, 4)),
}


# B09 ordinary-form Japanese sample identities, verified against their own FMOD event paths.
JAPANESE_PROGRAMMER_ALIASES.update({'event:/voc/skill/c_basar_m_skill_03': (('voc_c2053_skill3_2_1', 'voc_c2053_skill3_2_1(J)'), ('voc_c2053_skill3_2_2', 'voc_c2053_skill3_2_2(J)'), ('voc_c2053_skill3_3_1', 'voc_c2053_skill3_3_1(J)'), ('voc_c2053_skill3_3_2', 'voc_c2053_skill3_3_2(J)')), 'event:/voc/skill/c_onehanded_fire_c_skill_01': (('voc_c4001_skill_1_1', 'voc_c4001_skill1_1'), ('voc_c4001_skill_1_2', 'voc_c4001_skill1_2'), ('voc_c4001_skill_1_3', 'voc_c4001_skill1_3'), ('voc_c4001_skill_1_4', 'voc_c4001_skill1_4')), 'event:/voc/skill/c_onehanded_fire_c_skill_03': (('voc_c4001_skill_3_1_1', 'voc_c4001_skill3_1_1'), ('voc_c4001_skill_3_1_2', 'voc_c4001_skill3_1_2'), ('voc_c4001_skill_3_2_1', 'voc_c4001_skill3_2_1'), ('voc_c4001_skill_3_2_2', 'voc_c4001_skill3_2_2'), ('voc_c4001_skill_3_3_1', 'voc_c4001_skill3_3_1'), ('voc_c4001_skill_3_3_2', 'voc_c4001_skill3_3_2'))})

# B10 aliases proven by the same event, JA sample table and @master JA paths.
JAPANESE_PROGRAMMER_ALIASES.update({'event:/voc/skill/c_bow_dark_c_skill_01': (('voc_c4065_skill_1_1', 'voc_c4065_skill1_1'), ('voc_c4065_skill_1_2', 'voc_c4065_skill1_2'), ('voc_c4065_skill_1_3', 'voc_c4065_skill1_3'), ('voc_c4065_skill_1_4', 'voc_c4065_skill1_4')), 'event:/voc/skill/c_bow_dark_c_skill_02': (('voc_c4065_skill_3_1_1', 'voc_c4065_skill3_1_1'), ('voc_c4065_skill_3_1_2', 'voc_c4065_skill3_1_2'), ('voc_c4065_skill_3_2_1', 'voc_c4065_skill3_2_1'), ('voc_c4065_skill_3_2_2', 'voc_c4065_skill3_2_2'), ('voc_c4065_skill_3_3_1', 'voc_c4065_skill3_3_1'), ('voc_c4065_skill_3_3_2', 'voc_c4065_skill3_3_2'))})

JAPANESE_PROGRAMMER_ALIASES.update({'event:/voc/skill/c_banshee_fire_c_skill_03': (('voc_c4071_skill3_1_2', 'voc_c4071_skill3_1_2(J)'),), 'event:/voc/skill/c_mercedes_a01_skill_03': (('voc_c5004_skill3_3_2', 'voc_c5004_skill3_3_2(j)'),)})

def verified_japanese_aliases(used_events, audio, loaded_keys, source_events):
    aliases = {}
    for event in sorted(JAPANESE_PROGRAMMER_ALIASES.keys() & used_events):
        event_keys = {canonical_programmer_key(key) for key in audio.get(event, ())}
        # @master records locale-specific original file paths for this exact event.
        japanese_files = {path.rsplit("\\", 1)[-1].removesuffix(".wav")
                          for path in source_events.get(event, ()) if re.search(r"\\voc\\ja_[0-9]+\\", path)}
        for requested, sample in JAPANESE_PROGRAMMER_ALIASES[event]:
            if (requested not in event_keys or sample not in event_keys or sample not in loaded_keys or
                    sample not in japanese_files or requested == sample or (event, requested) in aliases):
                raise ValueError(f"Invalid source Japanese alias: {event}: {requested} -> {sample}")
            aliases[event, requested] = sample
    return aliases


def voice_display_key(sample):
    key = re.sub(r"\(([a-z0-9]+)\)$", r"_\1", sample.lower().replace("-", "_"))
    if not re.fullmatch(r"[a-z][a-z0-9_]*", key):
        raise ValueError(f"Unsupported voice localization key spelling: {sample}")
    return "character.voice." + key


def voice_display_keys(samples):
    labels = [voice_display_key(sample) for sample in samples]
    if len(set(labels)) != len(labels):
        raise ValueError(f"Japanese voice localization keys collide: {samples}")
    return labels


# These specialty change models have a single skin despite the base character color in the source table.
BATTLE_SKIN_CHOICES = {
    ("c4071", "model/banshee_fire_c.scsp", "fire"):
        ("3420d24cef25de79bb68d681774b3147446b7ad334f2fca583408843963a0413", "default"),
    ("c4025", "model/axe_dark_c.scsp", "dark"):
        ("911ca6950b1c28ca9966e5b8fa8ef6aeaf521e11899dedc573d404bff272c3e1", "default"),
}

def resolve_battle_skin(cid, source, requested, source_sha, skins):
    if requested in skins:
        return requested
    choice = BATTLE_SKIN_CHOICES.get((cid, source, requested))
    if choice and source_sha == choice[0] and list(skins) == [choice[1]]:
        return choice[1]
    raise ValueError(f"Unresolved battle skin: {cid}/{source}/{requested}")

def apply_reviewed_battle_skin(record, root, model):
    cid = record["id"]
    for owner, source, requested in BATTLE_SKIN_CHOICES:
        if owner != cid:
            continue
        if source != f"model/{model}.scsp":
            raise ValueError(f"Reviewed battle skin refers to a different model: {cid}/{model}")
        data = _name_paths.read_path(safe_source(root, source)).read_bytes()
        decoded, _ = decode_scsp(data)
        skins = decoded["skins"]
        available = list(skins) if isinstance(skins, dict) else [item["name"] for item in skins]
        digest = hashlib.sha256(data).hexdigest()
        record["battleSkin"] = resolve_battle_skin(cid, source, requested, digest, available)
        record["battleSkinSource"] = {"requested": requested, "model": source, "sourceSha256": digest}

def master_character_voices(cid, model, keys, source_events):
    """Only bind direct Japanese character references on the exact model, never a sibling form or skill."""
    prefix = f"event:/voc/character/{model}/"
    allowed = {key for key in keys if key.startswith(f"voc_{cid}_")}
    result = {}
    for event, samples in source_events.items():
        if not event.startswith(prefix):
            continue
        for path in samples:
            match = re.fullmatch(r"assets\\voc\\ja_\d+\\([^\\]+)\.wav", path)
            if not match or match[1] not in allowed:
                continue
            key = match[1]
            if result.setdefault(key, event) != event:
                raise ValueError(f"Ambiguous Japanese character voice: {key}")
    return result


def build_catalog(closure,characters,include_banks):
    voice_tables = {}
    for bank in sorted({japanese_bank(cid) for cid in characters}):
        table = safe_source(closure.root, str(PurePosixPath(bank).with_suffix(".yml")))
        voice_tables[bank] = (table, voice_keys(_name_paths.read_path(table).read_text(encoding="utf-8-sig")))
    loaded_keys = {key for _, keys in voice_tables.values() for key in keys}
    event_text=_name_paths.read_path(safe_source(closure.root,"sound/voc.event.yml")).read_text(encoding="utf-8-sig")
    voice_events={}
    audio=audio_events(event_text)
    for event,keys in audio.items():
        for key in keys:voice_events.setdefault(key,event)
    for name in ("sfx1","gerneal"):
        document=_name_paths.read_path(safe_source(closure.root,f"sound/{name}.yml")).read_text(encoding="utf-8-sig")
        for event,keys in audio_events(document).items():
            audio.setdefault(event,[]).extend(keys)
    # c5050's character events are present in the master, absent from voc.event.yml.
    source_events = {}
    if "c5050" in characters:
        source_events = audio_events(_name_paths.read_path(safe_source(closure.root,"sound/@master.yml")).read_text(encoding="utf-8-sig"))
    records=[]
    used_events=set()
    for cid,(hero,name) in characters.items():
        bank = japanese_bank(cid)
        keys=sorted(key for key in voice_tables[bank][1] if key.startswith(f"voc_{cid}_"))
        timeline=f"model/{hero}.timeline"
        if cid in REVIEWED_CHARACTER_MODELS:
            keys = [key for key in keys if not re.match(rf"voc_{cid}_s[0-9]+_", key)]
        if cid == "c5050":
            recovered = master_character_voices(cid, hero, keys, source_events)
            for key, event in recovered.items():
                if voice_events.setdefault(key, event) != event:
                    raise ValueError(f"Conflicting Japanese character voice: {key}")
        labels = voice_display_keys(keys)
        voices=[{"id":key,"audioTableKey":key,"eventPath":voice_events.get(key,""),"displayNameKey":label} for key,label in zip(keys,labels)]
        skills=[]
        forms=[]
        models_by_skill={}
        for status,(model,actions) in STATUS_FORMS.get(cid,{}).items():
            body=f"model/{model}.scsp"
            if cid not in closure.owners[body]:
                raise ValueError(f"Status form is not referenced by this character's graph: {cid}/{body}")
            model_address=address(body)
            form_timeline=f"model/{model}.timeline"
            forms.append({"status":status,"modelAddress":model_address,
                          "timelineAddress":address(form_timeline) if form_timeline in closure.dependencies else "", "skin":"default"})
            models_by_skill.update({action:model_address for action in actions})
        labels_by_skill={graph:f"character.{hero}.skill{slot}" for slot,graph in primary_graphs(cid).items()}
        labels_by_skill.update(EXTRA_SKILL_GRAPHS.get(cid,{}))
        for skill,display_key in labels_by_skill.items():
            effect=f"event:/skill/{skill}"
            voice=f"event:/voc/skill/{skill}"
            call=f"{voice}_c"
            answer=f"{voice}_a"
            skills.append({"id":skill,"displayNameKey":display_key,
                "graphAddress":address(f"stagept/{skill}.stg"),"eventPath":effect if audio.get(effect) else "",
                "voiceEventPath":voice if audio.get(voice) else "",
                "dualCallVoiceEventPath":call if audio.get(call) else "",
                "dualAnswerVoiceEventPath":answer if audio.get(answer) else ""})
            if skill in models_by_skill:skills[-1]["modelAddress"]=models_by_skill[skill]
            used_events.update((effect,voice,call,answer))
        used_events.update(voice["eventPath"] for voice in voices)
        records.append({"id":cid,"name":name,"displayNameKey":f"character.{hero}.name",
            "battleSkeletonAddress":address(f"model/{hero}.scsp"),"portraitSkeletonAddress":address(portrait_source(cid)),
            "voiceBankAddress":address(bank) if include_banks else "",
            "timelineAddress":address(timeline) if timeline in closure.dependencies else "","voices":voices,"skills":skills})
        apply_reviewed_battle_skin(records[-1], closure.root, hero)
        # Explicit native public entrypoints disambiguate shared graphs from residual inspection graphs.
        if cid in {"c3041","c3042","c3043","c3044","c3045","c3051","c3052","c3053","c3054","c3055"} | {'c3061','c3062','c3063','c3064','c3065','c3071','c3072','c3073','c3074','c3075'} | REVIEWED_CHARACTER_MODELS.keys():
            records[-1]["publicPrimaryGraphs"]={str(slot):graph for slot,graph in primary_graphs(cid).items()}
        if forms:records[-1]["statusForms"]=forms
    if include_banks and not source_events and JAPANESE_PROGRAMMER_ALIASES.keys() & used_events:
        source_events = audio_events(_name_paths.read_path(safe_source(closure.root,"sound/@master.yml")).read_text(encoding="utf-8-sig"))
    aliases = verified_japanese_aliases(used_events, audio, loaded_keys, source_events) if include_banks else {}
    requested = {(event, canonical_programmer_key(key))
        for event in used_events for key in audio.get(event,()) if key.startswith("voc_")}
    missing = {key for event, key in requested if aliases.get((event, key), key) not in loaded_keys}
    if missing and include_banks:
        loaded_tables = {table for table, _ in voice_tables.values()}
        for table in sorted(_name_paths.logical_glob(next(iter(loaded_tables)).parent, "*.audio_ja.yml", False)):
            if table in loaded_tables:continue
            unloaded=missing & voice_keys(_name_paths.read_path(table).read_text(encoding="utf-8-sig"))
            if unloaded:
                raise ValueError(f"Japanese programmer keys require bank {table.name}: {', '.join(sorted(unloaded))}")
    catalog = {"schemaVersion":1,"characters":records,"sharedBanks":[address(p) for p in selected_banks(characters)] if include_banks else [],
        "missingJapaneseProgrammerKeys":sorted(missing) if include_banks else []}
    if aliases:
        catalog["japaneseProgrammerAliases"] = [
            {"eventPath": event, "requestedKey": requested, "audioTableKey": sample}
            for (event, requested), sample in sorted(aliases.items())]
    return catalog


def verify_manifest(project,manifest,source_root=None):
    project=Path(project).resolve();_name_paths.configure_project(project);addresses=set();source_hashes={}
    for item in manifest["entries"]:
        if item["address"] in addresses:raise ValueError("Duplicate asset address "+item["address"])
        addresses.add(item["address"])
        conversion=item.get("conversion",{})
        if item.get("type")=="spine-json" and conversion.get("spineVersion")=="2.1.27":
            if conversion.get("curveSemantics")!="scsp-v2-sentinel/1" or not isinstance(conversion.get("curveTimelines"),dict):
                raise ValueError("Missing SCSP v2 curve audit; reimport source: "+item["path"])
        output=_name_paths.read_path(project/item["path"]).resolve()
        if not output.is_relative_to(_name_paths.read_path(project/RES).resolve()):raise ValueError("Manifest output outside Res")
        if hash_file(output)!=item["outputSha256"]:raise ValueError("Output hash mismatch: "+item["path"])
        if source_root:
            if item["source"] not in source_hashes:source_hashes[item["source"]]=hash_file(safe_source(Path(source_root),item["source"]))
            if source_hashes[item["source"]]!=item["sourceSha256"]:raise ValueError("Source hash mismatch")
    for item in manifest["entries"]:
        for dep in item["dependencies"]:
            if dep not in addresses:raise ValueError("Unresolved address "+dep)


if __name__=="__main__":
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--source",type=Path,default=None);parser.add_argument("--project",type=Path,default=Path(__file__).resolve().parents[2])
    parser.add_argument("--characters",nargs="+",default=list(CHARACTERS));parser.add_argument("--closure-only",action="store_true");parser.add_argument("--no-banks",action="store_true");parser.add_argument("--verify",action="store_true")
    args=parser.parse_args()
    if args.source is None: args.source = SourceOrigins().resolve("SevenEpicRaw")
    _name_paths.configure_project(args.project)
    if args.verify:
        verify_manifest(args.project,json.loads((_name_paths.read_path(args.project/MANIFEST)).read_text(encoding="utf-8")),args.source);print("Manifest verified")
    elif args.closure_only:
        closure=Closure(args.source).build(select_characters(args.characters),not args.no_banks)
        print(json.dumps({"assets":len(closure.dependencies),"shared":sum(len(v)>1 for v in closure.owners.values()),"types":dict(Counter(PurePosixPath(p).suffix for p in closure.dependencies)),"sources":sorted(closure.dependencies),"diagnostics":closure.diagnostics},ensure_ascii=False,indent=2))
    else:import_assets(args.source,args.project,args.characters,not args.no_banks)
