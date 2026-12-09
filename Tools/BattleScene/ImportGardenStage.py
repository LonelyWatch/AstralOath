"""Import one reproducible, source-atlas static Garden phase for Mock Arena.

Run after Tools/ProjectEnvironment.ps1. Existing NumPy/Pillow only; no OpenCV.
GardenStage.json freezes native source hashes and reviewed landmark transforms.
This is a project-fitted static phase, not recovered original camera/idle/CFX logic.
"""
import sys
sys.dont_write_bytecode = True
import argparse
import hashlib
import importlib.util
import io
import json
import re
from pathlib import Path
sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
from SourceOrigins import SourceOrigins

REPO = next(folder for folder in Path(__file__).resolve().parents if (folder / "AGENTS.md").is_file())
names_file = REPO / "Tools/CharacterAssets/NamePaths.py"
spec = importlib.util.spec_from_file_location("astraloath_name_paths", names_file)
names = sys.modules.get("astraloath_name_paths")
if names is None or Path(names.__file__).resolve() != names_file.resolve():
    names = importlib.util.module_from_spec(spec)
    sys.modules["astraloath_name_paths"] = names
    spec.loader.exec_module(names)
names.install_modules()
sys.path[:0] = [str(names.read_path(REPO / "Tools/CharacterAssets")),
               str(names.read_path(REPO / "Tools/BattleScene")), str(names.read_path(REPO / "Tools/Arena"))]
import numpy as np
from PIL import Image, __version__ as PIL_VERSION
from Convert import decode_sct
from ImportRtaStage import atlas_regions
from ImportArenaArt import texture_importer


def inverse_affine(matrix):
    m = np.asarray(matrix, dtype=np.float64)
    inverse = np.empty((2, 3), dtype=np.float64)
    determinant = m[0, 0] * m[1, 1] - m[0, 1] * m[1, 0]
    if not np.isfinite(determinant) or determinant == 0:
        raise ValueError("Singular/non-finite source affine")
    reciprocal = 1.0 / determinant
    inverse[0, 0] = m[1, 1] * reciprocal
    inverse[0, 1] = m[0, 1] * -reciprocal
    inverse[1, 0] = m[1, 0] * -reciprocal
    inverse[1, 1] = m[0, 0] * reciprocal
    inverse[0, 2] = -inverse[0, 0] * m[0, 2] - inverse[0, 1] * m[1, 2]
    inverse[1, 2] = -inverse[1, 0] * m[0, 2] - inverse[1, 1] * m[1, 2]
    return inverse

def sample_quantized(texture, qx, qy):
    x, y = qx >> 5, qy >> 5
    fx = (qx & 31).astype(np.float32) / 32
    fy = (qy & 31).astype(np.float32) / 32
    weights = [(1 - fy) * (1 - fx), (1 - fy) * fx, fy * (1 - fx), fy * fx]
    result = None
    for (dx, dy), weight in zip([(0, 0), (1, 0), (0, 1), (1, 1)], weights):
        sx, sy = x + dx, y + dy
        inside = (sx >= 0) & (sx < texture.shape[1]) & (sy >= 0) & (sy < texture.shape[0])
        color = texture[np.clip(sy, 0, texture.shape[0] - 1), np.clip(sx, 0, texture.shape[1] - 1)]
        term = color * (weight * inside)[..., None]
        result = term if result is None else result + term
    return result

def affine(texture, matrix, size):
    width, height = size
    inverse = inverse_affine(matrix)
    ax = np.rint(inverse[0, 0] * np.arange(width) * 1024).astype(np.int64)
    ay = np.rint(inverse[1, 0] * np.arange(width) * 1024).astype(np.int64)
    output = np.empty((height, width, 4), dtype=np.float32)
    for top in range(0, height, 64):
        rows = np.arange(top, min(top + 64, height))
        base_x = np.rint((inverse[0, 1] * rows + inverse[0, 2]) * 1024).astype(np.int64) + 16
        base_y = np.rint((inverse[1, 1] * rows + inverse[1, 2]) * 1024).astype(np.int64) + 16
        qx = (base_x[:, None] + ax) >> 5
        qy = (base_y[:, None] + ay) >> 5
        output[top:top + len(rows)] = sample_quantized(texture, qx, qy)
    return output

