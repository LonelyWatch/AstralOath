"""Import official zh-CN battle text, or verify Luban's localization input."""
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
import hashlib
import json
import re
from decimal import Decimal
from pathlib import Path


ROOT = Path(__file__).resolve().parents[2]
CONFIG = ROOT / "Config"
TABLES = CONFIG / "Tables"
SOURCE = CONFIG / "BattleText" / "original-zhs.json"
MESSAGES = TABLES / "battle_messages.csv"
STATUS_ASSETS = ROOT / "Assets/Game/Modules/BattleScene/Res/Textures/Hud/Statuses/source.json"
PERCENT = re.compile(r"\{per(?:_s)?\((\w+)\)\}")
COLOR = re.compile(r"<#([\da-fA-F]{6})>")
TEXT_PATH = "text/zhs/text.db"
STATUS_TEXT_IDS = {
    "stic_bless": "stic_revival",
    "stic_endure_1": "stic_endure",
    "stic_debuf_impossible": "stic_res_up",
    "stic_spiritlord_keep": "stic_spiritlord",
    "stic_spirit_keep": "stic_spirit",
    "stic_showtime_aura": "stic_showtime",
    "stic_manafield_keep": "stic_manafield",
    "stic_detection_keep": "stic_detection",
    "stic_target": "stic_sign",
    "stic_att_inc": "stic_weekthrough",
    "stic_illusion_aura": "stic_illusion",
    "stic_lovely_aura": "stic_lovely",
    "stic_wargod_aura": "stic_wargod",
}


def read_json(path):
    return json.loads(__name_paths.read_path(path).read_text(encoding="utf-8"))


def read_csv(path):
    with __name_paths.read_path(path).open(encoding="utf-8", newline="") as source:
        return list(csv.DictReader(source))


def require(condition, message):
    if not condition:
        raise ValueError(message)


def records(export, name):
    result = {}
    for member in (name, name + "_grade3"):
        columns_path = export / f"{member}.columns.json"
        rows_path = export / f"{member}.source.json"
        has_columns = __name_paths.read_path(columns_path).is_file()
        has_rows = __name_paths.read_path(rows_path).is_file()
        if member != name and not has_columns and not has_rows:
            continue
        require(has_columns and has_rows, f"Incomplete original export: {member}")
        columns = read_json(columns_path)
        require(set(columns.values()) == set(range(len(columns))),
                f"Original export schema indexes are invalid: {member}")
        for key, values in read_json(rows_path).items():
            # Existing native export caches retain exactly one CDBM row terminator.
            if len(values) == len(columns) + 1 and values[-1] == "":
                values = values[:-1]
            require(len(values) == len(columns), f"Original export column count differs: {member}/{key}")
            require(key not in result, f"Duplicate original source identity: {member}/{key}")
            result[key] = {field: values[index] for field, index in columns.items()}
    return result


def followup_graphs():
    skills = read_csv(TABLES / "battle_skills.csv")
    by_id = {row["id"]: row for row in skills}
    slots = {(row["heroId"], row["slot"]): row for row in skills}
    for effect in read_csv(TABLES / "battle_skill_effects.csv"):
        if effect["operation"] == "trigger_readiness":
            parent = by_id[effect["skillId"]]
            hero = parent["heroId"]
            graph_slot = slots[hero, effect["turns"]]
            key = f"battle.skill.{parent['id']}.followup.{graph_slot['presentationId']}.name"
            yield key, hero, parent["slot"], graph_slot["slot"]


# The fixed r4262 hidden follow-up has no own ZHS description. Keep a dedicated
# project key while recording the actual S1 text row and parameter owner.
DESCRIPTION_SOURCE_ALIASES = {
    "sk_c2048_4": "sk_c2048_1",
    "sk_c4051_6": "sk_c4051_2",
    "sk_c1089_4": "sk_c1089_2",
    "sk_c2053_5": "sk_c2053_2",
    "sk_c2053_7": "sk_c2053_2",
    "sk_c3091_4": "sk_c3091_2",
    "sk_c3095_4": "sk_c3095_1",
    "sk_c2043_4": "sk_c2043_1",
    "sk_c1100_4": "sk_c1100_2",
}


