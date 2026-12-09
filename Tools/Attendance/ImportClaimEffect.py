"""Import the original calendar CFX as Canvas quads sampled at the authored 30 fps."""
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
import json
import math
from pathlib import Path
import plistlib
import random
import struct
import subprocess
import sys

from PIL import Image

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "Tools"))
from SourceOrigins import SourceOrigins
sys.path.insert(0, str(__name_paths.read_path(str(ROOT / "Tools/CharacterAssets"))))
from Convert import decode_scsp, decode_sct

FPS = 30
OUT = ROOT / "Assets/Game/Modules/Home/Res/Attendance"


def particles(emitters, delay):
    rng = random.Random(1004)
    for emitter in emitters:
        def sample(key, variance):
            return emitter[key] + rng.uniform(-1, 1) * emitter[variance]
        ramp = [list(map(float, row.split(","))) for row in emitter["colorBlends"][0].split(";")]
        burst = emitter["burningType"] == 1
        count = int(emitter["maxParticles"] if burst else emitter["duration"] * emitter["emissionRate"])
        for i in range(count):
            yield dict(born=delay + (0 if burst else i / emitter["emissionRate"]),
                       life=sample("particleLifespan", "particleLifespanVariance"),
                       x=sample("sourcePositionx", "sourcePositionVariancex"),
                       y=sample("sourcePositiony", "sourcePositionVariancey"),
                       angle=math.radians(sample("angle", "angleVariance")),
                       rotation=math.radians(sample("rotationStart", "rotationStartVariance")),
                       speed=sample("speed", "speedVariance"), gravity=emitter["gravityy"],
                       orbit=emitter["emitterType"] == 1, radius=sample("maxRadius", "maxRadiusVariance"),
                       endRadius=sample("minRadius", "minRadiusVariance"),
                       size=sample("startParticleSize", "startParticleSizeVariance"),
                       endSize=sample("finishParticleSize", "finishParticleSizeVariance"), ramp=ramp)


def star_quad(star, age):
    t = age / star["life"]
    left, right = next((a,b) for a,b in zip(star["ramp"], star["ramp"][1:]) if a[0] <= t <= b[0])
    w = (t - left[0]) / (right[0] - left[0])
    a,r,g,b = [left[i] * (1-w) + right[i] * w for i in range(1,5)]
    if star["orbit"]:
        distance = -(star["radius"]*(1-t) + star["endRadius"]*t)
    else:
        distance = age * star["speed"]
    x = star["x"] + math.cos(star["angle"]) * distance
    y = star["y"] + math.sin(star["angle"]) * distance + .5*star["gravity"]*age**2
    size = star["size"]*(1-t) + star["endSize"]*t
    dx = size * math.cos(star["rotation"])
    dy = size * math.sin(star["rotation"])
    return (r,g,b,a), (x - (dx-dy)*.5, y - (dy+dx)*.5, -dy,dx,dx,dy)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--source", type=Path, default=None)
    parser.add_argument("--sampler", type=Path, help="Prebuilt Tools/Arena/EquipmentResultEffect sampler DLL")
    args = parser.parse_args()
    if args.source is None:
        args.source = SourceOrigins(project=ROOT).resolve("SevenEpicRaw")
    effect = args.source / "effect/ui_calendar_eff"
    scratch = ROOT / ".artifacts/attendance-visual"
    __name_paths.write_path(scratch).mkdir(exist_ok=True, parents=True)
    spine, emitter = plistlib.loads(__name_paths.read_path(effect.with_suffix(".cfx")).read_bytes())["primitive"]
    assert spine["source"] == effect.name and spine["format"] == "spine" and emitter["format"] == "particle"
    skeleton, _ = decode_scsp(__name_paths.read_path(effect.with_suffix(".scsp")).read_bytes())
    skeleton_path, geometry = scratch / "calendar.json", scratch / "geom.json"
    __name_paths.write_path(skeleton_path).write_text(json.dumps(skeleton), encoding="utf8")
    dotnet = ROOT / ".tools/dotnet/dotnet.exe"
    sampler = args.sampler or scratch / "bin/EquipmentResultEffect.dll"
    if not args.sampler:
        subprocess.run(__name_paths.process_args([dotnet, "build", ROOT / "Tools/Arena/EquipmentResultEffect/EquipmentResultEffect.csproj",
                        "-o", sampler.parent], reads=(2,), writes=()), check=True)
    subprocess.run(__name_paths.process_args([dotnet, sampler, skeleton_path, effect.with_suffix(".atlas"), geometry], reads=(1,), writes=()), check=True)
    samples = json.loads(__name_paths.read_path(geometry).read_bytes())
    assert samples["fps"] == FPS
    emitters = plistlib.loads((__name_paths.read_path(effect.parent / (emitter["source"] + ".particle"))).read_bytes())["emitters"]
    assert all(e["textureFileName"] == "particle/zodiac_star1.sct" and not e["disable"] for e in emitters)
    stars = list(particles(emitters, int(emitter["delay"]) / 1000))
    art, _ = decode_sct(__name_paths.read_path(effect.with_suffix(".sct")).read_bytes())
    star, _ = decode_sct((__name_paths.read_path(args.source / emitters[0]["textureFileName"])).read_bytes())
    canvas, frames = encode_quads(art, star, samples, stars)
    canvas.save(__name_paths.write_path(OUT / "ui_calendar_eff.png"))
    (__name_paths.write_path(OUT/"ui_calendar_eff.bytes")).write_bytes(frames)


