"""从已审定的属性预算和本期怪物目录生成副本敌阵，不改动关卡经济。"""
import hashlib
import json
from copy import deepcopy
from pathlib import Path

from EnemyConfig import STAT_BOUNDS, validate_enemies

ROOT = Path(__file__).resolve().parents[2]


# result 为历史敌阵 dict，stages 为现行关卡 list[dict]。返回 None，追加独立模板与阵型，绝不复用原关卡的可变节点。
def add_artifact_waves(result, stages):
    selected = [s for s in stages if s['typeId'] == 'artifact_stone']
    if not selected:
        return
    ids = ['artifact_stone_' + suffix for suffix in ('starter', '1', '10', '20', '30', '40', '50', '60')]
    if sorted(s['difficulty'] for s in selected) != list(range(8)) or any(
            s['id'] != ids[s['difficulty']] or s['enemyRef'] != s['id'] for s in selected):
        raise ValueError('Expected eight stable artifact stone identities with matching enemy references.')
    formations = {row['id']: row for row in result['formations']}
    templates = {row['id']: row for row in result['templates']}
    by_tier = {(s['typeId'], s['difficulty']): formations[s['enemyRef']] for s in stages
               if s['typeId'] in ('gold', 'equipment_stone')}
    for tier, ident in enumerate(ids):
        # 沿用光精灵与金币关的首波守卫。取两类未折减的同档守卫预算均值，后续再统一处理援军和倍率。
        formation = deepcopy(by_tier['gold', tier])
        formation['id'] = ident
        for wave in formation['waves']:
            template = deepcopy(templates[wave['units'][0]['templateRef']])
            rank = 'boss' if wave['isBoss'] else 'normal'
            template['id'] = f'tier_{tier}_{rank}_8'
            if not wave['isBoss']:
                other = by_tier['equipment_stone', tier]['waves'][0]['units'][0]['templateRef']
                for key, value in templates[other]['stats'].items():
                    template['stats'][key] = (template['stats'][key] + value + 1) // 2
            result['templates'].append(template)
            for unit in wave['units']:
                unit['templateRef'] = template['id']
        result['formations'].append(formation)


