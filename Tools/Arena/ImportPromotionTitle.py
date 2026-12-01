"""Sample the original promotion title burst with the project's Spine 3.8 runtime."""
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
import io
import json
import math
import plistlib
import random
import subprocess
import sys
from pathlib import Path

from ImportArenaArt import REPO, UNCOMPRESSED_UI, metadata, texture_importer, write

NAME = "uieff_msgbox_title"

def title_particles(emitters, names, particles, fps):
    stars = iter(particles(emitters, 0))
    rng = random.Random(1005)
    for emitter in emitters:
        for _ in range(int(emitter["maxParticles"])):
            star = next(stars)
            star["textureIndex"] = names.index(emitter["textureFileName"])
            if not star["orbit"]:
                # Gravity mode also accelerates radially from the emitter origin.
                # Keep Cocos' velocity-before-position integration at the authored cadence.
                x,y = star["x"],star["y"]
                vx = math.cos(star["angle"]) * star["speed"]
                vy = math.sin(star["angle"]) * star["speed"]
                radial = emitter["radialAcceleration"] + rng.uniform(-1,1) * emitter["radialAccelVariance"]
                path = [(x,y)]
                for _ in range(math.ceil(star["life"] * fps)):
                    length = math.hypot(x,y)
                    if length:
                        vx += x / length * radial / fps
                        vy += y / length * radial / fps
                    vy += star["gravity"] / fps
                    x += vx / fps
                    y += vy / fps
                    path.append((x,y))
                star["path"] = path
            yield star

def import_title(read, destination, check):
    sys.path[:0] = [str(REPO/"Tools/CharacterAssets"), str(REPO/"Tools/Attendance")]
    from convert import decode_scsp, decode_sct
    from ImportClaimEffect import FPS, encode_quads, particles, star_quad

    active = [part for part in plistlib.loads(read(f"effect/{NAME}.cfx"))["primitive"]
              if not part.get("disable", False)]
    spine, particle = active
    assert spine["format"] == "spine" and spine["source"] == NAME and int(spine["z"]) == 2
    assert particle["format"] == "particle" and int(particle.get("z", 0)) == 0
    rig, _ = decode_scsp(read(f"effect/{NAME}.scsp"))
    assert rig["skeleton"]["spine"].startswith("3.8.")
    work = REPO/".artifacts/hero-growth-review/promotion-result-sampler"
    __name_paths.write_path(work).mkdir(parents=True, exist_ok=True)
    runtime_name = Path("Library/ScriptAssemblies/AstralOath.ThirdParty.Spine38.dll")
    candidates = [REPO/runtime_name, REPO/".artifacts/UnityProject"/runtime_name]
    runtime = next((path for path in candidates if __name_paths.read_path(path).is_file()), None)
    if runtime is None:
        raise FileNotFoundError("Import the project's Spine 3.8 package in Unity to produce " + str(runtime_name))
    dotnet = REPO/".tools/dotnet/dotnet.exe"
    project = REPO/"Tools/Arena/PromotionResultEffect/PromotionResultEffect.csproj"
    subprocess.run(__name_paths.process_args([dotnet, "build", project, "-o", work, "-p:SpineRuntimeAssembly="+str(runtime),
                    "--nologo", "-v", "quiet"], reads=(2,), writes=()), check=True)
    skeleton, atlas, frames = [work/file for file in ("rig.json", "rig.atlas", "frames.json")]
    __name_paths.write_path(skeleton).write_text(json.dumps(rig), encoding="utf8")
    __name_paths.write_path(atlas).write_bytes(read(f"effect/{NAME}.atlas"))
    subprocess.run([dotnet, work/"PromotionResultEffect.dll", skeleton, atlas, frames], check=True)
    samples = json.loads(__name_paths.read_path(frames).read_bytes())
    assert samples["fps"] == 30 and all(len(frame)==3 for frame in samples["frames"])
    emitters = [e for e in plistlib.loads(read(f"effect/{particle['source']}.particle"))["emitters"]
                if not e.get("disable", False)]
    assert [e["maxParticles"] for e in emitters] == [50, 150, 100]
    assert all(e["burningType"] == 1 and e["startDelay"] == 0 and e["repeat"] == 1 for e in emitters)
    names = list(dict.fromkeys(e["textureFileName"] for e in emitters))
    assert names == ["particle/zodiac_star1.sct", "particle/pati_03.sct"]
    stars = list(title_particles(emitters,names,particles,FPS))
    textures = [decode_sct(read(name))[0] for name in names]
    art, _ = decode_sct(read(f"effect/{NAME}.sct"))
    def title_quad(star,age):
        color, transform = star_quad(star,age)
        if "path" in star:
            x,y = star["path"][round(age * FPS)]
            _,_,abx,aby,adx,ady = transform
            transform = (x-(abx+adx)/2,y-(aby+ady)/2,abx,aby,adx,ady)
        return color,transform
    canvas, data = encode_quads(art, textures[0], samples, stars, sprite_images=textures[1:],
                                particles_first=True, sample_particle=title_quad)
    png = io.BytesIO()
    canvas.save(__name_paths.write_path(png), "PNG")
    UNCOMPRESSED_UI.add(NAME)
    for suffix, content in [(".png", png.getvalue()), (".bytes", data)]:
        path = destination/(NAME+suffix)
        write(path, content, check)
        metadata(path, check, texture_importer(path, sprite=False) if suffix==".png" else "TextScriptImporter:\n  externalObjects: {}\n")
