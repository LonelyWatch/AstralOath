"""Import the original account Rank animation, backing and particle assets."""
from __future__ import annotations

import argparse
import hashlib
import io
import json
import os
from pathlib import Path
import plistlib
import re
import subprocess
import sys
import wave

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "Tools"))
from SourceOrigins import SourceOrigins
sys.path[:0] = [str(ROOT / "Tools/CharacterAssets"), str(ROOT / "Tools/Arena")]
from Convert import decode_scsp, decode_sct
from ImportArenaArt import UNCOMPRESSED_UI, metadata, texture_importer, write
from InspectDraftLayout import Csb
sys.path.insert(0, str(ROOT / "Tools/Common"))
from ImportInventoryAudio import trimmed

DESTINATION = ROOT / "Assets/Game/Modules/FoundationDemo/Res/RankUp"
REUSED_ART = {
    "img/_grow.png": "Assets/Game/Common/Res/Textures/Hud/Grow.png",
    "img/cm_icon_etcarrow.png": "Assets/Game/Modules/Home/Res/Textures/Inventory/Equipment/Management/CmIconEtcarrow.png",
    "font/daum.ttf": "Assets/Game/Common/Res/Fonts/EpicSeven.ttf",
}


def digest(data):
    return hashlib.sha256(data).hexdigest()


def packed_json(value):
    return (json.dumps(value, ensure_ascii=False, separators=(",", ":")) + "\n").encode()


