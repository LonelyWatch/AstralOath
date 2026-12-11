"""Import the individual UI sprites referenced by the retail hero growth layouts."""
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
import json
import io
import plistlib
import re
import subprocess
import sys
from pathlib import Path
from PIL import Image
from ImportArenaArt import REPO, SOURCE_FOLDER, UNCOMPRESSED_UI, digest, metadata, read_source, texture_importer, write
from ReGroConstellati6DB8 import SIGNS,chart
from ImportPromotionTitle import import_title

ROOT = Path("D:/sevenepic") / SOURCE_FOLDER
DEST = REPO / "Assets/Game/Modules/Home/Res/Textures/Inventory/Growth"
SPRITES = ("icon_menu_heroup", "icon_menu_mura", "icon_menu_awake", "hero_dedi_type2",
           "hero_zodiac_keystone", "hero_zodiac_now", "cm_zodiac_slot", "cm_material_slot",
           "cm_select_lineon", "cm_select_lineoff", "_progress_bg", "_progress_bar", "memory_imprint_bg3",
           "dlg_promote_line","dlg_promote_deco1","dlg_promote_deco3","renew_glow_quick_deco_2",
           "hero_jodiac_stone_green","hero_jodiac_stone_blue","hero_jodiac_stone_red","hero_jodiac_stone_yellow",
           "hero_jodiac_stone_purple","hero_jodiac_stone_none","hero_jodiac_stone_skill","hero_jodiac_label_orange",
           "_skillup_bg","_skillup_bg_un","change_icon","icon_quick_blessing","icon_menu_favorite","icon_menu_share_chat",
           "_upgrade_num_orange2","upgrade_star","upgrade_halo","upgrade_jewel","upgrade_bar_deco","_cm_arrow_big","cm_icon_stat_coop",
           "hero_dedi_a_d","hero_dedi_a_c","hero_dedi_a_b","hero_dedi_a_a",
           "hero_dedi_a_s","hero_dedi_a_ss","hero_dedi_a_sss")

def growth_backdrop_sources(check):
    """Keep source filenames as provenance while emitting canonical local assets."""
    entries = []
    for source_stem, asset_stem, border in (
        ("_gradient", "SkillPanelGradient", (0, 0, 0, 0)),
        ("_grow_s_white_2", "SkillPanelRamp", (36, 6, 141, 6)),
        ("line_crevice02", "SkillPanelEdge", (0, 0, 0, 0)),
        ("seasonpass_bg_deco", "GrowthHeaderGlow", (0, 0, 0, 0)),
    ):
        source = "img/" + source_stem + ".png"
        data = read_source(ROOT, source)
        target = DEST / (asset_stem + ".png")
        UNCOMPRESSED_UI.add(asset_stem)
        importer = texture_importer(target, sprite=True)
        x, y, z, w = border
        importer = re.sub(r"(?m)^  spriteBorder: .*",
                          f"  spriteBorder: {{x: {x}, y: {y}, z: {z}, w: {w}}}", importer)
        write(target, data, check)
        metadata(target, check, importer)
        entries.append({"source": source, "asset": __name_paths.read_path(target).relative_to(REPO).as_posix(),
                        "sha256": digest(data)})
    return entries

def potion_background_sources(check):
    """The two elixirs share the sky, vignette and tinted layers of unit_max_level_upgrad."""
    entries = []
    for stem in ("base_mystic", "_grow_s_white"):
        name = stem + ".png"
        source = "img/" + name
        data = read_source(ROOT, source)
        UNCOMPRESSED_UI.add(stem)
        write(DEST / name, data, check)
        metadata(DEST / name, check, texture_importer(DEST / name, sprite=True))
        entry = {"source": source, "sha256": digest(data)}
        if stem == "_grow_s_white":
            # Three of the original ramps turn 90 degrees. Rotating their texture axes
            # preserves the anchored source rectangles at every picker aspect ratio.
            variant = DEST / "_grow_s_white_ccw.png"
            UNCOMPRESSED_UI.add(variant.stem)
            png = io.BytesIO()
            with Image.open(__name_paths.read_path(io.BytesIO(data))) as img:
                img.transpose(Image.Transpose.ROTATE_90).save(__name_paths.write_path(png), "PNG")
            write(variant, png.getvalue(), check)
            metadata(variant, check, texture_importer(variant, sprite=True))
            entry["quarterTurnCCW"] = {"asset": __name_paths.read_path(variant).name, "sha256": digest(png.getvalue())}
        entries.append(entry)
    for stem, owner in (("vignetting", "Arena/Res/Textures"),
                        ("_grow_small", "Home/Res/Textures/Inventory/Equipment/Management"),
                        ("_grow_white", "Summon/Res/Textures"), ("_grow", "Arena/Res/Textures")):
        source = "img/" + stem + ".png"
        data = read_source(ROOT, source)
        path = REPO / "Assets/Game/Modules" / owner / (stem + ".png")
        write(path, data, check=True)  # The owning module already imports this texture.
        entry = {"source": source, "asset": __name_paths.read_path(path).relative_to(REPO).as_posix(), "sha256": digest(data)}
        if stem == "vignetting":
            entry["sourceCapInsetsXYWH"] = [16, 29, 94, 32]
        entries.append(entry)
    return entries

