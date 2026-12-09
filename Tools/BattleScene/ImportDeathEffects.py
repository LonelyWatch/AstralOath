"""Import the explicitly selected original death-effect dependency closure (never the whole source tree)."""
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
from hashlib import sha256
from io import BytesIO
import json
from pathlib import Path, PurePosixPath
import sys as OriginSys
OriginSys.path.insert(0, str(Path(__file__).resolve().parents[1]))
from SourceOrigins import SourceOrigins
SOURCE_ORIGINS = SourceOrigins()
import re
import sys
import uuid

REPO = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(__name_paths.read_path(str(REPO / "Tools/CharacterAssets"))))
from Convert import decode_sct
from ImportCharacters import Closure, safe_source, hash_file
OUTPUT = REPO / "Assets/Game/Modules/BattleScene/Res/Effects/Death"
EFFECTS = ("death_eff_01", "death_eff_02")

def collect_effect(source, effect):
    root="effect/"+effect+".cfx"
    closure=Closure(source);closure.include(root,"battle-death")
    files=[];payloads={}
    for name in sorted(closure.dependencies):
        raw=safe_source(source,name);suffix=raw.suffix
        if suffix==".sct":
            image,encoding=decode_sct(__name_paths.read_path(raw).read_bytes());stream=BytesIO();image.save(__name_paths.write_path(stream),format="PNG")
            data=stream.getvalue();relative="Particles/"+raw.stem+".png"
        elif suffix in (".particle",".cfx"):
            data=(json.dumps(closure.structures[name],ensure_ascii=False,indent=2,allow_nan=False)+"\n").encode("utf-8")
            relative=("Particles/" if suffix==".particle" else "")+raw.name+".json"
        else: raise ValueError("Unsupported death dependency: "+name)
        payloads[relative]=data
        files.append(dict(source="SevenEpicRaw/"+name,sourceSha256=hash_file(raw),asset=relative,assetSha256=sha256(data).hexdigest(),dependencies=sorted(closure.dependencies[name])))
    offline = effect == EFFECTS[0]
    selection = ("Project default; source-client default variant mapping is unconfirmed." if offline
        else "Online arena; red smoke and fragments matched to the supplied battle reference.")
    manifest=dict(schemaVersion=1,root=root,selection=selection,premultipliedAlpha=True,converterSha256=hash_file(REPO/"Tools/CharacterAssets/convert.py"),files=files)
    manifest_name = "source.json" if offline else "source-online.json"
    payloads[manifest_name]=(json.dumps(manifest,ensure_ascii=False,indent=2)+"\n").encode("utf-8")
    return payloads


def main():
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--source",type=Path,default=None)
    parser.add_argument("--effect",choices=EFFECTS,help="Select one effect. The default imports both variants.")
    parser.add_argument("--check",action="store_true")
    args=parser.parse_args()
    source=SOURCE_ORIGINS.resolve("SevenEpicRaw", args.source.absolute() if args.source is not None else None).resolve(strict=True)
    if OUTPUT.resolve().is_relative_to(source): raise ValueError("Read-only sources cannot be overwritten")
    effects = (args.effect,) if args.effect else EFFECTS
    payloads = {}
    for effect in effects:
        for name, data in collect_effect(source, effect).items():
            if name in payloads and payloads[name] != data:
                raise ValueError(f"Conflicting shared death dependency: {name}")
            payloads[name] = data
    missing=[]
    png_template=(__name_paths.read_path(REPO/"Assets/Game/Modules/BattleScene/Res/Effects/Hud/Particles/ticle_02.png.meta")).read_text(encoding="utf-8-sig")
    for name,data in payloads.items():
        path=OUTPUT/name
        if not __name_paths.read_path(path).exists() or __name_paths.read_path(path).read_bytes()!=data:
            if args.check: missing.append(name);continue
            __name_paths.write_path(path.parent).mkdir(parents=True,exist_ok=True);__name_paths.write_path(path).write_bytes(data)
        if not args.check:
            meta=Path(str(path)+".meta")
            if not __name_paths.read_path(meta).exists():
                guid=uuid.uuid5(uuid.NAMESPACE_URL,"astraloath:"+path.relative_to(REPO).as_posix()).hex
                content=re.sub(r"guid: [a-f0-9]+","guid: "+guid,png_template,count=1) if path.suffix==".png" else "fileFormatVersion: 2\nguid: "+guid+"\nTextScriptImporter:\n  externalObjects: {}\n"
                __name_paths.write_path(meta).write_text(content,encoding="utf-8")
    if not args.check:
        for folder in (OUTPUT,OUTPUT/"Particles"):
            meta=Path(str(folder)+".meta")
            if not __name_paths.read_path(meta).exists(): __name_paths.write_path(meta).write_text("fileFormatVersion: 2\nguid: "+uuid.uuid5(uuid.NAMESPACE_URL,"astraloath:"+folder.relative_to(REPO).as_posix()).hex+"\nfolderAsset: yes\nDefaultImporter:\n  externalObjects: {}\n",encoding="utf-8")
    if missing: parser.exit(1,"Missing or changed death assets: "+", ".join(missing)+"\n")
    print(("Verified" if args.check else "Imported")+f" {len(payloads)} death files from {', '.join(effects)}.")
if __name__=="__main__":main()
