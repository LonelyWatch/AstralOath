"""从项目已审核的明文怪物记录生成五系副本首领。外部文件只会读取四张显式选择的回合头像。"""
from pathlib import Path
import argparse
import hashlib
import json
import re
import sys

from CompileMonsters import effect
from ImportMonsters import ROOT, OUTPUT, plan_sources, write_meta, write_json

sys.path.insert(0, str(ROOT / 'Tools'))
from SourceOrigins import SourceOrigins

CONFIG = ROOT / 'Config/Monsters'
ART = ROOT / OUTPUT
SPEC = CONFIG / 'SpiritBosses.json'


# path 为已知 JSON 文件 Path。返回 dict，读取配置或项目明文来源记录。
def read(path):
    return json.loads(path.read_text(encoding='utf-8-sig'))


# proof 是原怪物明文来源记录，spec 为项目首领配置，art 为 ID 到素材的映射。返回 dict，同步服务端与客户端的怪物战斗规则。
def catalog(proof, spec, art):
    if spec['schemaVersion'] != 1 or proof['sourcePins'].get(spec['source']) != spec['sourceSha256']:
        raise ValueError('请先重新核对副本首领的原技能来源版本')
    base = spec['ruleTemplate']
    if base != 'spirit_d_b_mon1' or len(spec['bosses']) != 4:
        raise ValueError('首领配置必须包含一个暗祭坛模板和四种项目首领')
    budget = spec['summonBudget']
    levels = [r['level'] for r in budget['anchors']]
    if (budget['id'] != 'normal' or budget['levelPolicy'] != 'clamp' or not 1 <= len(levels) <= 32 or
            levels != sorted(set(levels)) or levels[0] < 1 or levels[-1] > 10000):
        raise ValueError('召唤物预算的等级锚点必须在有效范围内递增')
    skills, effects, definitions = {}, [], []
    for item in proof['skills']:
        if item['skillId'] not in skills:
            skills[item['skillId']] = item['compiledSkill']
            effects.extend(item['effects'])
    immune = proof['immuneSourceGroup']['cs'].split(',')
    for m in proof['sourceCharacters']:
        if m['skill_immune'] and m['skill_immune'] != proof['immuneSourceSkill']['id']:
            raise ValueError('未核验的基础怪物免疫规则 ' + m['skill_immune'])
        ids = [p['skillId'] for p in proof['skills'] if p['monsterId'] == m['id']]
        definitions.append(dict(id=m['id'], nameKey=m['name'], formId='ordinary', presentationId=m['model_id'],
                                element=m['ch_attribute'], skillIds=ids, hiddenSkillIds=[],
                                immuneStatusIds=immune if m['skill_immune'] else []))
    template = next(d for d in definitions if d['id'] == base)
    slow = next(e for e in effects if e['skillId'] == 'ms_skel_w_2' and e['status'] == 'SpeedDown')
    passive = next(e for e in effects if e['skillId'] == template['skillIds'][2])
    for b in spec['bosses']:
        mid = b['id']
        if mid not in art or not mid.startswith('spirit_'):
            raise ValueError('首领未绑定精灵模型 ' + mid)
        for field, limit in [('attackRateBp', 1000000), ('penetrationBp', 10000)]:
            if len(b[field]) != 2 or any(type(v) is not int or not 0 <= v <= limit for v in b[field]):
                raise ValueError('技能倍率或穿透超出战斗范围 ' + mid)
        if 'summon' in b and b['summon'] not in {m['id'] for m in proof['sourceCharacters'] if m['id'] != base}:
            raise ValueError('召唤对象必须是已验证的普通怪物 ' + mid)
        if 'readinessHits' in b or 'readinessDropBp' in b:
            hits, drop = b.get('readinessHits'), b.get('readinessDropBp')
            if (type(hits) is not int or type(drop) is not int or not 1 <= hits <= 5 or
                    not 1 <= drop <= 10000 or 'summon' in b):
                raise ValueError('降条判定须对应来源槽位，且不可叠用召唤分支 ' + mid)
        model = art[mid]
        ids = b['skills']
        if ids != [model['sourceCharacter'][f'skill{i}'] for i in (1, 2, 3)]:
            raise ValueError('技能顺序与原首领身份不符 ' + mid)
        definitions.append(dict(template, id=mid, nameKey=model['nameKey'], element=model['element'],
                                presentationId=model['sourceCharacter']['model_id'], skillIds=ids))
        for i, sid in enumerate(ids):
            action = next(s for s in model['skills'] if s['id'] == sid)
            row = dict(skills[template['skillIds'][i]], id=sid, heroId=mid, nameKey=action['nameKey'],
                       presentationId=action['presentationId'])
            if sid in skills or action['passive'] != (i == 2) or action['cooldownTurns'] != row.get('cooldownTurns', 0):
                raise ValueError('首领技能重复或动作和冷却不符 ' + sid)
            skills[sid] = row
            if i == 2:
                effects.append(dict(passive, id=sid+'.1', skillId=sid))
            else:
                row.update(attackRateBp=b['attackRateBp'][i], defensePenetrationBp=b['penetrationBp'][i])
                effects.append(effect(sid, 1, 'damage'))
        if b.get('slow'):
            effects.append(dict(slow, id=ids[0]+'.2', skillId=ids[0]))
        if b.get('summon'):
            for order in (2, 3):
                effects.append(effect(ids[1], order, 'monster_summon', b['summon'], 'self', phase='after_attack'))
        for hit in range(b.get('readinessHits', 0)):
            effects.append(effect(ids[1], hit+2, 'reduce_readiness', value=b['readinessDropBp'], phase='after_hit'))
    units = {e['status'] for e in effects if e['operation'] == 'monster_summon'}
    if not units.issubset(art) or set(art) != {d['id'] for d in definitions} or len(art) != len(definitions):
        raise ValueError('怪物身份、召唤对象与素材白名单不一致')
    if {d['element'] for d in definitions if d['id'].startswith('spirit_')} != {'fire','ice','wind','light','dark'}:
        raise ValueError('五种首领属性未齐全')
    summons = [dict(id=mid, definitionId=mid, rank='Normal', levelOffset=0, statProfileId='normal') for mid in sorted(units)]
    return dict(schemaVersion=1, definitions=definitions, skills=list(skills.values()), effects=effects,
                summons=summons, statProfiles=[budget])