if __name__ == "__main__":
    import argparse
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--check", action="store_true")
    parser.add_argument("--backdrops-only", action="store_true",
                        help="Refresh only the original skill-page and header backdrop sprites.")
    parser.add_argument("--result-title-only", action="store_true",
                        help="Refresh just the promotion result effect and its source manifest.")
    args = parser.parse_args()
    check = args.check
    def record_title(manifest):
        def tracked(relative):
            data = read_source(ROOT, relative)
            row = {"source": relative, "sha256": digest(data)}
            existing = next((v for v in manifest["images"] if v["source"] == relative), None)
            if existing:
                existing.update(row)
            else:
                manifest["images"].append(row)
            return data
        for layout in ("unit_up","dlg_promote_reward_stat"):
            if layout not in manifest["layouts"]:
                manifest["layouts"].append(layout)
            tracked("wnd/"+layout+".csb")
        import_title(tracked, DEST, check)
    manifest_file = DEST / "source-manifest.json"
    if args.backdrops_only:
        manifest = json.loads(__name_paths.read_path(manifest_file).read_bytes())
        for entry in growth_backdrop_sources(check):
            prior = next((item for item in manifest["images"] if item["source"] == entry["source"]), None)
            if prior is None:
                manifest["images"].append(entry)
            else:
                prior.update(entry)
        for layout in ("unit_skill_renewal", "hero_detail_base", "top_bar"):
            if layout not in manifest["layouts"]:
                manifest["layouts"].append(layout)
        write(manifest_file, (json.dumps(manifest, indent=2) + "\n").encode(), check)
        sys.exit(0)
    if args.result_title_only:
        manifest=json.loads(__name_paths.read_path(manifest_file).read_bytes())
        record_title(manifest)
        write(manifest_file,(json.dumps(manifest,indent=2)+"\n").encode(),check)
        sys.exit(0)
    UNCOMPRESSED_UI.update(SPRITES)
    UNCOMPRESSED_UI.add("HeroDediType2")
    sources = potion_background_sources(check) + growth_backdrop_sources(check)
    for stem in SPRITES:
        path = (REPO / "Assets/Game/Common/Res/Textures/Formation/Controls/HeroDediType2.png") if stem == "hero_dedi_type2" else DEST / (stem + ".png")
        source = "img/" + stem + ".png"
        data = read_source(ROOT, source)
        write(path, data, check)
        metadata(path, check, texture_importer(path, sprite=True))
        sources.append({"source": source, "sha256": digest(data)})
    shell_name = "ma_que006"
    source = f"item/{shell_name}.png"
    path = DEST / f"{shell_name}.png"
    shell = read_source(ROOT, source)
    UNCOMPRESSED_UI.add(shell_name)
    write(path, shell, check)
    metadata(path, check, texture_importer(path, sprite=True))
    sources.append({"source": source, "sha256": digest(shell)})
    sys.path.insert(0,str(__name_paths.read_path(str(REPO/"Tools/CharacterAssets"))))
    from convert import decode_scsp,decode_sct
    def read(relative):
        data=read_source(ROOT,relative)
        sources.append({"source":relative,"sha256":digest(data)})
        return data
    name="hero_enchant_circle"
    native=plistlib.loads(read("effect/"+name+".cfx"))["primitive"]
    assert native[0]["ani"]=="intro,loop" and native[0]["scale"]=="1.48" and native[1]["source"]==name+"_pati"
    document,_=decode_scsp(read("effect/"+name+".scsp"))
    emitters=plistlib.loads(read("effect/"+name+"_pati.particle"))
    assert {e["textureFileName"] for e in emitters["emitters"]}=={"particle/pati_01.sct"}
    image,_=decode_sct(read("effect/"+name+".sct"))
    buf=io.BytesIO();image.save(__name_paths.write_path(buf),"PNG")
    UNCOMPRESSED_UI.add(name)
    for filename,data in [(name+".json",json.dumps(document,separators=(",",":")).encode()),
                          (name+".atlas.txt",read("effect/"+name+".atlas")),
                          (name+"_pati.json",json.dumps(emitters,separators=(",",":")).encode()),
                          (name+".png",buf.getvalue())]:
        path=DEST/filename
        write(path,data,check)
        metadata(path,check,texture_importer(path,sprite=False) if path.suffix==".png" else "TextScriptImporter:\n  externalObjects: {}\n")
    star="uieff_char_promotion_star"
    parts=plistlib.loads(read("effect/"+star+".cfx"))["primitive"]
    def export(filename, data):
        path=DEST/filename
        write(path,data,check)
        metadata(path,check,texture_importer(path,sprite=False) if path.suffix==".png" else "TextScriptImporter:\n  externalObjects: {}\n")
    def export_texture(stem,relative):
        img,_=decode_sct(read(relative))
        png=io.BytesIO()
        img.save(__name_paths.write_path(png),"PNG")
        UNCOMPRESSED_UI.add(stem)
        export(stem+".png",png.getvalue())
    spine_parts=[p for p in parts if p["format"]=="spine"]
    assert len(spine_parts)==5 and all(p.get("loop")==1 for p in spine_parts)
    assert [p["scale"] for p in spine_parts]==["2.24","-2.24,2.24","2.24","2.24","2.24"]
    for stem in dict.fromkeys(p["source"] for p in spine_parts):
        rig,_=decode_scsp(read("effect/"+stem+".scsp"))
        export(stem+".json",json.dumps(rig,separators=(",",":")).encode())
        export(stem+".atlas.txt",read("effect/"+stem+".atlas"))
        export_texture(stem,"effect/"+stem+".sct")
    particle=parts[-1]["source"]
    emitters=plistlib.loads(read("effect/"+particle+".particle"))
    assert {e["textureFileName"] for e in emitters["emitters"]}=={"particle/fire.sct"}
    export(particle+".json",json.dumps(emitters,separators=(",",":")).encode())
    export_texture("fire","particle/fire.sct")
    sky_layers=[]
    for effect in ("zodiac_stars_back", "zodiac_stars_front"):
        for part in plistlib.loads(read("effect/"+effect+".cfx"))["primitive"]:
            assert part["format"]=="particle"
            emitters=plistlib.loads(read("effect/"+part["source"]+".particle"))["emitters"]
            for emitter in emitters:
                if not emitter.get("disable"):
                    emitter["startDelay"]+=int(part.get("delay",0))/1000
                    sky_layers.append(emitter)
    assert {e["textureFileName"] for e in sky_layers}=={"particle/zodiac_star1.sct","particle/pati_01.sct"}
    export("zodiac_sky.json",json.dumps({"emitters":sky_layers},separators=(",",":")).encode())
    # The verified skill CFX consists of one additive region skeleton followed by
    # two additive particle emitters. Use the same Canvas quad format as attendance.
    sys.path.insert(0,str(__name_paths.read_path(str(REPO/"Tools/Attendance"))))
    from ImportClaimEffect import encode_quads, particles
    skill="ui_skill_enchant_eff"
    skill_parts=plistlib.loads(read("effect/"+skill+".cfx"))["primitive"]
    assert [p["format"] for p in skill_parts]==["spine","particle","particle"]
    assert [int(p["delay"]) for p in skill_parts[1:]]==[0,170]
    rig,_=decode_scsp(read("effect/"+skill+".scsp"))
    assert all(s.get("additive") for s in rig["slots"])
    scratch=REPO/".artifacts/hero-growth-review/skill-sampler"
    __name_paths.write_path(scratch).mkdir(exist_ok=True,parents=True)
    dll=scratch/"EquipmentResultEffect.dll"
    dotnet=REPO/".tools/dotnet/dotnet.exe"
    if not __name_paths.read_path(dll).exists():
        subprocess.run(__name_paths.process_args([dotnet,"build",REPO/"Tools/Arena/EquipmentResultEffect/EquipmentResultEffect.csproj","-o",scratch], reads=(2,), writes=()),check=True)
    (__name_paths.write_path(scratch/"rig.json")).write_text(json.dumps(rig),encoding="utf8")
    (__name_paths.write_path(scratch/"rig.atlas")).write_bytes(read("effect/"+skill+".atlas"))
    subprocess.run([dotnet,dll,scratch/"rig.json",scratch/"rig.atlas",scratch/"frames.json"],check=True)
    samples=json.loads((__name_paths.read_path(scratch/"frames.json")).read_text())
    sparkles=[]
    for part in skill_parts[1:]:
        emitters=plistlib.loads(read("effect/"+part["source"]+".particle"))["emitters"]
        assert all(e["textureFileName"]=="particle/pati_03.sct" and e["burningType"]==1 and e["emitterType"]==0 for e in emitters)
        sparkles.extend(particles(emitters,int(part["delay"])/1000))
    atlas,_=decode_sct(read("effect/"+skill+".sct"))
    spark,_=decode_sct(read("particle/pati_03.sct"))
    canvas,frames=encode_quads(atlas,spark,samples,sparkles)
    png=io.BytesIO()
    canvas.save(__name_paths.write_path(png),"PNG")
    UNCOMPRESSED_UI.add(skill)
    export(skill+".png",png.getvalue())
    export(skill+".bytes",frames)
    manifest = {"layouts": ["unit_detail", "hero_detail_base", "top_bar", "unit_level_up", "unit_max_level_upgrad", "unit_skill_renewal",
                            "unit_zodiac2_renewal", "unit_upgrade","dlg_promote_levelup"], "images": sources}
    layouts={"signs":[chart(sign,read("zodiac2/wnd_"+stem+".csb")) for sign,stem in SIGNS.items()]}
    layouts_file=DEST/"constellations.json"
    write(layouts_file,(json.dumps(layouts,ensure_ascii=False,indent=2)+"\n").encode(),check)
    metadata(layouts_file,check,"TextScriptImporter:\n  externalObjects: {}\n")
    record_title(manifest)
    write(manifest_file, (json.dumps(manifest, indent=2) + "\n").encode(), check)
