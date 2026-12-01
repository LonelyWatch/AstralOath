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
PERCENT = {"critChanceBp", "critDamageBp", "effectivenessBp", "resistanceBp"}
NATIVE_ROLL_FAMILY = {"speed": "speed", "critChanceBp": "crit_chance_percent", "critDamageBp": "crit_damage_percent"}
EMPTY = {"id": "bare", "equipment": []}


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
    donor = dict(guard="c1002", medic="c1017", battery="c1003", opener="c1004", control="c1037",
                 breaker="c1024", debuffer="c1015", bruiser="c1013", duelist="c1011",
                 cleave="c1007", execution="c1038")
    fields = ["heroId", "referenceId", "referenceHeroId", "relationship", "sampleCount", "buildDate",
              "responseSha256", "sets", "artifactCode", "gs", *REFERENCE_STATS.values()]
    with (__name_paths.write_path(CONFIG / "hero-build-references.csv")).open("w", encoding="utf-8", newline="") as stream:
        writer = csv.DictWriter(stream, fields, lineterminator="\n")
        writer.writeheader()
        for hero, role in sorted(hero_roles.items()):
            reference = observed[hero] if hero in observed else observed[donor[role]]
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
    if not best:
        raise ValueError(f"No historical anchor for {heroes} / {historical}")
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
        self.builds = {"bare": EMPTY}

    def roll(self, tier, kind):
        family = NATIVE_ROLL_FAMILY.get(kind, "percent")
        options = self.rolls[tier["itemLevel"], tier["grade"], family]
        threshold = float(tier["rollQuantile"]) * sum(weight for _, weight in options)
        cumulative = 0
        for value, weight in options:
            cumulative += weight
            if cumulative >= threshold:
                return value if kind == "speed" else 100 * value
        raise ValueError("Invalid roll quantile")

    def build(self, hero, role_id, tier_id):
        if role_id not in self.roles:
            raise ValueError(f"Unknown role {role_id}")
        if tier_id == "0":
            return EMPTY
        hero_id = hero["id"]
        key = f"{hero_id}-{role_id}-{tier_id}"
        if key in self.builds:
            return self.builds[key]
        role = self.roles[role_id] | self.tunings.get((hero_id, role_id), {})
        tier = self.tiers[tier_id]
        priorities = role["priority"].split()
        slots = role["firstSlots"].split()[:int(tier["pieceCount"])]
        if len(set(slots)) != len(slots) or any(slot not in SLOTS for slot in slots):
            raise ValueError(f"Invalid equipment slots in {role_id}")
        gear = []
        for slot in slots:
            kind = LEFT[slot] if slot in LEFT else role[slot]
            main = self.mains[tier["itemLevel"], tier["grade"], slot, kind, tier["enhance"]]
            # A four-piece speed foundation. Tanks/supports may wear a broken fifth/sixth speed piece.
            set_id = "speed" if slot in ("weapon", "helmet", "armor", "boots") else role["secondarySet"]
            gear.append(dict(slot=slot, setId=set_id, mainStat=dict(kind=kind, value=main), substats=[]))

        # Compare a real hero's complete eight-stat build at level 60 to a projected level-60 panel.
        # Only the rolls actually allowed by this stage's rarity/enhancement budget are allocated.
        base = {k: int(hero[src]) for k, src in BASE_STATS.items()}
        current = base.copy()
        if sum(p["setId"] == "speed" for p in gear) >= 4:
            current["speed"] += base["speed"] // 4
        current["critChanceBp"] += 1200 * (sum(p["setId"] == "critical" for p in gear) // 2)
        reference = self.references[hero_id]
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
        weights["speed"] = 3.5 if role_id == "opener" else 2.2 if role_id in ("battery", "breaker") else weights.get("speed", 1)

        def merit(kind):
            return weights.get(kind, .34) * (target[kind] - current[kind]) / scales[kind]

        def apply_roll(piece, new):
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
            if new:
                subs.append(dict(kind=kind, value=roll))
            else:
                next(s for s in subs if s["kind"] == kind)["value"] += roll
            add(kind, roll)

        rarity = tier["grade"]
        for _ in range({"rare": 2, "heroic": 3, "epic": 4}[rarity]):
            for piece in gear:
                apply_roll(piece, True)
        unlocks = {"rare": (9, 12), "heroic": (12,), "epic": ()}[rarity]
        for milestone in range(3, int(tier["enhance"]) + 1, 3):
            for piece in gear:
                apply_roll(piece, milestone in unlocks)
        gear.sort(key=lambda p: SLOTS.index(p["slot"]))
        build = dict(id=key, referenceId=reference["referenceId"], equipment=gear)
        self.builds[key] = build
        return build


def catalog():
    heroes = indexed(TABLES / "battle_heroes.csv", "id")
    growth = indexed(TABLES / "battle_growth_presets.csv", "id")
    awakenings = rows(TABLES / "battle_awakening_steps.csv")
    history, links = authored_sources()
    designer = GearDesigner()
    ranks = [dict(rankId=r["rankId"], requiredClears=int(r["requiredClears"])) for r in rows(CONFIG / "ranks.csv")]
    stages = []
    signatures = set()
    for row in rows(CONFIG / "formations.csv"):
        stage, level, source = (int(row[k]) for k in ("stage", "level", "sourceRow"))
        members = [token.split(":") for token in row["defenders"].split()]
        ids = [m[0] for m in members]
        signature = tuple(sorted(ids))
        if not 2 <= len(ids) <= 4 or len(set(ids)) != len(ids) or signature in signatures:
            raise ValueError(f"Duplicate / incomplete lineup at stage {stage}")
        signatures.add(signature)
        defenders = []
        for slot, (hero_id, assignment) in enumerate(members, 1):
            role, _, individual_tier = assignment.partition("@")
            hero = heroes[hero_id]
            stars = max(int(hero["baseStars"]), (level + 9) // 10)
            awakened = min(stars, int(row["awakenings"]))
            build = designer.build(hero, role, individual_tier or row["gearTier"])
            speed = int(growth[hero["growthPresetId"]]["speedMilli"]) // 1000
            speed += sum(int(r["speedFlat"]) for r in awakenings if r["heroId"] == hero_id and int(r["rank"]) <= awakened)
            pieces = build["equipment"]
            if sum(p["setId"] == "speed" for p in pieces) >= 4:
                speed += speed // 4
            speed += sum(s["value"] for p in pieces for s in [p["mainStat"], *p["substats"]] if s["kind"] == "speed")
            defenders.append(dict(slot=slot, heroId=hero_id, role=role, stars=stars, awakenings=awakened,
                                  buildId=build["id"], speed=speed))
        stages.append(dict(stage=stage, level=level, reward=int(row["reward"]), defenders=defenders,
                           sourceRow=source, sourceMembers=match_observation(ids, history[source], links),
                           speedOrder=[d["slot"] for d in sorted(defenders, key=lambda d: -d["speed"])],
                           tactic=row["tactic"], plan=row["plan"]))
    if [s["stage"] for s in stages] != list(range(1, 101)) or {s["sourceRow"] for s in stages} != set(range(1, 101)):
        raise ValueError("All 100 stage numbers and historical source rows must occur once")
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
    print(f'{len(data["stages"])} stages, {sum(len(s["defenders"]) for s in data["stages"])} defenders, '
          f'{len(data["builds"])} unique fixed builds')