def strip(texture, matrix, size, clamp_y=False):
    width, height = size
    inverse = inverse_affine(matrix)
    padded = np.concatenate((texture[:, -1:], texture, texture[:, :1]), axis=1)
    output = np.empty((height, width, 4), dtype=np.float32)
    xx = np.arange(width, dtype=np.float32)[None, :]
    for top in range(0, height, 64):
        yy = np.arange(top, min(top + 64, height), dtype=np.float32)[:, None]
        mx = np.mod(inverse[0, 0] * xx + inverse[0, 1] * yy + inverse[0, 2], texture.shape[1]).astype(np.float32)
        my = (inverse[1, 0] * xx + inverse[1, 1] * yy + inverse[1, 2]).astype(np.float32)
        if clamp_y: my = np.clip(my, 0, texture.shape[0] - 1)
        qx = np.rint((mx + 1) * 32).astype(np.int64)
        qy = np.rint(my * 32).astype(np.int64)
        output[top:top + len(yy)] = sample_quantized(padded, qx, qy)
    return output


def digest(data):
    return hashlib.sha256(data).hexdigest()


def source_inputs(root, profile):
    result = {}
    for relative, expected in profile["sourceHashes"].items():
        path = (root / relative).resolve(strict=True)
        if not path.is_relative_to(root):
            raise ValueError("Source path escaped read-only native root")
        data = names.read_path(path).read_bytes()
        if digest(data) != expected["sha256"]:
            raise ValueError("Native source hash changed: " + relative)
        result[relative] = data
    return result


def compose(textures, profile, *, core):
    size = profile["coreSize"] if core else profile["outputSize"]
    width, height = size
    offset = np.zeros(2) if core else np.asarray(profile["coreOffset"])
    canvas = np.zeros((height, width, 3), dtype=np.float32)
    if core: canvas[:] = (.13, .025, .14)
    for row in sorted(profile["roles"], key=lambda x: x["layer"]):
        name = row["sourceSprite"]
        texture = textures[name]
        matrix = np.asarray(row["matrix"], dtype=np.float64).copy()
        matrix[:, 2] += offset
        wrapped = name == "garden_0" or not core and name in ["garden_10", "garden_11"]
        if wrapped:
            if row["tileCopy"]: continue
            layer = strip(texture, matrix, size, clamp_y=not core and name == "garden_11")
        else:
            layer = affine(texture, matrix, size)
        canvas[:] = layer[:, :, :3] + canvas * (1 - layer[:, :, 3:4])
    return np.rint(np.clip(canvas, 0, 1) * 255).astype(np.uint8)


def render(root, profile):
    inputs = source_inputs(root, profile)
    if profile["schemaVersion"] != 1 or profile["outputSize"] != [4096, 2048] or profile["coreSize"] != [2464, 1200]:
        raise ValueError("Unreviewed Garden profile schema/dimensions")
    page, _ = decode_sct(inputs[profile["texture"]])
    textures = atlas_regions(inputs[profile["atlas"]], page)
    core = compose(textures, profile, core=True)
    if digest(core.tobytes()) != profile["expectedCoreRgbSha256"]:
        raise ValueError("Native core RGB differs: " + digest(core.tobytes()))
    image = Image.fromarray(compose(textures, profile, core=False), "RGB")
    # Paste only our independently source-rendered core, never reference/actor/room pixels.
    image.paste(Image.fromarray(core, "RGB"), tuple(profile["coreOffset"]))
    output = io.BytesIO()
    image.save(names.write_path(output), format="PNG")
    data = output.getvalue()
    if digest(data) != profile["expectedPngSha256"]:
        raise ValueError("Generated PNG differs: " + digest(data))
    return data


