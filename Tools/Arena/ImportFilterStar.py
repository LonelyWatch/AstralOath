"""Reuse one original white five-point shape for the grade filter; no character glyph or hero-star replacement."""
from pathlib import Path
import argparse
import hashlib
import json
import sys
import uuid

ROOT=Path(__file__).resolve().parents[2]
sys.path.insert(0,str(ROOT/'Tools'))
from SourceOrigins import SourceOrigins
SOURCE_ID='SevenEpicRaw/profile/shape/custom_shape_star_s.png'
TARGET=ROOT/"Assets/Game/Modules/Arena/Res/Textures/Draft/Filters/FilterWhiteStar.png"
def main():
    parser=argparse.ArgumentParser();parser.add_argument("--check",action="store_true");args=parser.parse_args()
    SOURCE=SourceOrigins(project=ROOT).resolve(SOURCE_ID)
    raw=SOURCE.read_bytes();meta=Path(str(TARGET)+".meta")
    if not args.check:
        TARGET.parent.mkdir(parents=True,exist_ok=True)
        if TARGET.exists() and TARGET.read_bytes()!=raw:raise ValueError("Refusing to overwrite a changed white-star import")
        TARGET.write_bytes(raw)
        if not meta.exists():meta.write_text("fileFormatVersion: 2\nguid: "+uuid.uuid4().hex+"\nTextureImporter:\n  externalObjects: {}\n  serializedVersion: 12\n  mipmaps:\n    enableMipMap: 0\n    sRGBTexture: 1\n  isReadable: 0\n  textureSettings:\n    filterMode: 1\n    wrapU: 1\n    wrapV: 1\n  textureType: 8\n  spriteMode: 1\n  spritePixelsToUnits: 100\n  alphaIsTransparency: 1\n  textureCompression: 0\n",encoding="utf-8")
    if not TARGET.is_file() or not meta.is_file() or TARGET.read_bytes()!=raw:raise ValueError("Original white-star PNG/meta was not imported unchanged")
    proof={"source":SOURCE_ID,"sourceSha256":hashlib.sha256(raw).hexdigest(),"target":TARGET.relative_to(ROOT).as_posix(),"targetSha256":hashlib.sha256(TARGET.read_bytes()).hexdigest(),"metaSha256":hashlib.sha256(meta.read_bytes()).hexdigest(),"usage":"Original white profile star reused as a grade-filter image; the video does not prove this exact underlying source identity. Hero gold and awakened stars unchanged."}
    if not args.check:TARGET.with_name("FilterStarSource.json").write_text(json.dumps(proof,ensure_ascii=False,indent=2)+"\n",encoding="utf-8")
    print("Original white-star bytes verified")
if __name__=="__main__":main()
