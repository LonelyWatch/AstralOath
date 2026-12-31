"""Compile the authored Arena defense tables. No network or random rolls at build time."""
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
import json
from itertools import permutations
from pathlib import Path


ROOT = Path(__file__).resolve().parents[2]
CONFIG = ROOT / "Config/ArenaTower"
TABLES = ROOT / "Config/Tables"
SLOTS = ["weapon", "helmet", "armor", "necklace", "ring", "boots"]
LEFT = {"weapon": "attack", "helmet": "health", "armor": "defense"}
BASE_STATS = {"attackPct": "attack", "healthPct": "health", "defensePct": "defense",
              "speed": "speed", "critChanceBp": "critChanceBp", "critDamageBp": "critDamageBp",
              "effectivenessBp": "effectivenessBp", "resistanceBp": "effectResistanceBp"}
REFERENCE_STATS = dict(zip(BASE_STATS, ["atk", "hp", "def", "spd", "chc", "chd", "eff", "efr"]))
# Mirrors EquipmentSets.Pieces. The host independently verifies that all six slots activate.
PAIR_SETS = {"health", "defense", "critical", "hit", "resistance", "unity", "immunity",
             "penetration", "torrent", "chase", "might"}
PERCENT = {"critChanceBp", "critDamageBp", "effectivenessBp", "resistanceBp"}
NATIVE_ROLL_FAMILY = {"speed": "speed", "critChanceBp": "crit_chance_percent", "critDamageBp": "crit_damage_percent"}
# A partial sample supplies only a stat target. A role fallback never claims a same-hero observation.
DONORS = dict(guard="c1002", medic="c1017", battery="c1003", opener="c1004", control="c1037",
              breaker="c1024", debuffer="c1015", bruiser="c1013", duelist="c1011",
              cleave="c1007", execution="c1038", sentinel="c1002", vanguard="c1013")


def rows(path):
    with __name_paths.read_path(path).open(encoding="utf-8-sig", newline="") as stream:
        return list(csv.DictReader(stream))


def indexed(path, key):
    items = rows(path)
    result = {row[key]: row for row in items}
    if len(result) != len(items):
        raise ValueError(f"Duplicate {key} in {path}")
    return result


def import_references(snapshot):
    """Select one complete public build per hero. Retain sample attribution without player identifiers."""
    data = json.loads(__name_paths.read_path(snapshot).read_text(encoding="utf-8-sig"))
    observed = {h["id"]: h for h in data["heroes"] if h.get("samplesByGsPercentile")}
    formations = rows(CONFIG / "formations.csv")
    hero_roles = {}
    for stage in formations:
        for member in stage["defenders"].split():
            hero, role = member.split(":")
            hero_roles.setdefault(hero, role.partition("@")[0])
    # Explicit equivalent-role fallbacks for a missing same-form record. Never relabel a donor as the actual hero.
    fields = ["heroId", "referenceId", "referenceHeroId", "relationship", "sampleCount", "buildDate",
              "responseSha256", "sets", "artifactCode", "gs", *REFERENCE_STATS.values()]
    with (__name_paths.write_path(CONFIG / "hero-build-references.csv")).open("w", encoding="utf-8", newline="") as stream:
        writer = csv.DictWriter(stream, fields, lineterminator="\n")
        writer.writeheader()
        for hero, role in sorted(hero_roles.items()):
            reference = observed[hero] if hero in observed else observed[DONORS[role]]
            sample = reference["samplesByGsPercentile"]["p50"]
            origin = reference["id"]
            if sample["unitCode"] != origin:
                raise ValueError(f"Source hero mismatch: {origin} / {sample['unitCode']}")
            date = data["retrievedLocalDate"].replace("-", "")
            writer.writerow(dict(heroId=hero, referenceId=f"fhl-{date}-{origin}-p50", referenceHeroId=origin,
                                 relationship="same" if origin == hero else "roleOnly",
                                 sampleCount=reference["sampleCount"], buildDate=sample["createDate"],
                                 responseSha256=reference["responseSha256"],
                                 sets=" ".join(f"{k}:{v}" for k, v in sorted(sample["sets"].items())),
                                 artifactCode=sample["artifactCode"], gs=sample["gs"],
                                 **{k: sample[k] for k in REFERENCE_STATS.values()}))


