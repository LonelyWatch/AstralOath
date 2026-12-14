"""Compile the one-time MySQL defaults from observed costs and the project's matching battle rules."""
# AstralOath naming I/O boundary
import importlib.util as __names_import
import pathlib as __names_pathlib
import sys as __names_sys
__names_file = (__names_pathlib.Path(__file__).resolve().parent / '../CharacterAssets/NamePaths.py').resolve()
__name_paths = __names_sys.modules.get('astraloath_name_paths')
if __name_paths is None or __names_pathlib.Path(__name_paths.__file__).resolve() != __names_file:
    __names_spec = __names_import.spec_from_file_location('astraloath_name_paths', __names_file)
    __name_paths = __names_import.module_from_spec(__names_spec)
    __names_sys.modules['astraloath_name_paths'] = __name_paths
    __names_spec.loader.exec_module(__name_paths)
__name_paths.install_modules()
import argparse
import csv
import html
import json
import re
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
HERE = Path(__file__).resolve().parent
TABLES = ROOT / "Config/Tables"
SOURCE = HERE / "growth-observations.json"
SEED = ROOT / "Server/Host/Foundation/Migrations/032_hero_growth_seed.sql"


def csv_rows(name):
    with (__name_paths.read_path(TABLES / (name + ".csv"))).open(encoding="utf-8-sig", newline="") as f:
        return list(csv.DictReader(f))


def skill_steps():
    steps = {}
    for row in csv_rows("battle_skill_enhancements"):
        steps.setdefault(row["skillId"], set()).add(int(row["step"]))
    if any(ranks != set(range(1, max(ranks) + 1)) for ranks in steps.values()):
        raise ValueError("Non-consecutive enhancement steps")
    return {k: max(v) for k, v in steps.items()}


def observed(public):
    page = (__name_paths.read_path(public / "leveling.html")).read_text(encoding="utf-8")

    def attribute(name):
        return json.loads(html.unescape(re.search(f'data-{name}="([^"]+)"', page)[1]))

    leveling = attribute("levels")
    baseline = json.loads(__name_paths.read_path(SOURCE).read_text(encoding="utf-8"))["seedHeroIds"]
    costs = {}
    steps = skill_steps()
    for hero in csv_rows("battle_heroes"):
        hero_id = hero["id"]
        if hero_id not in baseline:
            continue
        page = (__name_paths.read_path(public / (hero_id + ".html"))).read_text(encoding="utf-8")
        ladders = re.findall(r'<ol\b[^>]*\bskw__ladder\b[^>]*>(.*?)</ol>', page, re.S)
        if len(ladders) != 3:
            raise ValueError(f"Expected three skill ladders on {hero_id}")
        for slot, ladder in enumerate(ladders, 1):
            skill_id = f"{hero_id}.s{slot}"
            if skill_id not in steps:
                continue
            sequence = []
            for li in re.findall(r"<li\b[^>]*>(.*?)</li>", ladder, re.S):
                pair = {k: int(v.replace(",", "")) for k, v in re.findall(
                    r'alt="(Gold|MolaGora|Stigma)"[^>]*>\s*<span[^>]*>([\d,]+)', li)}
                secondary = "Stigma" if hero["baseStars"] == "3" else "MolaGora"
                if set(pair) != {"Gold", secondary}:
                    raise ValueError(f"Missing or ambiguous cost on {skill_id}")
                sequence.append([pair["Gold"], pair[secondary]])
            if len(sequence) != steps[skill_id]:
                raise ValueError(f"Change in number of steps on {skill_id}")
            profile = hero["baseStars"] + "/" + str(steps[skill_id])
            if costs.setdefault(profile, sequence) != sequence:
                raise ValueError(f"Hero-specific cost override required on {skill_id}")
    promotion_page = (__name_paths.read_path(public / "leveling.html")).read_text(encoding="utf-8")
    promotions = json.loads(html.unescape(re.search('data-promo="([^"]+)"', promotion_page)[1]))["steps"]
    # All sixty level entries in the source are cumulative thresholds leading into levels 2–61.
    return dict(levelThresholds={str(i): col[:59] for i, col in enumerate(leveling["columns"], 1)},
                promotions=promotions,
                penguinXp={p["id"]: p["xp"] for p in leveling["penguins"] if p["id"].startswith("ma_")},
                skillCosts=dict(sorted(costs.items())), seedHeroIds=baseline)


