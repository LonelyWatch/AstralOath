"""Import the source bank shared by the preview slime hit and the Burn ready cue."""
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
import hashlib
import json
import shutil
from pathlib import Path
import sys as OriginSys
OriginSys.path.insert(0, str(Path(__file__).resolve().parents[1]))
from SourceOrigins import SourceOrigins
SOURCE_ORIGINS = SourceOrigins()

ROOT = Path(__file__).resolve().parents[2]
OUTPUT = ROOT / "Assets/Game/Modules/BattleScene/Res/Sounds"
SHARED_IMPACT_BANK = "Assets/Game/Modules/CharacterPresentation/Res/Shared/Sounds/sound/gerneal.bank.bytes"


def sha256(path):
    return hashlib.sha256(__name_paths.read_path(path).read_bytes()).hexdigest()


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--source", type=Path, default=None)
    parser.add_argument("--check", action="store_true")
    args = parser.parse_args()
    source = SOURCE_ORIGINS.resolve("SevenEpicRaw", args.source.absolute() if args.source is not None else None).resolve(strict=True)
    source_bank = source / "sound/gerneal.bank"
    destination = ROOT / SHARED_IMPACT_BANK
    stg = json.loads((__name_paths.read_path(source / "stagept/m_slime_skill_01.stg")).read_text(encoding="utf-8"))
    hit = next(node for node in stg["entities"] if node["etty"] == "HIT")
    if hit["effect"] != "hit_new_blunt_normal.cfx":
        raise ValueError("Slime source HIT effect changed; review the audio mapping before import")
    burn_event_name = r"battle\soulburn\ready"
    burn_sample = r"assets\ui\se_ui_battle_soul_burn_on.wav"
    sound_index = (__name_paths.read_path(source / "sound/gerneal.yml")).read_text(encoding="utf-8")
    if f"    {burn_event_name}:\n        - {burn_sample}\n" not in sound_index:
        raise ValueError("Burn ready event or source sample changed in the shared bank index")
    source_bank_hash = sha256(source_bank)
    if not args.check and (not __name_paths.read_path(destination).is_file() or sha256(destination) != source_bank_hash):
        __name_paths.write_path(destination.parent).mkdir(parents=True, exist_ok=True)
        shutil.copyfile(__name_paths.read_path(source_bank), __name_paths.write_path(destination))
    if not __name_paths.read_path(destination).is_file() or sha256(destination) != source_bank_hash:
        raise ValueError("Imported impact bank is missing or differs from the read-only source")
    manifest = {
        "schemaVersion": 1,
        "importerSha256": sha256(Path(__file__)),
        "files": [{"source": "SevenEpicRaw/sound/gerneal.bank", "sourceSha256": source_bank_hash,
                   "asset": __name_paths.project_path(SHARED_IMPACT_BANK), "assetSha256": sha256(destination)}],
        "evidence": [{"source": "SevenEpicRaw/" + name, "sourceSha256": sha256(source / name)} for name in (
            "stagept/m_slime_skill_01.stg", "model/slime.scsp", "sound/master.strings.bank", "sound/sfx1.bank",
            "sound/voc.event.bank", "sound/ja/voc1.audio_ja.bank", "sound/gerneal.yml", "sound/events.yml")],
        "events": {
            "preview.slime.s1": {"attack": "event:/model/slime/ani/skill1", "bank": "sfx1.bank",
                "impact": "event:/effect/hit_new_blunt_normal", "impactBank": "gerneal.bank",
                "sourceHitEffect": hit["effect"], "sourceHitSeconds": 0.7},
            "burnReady": {"event": "event:/battle/soulburn/ready", "bank": "gerneal.bank",
                "sourceSample": burn_sample, "sourceEventId": "39f88ea3-22f3-4523-ad8a-16c691a45136"},
            "targetReactions": {"source": "CharacterLab/Configs/catalog.json characters[].voices[].eventPath",
                "suffix": "/ani/attacked", "banks": ["voc.event.bank", "ja/voc1.audio_ja.bank"]}
        }
    }
    text = json.dumps(manifest, ensure_ascii=False, indent=2) + "\n"
    manifest_path = OUTPUT / "source.json"
    if args.check:
        if __name_paths.read_path(manifest_path).read_text(encoding="utf-8") != text:
            raise ValueError("Battle audio source manifest differs; run import and review")
        print("Battle audio bank and source evidence PASS")
    else:
        __name_paths.write_path(manifest_path).write_text(text, encoding="utf-8", newline="\n")
        print("Imported source impact bank", __name_paths.read_path(destination).stat().st_size, "bytes")


if __name__ == "__main__":
    main()
