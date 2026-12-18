"""Render the existing CharacterLab Japanese level lines as independently addressable UI clips."""

import argparse
import hashlib
import json
from pathlib import Path
import re
import subprocess
import sys
import tempfile
import wave

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "Tools/CharacterAssets"))
from NamePaths import read_path

MODULES = ROOT / "Assets/Game/Modules"
OUTPUT = MODULES / "Home/Res/Sounds/LevelVoices"


def level_rows():
    catalog = json.loads(read_path(MODULES / "CharacterLab/Configs/Catalog.json").read_bytes())
    for character in catalog["characters"]:
        cid = character["id"]
        # The Japanese table has both _lv_ and _lvup_ keys. Follow the event,
        # taking one stable line per hero even if the event has several takes.
        voices = [v for v in character["voices"] if v["eventPath"].endswith("/evt/lvup")]
        bank = character["voiceBankAddress"].removeprefix("characterlab/source/sound/").removesuffix(".bank")
        if not re.fullmatch(r"c[0-9]+", cid) or not voices or not re.fullmatch(r"ja/voc[0-9]+\.audio_ja", bank):
            raise ValueError("Missing Japanese level event for " + cid)
        voice = min(voices, key=lambda v: v["audioTableKey"])
        if not voice["audioTableKey"].startswith("voc_" + cid + "_"):
            raise ValueError("Unexpected Japanese voice owner for " + cid)
        yield dict(hero=cid, event=voice["eventPath"], bank=bank, key=voice["audioTableKey"],
                   asset="LevelJa" + cid.capitalize() + ".ogg")


def stage_banks(rows, folder):
    manifest = json.loads(read_path(MODULES / "CharacterPresentation/Configs/ImportManifest.json").read_bytes())
    entries = {row["source"]: row for row in manifest["entries"]}
    for bank in sorted({"master", "master.strings", "voc.event"} | {row["bank"] for row in rows}):
        row = entries["sound/" + bank + ".bank"]
        data = read_path(ROOT / row["path"]).read_bytes()
        if hashlib.sha256(data).hexdigest() != row["outputSha256"] or row["outputSha256"] != row["sourceSha256"]:
            raise ValueError("Bank differs from the project import manifest: " + bank)
        path = folder / (bank + ".bank")
        path.parent.mkdir(exist_ok=True)
        path.write_bytes(data)


def encode(path):
    with wave.open(str(path), "rb") as clip:
        if (clip.getframerate(), clip.getsampwidth(), clip.getnchannels()) != (48000, 2, 2):
            raise ValueError("Expected 48 kHz stereo PCM: " + str(path))
        pcm = clip.readframes(clip.getnframes())
    # FMOD's offline writer adds a varying number of whole silent buffers.
    # Preserve the complete nonzero signal and discard only digital silence.
    first = (len(pcm) - len(pcm.lstrip(b"\0"))) // 4
    end = (len(pcm.rstrip(b"\0")) + 3) // 4
    if end - first < 4800:
        raise ValueError("Empty level voice: " + str(path))
    return subprocess.run(["ffmpeg", "-v", "error", "-f", "s16le", "-ar", "48000", "-ac", "2", "-i", "-",
                           "-ac", "1", "-c:a", "libvorbis", "-q:a", "4", "-fflags", "+bitexact",
                           "-flags:a", "+bitexact", "-map_metadata", "-1", "-f", "ogg", "-"],
                          input=pcm[4 * first:4 * end], stdout=subprocess.PIPE, check=True).stdout


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--probe", type=Path, required=True, help="Built Tools/Summon/AudioProbe/AudioProbe.csproj")
    parser.add_argument("--check", action="store_true")
    args = parser.parse_args()
    sys.path.insert(0, str(ROOT / "Tools/Arena"))
    from ImportArenaArt import metadata, write
    rows = list(level_rows())
    template = read_path(OUTPUT.parent / "Growth/HeroLevelUp.wav.meta").read_text()
    settings = "AudioImporter:" + template.split("AudioImporter:", 1)[1]
    settings = settings.replace("compressionFormat: 0", "compressionFormat: 1").replace("preloadAudioData: 0", "preloadAudioData: 1")
    metadata(OUTPUT, args.check, "folderAsset: yes\nDefaultImporter:\n  externalObjects: {}\n")
    with tempfile.TemporaryDirectory(dir=ROOT / ".artifacts", prefix="level-voice-") as tmp:
        folder = Path(tmp)
        stage_banks(rows, folder)
        for start in range(0, len(rows), 12):
            batch = rows[start:start + 12]
            command = [ROOT / ".tools/dotnet/dotnet.exe", args.probe.resolve(strict=True), ROOT, folder]
            for row in batch:
                # AudioProbe directly resolves a programmer key for a sample,
                # avoiding random FMOD event selection and reverb.
                command.extend([row["key"], "{}", row["bank"], folder / (row["hero"] + ".wav")])
            subprocess.run(command, check=True, stdout=subprocess.PIPE)
            for row in batch:
                path = OUTPUT / row["asset"]
                data = encode(folder / (row["hero"] + ".wav"))
                write(path, data, args.check)
                metadata(path, args.check, settings)
    print(f"{len(rows)} Japanese level voices {'verified' if args.check else 'rendered'}")


if __name__ == "__main__":
    main()