def make_import(source, probe, check):
    entries = []
    hashes = {}

    def read(name):
        data = (source / name).read_bytes()
        hashes[name] = digest(data)
        return data

    def export(name, data, original):
        path = DESTINATION / name
        write(path, data, check)
        if path.suffix == ".png":
            UNCOMPRESSED_UI.add(path.stem)
            importer = texture_importer(path, sprite=False)
        elif path.suffix == ".wav":
            template = (ROOT / "Assets/Game/Common/Res/Sounds/UiRosterScroll.wav.meta").read_text(encoding="utf-8-sig")
            importer = "AudioImporter:" + template.split("AudioImporter:", 1)[1].replace("compressionFormat: 1", "compressionFormat: 0")
            importer = re.sub(r"(?m)^  userData:.*$", "  userData: AstralOath.ImportOverride", importer)
        else:
            importer = "TextScriptImporter:\n  externalObjects: {}\n"
        metadata(path, check, importer)
        if path.suffix == ".wav" and "  userData: AstralOath.ImportOverride" not in path.with_suffix(".wav.meta").read_text(encoding="utf-8-sig"):
            raise ValueError("The original PCM cue must retain its import override.")
        entries.append({"source": original, "asset": path.relative_to(ROOT).as_posix(), "sha256": digest(data)})

    def texture(name, original):
        image, _ = decode_sct(read(original))
        buffer = io.BytesIO()
        image.save(buffer, "PNG")
        export(name, buffer.getvalue(), original)

    def rig(stem, name):
        original = f"effect/{stem}.scsp"
        data, _ = decode_scsp(read(original))
        if not data["skeleton"]["spine"].startswith("3.8."):
            raise ValueError(f"Unexpected original Spine export: {stem}")
        export(f"{name}Rig.json", packed_json(data), original)
        original = f"effect/{stem}.atlas"
        export(f"{name}Atlas.txt", read(original), original)
        texture(f"{name}Page.png", f"effect/{stem}.sct")

    source_layout = Csb(read("wnd/rankup.csb")).extract()["tree"]
    layout = {node["name"]: node for node in source_layout["children"]}
    backgrounds = {node["name"]: node for node in layout["n_rankup"]["children"]}
    assert source_layout["size"] == [1280., 720.]
    assert layout["n_effpos"]["position"] == [640., 460.]
    assert backgrounds["dim_blue"]["resources"] == ["img/dim_4.png"]
    assert backgrounds["dim_blue"]["size"] == [1600., 720.] and backgrounds["dim_blue"]["opacity"] == 178
    assert backgrounds["grow"]["resources"] == ["img/_grow.png"] and backgrounds["grow"]["opacity"] == 165
    assert layout["n_arrow"]["children"][0]["resources"] == ["img/cm_icon_etcarrow.png"]
    read("wnd/dlg_rankup_up.csb")
    export("Backdrop.png", read("img/dim_4.png"), "img/dim_4.png")
    for original, asset in REUSED_ART.items():
        if read(original) != (ROOT / asset).read_bytes():
            raise ValueError(f"The shared art does not match the original: {asset}")
        entries.append({"source": original, "asset": asset, "sha256": hashes[original], "shared": True})

    parts = plistlib.loads(read("effect/new_rankup_eff.cfx"))["primitive"]
    assert parts[0] == {"source": "new_rankup", "ani": "intro,loop", "format": "spine", "loop": 1}
    assert [part["x"] for part in parts[1:]] == ["-400", "400"]
    assert all(part == {"source": "new_rankup_pat", "x": part["x"], "scale": "1.2", "format": "particle"} for part in parts[1:])
    rig("new_rankup", "Emblem")
    rig("new_rankup_number", "Digit")
    original = "effect/new_rankup_pat.particle"
    particles = plistlib.loads(read(original))
    emitters = particles["emitters"]
    assert len(emitters) == 1 and emitters[0]["textureFileName"] == "particle/pati_01.sct"
    export("Particles.json", packed_json(particles), original)
    texture("ParticlePage.png", emitters[0]["textureFileName"])

    event_name = "event:/ui/rankup"
    event_guid = "c3e32dd4-afa9-43ca-95d1-a66c110b79ee"
    event_source = "sound/ui1.bank"
    event_map = read("sound/events.yml").decode("utf-8-sig")
    assert "ui\\rankup:\n    name: ui\\rankup\n    id: '{" + event_guid + "}'\n    Bank Name: ui1" in event_map
    read(event_source)
    work = ROOT / ".artifacts/RankPopupRef/AudioImport"
    work.mkdir(parents=True, exist_ok=True)
    stage = work / "RankEvent.wav"
    subprocess.run([str(ROOT / ".tools/dotnet/dotnet.exe"), str(probe), str(ROOT), str(source / "sound"), "--record-ui-event",
                    str(stage), event_name, "{" + event_guid + "}", "4250"], check=True,
                   env=dict(os.environ, TEMP=str(work), TMP=str(work), TMPDIR=str(work)))
    pcm = io.BytesIO()
    with wave.open(str(stage)) as original:
        assert (original.getnchannels(), original.getsampwidth(), original.getframerate()) == (2, 2, 48000)
        original.setpos(5120)
        with wave.open(pcm, "wb") as output:
            output.setparams((2, 2, 48000, 0, "NONE", ""))
            output.writeframes(original.readframes(180000))
    sound, frames = trimmed(pcm.getvalue())
    export("RankCue.wav", sound, event_source)

    manifest = {"sourceSha256": hashes, "assets": entries, "effect": parts,
                "audio": {"event": event_name, "guid": event_guid, "pcmFrames": frames},
                "sourceDesign": {"size": source_layout["size"], "effectOrigin": layout["n_effpos"]["position"],
                                 "background": backgrounds["dim_blue"], "shade": backgrounds["grow"],
                                 "arrow": layout["n_arrow"]["children"][0]}}
    path = DESTINATION / "SourceManifest.json"
    write(path, (json.dumps(manifest, ensure_ascii=False, indent=2) + "\n").encode(), check)
    metadata(path, check, "TextScriptImporter:\n  externalObjects: {}\n")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--source", type=Path, default=None)
    parser.add_argument("--audio-probe", type=Path,
                        default=ROOT / ".artifacts/equipment-enhancement-reference/audio-probe/AudioProbe.dll")
    parser.add_argument("--check", action="store_true")
    args = parser.parse_args()
    if args.source is None:
        args.source = SourceOrigins(project=ROOT).resolve("SevenEpicRaw")
    make_import(args.source.resolve(strict=True), args.audio_probe.resolve(strict=True), args.check)