def literal(value):
    if value is None:
        return "NULL"
    if isinstance(value, int):
        return str(value)
    return "'" + value.replace("\\", "\\\\").replace("'", "''").replace("\n", " ") + "'"


def insert(table, columns, values):
    if not values:
        raise ValueError(f"Empty SQL seed for {table}")
    first_key = columns[0]
    tuples = ["  (" + ",".join(literal(v) for v in row) + ")" for row in values]
    return (f"INSERT INTO {table} (" + ",".join(f"`{col}`" for col in columns) + ") VALUES\n" +
            ",\n".join(tuples) + f"\nON DUPLICATE KEY UPDATE `{first_key}`={table}.`{first_key}`;\n")


def compile_seed(source, hero_ids=None):
    release_batch = hero_ids is not None
    if hero_ids is None:
        hero_ids = set(source["seedHeroIds"])
    penguins = source["penguinXp"]
    items = [
        ("ma_m8011","material","level","初始企鹅","协助英雄成长，提供5,500经验。","icon_ma_m8011",2,penguins["ma_m8011"],600,10),
        ("ma_m8021","material","level","老练企鹅","协助英雄成长，提供16,500经验。","icon_ma_m8021",3,penguins["ma_m8021"],750,11),
        ("ma_m8031","material","level","传说企鹅","协助英雄成长，提供49,500经验。","icon_ma_m8031",4,penguins["ma_m8031"],900,12),
        ("ma_elemental_1","material","promote","下级精灵之花","用于将英雄提升至3星或4星。","ma_elemental_1",2,0,0,20),
        ("ma_elemental_2","material","promote","上级精灵之花","用于将英雄提升至5星。","ma_elemental_2",3,0,0,21),
        ("ma_elemental_3","material","promote","最上级精灵之花","用于将英雄提升至6星。","ma_elemental_3",4,0,0,22),
        ("ma_moragora1","material","none","魔罗戈拉","用于强化英雄技能的珍贵材料。","ma_moragora1",3,0,0,30),
        ("ma_gradejump_1","tool","ascend","飞翔的灵药","使英雄直接升至6星，保留当前等级。","icon_ma_gradejump_1",5,6,0,40),
        ("ma_awakenjump_1","tool","awaken","觉醒的灵药","使符合条件的英雄直接觉醒至第6阶段。","icon_ma_awakenjump_1",5,6,0,41),
    ]
    levels = []
    for native, thresholds in source["levelThresholds"].items():
        if len(thresholds) != 59 or thresholds != sorted(set(thresholds)):
            raise ValueError("Invalid cumulative experience curve")
        before = 0
        for level, threshold in enumerate(thresholds, 1):
            levels.append((int(native), level, threshold-before))
            before = threshold
        levels.append((int(native), 60, 0))

    promotions = [(r["to"]-1, r["bloom"], r["count"], r["gold"]) for r in source["promotions"]]
    heroes = {r["id"]: r for r in csv_rows("battle_heroes")}
    if hero_ids is not None:
        if not hero_ids or not hero_ids <= set(heroes):
            raise ValueError("The hero batch must contain known battle heroes")
        heroes = {identifier: heroes[identifier] for identifier in heroes if identifier in hero_ids}
    prices = []
    for skill_id, length in sorted(skill_steps().items()):
        if skill_id.split(".")[0] not in heroes:
            continue
        native = heroes[skill_id.split(".")[0]]["baseStars"]
        curve = source["skillCosts"][native + "/" + str(length)]
        if len(curve) != length:
            raise ValueError("Incomplete price curve for " + skill_id)
        for step, (gold, original_material) in enumerate(curve, 1):
            # The project uses only gold and MolaGora. 1–500 original Stigma becomes one MolaGora.
            mola = (original_material + 499) // 500 if native == "3" else original_material
            prices.append((skill_id, step, gold, mola))

    original = json.loads((__name_paths.read_path(ROOT / "Config/BattleText/original-zhs.json")).read_text(encoding="utf-8"))["entries"]
    strings = {r["key"]: r["zhCn"] for r in csv_rows("battle_messages")}
    awakened = {}
    for skill in csv_rows("battle_skills"):
        # Hidden follow-ups may reuse the awakened text of a public skill.
        if skill["heroId"] not in heroes or skill["hidden"] == "true":
            continue
        key = skill["descriptionKey"]
        if original[key]["sourceId"].endswith("u"):
            if skill["heroId"] in awakened:
                raise ValueError(f"Duplicate third awakening skill on {skill['heroId']}")
            awakened[skill["heroId"]] = (skill["id"], strings[skill["nameKey"]],
                                          re.sub(r"<[^>]+>", "", strings[key]).strip())
    if set(awakened) != set(heroes):
        raise ValueError("Missing original awakening skill")
    stat_names = {"attackFlat":"攻击力","healthFlat":"生命值","attackPercentBp":"攻击力","healthPercentBp":"生命值",
                  "defensePercentBp":"防御力","speedFlat":"速度","critChanceBp":"暴击率","critDamageBp":"暴击伤害",
                  "effectivenessBp":"效果命中","effectResistanceBp":"效果抗性"}
    awakening = []
    for step in csv_rows("battle_awakening_steps"):
        hero, rank = step["heroId"], int(step["rank"])
        if hero not in heroes:
            continue
        description = []
        skill_id = None
        for field, name in stat_names.items():
            amount = int(step[field])
            if amount:
                formatted = f"{amount/100:g}%" if field.endswith("Bp") else str(amount)
                description.append(f"{name} +{formatted}")
        if rank == 3:
            skill_id, name, text = awakened[hero]
            description.append(f"强化技能「{name}」。{text}")
        awakening.append((hero, rank, skill_id, "，".join(description)))
    shared_seed = [insert("hero_growth_item_config", ["item_id","category","action_id","display_name","description","icon","rarity",
                                          "effect_value","gold_cost","sort_order"], items),
        insert("hero_growth_level_config", ["native_stars","level","next_xp"], levels),
        insert("hero_growth_promotion_config", ["from_stars","item_id","quantity","gold_cost"], promotions)]
    return "\n".join([
        "-- Generated by Tools/HeroGrowth/BuildSeed.py. Live configuration lives in these MySQL tables.\n",
        *([] if release_batch else shared_seed),
        insert("hero_growth_skill_cost_config", ["skill_id","step","gold_cost","mola_count"], prices),
        insert("hero_growth_awakening_config", ["hero_id","rank","skill_id","description"], awakening),
    ])


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--import-pages", type=Path, help="Refresh the cost observations from all 70 saved hero pages and leveling.html")
    parser.add_argument("--check", action="store_true")
    parser.add_argument("--hero-batch", type=Path, help="Append growth rows for the explicit heroes in a release batch JSON")
    parser.add_argument("--output", type=Path, help="New migration path; required with --hero-batch")
    args = parser.parse_args()
    if bool(args.hero_batch) != bool(args.output):
        parser.error("--hero-batch and --output must be supplied together")
    target = args.output if args.output else SEED
    selected = None
    if args.hero_batch:
        if args.import_pages or target.resolve() == SEED.resolve():
            parser.error("A release batch must use a new migration and existing cost observations")
        batch = json.loads(args.hero_batch.read_text(encoding="utf-8-sig"))["heroes"]
        selected = {row["id"] for row in batch}
        if len(selected) != len(batch):
            parser.error("Duplicate hero in release batch")
    if args.import_pages:
        if args.check:
            parser.error("--import-pages cannot be used together with --check")
        __name_paths.write_path(SOURCE).write_text(json.dumps(observed(args.import_pages), ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    seed = compile_seed(json.loads(__name_paths.read_path(SOURCE).read_text(encoding="utf-8")), selected)
    if args.check:
        if __name_paths.read_path(target).read_text(encoding="utf-8") != seed:
            raise SystemExit(f"{target.name} differs from its recorded growth data")
    else:
        __name_paths.write_path(target).write_bytes(seed.encode("utf-8"))
    print(f"{target.name}: {len(seed.encode('utf-8'))} bytes")