# catalog 和 monsters 是关卡和怪物目录字典，tuning 是可选的阵容与属性倍率字典。返回 dict，含正式敌阵和数值模板。
def compose(catalog, monsters, tuning=None):
    from BuildSeed import before_bosses
    if tuning is None:
        tuning = json.loads((ROOT / 'Config/Dungeons/BossWaves.json').read_text(encoding='utf-8'))
    if (set(tuning) != {'statPercent', 'rosters'} or type(tuning['statPercent']) is not int or
            tuning['statPercent'] <= 0 or not isinstance(tuning['rosters'], dict)):
        raise ValueError('Expected a positive integer statPercent and a roster map.')
    rosters = tuning['rosters']
    spirits = json.loads((ROOT / 'Config/Monsters/SpiritBosses.json').read_text(encoding='utf-8'))
    bosses = {row['id'] for row in spirits['bosses']} | {spirits['ruleTemplate']}
    types = {s['typeId'] for s in catalog['stages']}
    # 092 和 096 的历史目录仍只有七类。只允许完整旧目录忽略后加的神器本。
    if len(catalog['stages']) == 56 and 'artifact_stone' not in types and len(catalog['types']) == 7:
        rosters = {key: row for key, row in rosters.items() if key != 'artifact_stone'}
    if set(rosters) != types:
        raise ValueError('Every dungeon type must specify a boss.')
    for key, row in rosters.items():
        if not isinstance(row, dict) or not isinstance(row.get('boss'), str) or row['boss'] not in bosses:
            raise ValueError(f'Invalid boss identity: {key}')
        if (set(row) != {'boss', 'guards', 'strengthPct'} or not isinstance(row['guards'], list) or
                len(row['guards']) != 3 or any(not isinstance(u, str) or u in bosses for u in row['guards']) or
                not isinstance(row['strengthPct'], list) or len(row['strengthPct']) != 7 or
                any(type(n) is not int or n <= 0 for n in row['strengthPct'])):
            raise ValueError(f'Invalid guard or difficulty settings: {key}')
    result, _ = before_bosses()
    add_artifact_waves(result, catalog['stages'])
    result['definitions'] = [
        dict(id=row['id'], definitionId=row['id'], nameKey=row['nameKey'], formId=row['formId'],
             presentationId=row['presentationId'], element=row['element'].capitalize(), skillIds=row['skillIds'])
        for row in monsters['definitions']]
    result['provenance'].update(
        balance='Project budgets based on the dark Spirit per-tier baseline. Later guard waves share a reduced budget.',
        presentation='Five Spirit bosses and the selected skeleton/candle guards use independent monster definitions.',
        waveReference='Video 2026-12-10 21-55-49 at 12:00-13:30 shows one guard wave and a dark boss. '
                      'The project adds a guard wave for stages unlocked at rank 40 and above.',
        summoning='Summons follow the monster catalog. No wave grants intermediate rewards.')
    formations = {row['id']: row for row in result['formations']}
    templates = {row['id']: row for row in result['templates']}
    dark = {s['difficulty']: formations[s['enemyRef']]['waves'][-1]['units'][0]['templateRef']
            for s in catalog['stages'] if s['typeId'] == 'equipment_stone'}
    budgets = {tier: dict(templates[key]['stats']) for tier, key in dark.items()}
    for stage in catalog['stages']:
        roster = rosters[stage['typeId']]
        waves = formations[stage['enemyRef']]['waves']
        normal = waves[0]['units'][0]['templateRef']
        leader = waves[-1]['units'][0]
        leader['definitionRef'] = roster['boss']
        tier = stage['difficulty']
        # 同档暗首领作为预算基线。按攻击形态和破防强度调整攻击，生命只跟进一半，入门保留裸装预算。
        stats = templates[leader['templateRef']]['stats']
        stats.update(budgets[tier])
        if tier:
            strength = roster['strengthPct'][tier - 1]
            stats['attack'] = (stats['attack'] * strength + 50) // 100
            stats['maxHealth'] = (stats['maxHealth'] * (strength + 100) + 100) // 200
        if stage['unlockRank'] >= 40:
            waves.insert(1, dict(id='reinforcements', isBoss=False, units=[
                dict(slot=i, definitionRef=mid, templateRef=normal) for i, mid in enumerate(roster['guards'], 1)]))
            guard = templates[normal]['stats']
            guard['attack'] = guard['attack'] * 72 // 100
            guard['maxHealth'] = guard['maxHealth'] * 65 // 100
    # 所有波次完成预算分配后，按模板只计算一次，避免入门共享模板及两波共用守卫重复加成。
    for template in result['templates']:
        stats = template['stats']
        for key, (minimum, maximum) in STAT_BOUNDS.items():
            stats[key] = max(minimum, min(maximum, (stats[key] * tuning['statPercent'] + 50) // 100))
    errors = validate_enemies(result, monster_catalog=monsters)
    if errors:
        raise ValueError('; '.join(errors))
    return result


# 无参数，返回 None。只写配置生成物和本地校验收据，源目录、经验及掉落保持原样。
def main():
    source = ROOT / 'Config/Dungeons/Catalog.json'
    target = source.with_name('Enemies.json')
    catalog = json.loads(source.read_text(encoding='utf-8'))
    monsters = json.loads((ROOT / 'Config/Monsters/Catalog.json').read_text(encoding='utf-8'))
    result = compose(catalog, monsters)
    target.write_text(json.dumps(result, ensure_ascii=False, indent=2) + '\n', encoding='utf-8', newline='\n')
    receipt = dict(stages=len(result['formations']), waves=sum(len(f['waves']) for f in result['formations']),
                   definitions=len(result['definitions']),
                   distinctBosses=len({f['waves'][-1]['units'][0]['definitionRef'] for f in result['formations']}),
                   catalogSha256=hashlib.sha256(source.read_bytes()).hexdigest(),
                   enemiesSha256=hashlib.sha256(target.read_bytes()).hexdigest())
    output = ROOT / '.artifacts/DungeonBoss/EnemyAuthor.json'
    output.parent.mkdir(parents=True, exist_ok=True)
    output.write_text(json.dumps(receipt, indent=2) + '\n', encoding='utf-8')
    print(json.dumps(receipt))


if __name__ == '__main__':
    main()