def description_source(selected, skills, text):
    if selected["sk_description"] in text:
        return selected
    alias_id = DESCRIPTION_SOURCE_ALIASES.get(selected["id"])
    require(alias_id is not None, f"Missing original description: {selected['id']}/{selected['sk_description']}")
    require(alias_id in skills and skills[alias_id]["sk_description"] in text,
            f"Missing reviewed description source: {selected['id']} -> {alias_id}")
    return skills[alias_id]


MECHANIC_SOURCES = {
    "dual_attack": "stic_coop",
    "extra_turn": "stic_addturn",
    "piercing": "stic_piercing",
}


def mechanic_text_ids():
    for mechanic, source_id in MECHANIC_SOURCES.items():
        yield f"battle.inspect.{mechanic}.name", source_id + "_skeffnm", source_id
        yield f"battle.inspect.{mechanic}.description", source_id + "_de", source_id


def build_source(export, release, manifest_sha256):
    text = read_json(export / "text.zhs.json")
    skills = records(export, "skill_player")
    statuses = records(export, "cs_player")
    entries = {}

    def add(key, text_id, source_id, row=None, section_prefix=None):
        raw = text[text_id]
        require(bool(raw), f"Empty original value: {text_id}")
        entry = {"sourceId": source_id, "textId": text_id, "text": raw}
        if section_prefix is not None:
            entry["sectionPrefix"] = section_prefix
        fields = {}
        for name in PERCENT.findall(raw):
            if name in ("ps_refer", "ps_refer2"):
                owner = row
                # Elena's hidden heal uses the visible passive's exact description and parameter.
                if not row["sk_passive"] and row["id"] == "sk_c1091_4":
                    owner = skills.get("sk_c1091_2")
                    require(owner and owner["sk_description"] == text_id,
                            f"Mismatched passive parameter owner for {source_id}")
                require(owner["sk_passive"] in statuses, f"Missing passive parameter owner for {source_id}")
                passive = statuses[owner["sk_passive"]]
                field = "cs_refer" if name == "ps_refer" else "cs_refer2"
                fields[name] = {"sourceField": passive["id"] + "." + field, "value": passive[field]}
            else:
                fields[name] = {"sourceField": row["id"] + "." + name, "value": row[name]}
        if fields:
            entry["parameters"] = fields
        entries[key] = entry

    for skill in read_csv(TABLES / "battle_skills.csv"):
        base_id = f"sk_{skill['heroId']}_{skill['slot']}"
        base = skills[base_id]
        upgraded = skills.get(base_id + "u")
        awakened = upgraded and upgraded["base_skill"] == base_id and upgraded["parent_skill"] == upgraded["id"]
        selected = upgraded if awakened else base
        prefix = f"battle.skill.{skill['id']}"
        name_id = selected["name"]
        if name_id not in text:
            owner = {"sk_c4051_6": "sk_c4051_2", "sk_c2053_5": "sk_c2053_2"}.get(selected["id"])
            require(owner in skills and skills[owner]["name"] in text,
                    f"Missing original skill name: {selected['id']}/{name_id}")
            name_id = skills[owner]["name"]
        add(skill["nameKey"], name_id, selected["id"])
        if name_id != selected["name"]:
            entries[skill["nameKey"]]["sourceAliasReason"] = "Selected name absent, actual base/public passive name"
        entries[skill["nameKey"]]["sourceIcon"] = selected["sk_icon"]
        description = description_source(selected, skills, text)
        add(skill["descriptionKey"], description["sk_description"], description["id"], description)
        if description is not selected and selected["id"] != "sk_c2048_4":
            entries[skill["descriptionKey"]]["sourceAliasReason"] = "Hidden owner description"
        if awakened:
            add(prefix + ".unawakened.description", base["sk_description"], base_id, base)
        burn_id = selected["soulburn_skill"]
        require(bool(burn_id) == (int(skill["soulBurnCost"]) > 0), f"Soulburn coverage differs for {base_id}")
        if burn_id:
            burn = skills[burn_id]
            add(prefix + ".burn.description", burn["sk_description"], burn_id, burn)
        if skill.get("alternateDescriptionKey"):
            variants = selected["skillset"].split(",")
            require(len(variants) == 2, f"Expected two form-dependent variants for {base_id}")
            variant = skills[records(export, "skillset_player")[variants[1]]["id"]]
            if variant["id"] == "sk_c3093_1_ss_2" and variant["sk_description"] not in text:
                # The second random branch repeats the first name field. Its own title
                # identifies a unique section of the explicitly linked parent skill.
                title = variant["id"] + "_sknm"
                require(variant["parent_skill"] == selected["id"] and title in text,
                        f"Missing reviewed random branch text for {base_id}")
                add(skill["alternateNameKey"], title, variant["id"])
                entries[skill["alternateNameKey"]]["sourceAliasReason"] = "Branch title from parent section"
                add(skill["alternateDescriptionKey"], selected["sk_description"], selected["id"], selected,
                    section_prefix=text[title] + "：")
            else:
                add(skill["alternateNameKey"], variant["name"], variant["id"])
                add(skill["alternateDescriptionKey"], variant["sk_description"], variant["id"], variant,
                    section_prefix="（歌姬）" if skill.get("alternatePresentationStatus") == "Idol" else None)
        if skill["speedUpDescriptionKey"]:
            options = selected["skillset"].split(",")
            require(len(options) == 2, f"Review original speed-up variant selection for {base_id}")
            variant = skills[options[1]]
            add(skill["speedUpNameKey"], variant["name"], variant["id"])
            variant_title = text[variant["name"]]
            description_id = variant["sk_description"]
            if description_id in text:
                add(skill["speedUpDescriptionKey"], description_id, variant["id"], variant)
            else:
                add(skill["speedUpDescriptionKey"], selected["sk_description"], selected["id"], selected,
                    section_prefix=variant_title + "：")

    for key, hero, parent_slot, graph_slot in followup_graphs():
        parent = skills[f"sk_{hero}_{parent_slot}"]
        matches = []
        for field, operation in parent.items():
            if not field.startswith("sk_add_eff") or operation != "SKILLUSE":
                continue
            index = field.removeprefix("sk_add_eff")
            hidden_slot = parent[f"sk_eff_value{index}"]
            triggered = skills[f"sk_{hero}_{hidden_slot}"]
            if triggered["skillact"] == f"sk_{hero}_{graph_slot}":
                matches.append(triggered)
        require(len(matches) == 1, f"Expected one original triggered skill matching {key}")
        variant = matches[0]
        add(key, variant["name"], variant["id"])

    for status in read_json(STATUS_ASSETS)["statuses"]:
        texture_id = __name_paths.source_name(Path(status["asset"]).stem)
        text_id = STATUS_TEXT_IDS.get(texture_id, texture_id)
        prefix = "battle.status." + status["kind"].lower()
        source_id = "lovely" if texture_id == "stic_lovely_aura" else texture_id
        add(prefix + ".name", text_id + "_skeffnm", source_id)
        add(prefix + ".description", text_id + "_de", source_id)

    if any(row["operation"] == "war_god_ally_death" for row in read_csv(TABLES / "battle_skill_effects.csv")):
        status = statuses["pa_c2019_8_1"]
        add("battle.status.wargod.name", "stic_wargod_skeffnm", status["id"])
        add("battle.status.wargod.description", "stic_wargod_de", status["id"])
    for key, text_id, source_id in mechanic_text_ids():
        add(key, text_id, source_id)
    return {
        "schemaVersion": 1,
        "locale": "zh-CN",
        "release": release,
        "manifestSha256": manifest_sha256,
        "textPath": TEXT_PATH,
        "textSha256": hashlib.sha256((__name_paths.read_path(export / "text.zhs.raw")).read_bytes()).hexdigest(),
        "entries": dict(sorted(entries.items())),
    }


