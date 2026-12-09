"""Import the source HUD sprites referenced by the battle roster CSV files."""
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
import io
import json
import re
import uuid
from pathlib import Path
__names_sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
from SourceOrigins import SourceOrigins
SOURCE_ORIGINS = SourceOrigins()

from PIL import Image

__names_sys.path.insert(0, str(__names_file.parent))
from UnityMeta import native_texture_meta


REPO = Path(__file__).resolve().parents[2]
HUD = REPO / "Assets/Game/Modules/BattleScene/Res/Textures/Hud"
MANIFEST = HUD / "source-manifest.json"
ROLE_NAMES = {"thief": "assassin", "soul_weaver": "manauser"}


def table(name):
    with (__name_paths.read_path(REPO / "Config/Tables" / f"{name}.csv")).open(encoding="utf-8-sig", newline="") as source:
        return list(csv.DictReader(source))


def roster_art(heroes, skills, source):
    files = {
        "Skills/_frame_passive.png": "skill/_frame_passive.png",
        "Skills/cm_cool_skill.png": "img/cm_cool_skill.png",
        "Skills/cm_cool_skill_passive.png": "img/cm_cool_skill_passive.png",
    }
    for hero in heroes:
        identifier = hero["id"]
        for suffix in ("s", "su"):
            name = f"{identifier}_{suffix}.png"
            files[f"Faces/{name}"] = f"face/{name}"
        role = ROLE_NAMES.get(hero["heroClass"], hero["heroClass"])
        for name in (f"cm_icon_prom{hero['element']}.png", f"cm_icon_role_{role}.png"):
            files[name] = f"img/{name}"
    for skill in skills:
        for field in ("iconAsset", "speedUpIconAsset", "alternateIconAsset"):
            if not skill.get(field):
                continue
            leaf = skill[field]
            if not re.fullmatch(r"[a-z0-9_]+\.png", leaf):
                raise ValueError(f"Skill icon must be a PNG filename: {leaf}")
            path = Path("Skills") / leaf
            files[path.as_posix()] = f"skill/{path.name}"
        if skill["target"] == "passive":
            name = f"pa_{skill['heroId']}_{skill['slot']}.png"
            original = f"skill/{name}"
            if __name_paths.read_path(SOURCE_ORIGINS.resolve(f"SevenEpicRaw/{original}", source)).is_file():
                files[f"Skills/{name}"] = original
    return files


def contained(root, relative):
    path = (root / relative).resolve()
    if not path.is_relative_to(root):
        raise ValueError(f"Asset escaped its root: {relative}")
    return path


def import_art(source, files, check=False):
    manifest = json.loads(__name_paths.read_path(MANIFEST).read_text(encoding="utf-8-sig"))
    registered = {__name_paths.logical_asset_path(HUD, row["asset"]):
                  {**row, "asset": __name_paths.asset_path(HUD, row["asset"])} for row in manifest["assets"]}
    template = (__name_paths.read_path(HUD / "Skills/sk_c1001_1.png.meta")).read_text(encoding="utf-8-sig")
    template = native_texture_meta(template)
    additions = []
    outputs = []
    hud = HUD.resolve()
    for asset, original in sorted(files.items()):
        relative = f"SevenEpicRaw/{original}"
        data = __name_paths.read_path(SOURCE_ORIGINS.resolve(relative, source)).read_bytes()
        with Image.open(__name_paths.read_path(io.BytesIO(data))) as image:
            if image.format != "PNG":
                raise ValueError(f"Expected PNG: {relative}")
            bounds = image.convert("RGBA").getchannel("A").getbbox()
            if bounds is None:
                raise ValueError(f"Entirely transparent sprite: {relative}")
            entry = {"asset": __name_paths.asset_path(HUD, asset), "source": relative, "sha256": hashlib.sha256(data).hexdigest(),
                     "width": image.width, "height": image.height, "alphaBoundsLTRB": list(bounds)}
        previous = registered.get(asset)
        if previous is None:
            additions.append(entry)
        elif previous != entry:
            raise ValueError(f"Existing source manifest differs: {asset}")
        target = contained(hud, asset)
        metadata = target.with_suffix(".png.meta")
        if check:
            if not __name_paths.read_path(target).is_file() or __name_paths.read_path(target).read_bytes() != data or not __name_paths.read_path(metadata).is_file():
                raise ValueError(f"Imported sprite or metadata differs: {asset}")
        else:
            outputs.append((target, metadata, data))
    if check and additions:
        raise ValueError("Missing roster entries in the source manifest: " + ", ".join(row["asset"] for row in additions))
    for target, metadata, data in outputs:
        __name_paths.write_path(target.parent).mkdir(parents=True, exist_ok=True)
        if not __name_paths.read_path(target).exists() or __name_paths.read_path(target).read_bytes() != data:
            __name_paths.write_path(target).write_bytes(data)
        if not __name_paths.read_path(metadata).exists():
            guid = uuid.uuid5(uuid.NAMESPACE_URL, "astraloath:" + target.relative_to(REPO).as_posix()).hex
            __name_paths.write_path(metadata).write_text(re.sub(r"(?m)^guid: [0-9a-f]+$", "guid: " + guid, template, count=1),
                                encoding="utf-8", newline="\n")
    if additions:
        manifest["assets"].extend(additions)
        __name_paths.write_path(MANIFEST).write_text(json.dumps(manifest, ensure_ascii=False, indent=2) + "\n", encoding="utf-8", newline="\n")
    print(f"{'Verified' if check else 'Imported'} {len(files)} roster HUD sprites, {len(additions)} new manifest entries.")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--source", type=Path, default=None)
    parser.add_argument("--check", action="store_true")
    args = parser.parse_args()
    source = SOURCE_ORIGINS.resolve("SevenEpic", args.source.absolute() if args.source is not None else None).resolve(strict=True)
    import_art(source, roster_art(table("battle_heroes"), table("battle_skills"), source), args.check)


if __name__ == "__main__":
    main()