def encode_quads(art, star, samples, stars, *, sprite_images=(), particles_first=False, sample_particle=star_quad):
    textures = [star, *sprite_images]
    height = art.height + sum(img.height + 4 for img in textures)
    canvas = Image.new("RGBA", (max(art.width, *(img.width for img in textures)), height))
    canvas.paste(art, (0,0))
    top = art.height
    particle_regions = []
    for texture in textures:
        top += 4
        canvas.paste(texture, (0, top))
        right = texture.width / canvas.width
        high = 1 - top / canvas.height
        top += texture.height
        low = 1 - top / canvas.height
        particle_regions.append((0,low,0,high,right,high,right,low))
    regions = []
    def quad(uv, rgba, transform):
        if uv not in regions:
            regions.append(uv)
        color = [max(0, min(255, round(v*255))) for v in rgba]
        return struct.pack("<5B6f", regions.index(uv), *color, *transform)
    frames = []
    end = max(samples["duration"], max(s["born"] + s["life"] for s in stars))
    for index in range(math.ceil(end * FPS) + 1):
        quads = []
        time = index/FPS
        if index < len(samples["frames"]):
            for layer in samples["frames"][index]:
                assert layer["Additive"]
                if layer["Color"][3] < .5/255:
                    continue
                xy = layer["Positions"]
                uv = tuple(value * art.width / canvas.width if i%2 == 0 else 1-value*art.height/canvas.height
                           for i,value in enumerate(layer["UVs"]))
                quads.append(quad(uv, layer["Color"], (xy[0],xy[1],xy[2]-xy[0],xy[3]-xy[1],xy[6]-xy[0],xy[7]-xy[1])))
        particles_layer = []
        for s in stars:
            if 0 <= time-s["born"] < s["life"]:
                color, transform = sample_particle(s,time-s["born"])
                particles_layer.append(quad(particle_regions[s.get("textureIndex",0)], color, transform))
        quads = particles_layer + quads if particles_first else quads + particles_layer
        frames.append(struct.pack("<H",len(quads)) + b"".join(quads))
    result = struct.pack("<3i",FPS,len(frames),len(regions))
    result += b"".join(struct.pack("<8f",*region) for region in regions)
    return canvas, result + b"".join(frames)

if __name__ == "__main__":
    main()