def render(entry):
    raw = entry["text"]
    if prefix := entry.get("sectionPrefix"):
        matches = [line[len(prefix):] for line in raw.split(r"\n") if line.startswith(prefix)]
        require(len(matches) == 1, f"Cannot find unique original section in {entry['textId']}")
        raw = matches[0]

    def percent(match):
        parameter = entry["parameters"][match[1]]
        value = Decimal(parameter["value"]) * 100
        return format(value.normalize(), "f")

    value = PERCENT.sub(percent, raw)
    value = COLOR.sub(r"<color=#\1>", value).replace("</>", "</color>").replace(r"\n", "\n")
    require(not any(marker in value for marker in ("{", "}", "<#", "</>")),
            f"Unsupported display syntax in {entry['textId']}")
    return value


def validate_coverage(entries):
    expected = {key for key, *_ in mechanic_text_ids()}
    expected.update(key for key, *_ in followup_graphs())
    for skill in read_csv(TABLES / "battle_skills.csv"):
        expected.update((skill["nameKey"], skill["descriptionKey"]))
        if int(skill["soulBurnCost"]):
            expected.add(f"battle.skill.{skill['id']}.burn.description")
        if skill.get("alternateNameKey"):
            expected.update((skill["alternateNameKey"], skill["alternateDescriptionKey"]))
        if skill["speedUpNameKey"]:
            expected.update((skill["speedUpNameKey"], skill["speedUpDescriptionKey"]))
    for status in read_json(STATUS_ASSETS)["statuses"]:
        prefix = "battle.status." + status["kind"].lower()
        expected.update((prefix + ".name", prefix + ".description"))
    missing = expected - entries.keys()
    require(not missing, "Missing original text: " + ", ".join(sorted(missing)))