def authored_sources():
    historical = json.loads((__name_paths.read_path(CONFIG / "defenses-global-2020-07-11.json")).read_text(encoding="utf-8"))
    links = indexed(CONFIG / "defense-hero-links.csv", "historicalHero")
    return {row["row"]: row["heroes"] for row in historical["observations"]}, links


def match_observation(heroes, historical, links):
    # Preserve only defensible one-to-one links, and leave original/project-only positions visible.
    kinds = [("identicalHeroId", "same", 1000), ("alternateFormHeroId", "otherForm", 950),
             ("roleSubstitute", "roleOnly", 140)]
    best_score = -1
    best = []
    for original_slots in permutations(range(4), len(heroes)):
        score = 0
        matches = []
        for hero, slot in zip(heroes, original_slots):
            candidates = links[historical[slot]]
            for field, kind, value in kinds:
                if candidates[field] == hero:
                    matches.append({"heroId": hero, "sourceSlot": slot + 1, "match": kind})
                    score += value
                    break
        if score > best_score:
            best_score, best = score, matches
    return best


class GearDesigner:
    def __init__(self):
        self.tiers = indexed(CONFIG / "gear-tiers.csv", "tier")
        self.roles = indexed(CONFIG / "gear-roles.csv", "role")
        self.tunings = {(r["heroId"], r["role"]): r for r in rows(CONFIG / "hero-tuning.csv")}
        self.references = indexed(CONFIG / "hero-build-references.csv", "heroId")
        self.mains = {(r["itemLevel"], r["grade"], r["slot"], r["mainKind"], r["enhance"]): int(r["mainValue"])
                      for r in rows(TABLES / "equipment_enhancement_profiles.csv")}
        self.rolls = {}
        for row in rows(TABLES / "equipment_enhancement_rolls.csv"):
            key = (row["itemLevel"], row["grade"], row["family"])
            self.rolls.setdefault(key, []).append((int(row["value"]), int(row["weight"])))
        rules = json.loads((ROOT / "Config/Equipment/EnhanceRules.json").read_text(encoding="utf-8"))
        self.grades = {g["id"]: g for g in rules["grades"]}
        self.sets = set(rules["allowedSets"])
        self.builds = {}

    def roll(self, tier, kind):
        family = NATIVE_ROLL_FAMILY.get(kind, "percent")
        options = self.rolls[tier["profileLevel"], tier["grade"], family]
        threshold = float(tier["rollQuantile"]) * sum(weight for _, weight in options)
        cumulative = 0
        for value, weight in options:
            cumulative += weight
            if cumulative >= threshold:
                return self.scaled(tier, value if kind == "speed" else 100 * value)
        raise ValueError("Invalid roll quantile")

    @staticmethod
    def scaled(tier, value):
        # Training items below the lowest droppable item level use their own fixed +15 budget.
        return max(1, (value * int(tier["budgetBp"]) + 5000) // 10000)

    # 生成或复用六件装备。self 为 GearDesigner 设计器，hero 为dict 英雄行，role_id、tier_id 为 str 职责与装备档位。返回 dict 装备配置。
    def build(self, hero, role_id, tier_id):
        if role_id not in self.roles:
            raise ValueError(f"Unknown role {role_id}")
        hero_id = hero["id"]
        key = f"{hero_id}-{role_id}-{tier_id}"
        if key in self.builds:
            return self.builds[key]
        role = self.roles[role_id].copy()
        role.update({k: v for k, v in self.tunings.get((hero_id, role_id), {}).items() if v})
        tier = self.tiers[tier_id]
        level, profile, budget = (int(tier[k]) for k in ("itemLevel", "profileLevel", "budgetBp"))
        # 职责分配沿用原分位，实际强化另按本档分位及普通百分比词条的降档比例结算。
        allocation = dict(tier, rollQuantile=tier["allocationQuantile"])
        lower_bp = int(tier["lowerRollBp"])
        # 从已给定的速度投点里少量择优，不新增词条。单英雄至多两件各提升 1 速。
        fast_bp = int(tier["fastRollBp"])
        if not (0 <= fast_bp <= 10000):
            raise ValueError(f"Invalid speed roll share at tier {tier_id}")
        if fast_bp:
            current_speed = self.roll(tier, "speed")
            speed_values = self.rolls[tier["profileLevel"], tier["grade"], "speed"]
            if (current_speed + 1) not in [v for v, w in speed_values if w > 0]:
                raise ValueError(f"No adjacent legal speed roll at tier {tier_id}")
        if not (0 <= lower_bp <= 10000 and 0 <= float(tier["rollQuantile"]) <= float(tier["allocationQuantile"]) <= 1):
            raise ValueError(f"Invalid substat budget at tier {tier_id}")
        if tier["enhance"] != "15" or not (
            1 <= level < 30 and profile == 30 and 0 < budget < 10000 or
            30 <= level <= 85 and profile == level and budget == 10000):
            raise ValueError(f"Invalid equipment tier {tier_id}")
        priorities = role["priority"].split()
        sets = role["sets"].split()
        sizes = [2 if name in PAIR_SETS else 4 for name in sets]
        if sizes not in ([4, 2], [2, 2, 2]) or set(sets) - self.sets or set(priorities) - BASE_STATS.keys():
            raise ValueError(f"Invalid tactical loadout {key}")
        # Slots 1–4 + 5–6, or three pairs. Server validates actual set thresholds.
        sets = ([sets[0]] if len(sets) == 2 else []) + sets
        gear = []
        for index, slot in enumerate(SLOTS):
            kind = LEFT[slot] if slot in LEFT else role[slot]
            main = self.mains[tier["profileLevel"], tier["grade"], slot, kind, tier["enhance"]]
            gear.append(dict(slot=slot, setId=sets[index // 2],
                             mainStat=dict(kind=kind, value=self.scaled(tier, main)), substats=[]))

        # Compare a real hero's complete eight-stat build at level 60 to a projected level-60 panel.
        # Only the rolls actually allowed by this stage's rarity/enhancement budget are allocated.
        base = {k: int(hero[src]) for k, src in BASE_STATS.items()}
        current = base.copy()
        for kind, set_id, count, bonus in (("speed", "speed", 2, 2500), ("speed", "revenge", 2, 1200),
                ("speed", "revenant", 2, 1500), ("speed", "weak", 2, 1500), ("attackPct", "attack", 2, 4500),
                ("healthPct", "health", 1, 2000), ("healthPct", "torrent", 1, -1000),
                ("healthPct", "opener", 2, 2000), ("defensePct", "defense", 1, 2000)):
            current[kind] += base[kind] * (sets.count(set_id) // count) * bonus // 10000
        current["critChanceBp"] += 1200 * sets.count("critical")
        current["critDamageBp"] += 6000 * (sets.count("destruction") // 2)
        current["effectivenessBp"] += 2000 * sets.count("hit")
        current["resistanceBp"] += 2000 * sets.count("resistance")
        reference = self.references.get(hero_id) or self.references[DONORS[role_id]]
        target = {k: int(reference[col]) * (100 if k in PERCENT else 1) for k, col in REFERENCE_STATS.items()}
        # Tactical initiative is a project decision. Removing up to 5% opening CR noise is not assumed.
        pace = int(role["pace"])
        target["speed"] = min(pace + 12, max(pace - 12, target["speed"]))
        target["critChanceBp"] = min(10000, target["critChanceBp"])
        if role_id in ("execution", "cleave", "duelist") and "critChanceBp" in priorities:
            target["critChanceBp"] = max(target["critChanceBp"], 9000)
        if role_id in ("breaker", "control", "opener", "debuffer"):
            target["effectivenessBp"] = max(target["effectivenessBp"], 7500)
        scales = dict(attackPct=2500, healthPct=14000, defensePct=1100, speed=110,
                      critChanceBp=8500, critDamageBp=14000, effectivenessBp=13000, resistanceBp=15000)

        def add(kind, value):
            if kind in ("attack", "health", "defense"):
                current[kind + "Pct"] += value
            elif kind.endswith("Pct"):
                current[kind] += base[kind] * value / 10000
            else:
                current[kind] += value

        for piece in gear:
            add(piece["mainStat"]["kind"], piece["mainStat"]["value"])
        weights = {k: 1.55 - index * .12 for index, k in enumerate(priorities)}
        if role_id == "opener" or pace >= 260:
            weights["speed"] = 3.5
        elif role_id in ("battery", "breaker"):
            weights["speed"] = 2.2

        # kind 为 str 副属性类型。返回 float 当前缺口权重，超出暴击上限时排除。
        def merit(kind):
            if kind == "critChanceBp" and current[kind] + self.roll(allocation, kind) > 10000:
                return float("-inf")
            return weights.get(kind, .34) * (target[kind] - current[kind]) / scales[kind]

        # 在六件装备上均匀分摊普通百分比降档次数。只采用强化表中相邻的合法值，不改速度或主属性。
        lower_remainder = 5000
        fast_remainder, faster_slots = 5000, set()
        if lower_bp:
            percent = self.roll(tier, "healthPct")
            choices = self.rolls[tier["profileLevel"], tier["grade"], "percent"]
            previous = max(self.scaled(tier, 100 * v) for v, w in choices
                           if w > 0 and self.scaled(tier, 100 * v) < percent)

        # piece 为 dict 装备，new 为 bool 新增词条标记。写入一次合法的副属性投点，返回 None。
        def apply_roll(piece, new):
            nonlocal lower_remainder, fast_remainder
            subs = piece["substats"]
            if new:
                forbidden = {piece["mainStat"]["kind"], *(s["kind"] for s in subs)}
                if piece["slot"] == "weapon":
                    forbidden.add("defensePct")
                if piece["slot"] == "armor":
                    forbidden.add("attackPct")
                eligible = [k for k in BASE_STATS if k not in forbidden]
            else:
                eligible = [s["kind"] for s in subs]
            kind = max(eligible, key=merit)
            roll = self.roll(tier, kind)
            if kind == "speed" and fast_bp and len(faster_slots) < 2:
                fast_remainder += fast_bp
                if fast_remainder >= 10000 and piece["slot"] not in faster_slots:
                    fast_remainder -= 10000
                    faster_slots.add(piece["slot"])
                    roll += 1
            if lower_bp and kind not in NATIVE_ROLL_FAMILY:
                lower_remainder += lower_bp
                if lower_remainder >= 10000:
                    lower_remainder -= 10000
                    roll = previous
            if new:
                subs.append(dict(kind=kind, value=roll))
            else:
                next(s for s in subs if s["kind"] == kind)["value"] += roll
            add(kind, self.roll(allocation, kind))

        grade = self.grades[tier["grade"]]
        for _ in range(grade["initialSubstats"]):
            for piece in gear:
                apply_roll(piece, True)
        unlocks = grade["addMilestones"]
        for milestone in range(3, int(tier["enhance"]) + 1, 3):
            for piece in gear:
                apply_roll(piece, milestone in unlocks)
        build = dict(id=key, referenceId=reference["referenceId"], referenceHeroId=reference["referenceHeroId"],
                     itemLevel=level, grade=tier["grade"], enhance=int(tier["enhance"]), equipment=gear)
        self.builds[key] = build
        return build


# 无参数，按段位、阵容与装备预算生成竞技场目录。返回 dict，含段位、装备及关卡。
def catalog():
    heroes = indexed(TABLES / "battle_heroes.csv", "id")
    growth = indexed(TABLES / "battle_growth_presets.csv", "id")
    awakenings = rows(TABLES / "battle_awakening_steps.csv")
    specialties = indexed(TABLES / "BattleSpecialties.csv", "heroId")
    artifact_catalog = ROOT / "Assets/Game/Modules/Home/Configs/ArtifactCatalog.json"
    artifacts = {item["id"]: item for item in json.loads(artifact_catalog.read_text(encoding="utf-8-sig"))["templates"]}
    history, links = authored_sources()
    designer = GearDesigner()
    timeline = json.loads((ROOT / "Config/HeroRelease/Timeline.json").read_text(encoding="utf-8"))
    dates = {h["id"]: h.get("releasedUtc") or h.get("knownByUtc") for h in timeline["heroes"]}
    cutoff = dates[timeline["cutoffId"]] if timeline.get("cutoffId") else None
    ranks = []
    tiers = ("bronze", "silver", "gold", "master", "challenger", "champion", "emperor", "legend")
    expected = [(tier, division) for tier in tiers for division in range(6 if tier == "legend" else 5, 0, -1)]
    for row in rows(CONFIG / "Ranks.csv"):
        rank_id = row["rankId"]
        division, score, reward = (int(row[k]) for k in ("division", "requiredScore", "skystones"))
        weekly, medals = int(row["weeklySkystones"]), int(row["weeklyMedals"])
        key = (rank_id, division)
        if (len(ranks) >= len(expected) or key != expected[len(ranks)] or not 0 <= reward <= 1_000_000
                or (ranks and (score <= ranks[-1]["requiredScore"] or reward == 0))):
            raise ValueError(f"Invalid tower rank {key} at score {score} with reward {reward}")
        if not (1 <= weekly <= 1_000_000 and 1 <= medals <= 1_000_000):
            raise ValueError(f"Invalid weekly rewards for tower rank {key}: {weekly} skystones, {medals} medals")
        ranks.append(dict(rankId=rank_id, division=division, requiredScore=score, skystones=reward,
                          weeklySkystones=weekly, weeklyMedals=medals))
    if len(ranks) != len(expected):
        raise ValueError(f"Missing tower rank {expected[len(ranks)]}")
    if ranks[0]["requiredScore"] != 0 or ranks[0]["skystones"] != 0:
        raise ValueError("The initial tower rank must be Bronze V at 0 with no claimable reward")
    stages = []
    signatures = set()
    for row in rows(CONFIG / "formations.csv"):
        stage, level, source = (int(row[k]) for k in ("stage", "level", "sourceRow"))
        if stage <= 100 and source not in history or stage > 100 and source != 0:
            raise ValueError(f"Invalid defense source at stage {stage}")
        reward = int(row["reward"])
        if not 1 <= reward <= 1_000_000:
            raise ValueError(f"Invalid victory reward at stage {stage}")
        if not 1 <= level <= 60 or (stages and level < stages[-1]["level"]):
            raise ValueError(f"Invalid or decreasing level at stage {stage}")
        if not 0 <= int(row["awakenings"]) <= level // 10:
            raise ValueError(f"Invalid awakening rank at stage {stage}")
        members = [token.split(":") for token in row["defenders"].split()]
        ids = [m[0] for m in members]
        signature = tuple(sorted(ids))
        if len(ids) != 4 or len(set(ids)) != 4 or signature in signatures:
            raise ValueError(f"Duplicate / incomplete lineup at stage {stage}")
        signatures.add(signature)
        artifact_level = int(row["artifactLevel"])
        equipped = row["artifacts"].split()
        if (not equipped and artifact_level != 0) or (equipped and (len(equipped) != 4 or not 1 <= artifact_level <= 30)):
            raise ValueError(f"Invalid artifact level or slots at stage {stage}")
        defenders = []
        for slot, (hero_id, assignment) in enumerate(members, 1):
            role, _, individual_tier = assignment.partition("@")
            if cutoff and (not dates.get(hero_id) or dates[hero_id] > cutoff):
                raise ValueError(f"Unavailable defender {hero_id} in stage {stage}")
            hero = heroes[hero_id]
            stars = max(int(hero["baseStars"]), (level + 9) // 10)
            awakened = int(row["awakenings"])
            build = designer.build(hero, role, individual_tier or row["gearTier"])
            speed = int(growth[hero["growthPresetId"]]["speedMilli"]) // 1000
            speed += int(specialties.get(hero_id, {}).get("speedFlat", 0))
            speed += sum(int(r["speedFlat"]) for r in awakenings if r["heroId"] == hero_id and int(r["rank"]) <= awakened)
            pieces = build["equipment"]
            speed_sets = {"speed": 2500, "revenge": 1200, "revenant": 1500, "weak": 1500}
            speed += speed * sum(bp for sid, bp in speed_sets.items()
                                 if sum(p["setId"] == sid for p in pieces) >= 4) // 10000
            speed += sum(s["value"] for p in pieces for s in [p["mainStat"], *p["substats"]] if s["kind"] == "speed")
            defender = dict(slot=slot, heroId=hero_id, role=role, stars=stars, awakenings=awakened,
                            buildId=build["id"], speed=speed)
            if equipped:
                artifact = artifacts.get(equipped[slot - 1])
                if not artifact or not artifact.get("effect") or artifact["heroClass"] != hero["heroClass"]:
                    raise ValueError(f"Invalid artifact at stage {stage} slot {slot}")
                defender.update(artifactId=artifact["id"], artifactLevel=artifact_level)
            defenders.append(defender)
        stages.append(dict(stage=stage, level=level, reward=reward, defenders=defenders,
                           sourceRow=source, sourceMembers=match_observation(ids, history[source], links) if source else [],
                           speedOrder=[d["slot"] for d in sorted(defenders, key=lambda d: -d["speed"])],
                           tactic=row["tactic"], plan=row["plan"]))
    if [s["stage"] for s in stages] != list(range(1, 201)):
        raise ValueError("Expected stages 1 through 200 exactly once and in order")
    if {s["sourceRow"] for s in stages[:100]} != set(range(1, 101)):
        raise ValueError("Each historical source must occur once across the first 100 stages")
    return dict(ranks=ranks, builds=list(designer.builds.values()), stages=stages)


def encode(data):
    # One record per line keeps a single changed defender or equipment build reviewable.
    sections = []
    for key, records in data.items():
        lines = [json.dumps(r, ensure_ascii=False, separators=(",", ":")) for r in records]
        sections.append(f'  "{key}": [\n    ' + ",\n    ".join(lines) + "\n  ]")
    return "{\n" + ",\n".join(sections) + "\n}\n"


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--check", action="store_true", help="Reject an out-of-date compiled catalog")
    parser.add_argument("--references", type=Path, help="First import a newly collected Fribbels observation snapshot")
    args = parser.parse_args()
    if args.references:
        if args.check:
            parser.error("--references writes the source table and cannot be combined with --check")
        import_references(args.references)
    data = catalog()
    actual = encode(data)
    path = CONFIG / "catalog.json"
    if args.check:
        if __name_paths.read_path(path).read_text(encoding="utf-8") != actual:
            raise SystemExit("catalog.json differs from the authored configuration; regenerate it")
    else:
        __name_paths.write_path(path).write_bytes(actual.encode("utf-8"))
    print(f'{len(data["ranks"])} divisions, {len(data["stages"])} stages, {sum(len(s["defenders"]) for s in data["stages"])} defenders, '
          f'{len(data["builds"])} unique fixed builds')
