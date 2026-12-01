"""Archive public Hero Library equipment panels for a dated arena design review."""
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
from datetime import date
import gzip
import hashlib
import json
from pathlib import Path
from urllib.request import Request, urlopen

ROOT = Path(__file__).resolve().parents[2]
HERO_INDEX = "https://e7-optimizer-game-data.s3-accelerate.amazonaws.com/herodata.json"
BUILDS = "https://krivpfvxi0.execute-api.us-west-2.amazonaws.com/dev/getBuilds"
PANEL = ("unitCode", "unitName", "createDate", "sets", "artifactCode", "gs", "atk",
         "def", "hp", "spd", "chc", "chd", "eff", "efr")
REFERENCE_OPPONENTS = {"Harsetti", "Notos", "Lady of the Scales", "Boss Arunka", "Ruele of Light",
                       "Lone Crescent Bellona", "Monarch of the Sword Iseria", "Lisette"}


def get_payload(url, path, offline, hero_name=None):
    if __name_paths.read_path(path).exists():
        return gzip.decompress(__name_paths.read_path(path).read_bytes())
    if offline:
        raise FileNotFoundError(path.name)
    body = hero_name.encode() if hero_name is not None else None
    request = Request(url, data=body, headers={"Content-Type": "application/x-www-form-urlencoded",
                                               "User-Agent": "AstralOath arena source review"})
    with urlopen(request, timeout=35) as response:
        payload = response.read()
    json.loads(payload)
    __name_paths.write_path(path).write_bytes(gzip.compress(payload, mtime=0))
    return payload


def summarize(code, name, payload):
    panels = []
    for build in json.loads(payload)["data"]:
        if build["unitCode"] != code or build["unitName"] != name:
            raise ValueError(f"Unexpected hero in the data for {name}")
        panels.append({field: build[field] for field in PANEL})
    result = dict(id=code, hero=name, sampleCount=len(panels), responseSha256=hashlib.sha256(payload).hexdigest())
    if panels:
        panels.sort(key=lambda p: (int(p["gs"]), p["createDate"], json.dumps(p, sort_keys=True)))
        dates = [p["createDate"] for p in panels]
        result.update(oldest=min(dates), newest=max(dates), samplesByGsPercentile={
            f"p{q}": panels[round((len(panels) - 1) * q / 100)] for q in (0, 10, 25, 50, 75, 90, 100)})
    return result


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--responses", type=Path, required=True, help="Directory for compressed source responses")
    parser.add_argument("--output", type=Path, required=True)
    parser.add_argument("--date", default=date.today().isoformat(), help="Date of the captured sources")
    parser.add_argument("--offline", action="store_true", help="Use the saved responses only")
    args = parser.parse_args()
    __name_paths.write_path(args.responses).mkdir(exist_ok=True, parents=True)
    index = json.loads(get_payload(HERO_INDEX, args.responses / "public-hero-index.json.gz", args.offline))
    names = {record["code"]: name for name, record in index.items()}
    with (__name_paths.read_path(ROOT / "Config/Tables/battle_heroes.csv")).open(encoding="utf-8-sig", newline="") as stream:
        codes = {record["id"] for record in csv.DictReader(stream)}
    codes.update(code for code, name in names.items() if name in REFERENCE_OPPONENTS)
    codes.add("c0002")  # Hero Library's separate, playable Mercedes.
    heroes = []
    for code in sorted(codes.intersection(names)):
        name = names[code]
        try:
            payload = get_payload(BUILDS, args.responses / (code + ".json.gz"), args.offline, name)
            heroes.append(summarize(code, name, payload))
        except OSError as error:
            heroes.append(dict(id=code, hero=name, sampleCount=0, unavailable=str(error)))
    __name_paths.write_path(args.output).write_text(json.dumps(dict(retrievedLocalDate=args.date, heroes=heroes),
                                      ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    print(f"{sum(bool(h['sampleCount']) for h in heroes)} heroes, {sum(h['sampleCount'] for h in heroes)} equipped builds")


if __name__ == "__main__":
    main()
