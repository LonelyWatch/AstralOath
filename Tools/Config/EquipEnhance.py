"""Pure numeric equipment generator; the CLI never reads the external source pack."""
import argparse
import csv
import hashlib
import io
import json
from collections import Counter
from decimal import Decimal, InvalidOperation, ROUND_CEILING, ROUND_FLOOR, ROUND_HALF_UP
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
SOURCE = ROOT / "Config/Equipment/EnhanceRules.json"
SLOTS = ("weapon", "helmet", "armor", "boots", "necklace", "ring")
KINDS = ("attack", "health", "defense", "speed", "attackPct", "healthPct", "defensePct", "critChanceBp", "critDamageBp", "effectivenessBp", "resistanceBp")
FAMILY = {"attack":"attack", "health":"health", "defense":"defense", "speed":"speed", "attackPct":"percent", "healthPct":"percent", "defensePct":"percent", "effectivenessBp":"percent", "resistanceBp":"percent", "critChanceBp":"crit_chance_percent", "critDamageBp":"crit_damage_percent"}
FAMILIES = tuple(dict.fromkeys(FAMILY.values()))
MAIN_POOLS = {"weapon":{"attack"},"helmet":{"health"},"armor":{"defense"},
              "boots":{"attack","health","defense","attackPct","healthPct","defensePct","speed"},
              "necklace":{"attack","health","defense","attackPct","healthPct","defensePct","critChanceBp","critDamageBp"},
              "ring":{"attack","health","defense","attackPct","healthPct","defensePct","effectivenessBp","resistanceBp"}}


def number(value, low=0, high=1000000000):
    try: result = Decimal(str(value))
    except InvalidOperation as error: raise ValueError("Invalid equipment numeric value") from error
    if not result.is_finite() or not low <= result <= high: raise ValueError("Equipment value outside supported bounds")
    return result


def integer(value, low=0, high=1000000000):
    result = number(value, low, high)
    if result != int(result): raise ValueError("Expected an integer equipment value")
    return int(result)


def validate(data):
    if data["schema"] != 1 or [g["id"] for g in data["grades"]] != ["normal", "good", "rare", "heroic", "epic"]: raise ValueError("Unsupported enhancement schema/qualities")
    if len(data["mainPowers"]) != 16 or len(data["cumulativeExperience"]) != 16: raise ValueError("Enhancement curves must cover +0 through +15")
    if number(data["cumulativeExperience"][0]) != 0: raise ValueError("The +0 XP threshold must be zero")
    for key in ["mainPowers", "cumulativeExperience"]:
        values = [number(v,0,1000000) for v in data[key]]
        if not all(a < b for a,b in zip(values, values[1:])): raise ValueError("Enhancement curves must increase")
    number(data["estimatedRollQuantum"], Decimal("0.01"), 1)
    for grade in data["grades"]:
        count = integer(grade["initialSubstats"], 0, 4); milestones = grade["addMilestones"]
        if sorted(set(milestones)) != milestones or any(m not in (3,6,9,12) for m in milestones) or count+len(milestones) != 4: raise ValueError("Invalid quality milestone schedule")
        if count == 0 and (not milestones or milestones[0] != 3): raise ValueError("A statless item must add its first stat at +3")
        number(grade["experienceRate"], Decimal("0.01"), 10); number(grade["estimatedRollPower"], Decimal("0.01"), 10)
    seen=set()
    required_grades={}
    for level in data["levels"]:
        item_level=integer(level["itemLevel"],1,1000)
        if item_level in seen: raise ValueError("Duplicate equipment level")
        seen.add(item_level); integer(level["baseExperience"],1,100000)
        if set(level["mains"]) != set(SLOTS): raise ValueError("Every level requires six slots")
        for slot,mains in level["mains"].items():
            if not mains or not set(mains) <= MAIN_POOLS[slot]: raise ValueError("Invalid slot main kind")
            for value in mains.values(): integer(value,1,1000000)
        if "fixedGrade" in level:
            if (not level["supported"] or level["fixedGrade"] != "epic" or
                    any(len(mains) != 1 for mains in level["mains"].values()) or
                    set(level["sourceItems"]) != set(SLOTS) or not level["rollBand"]):
                raise ValueError("Fixed equipment needs one epic profile per slot and published roll weights")
        elif level["supported"]:
            if set(level["estimatedSubRanges"]) != set(KINDS): raise ValueError("Incomplete raw substat ranges")
            for span in level["estimatedSubRanges"].values():
                if number(span["min"],1) > number(span["max"],1): raise ValueError("Reversed substat range")
            for family in FAMILIES:
                spans=[level["estimatedSubRanges"][kind] for kind in KINDS if FAMILY[kind]==family]
                if any(span!=spans[0] for span in spans): raise ValueError("Shared stat family ranges must agree")
        if level["supported"] and level["rollBand"] is not None:
            qualities={level["fixedGrade"]} if "fixedGrade" in level else {"rare","heroic","epic"}
            required_grades.setdefault(level["rollBand"],set()).update(qualities)
    if set(required_grades)!=set(data["rollBands"]): raise ValueError("Unknown or unused official roll band")
    for band,grades in data["rollBands"].items():
        if set(grades)!=required_grades[band]: raise ValueError("Incomplete official roll qualities")
        for families in grades.values():
            if set(families) != set(FAMILIES): raise ValueError("Incomplete official roll family")
            for choices in families.values():
                if not choices: raise ValueError("Empty probability distribution")
                for value,weight in choices: integer(value,1,1000000); integer(weight,1,100000000)
                if sum(weight for _,weight in choices)>2147483647: raise ValueError("Probability total exceeds server integer range")
    ids=set()
    for row in data["materials"]:
        if row["id"] in ids or not row["id"].isascii() or not row["slots"] or not set(row["slots"]) <= set(SLOTS): raise ValueError("Invalid material identity/scope")
        ids.add(row["id"]); integer(row["experience"],1); integer(row["goldPerUnit"],1)
    if len(data["successes"]) != 3 or sum(integer(s["probabilityBp"],1,10000) for s in data["successes"]) != 10000: raise ValueError("Success probabilities must total 10000")
    for row in data["successes"]: integer(row["multiplierBp"],1,100000)
    if not data["allowedSets"] or len(set(data["allowedSets"])) != len(data["allowedSets"]): raise ValueError("Invalid set pool")
    for key in data["allowedSets"]:
        if not isinstance(key,str) or not key.isascii() or not key.isalnum(): raise ValueError("Invalid set identity")
    if set(data["mainKindWeights"]) != set(KINDS): raise ValueError("Incomplete main selection weights")
    for value in data["mainKindWeights"].values(): integer(value,1,1000000)