# source 是可选只读来源根，check 表示只检查。返回 None，核对头像、动作、来源、显示文本并生成客户端和服务端文件。
def generate(source, check):
    spec, manifest = read(SPEC), read(ART / 'MonsterArt.json')
    art = {m['id']: m for m in manifest['monsters']}
    selection = read(CONFIG / 'Selection.json')
    if (len(art) != len(manifest['monsters']) or list(art) != selection['monsterIds'] or
            set(selection['playableMonsterIds']) | {b['id'] for b in spec['bosses']} != set(art)):
        raise ValueError('项目副本身份与素材候选名单不匹配')
    rules = catalog(read(CONFIG / 'SourceRules.json'), spec, art)
    texts = read(ART / 'MonsterText.json')
    messages = {m['key']: m['zhCn'] for m in texts['messages']}
    texts['sources'] = [s for s in texts['sources'] if s['displayOrigin'] != 'project-spirit-boss']
    assets = {a['address']: a for a in manifest['assets']}
    images = []
    for b in spec['bosses']:
        m = art[b['id']]
        character = m['sourceCharacter']
        face = character['face_id']
        if not re.fullmatch(r'm918[1-4]', face):
            raise ValueError('未批准的头像 ' + face)
        name = 'face/' + face + '_su.png'
        image = plan_sources([name], {})[0]
        path = ROOT / image['path']
        origin = 'SevenEpicRaw/' + name
        raw = SourceOrigins(ROOT).resolve(origin, source).read_bytes() if source else path.read_bytes()
        sha = hashlib.sha256(raw).hexdigest()
        if not raw.startswith(b'\x89PNG\r\n\x1a\n') or (not source and assets[image['address']]['sourceSha256'] != sha):
            raise ValueError('头像格式或原文件摘要错误 ' + name)
        image.update(sourceId=origin, sourceSha256=sha, sourceBytes=len(raw), dependencies=[], outputSha256=sha)
        assets[image['address']] = image
        images.append((path, raw, name))
        m.update(playable=True, turnPortrait=name, turnPortraitAddress=image['address'],
                 immunities=art[spec['ruleTemplate']]['immunities'])
        # 保留未启用的原技能元数据，项目的三技能版本不展示尚未接入的原状态或额外被动。
        original = m.setdefault('sourceSkills', m['skills'])
        for row in original[:3]:
            addresses = [row['iconAddress']] + ([] if row['passive'] else [row['graphAddress']])
            if any(a not in assets or not (ROOT/assets[a]['path']).is_file() for a in addresses):
                raise ValueError('实际技能演出或图标未导入 ' + row['id'])
        m['skills'] = [dict(next(s for s in original if s['id'] == sid),
                            relatedStatusIds=['204'] if i == 0 and b.get('slow') else [])
                       for i, sid in enumerate(b['skills'])]
        timeline = read(ROOT / assets[m['timelineAddress']]['path'])
        bones = {bone['name'] for bone in read(ROOT / assets[m['modelAddress']+'/json']['path'])['bones']}
        idle = []
        for frame in timeline['timeline']['default']['idle']['frames']:
            p = frame['param']
            if p == {'location': 5, 'scale': 1}:
                continue  # 火焰待机末尾无来源的占位帧。
            vfx = 'effect/' + p['source'] + '.cfx'
            bone = p.get('locationBone', 'root')
            if (frame['func'] != 'effect' or p['location'] != 1 or bone not in bones or
                    vfx not in assets[m['timelineAddress']]['dependencies']):
                raise ValueError('待机挂点或特效依赖缺失 ' + vfx)
            idle.append(dict(source=vfx, bone=bone, offset={'x':p.get('x',0),'y':p.get('y',0)},
                             scale=p.get('scale',1), sortingOrder=p.get('z',0), loop=True))
        m.update(idleEffects=idle, idleAnimations=['idle'])
        localized = {m['nameKey']:b['name'], character['2line']:b['intro'], character['story']:b['story']}
        passive = art[spec['ruleTemplate']]['skills'][2]
        actions = b['actions'] + [[messages[passive['nameKey']], messages[passive['descriptionKey']]]]
        for skill, (title, detail) in zip(m['skills'], actions, strict=True):
            localized[skill['nameKey']] = title
            localized[skill['descriptionKey']] = detail
        for key, value in localized.items():
            messages[key] = value
            texts['sources'].append(dict(key=key, sourceId='Config/Monsters/SpiritBosses.json#'+m['id'],
                                         text=value, displayOrigin='project-spirit-boss'))
    manifest['assets'] = sorted(assets.values(), key=lambda a:a['source'])
    texts['messages'] = [dict(key=k, zhCn=v) for k,v in sorted(messages.items())]
    for path, raw, name in images:
        meta = path.with_name(path.name+'.meta')
        if check:
            if path.read_bytes() != raw or not meta.exists():
                raise ValueError('回合头像或元数据缺失 ' + name)
        else:
            if not path.is_file() or path.read_bytes() != raw:
                path.write_bytes(raw)
            write_meta(meta, name, texture=True, sprite=True)
    for path, value in [(CONFIG/'Catalog.json',rules), (ART/'MonsterRules.json',rules),
                        (ART/'MonsterText.json',texts), (ART/'MonsterArt.json',manifest)]:
        if check:
            if read(path) != value:
                raise ValueError('请更新副本首领生成物 ' + path.name)
        else:
            write_json(path, value)
    print('首领与怪物核对完成', len(rules['definitions']), '个定义', len(rules['skills']), '个技能')


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--source')
    parser.add_argument('--check', action='store_true')
    args = parser.parse_args()
    generate(args.source, args.check)
