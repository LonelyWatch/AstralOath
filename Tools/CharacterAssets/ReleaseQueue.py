"""Read the pinned Global release timeline and compare it to the playable roster."""

import argparse
import csv
from collections import Counter
from datetime import date
import json
from pathlib import Path
import re
import sys


ROOT = Path(__file__).resolve().parents[2]
TIMELINE = ROOT / 'Config/HeroRelease/Timeline.json'
SOURCE = ROOT / 'Config/Tables/battle_heroes.csv'
BATTLE = ROOT / 'Assets/Game/Modules/BattleScene/Configs/BattleCatalog.json'
ID_PATTERN = re.compile(r'c[0-9]{4}')


def order_key(hero):
    return hero.get('releasedUtc') or hero['knownByUtc'], hero['id']


def read_data():
    timeline = json.loads(TIMELINE.read_text(encoding='utf-8'))
    heroes = timeline['heroes']
    by_id = {hero['id']: hero for hero in heroes}
    if len(by_id) != len(heroes) or heroes != sorted(heroes, key=order_key):
        raise ValueError('Timeline contains duplicates or is out of order.')
    as_of = date.fromisoformat(timeline['asOfUtc'])
    for hero in heroes:
        if (not ID_PATTERN.fullmatch(hero['id']) or hero['stars'] not in (3, 4, 5)
                or not all(hero.get(key) for key in ('nameZh', 'nameEn', 'source'))
                or bool(hero.get('releasedUtc')) == bool(hero.get('knownByUtc'))
                or date.fromisoformat(order_key(hero)[0]) > as_of):
            raise ValueError(f"Invalid Global timeline row {hero['id']}.")
    with SOURCE.open(encoding='utf-8-sig', newline='') as stream:
        configured = {row['id']: int(row['baseStars']) for row in csv.DictReader(stream)}
    battle = {row['id']: row['baseStars'] for row in json.loads(BATTLE.read_text(encoding='utf-8-sig'))['heroes']}
    if battle != configured:
        raise ValueError('Battle source and playable catalog differ. Rebuild the battle catalog.')
    for hero_id, stars in battle.items():
        if hero_id not in by_id or by_id[hero_id]['stars'] != stars:
            raise ValueError(f'Different Global roster identity or original grade for {hero_id}.')
    cutoff = by_id.get(timeline['cutoffId'])
    if timeline['cutoffId'] and (cutoff is None or not cutoff.get('releasedUtc')):
        raise ValueError('Configured cutoff must be a hero with a release date.')
    return timeline, configured, cutoff


def describe(hero):
    label = hero.get('releasedUtc') or f"截至 {hero['knownByUtc']} 已列名，日序待考"
    if hero['precision'] == 'indexed':
        label += '（索引日期）'
    return f"- {label} · {hero['stars']} 星 · {hero['nameZh']} / {hero['nameEn']} (`{hero['id']}`)"


def markdown(timeline, configured, cutoff):
    heroes = timeline['heroes']
    cutoff_date = cutoff['releasedUtc'] if cutoff else timeline['asOfUtc']
    before = [hero for hero in heroes if order_key(hero)[0] < cutoff_date]
    missing = [hero for hero in before if hero['id'] not in configured]
    boundary = [hero for hero in heroes if order_key(hero)[0] == cutoff_date]
    hidden = [hero for hero in heroes if order_key(hero)[0] > cutoff_date and hero['id'] in configured]
    grades = Counter(hero['stars'] for hero in missing)
    lines = [
        '# 国际服英雄缺失名单', '',
        f"快照截至 {timeline['asOfUtc']}。以国际服时间线比对项目战斗源表和运行目录。",
        f'分界前有 {len(before)} 名，项目已配置 {len(before) - len(missing)} 名，缺 {len(missing)} 名。'
        f'缺失包括 3 星 {grades[3]} 名、4 星 {grades[4]} 名、5 星 {grades[5]} 名。', '',
        '日期以 UTC 日历为口径。早期仅有名录证据的角色保留时间范围，同批或同日使用配置 ID 稳定排序。',
        '转职、同名异形态各以独立 ID 核对。', '',
        f'## 分界前缺失 · {len(missing)} 名', '', *map(describe, missing), '',
        '## 分界当天', '',
        *(describe(hero) + (' · 项目已配置' if hero['id'] in configured else ' · 项目缺失') for hero in boundary), '',
        f'## 项目已配置且暂时隐藏 · {len(hidden)} 名', '', *map(describe, hidden), '',
        '[完整英雄时间线](Timeline.json) · [来源、开启规则与更新方式](README.md)', '',
    ]
    return '\n'.join(lines)


def export_csv(path, timeline, configured, cutoff):
    path.parent.mkdir(parents=True, exist_ok=True)
    with path.open('w', encoding='utf-8-sig', newline='') as stream:
        writer = csv.writer(stream)
        writer.writerow(('序号', '英雄 ID', '中文', '英文', '初始星级', '推出 UTC 日期', '最迟列名日期', '日期证据', '项目配置', '开放范围', '来源'))
        for i, hero in enumerate(timeline['heroes'], start=1):
            open_date = not cutoff or order_key(hero)[0] <= cutoff['releasedUtc']
            writer.writerow((i, hero['id'], hero['nameZh'], hero['nameEn'], hero['stars'], hero.get('releasedUtc'),
                             hero.get('knownByUtc'), hero['precision'], '已配置' if hero['id'] in configured else '缺失',
                             '分界内' if open_date else '分界后', hero['source']))


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--csv', type=Path, help='Also export the complete lineup in release order.')
    parser.add_argument('--output', type=Path, help='Write the missing list as Markdown. Defaults to stdout.')
    args = parser.parse_args()
    timeline, configured, cutoff = read_data()
    report = markdown(timeline, configured, cutoff)
    if args.csv:
        export_csv(args.csv, timeline, configured, cutoff)
    if args.output:
        args.output.write_text(report, encoding='utf-8', newline='\n')
    else:
        sys.stdout.write(report)


if __name__ == '__main__':
    main()