def metadata_for(asset, profile):
    importer = texture_importer(asset, sprite=True)
    importer = re.sub(r"(?m)^(\s+maxTextureSize:) \d+$", r"\1 4096", importer)
    importer = re.sub(r"(?m)^(\s+textureCompression:) \d+$", r"\1 0", importer)
    importer = re.sub(r"(?m)^  userData:.*$", "  userData: AstralOath.ImportOverride", importer)
    importer = re.sub(r"(?m)^    enableMipMap:.*$", "    enableMipMap: 0", importer)
    result = "fileFormatVersion: 2\nguid: " + profile["guid"] + "\n" + importer
    if profile.get("newMetaLineEnding") == "CRLF": result = result.replace("\n", "\r\n")
    data = result.encode("utf-8")
    if digest(data) != profile["newMetaSha256"]:
        raise ValueError("New meta template differs; preserve existing metadata or review template change")
    return data


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--source", type=Path, default=None)
    parser.add_argument("--profile", type=Path, default=REPO / "Config/BattleScene/GardenStage.json")
    parser.add_argument("--preview", type=Path, help="Generate only PNG/meta/proof under a workspace .artifacts directory.")
    parser.add_argument("--check", action="store_true", help="Re-render and compare existing PNG/GUID; no writes.")
    args = parser.parse_args()
    profile_bytes = names.read_path(args.profile).read_bytes()
    profile = json.loads(profile_bytes)
    native = SourceOrigins(REPO).resolve(profile["sourceDirectory"], args.source.absolute() if args.source is not None else None).resolve(strict=True)
    canonical = REPO / profile["asset"]
    if not canonical.is_relative_to(REPO / "Assets/Game/Modules/BattleScene/Res/Textures"):
        raise ValueError("Unreviewed Garden output path")
    if args.preview:
        folder = args.preview.resolve()
        if not folder.is_relative_to(REPO / ".artifacts"):
            raise ValueError("Preview must remain inside workspace .artifacts")
        target = folder / canonical.name
    else:
        target = names.write_path(canonical)
    source_base = SourceOrigins(REPO).resolve("SevenEpic", args.source.absolute() if args.source is not None else None)
    if target.resolve().is_relative_to(source_base):
        raise ValueError("Cannot write the read-only native source")
    data = render(native, profile)
    meta = target.with_name(target.name + ".meta")
    existing_meta = names.read_path(meta)
    if existing_meta.is_file():
        old_meta = existing_meta.read_bytes()
        identifiers = re.findall(rb"(?m)^guid: ([0-9a-f]{32})\r?$", old_meta)
        if identifiers != [profile["guid"].encode("ascii")]:
            raise ValueError("Existing meta identity differs; never regenerate GUIDs")
    else:
        if args.check: raise ValueError("Missing Garden meta")
        old_meta = metadata_for(canonical, profile)
    existing = names.read_path(target)
    if args.check:
        if not existing.is_file() or existing.read_bytes() != data:
            raise ValueError("Missing or changed Garden PNG")
    else:
        names.write_path(target.parent).mkdir(parents=True, exist_ok=True)
        if not existing.is_file() or existing.read_bytes() != data:
            names.write_path(target).write_bytes(data)
        if not existing_meta.is_file(): names.write_path(meta).write_bytes(old_meta)
    proof = dict(status="VerifiedNoWrites" if args.check else "GeneratedNativeAtlasStaticPhase",
                 pngSha256=digest(data), profileSha256=digest(profile_bytes), metaSha256=digest(old_meta),
                 guid=profile["guid"], existingMetaPreserved=True, noOpenCvDependency=True,
                 noReferencePixels=True, staticPhase=True, originalCameraRecovered=False,
                 numpyVersion=np.__version__, pillowVersion=PIL_VERSION, openCvLoaded="cv2" in sys.modules,
                 sources={name: item["sha256"] for name, item in profile["sourceHashes"].items()})
    if args.preview and not args.check:
        (folder / "GardenProof.json").write_text(json.dumps(proof, indent=2) + "\n", encoding="utf-8")
    print(json.dumps(proof, ensure_ascii=True))


if __name__ == "__main__":
    main()
