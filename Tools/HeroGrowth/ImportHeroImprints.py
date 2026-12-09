"""Generate catalog imprint labels from the pinned native devotion tables."""
import argparse
import csv
from decimal import Decimal
import json
from pathlib import Path
import sys

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "Tools"))
from SourceOrigins import SourceOrigins
OUTPUT = ROOT / "Assets/Game/Modules/Home/Configs/HeroCatalogImprints.json"
RANKS = ("D", "C", "B", "A", "S", "SS", "SSS")
STAT_NAMES = {"att": "攻击力", "max_hp": "生命值", "def": "防御力", "speed": "速度",
              "att_rate": "攻击力 %", "max_hp_rate": "生命值 %", "def_rate": "防御力 %",
              "cri": "暴击率", "cri_dmg": "暴击伤害", "acc": "效果命中", "res": "效果抗性", "coop": "夹攻率"}
FLAT_STATS = frozenset(("att", "max_hp", "def", "speed"))


def rank_text(skill):
    kind = skill["type"]
    if kind not in STAT_NAMES:
        raise ValueError(f"Unknown imprint stat {kind} in {skill['id']}")
    parts = []
    for rank in RANKS:
        value = Decimal(skill.get("eff_grade_" + rank.lower()) or "0")
        if not value.is_finite() or value < 0:
            raise ValueError(f"Invalid imprint value in {skill['id']}")
        if not value:
            continue
        if kind not in FLAT_STATS:
            value *= 100
        amount = format(value.normalize(), "f")
        parts.append(f"{rank}  +{amount}" + ("" if kind in FLAT_STATS else "%"))
    if not parts:
        raise ValueError(f"No imprint ranks in {skill['id']}")
    return "    ".join(parts)


def build_hero(hero, skills):
    positions = hero["devotion_skill_slot"].split(";")
    if (not positions or len(set(positions)) != len(positions)
            or any(value not in ("1", "2", "3", "4") for value in positions)):
        raise ValueError(f"Invalid imprint formation in {hero['id']}")
    release = skills[hero["devotion_skill"]]
    focus = skills[hero["devotion_skill_self"]]
    release_text = rank_text(release)
    focus_text = rank_text(focus)
    return {"id": hero["id"], "direction": "".join(positions), "stat": STAT_NAMES[release["type"]],
            "release": release_text, "selfStat": STAT_NAMES[focus["type"]], "focus": focus_text}


def source_rows(root):
    sys.path.insert(0, str(ROOT / "Tools/Help"))
    from ImportHelp import derive_key, read_table
    database = root / "db"
    key = derive_key(database / "equip_stat.db")
    heroes = {}
    for filename in ("character_player.db", "character_player_grade3.db"):
        for row in read_table(database / filename, key):
            identifier = row["id"]
            if identifier in heroes:
                raise ValueError(f"Duplicate source hero id {identifier}")
            heroes[identifier] = row
    skills = read_table(database / "devotion_skill.db", key)
    return heroes, {row["id"]: row for row in skills}


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--source", type=Path, default=None)
    parser.add_argument("--check", action="store_true")
    args = parser.parse_args()
    if args.source is None:
        args.source = SourceOrigins(project=ROOT).resolve("SevenEpicRaw")
    heroes, skills = source_rows(args.source)
    with (ROOT / "Config/Tables/battle_heroes.csv").open(encoding="utf-8-sig", newline="") as stream:
        identifiers = [row["id"] for row in csv.DictReader(stream)]
    if len(set(identifiers)) != len(identifiers):
        raise ValueError("Duplicate battle hero")
    result = {"heroes": [build_hero(heroes[identifier], skills) for identifier in identifiers]}
    if args.check:
        if json.loads(OUTPUT.read_text(encoding="utf-8-sig")) != result:
            raise ValueError("HeroCatalogImprints.json differs from the source imprint tables and battle roster")
    else:
        OUTPUT.write_text(json.dumps(result, ensure_ascii=False, indent=2) + "\n", encoding="utf-8", newline="\n")
    print(f"{'Verified' if args.check else 'Generated'} {len(identifiers)} hero imprint records from native tables.")


if __name__ == "__main__":
    main()