def csv_text(fields, rows):
    stream=io.StringIO(newline=""); writer=csv.DictWriter(stream,fieldnames=fields)
    writer.writeheader(); writer.writerows(rows)
    return stream.getvalue()


def estimated_choices(span, power, quantum):
    # Explicit project estimate only where no official published distribution exists.
    start=(number(span["min"])*power/quantum).to_integral_value(rounding=ROUND_FLOOR)
    end=(number(span["max"])*power/quantum).to_integral_value(rounding=ROUND_FLOOR)
    if end-start > 100000: raise ValueError("Estimated probability grid is too large")
    counts=Counter(max(1,int((Decimal(tick)*quantum).to_integral_value(rounding=ROUND_FLOOR))) for tick in range(int(start),int(end)+1))
    return sorted(counts.items())


def build(data):
    validate(data); profiles=[]; rolls=[]
    for level in data["levels"]:
        for grade in data["grades"]:
            if "fixedGrade" in level and level["fixedGrade"] != grade["id"]: continue
            for slot, mains in level["mains"].items():
                for kind,basis in mains.items():
                    pct=kind not in ("attack","health","defense","speed")
                    for step in range(16):
                        value=int((Decimal(basis)*number(data["mainPowers"][step])).to_integral_value(rounding=ROUND_HALF_UP if pct else ROUND_FLOOR))*(100 if pct else 1)
                        integer(value,1,2147483647)
                        xp=int((Decimal(level["baseExperience"])*number(grade["experienceRate"])*number(data["cumulativeExperience"][step])).to_integral_value(rounding=ROUND_CEILING))
                        profiles.append(dict(itemLevel=level["itemLevel"],grade=grade["id"],slot=slot,mainKind=kind,enhance=step,mainValue=value,xpThreshold=xp))
            if not level["supported"]: continue
            official=data["rollBands"].get(level["rollBand"],{}).get(grade["id"],{})
            for family in FAMILIES:
                if family in official: choices=official[family]
                else:
                    kind=next(k for k,v in FAMILY.items() if v==family)
                    choices=estimated_choices(level["estimatedSubRanges"][kind],number(grade["estimatedRollPower"]),number(data["estimatedRollQuantum"]))
                for value,weight in choices: rolls.append(dict(itemLevel=level["itemLevel"],grade=grade["id"],family=family,value=value,weight=weight))
    materials=[dict(id=r["id"],slots="|".join(r["slots"]),experience=r["experience"],goldPerUnit=r["goldPerUnit"]) for r in data["materials"]]
    grouped={}
    for row in profiles: grouped.setdefault(tuple(row[k] for k in ("itemLevel","grade","slot","mainKind")),[]).append(row)
    supported={l["itemLevel"] for l in data["levels"] if l["supported"]}; cs=lambda v:json.dumps(v,ensure_ascii=True)
    lines=["// <auto-generated />", "// Run Tools/Config/GeneratEquiEnhan3CEA.py; edit Config/Equipment/EnhanceRules.json.", "namespace AstralOath.Server.Inventory;", "internal static class EquipmentEnhancementSource", "{", "    internal static EquipmentEnhancementProfile[] Profiles() =>", "    ["]
    for (level,grade,slot,kind),rows in grouped.items():
        identity="source-"+"-".join(map(str,(level,grade,slot,kind))); mains=",".join(str(r["mainValue"]) for r in rows); xp=",".join(str(r["xpThreshold"]) for r in rows); ok=level in supported
        lines.append(f'        new({cs(identity)}, {level}, {cs(grade)}, {cs(slot)}, {cs(kind)}, [{mains}], [{xp}], {str(ok).lower()}, '+('null' if ok else '"equipment_enhancement_cap"')+'),')
    drop_levels=" or ".join(str(level["itemLevel"]) for level in data["levels"] if level["supported"] and "fixedGrade" not in level)
    lines.extend(["    ];",f"    internal static bool IsDungeonLevel(int level) => level is {drop_levels};",
                  "    internal static EquipmentEnhancementRoll[] Rolls() =>","    ["])
    for row in rolls: lines.append('        new('+','.join([str(row['itemLevel']),cs(row['grade']),cs(row['family']),str(row['value']),str(row['weight'])])+'),')
    lines.extend(["    ];","    internal static EquipmentEnhancementMaterialRule[] Materials() =>","    ["])
    for row in data["materials"]: lines.append('        new('+cs(row['id'])+', ['+','.join(cs(s) for s in row['slots'])+'], '+str(row['experience'])+', '+str(row['goldPerUnit'])+'),')
    lines.extend(["    ];","    internal static EquipmentQualityRule[] Qualities() =>","    ["])
    for grade in data["grades"]: lines.append('        new('+cs(grade['id'])+', '+str(grade['initialSubstats'])+', ['+','.join(map(str,grade['addMilestones']))+']),')
    lines.extend(["    ];",'    internal static string[] AllowedSets() => ['+','.join(map(cs,data['allowedSets']))+'];', '    internal static int MainWeight(string kind) => kind switch',"    {"])
    for kind,weight in data["mainKindWeights"].items(): lines.append('        '+cs(kind)+' => '+str(weight)+',')
    lines.extend(['        _ => throw new System.IO.InvalidDataException("Unknown equipment main kind.")',"    };", "    internal static EquipmentEnhancementSuccess[] Successes() =>", "    ["])
    for success in data["successes"]: lines.append('        new('+cs(success['tier'])+', '+str(success['probabilityBp'])+', '+str(success['multiplierBp'])+'),')
    lines.extend(["    ];",'    internal const string RulesVersion = '+cs(data['rulesVersion'])+';', '    internal const string EconomyScope = '+cs(data['economyScope'])+';',"}"])
    manifest=dict(sourceConfig="Config/Equipment/EnhanceRules.json", sourceCanonicalSha256=hashlib.sha256(json.dumps(data,ensure_ascii=True,sort_keys=True,separators=(",", ":")).encode()).hexdigest(),provenance=data["provenance"],economyScope=data["economyScope"],precisionBoundary="Original source/official values and explicitly marked estimates coexist; see source provenance and Docs/Development/EquipmentEnhancement.md.")
    return {"Config/Tables/EquiEnhancProfil5ED7.csv":csv_text(list(profiles[0]),profiles), "Config/Tables/EquipEnhanceRollC21C.csv":csv_text(list(rolls[0]),rolls), "Config/Tables/EquiEnhanMateriaCEA4.csv":csv_text(list(materials[0]),materials), "Config/Tables/EquiEnhancSourceBF24.json":json.dumps(manifest,ensure_ascii=True,indent=2)+"\n", "Server/Host/Inventory/EquipmentEnhancementSource.g.cs":"\n".join(lines)+"\n"}


def main():
    parser=argparse.ArgumentParser(description=__doc__); parser.add_argument("--source",type=Path,default=SOURCE); parser.add_argument("--check",action="store_true"); args=parser.parse_args()
    source=args.source if args.source.is_absolute() else ROOT/args.source
    if not str(source).isascii(): parser.error("Equipment source paths must use ASCII")
    outputs=build(json.loads(source.read_text(encoding="utf-8-sig"))); drift=[]
    for relative,content in outputs.items():
        path=ROOT/relative; encoded=content.encode("utf-8")
        if args.check:
            if not path.exists() or path.read_bytes().replace(b"\r\n",b"\n") != encoded.replace(b"\r\n",b"\n"): drift.append(relative)
        else: path.parent.mkdir(parents=True,exist_ok=True); path.write_bytes(encoded)
    if drift: parser.exit(1,"Generated enhancement drift: "+", ".join(drift)+"\n")
    print("Equipment enhancement source validated; "+("outputs unchanged" if args.check else "generated five outputs"))


if __name__=="__main__": main()