def sync_messages(entries, check):
    rows = read_csv(MESSAGES)
    index = {row["key"]: row for row in rows}
    require(len(index) == len(rows), "Duplicate keys in battle_messages.csv")
    for key, entry in entries.items():
        value = render(entry)
        if check:
            require(key in index and index[key]["zhCn"] == value, f"Original text has drifted: {key}")
            continue
        if key not in index:
            row = {"##": "", "key": key, "zhCn": value}
            index[key] = row
            rows.append(row)
        else:
            index[key]["zhCn"] = value
    if not check:
        with __name_paths.write_path(MESSAGES).open("w", encoding="utf-8", newline="") as target:
            writer = csv.DictWriter(target, fieldnames=("##", "key", "zhCn"), lineterminator="\n")
            writer.writeheader()
            writer.writerows(rows)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    mode = parser.add_mutually_exclusive_group(required=True)
    mode.add_argument("--check", action="store_true", help="Validate the current table against the checked-in source.")
    mode.add_argument("--sync", action="store_true", help="Refresh the current table from the checked-in source.")
    mode.add_argument("--import-export", type=Path, help="Import selected rows from a locally decoded game-data export.")
    parser.add_argument("--release", help="Official source release ID, required with --import-export.")
    parser.add_argument("--manifest-sha256", help="SHA-256 of the official release manifest, required with --import-export.")
    options = parser.parse_args()
    if options.import_export:
        if not options.release or not re.fullmatch(r"[\da-fA-F]{64}", options.manifest_sha256 or ""):
            parser.error("--import-export requires --release and a valid --manifest-sha256")
        source = build_source(options.import_export, options.release, options.manifest_sha256.lower())
    else:
        source = read_json(SOURCE)
    entries = source["entries"]
    validate_coverage(entries)
    for key, entry in entries.items():
        display_hash = hashlib.sha256(render(entry).encode("utf-8")).hexdigest()
        if options.import_export:
            entry["displaySha256"] = display_hash
        else:
            require(entry["displaySha256"] == display_hash, f"Original text checksum differs: {key}")
    if options.import_export:
        __name_paths.write_path(SOURCE.parent).mkdir(exist_ok=True)
        __name_paths.write_path(SOURCE).write_text(json.dumps(source, ensure_ascii=False, indent=2) + "\n", encoding="utf-8", newline="\n")
    sync_messages(entries, options.check)
    print(f"Verified {len(entries)} original {source['locale']} battle text entries ({source['release']}).")


if __name__ == "__main__":
    main()
