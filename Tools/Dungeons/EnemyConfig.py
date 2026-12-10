"""Validate project-authored enemy definitions without a runtime or database."""
import re

KEY = re.compile(r"[a-z][a-z0-9_]{0,79}\Z")
STAT_BOUNDS = {
    "attack": (0, 1000000), "maxHealth": (1, 1000000000),
    "defense": (0, 1000000), "speed": (1, 10000),
    "critChanceBp": (0, 10000), "critDamageBp": (0, 1000000),
    "effectivenessBp": (0, 1000000), "effectResistanceBp": (0, 1000000),
}


def validate_enemies(enemies):
    """Return authoring errors; every row, including unused rows, is validated."""
    errors = []

    def fields(value, expected, at):
        if type(value) is not dict:
            errors.append(at + ": expected object")
            return False
        missing, unknown = expected - value.keys(), value.keys() - expected
        errors.extend(at + ": missing " + key for key in sorted(missing))
        errors.extend(at + ": unknown field " + key for key in sorted(unknown))
        return not missing and not unknown

    def integer(value, low, high, at):
        if type(value) is not int or not low <= value <= high:
            errors.append(at + ": integer outside bounds")

    def rows(value, at):
        if type(value) is not list or not 1 <= len(value) <= 100:
            errors.append(at + ": expected 1..100 rows")
            return []
        return value

    def identifier(value, at):
        valid = type(value) is str and KEY.fullmatch(value) is not None
        if not valid:
            errors.append(at + ": invalid bounded ASCII key")
        return valid

    def index(values, required, at):
        result = {}
        for i, row in enumerate(rows(values, at)):
            location = f"{at}[{i}]"
            if not fields(row, required, location):
                continue
            if identifier(row["id"], location + ".id"):
                if row["id"] in result:
                    errors.append(location + ": duplicate id")
                result[row["id"]] = row
        return result

    if not fields(enemies, {"schema", "provenance", "definitions", "templates", "formations"}, "enemies"):
        return errors
    integer(enemies["schema"], 1, 1, "enemies.schema")
    if type(enemies["provenance"]) is not dict:
        errors.append("enemies.provenance: expected metadata object")
    definitions = index(enemies["definitions"], {"id", "definitionId", "nameKey", "formId", "presentationId", "element", "skillIds"}, "definitions")
    templates = index(enemies["templates"], {"id", "level", "rank", "stats"}, "templates")
    formations = index(enemies["formations"], {"id", "units"}, "formations")
    for ident, definition in definitions.items():
        supported = {"definitionId": "preview.slime", "nameKey": "battle.preview.slime",
                     "formId": "preview", "presentationId": "slime", "skillIds": ["preview.slime.s1"]}
        for key, expected in supported.items():
            if definition[key] != expected:
                errors.append(f"definitions.{ident}.{key}: unsupported model/skill identity")
        if definition["element"] not in ("Fire", "Ice", "Wind", "Dark"):
            errors.append(f"definitions.{ident}.element: unsupported presentation element")
    for ident, template in templates.items():
        integer(template["level"], 1, 10000, f"templates.{ident}.level")
        if template["rank"] not in ("Normal", "Elite", "Boss"):
            errors.append(f"templates.{ident}.rank: unsupported unit rank")
        if fields(template["stats"], set(STAT_BOUNDS), f"templates.{ident}.stats"):
            for key, (low, high) in STAT_BOUNDS.items():
                integer(template["stats"][key], low, high, f"templates.{ident}.stats.{key}")
    for ident, formation in formations.items():
        units = formation["units"]
        if type(units) is not list or not 1 <= len(units) <= 4:
            errors.append(f"formations.{ident}.units: expected 1..4 units")
            continue
        for slot, unit in enumerate(units, 1):
            at = f"formations.{ident}.units[{slot - 1}]"
            if not fields(unit, {"slot", "definitionRef", "templateRef"}, at):
                continue
            integer(unit["slot"], slot, slot, at + ".slot")
            for key, target in [("definitionRef", definitions), ("templateRef", templates)]:
                if identifier(unit[key], at + "." + key) and unit[key] not in target:
                    errors.append(at + "." + key + ": unresolved reference")
    return errors
