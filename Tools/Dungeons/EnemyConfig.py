"""Validate project-authored enemy definitions without a runtime or database."""
import re
import json
from pathlib import Path

KEY = re.compile(r"[a-z][a-z0-9_]{0,79}\Z")
STAT_BOUNDS = {
    "attack": (0, 1000000), "maxHealth": (1, 1000000000),
    "defense": (0, 1000000), "speed": (1, 10000),
    "critChanceBp": (0, 10000), "critDamageBp": (0, 1000000),
    "effectivenessBp": (0, 1000000), "effectResistanceBp": (0, 1000000),
}


# enemies 为 dict 敌方配置，root 为 Path 仓库根，monster_catalog 为可选 dict 怪物目录。返回 list[str] 全部校验问题。
def validate_enemies(enemies, *, root=Path(__file__).resolve().parents[2], monster_catalog=None):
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

    # value 为待验数组，at 为 str 节名。返回 list，模板额外包含神器强化石八档各自的守卫和首领。
    def rows(value, at):
        limit = 116 if at == "templates" else 100
        if type(value) is not list or not 1 <= len(value) <= limit:
            errors.append(at + f": expected 1..{limit} rows")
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

    if not fields(enemies, {"schema", "provenance", "monsterCatalog", "definitions", "templates", "formations"}, "enemies"):
        return errors
    integer(enemies["schema"], 2, 2, "enemies.schema")
    if type(enemies["provenance"]) is not dict:
        errors.append("enemies.provenance: expected metadata object")
    definitions = index(enemies["definitions"], {"id", "definitionId", "nameKey", "formId", "presentationId", "element", "skillIds"}, "definitions")
    templates = index(enemies["templates"], {"id", "level", "rank", "stats"}, "templates")
    formations = index(enemies["formations"], {"id", "waves"}, "formations")
    relative=enemies['monsterCatalog']
    if type(relative) is not str or not relative.isascii() or any(x in relative for x in ['\\',':']) or any(p in ('','.','..') for p in relative.split('/')):
        errors.append('enemies.monsterCatalog: expected a bounded relative ASCII path within Config')
    else:
        try:
            target=(Path(root)/'Config'/relative).resolve();base=(Path(root)/'Config').resolve()
            if not target.is_relative_to(base):raise ValueError('outside Config')
            if monster_catalog is None:monster_catalog=json.loads(target.read_text(encoding='utf-8-sig'))
        except (OSError,ValueError):errors.append('enemies.monsterCatalog: missing or unsafe original monster catalog')
    originals={}
    if type(monster_catalog) is dict and monster_catalog.get('schemaVersion')==1:
        originals={r['id']:r for r in monster_catalog.get('definitions',[]) if type(r) is dict and type(r.get('id')) is str}
    if not originals:errors.append('enemies.monsterCatalog: empty or invalid independent original monster registry')
    for ident, definition in definitions.items():
        original=originals.get(definition['definitionId']) if type(definition['definitionId']) is str else None
        if original is None:
            errors.append(f'definitions.{ident}: unregistered original monster identity');continue
        supported = {"definitionId":original['id'],"nameKey":original['nameKey'],"formId":original['formId'],
                     "presentationId":original['presentationId'],"skillIds":original['skillIds'],'element':original['element'].capitalize()}
        for key, expected in supported.items():
            if definition[key] != expected:
                errors.append(f"definitions.{ident}.{key}: unsupported model/skill identity")
    for ident, template in templates.items():
        integer(template["level"], 1, 120, f"templates.{ident}.level")
        if template["rank"] not in ("Normal", "Elite", "Boss"):
            errors.append(f"templates.{ident}.rank: unsupported unit rank")
        if fields(template["stats"], set(STAT_BOUNDS), f"templates.{ident}.stats"):
            for key, (low, high) in STAT_BOUNDS.items():
                integer(template["stats"][key], low, high, f"templates.{ident}.stats.{key}")
    for ident, formation in formations.items():
        waves=formation['waves']
        if type(waves) is not list or not 1<=len(waves)<=10:
            errors.append(f'formations.{ident}.waves: expected 1..10 waves');continue
        seen=set()
        for wi,wave in enumerate(waves):
            prefix=f'formations.{ident}.waves[{wi}]'
            if not fields(wave,{'id','isBoss','units'},prefix):continue
            if identifier(wave['id'],prefix+'.id'):
                if wave['id'] in seen:errors.append(prefix+': duplicate wave id')
                seen.add(wave['id'])
            if type(wave['isBoss']) is not bool:errors.append(prefix+'.isBoss: expected boolean')
            elif wave['isBoss']!=(wi==len(waves)-1):errors.append(prefix+'.isBoss: only the final wave is the boss wave')
            units=wave['units']
            if type(units) is not list or not 1<=len(units)<=4:
                errors.append(prefix+'.units: expected 1..4 units');continue
            for slot,unit in enumerate(units,1):
                at=prefix+f'.units[{slot-1}]'
                if not fields(unit,{'slot','definitionRef','templateRef'},at):continue
                integer(unit['slot'],slot,slot,at+'.slot')
                for key,target in [('definitionRef',definitions),('templateRef',templates)]:
                    if identifier(unit[key],at+'.'+key) and unit[key] not in target:errors.append(at+'.'+key+': unresolved reference')
    return errors
