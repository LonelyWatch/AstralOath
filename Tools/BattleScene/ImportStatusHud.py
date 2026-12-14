"""Prepare battle status glyphs and preserve the native HUD number textures."""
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
import io
import json
from pathlib import Path
import sys as OriginSys
OriginSys.path.insert(0, str(Path(__file__).resolve().parents[1]))
from SourceOrigins import SourceOrigins
SOURCE_ORIGINS = SourceOrigins()
import re
import uuid

from PIL import Image

__names_sys.path.insert(0, str(__names_file.parent))
from UnityMeta import native_texture_meta


REPO = Path(__file__).resolve().parents[2]
HUD = REPO / "Assets/Game/Modules/BattleScene/Res/Textures/Hud"
OUTPUT = HUD / "Statuses"
# BattleStatusKind, presentation group, source glyph.
STATUSES = (
    ("AttackUp", "Buff", "stic_att_up"),
    ("DefenseUp", "Buff", "stic_def_up"),
    ("Immunity", "Buff", "stic_debuf_impossible"),
    ("Barrier", "Buff", "stic_protect"),
    ("Stun", "Debuff", "stic_stun"),
    ("Counter", "Buff", "stic_counter"),
    ("SpeedUp", "Buff", "stic_speed_up"),
    ("SpeedDown", "Debuff", "stic_speed_dn"),
    ("AttackDown", "Debuff", "stic_att_dn"),
    ("DefenseDown", "Debuff", "stic_def_dn"),
    ("Unhealable", "Debuff", "stic_heal_impossible"),
    ("Silence", "Debuff", "stic_silence"),
    ("EvasionUp", "Buff", "stic_dodge_up"),
    ("CriticalResistanceUp", "Buff", "stic_crires_up"),
    ("Stealth", "Buff", "stic_hide"),
    ("Provoke", "Debuff", "stic_provoke"),
    ("Indomitable", "Buff", "stic_indomitable"),
    ("GreaterSpeedUp", "Buff", "stic_speed_up2"),
    ("CriticalDamageUp", "Buff", "stic_cridmg_up"),
    ("EffectivenessUp", "Buff", "stic_acc_up"),
    ("Poison", "Debuff", "stic_dot"),
    ("Invincible", "Buff", "stic_invincible"),
    ("CriticalChanceUp", "Buff", "stic_cri_up"),
    ("ContinuousHealing", "Buff", "stic_heal"),
    ("Burn", "Debuff", "stic_blaze"),
    ("Bleed", "Debuff", "stic_blood"),
    ("Immortality", "Buff", "stic_immortality"),
    ("HitChanceDown", "Debuff", "stic_blind"),
    ("GreaterAttackUp", "Buff", "stic_att_up2"),
    ("Unbuffable", "Debuff", "stic_buf_impossible"),
    ("DamageLimit", "Buff", "stic_dmg_limit"),
    ("SpiritlordProtection", "Buff", "stic_spiritlord_keep"),
    ("Rage", "Buff", "stic_madness"),
    ("Targeted", "Debuff", "stic_target"),
    ("Reflect", "Buff", "stic_reflect"),
    ("Bomb", "Debuff", "stic_bomb"),
    ("VampiricTouch", "Debuff", "stic_vampire"),
    ("MagicNail", "Debuff", "stic_nail"),
    ("Sleep", "Debuff", "stic_sleep"),
    ("Restrict", "Debuff", "stic_ab_up_block"),
    ("Bind", "Debuff", "stic_restrict"),
    ("SkillNullifier", "Buff", "stic_endure_1"),
    ("Vigor", "Buff", "stic_haki"),
    ("Idol", "Buff", "stic_showtime_aura"),
    ("Venom", "Debuff", "stic_venom"),
    ("Perception", "Buff", "stic_detection_keep"),
    ("MagicBarrier", "Buff", "stic_manafield_keep"),
    ("Frostbite", "Debuff", "stic_freezing"),
    ("Rupture", "Debuff", "stic_rupture"),
    ("PenetrationResistanceUp", "Buff", "stic_penres_up"),
    ("SpiritBlessing", "Buff", "stic_spirit_keep"),
    ("WeaknessExploit", "Buff", "stic_att_inc"),
    ("Phantom", "Buff", "stic_illusion_aura"),
    ("Escort", "Buff", "stic_guard"),
    ("ReviveBuff", "Buff", "stic_bless"),
    ("Lovely", "Buff", "stic_lovely_aura"),
    ("WarGod", "Buff", "stic_wargod_aura"),
    ("Laceration", "Debuff", "stic_laceration"),
    ("Curse", "Debuff", "stic_curse2"),
    ("MindsEye", "Buff", "stic_wildeye"),
    ("EffectResistanceUp", "Buff", "stic_res_inc"),
    ("Lifesteal", "Buff", "stic_suck"),
    ("BloodAura", "Buff", "stic_bloodaura_keep"),
    ("HitChanceUp", "Buff", "stic_increase_hit"),
    ("Torrent", "Buff", "stic_torrent_keep"),
    ("Fear", "Debuff", "stic_fear"),
    ("RedirectedProvoke", "Debuff", "stic_provoke_hp"),
    ("Seal", "Debuff", "stic_dizzy"),
)


# cs1310 (Torrent) and cs1315 are visible with cs_turn=0 and have no HUD numeral.
# Lifetime and targeting remain authoritative Shared rules.
HIDE_TURNS = frozenset(("Phantom", "WarGod", "Torrent"))


def guid(path):
    return uuid.uuid5(uuid.NAMESPACE_URL, "astraloath:" + path.relative_to(REPO).as_posix()).hex


def srgb_to_linear(value):
    return value / 12.92 if value <= 0.04045 else ((value + 0.055) / 1.055) ** 2.4


def linear_to_srgb(value):
    return value * 12.92 if value <= 0.0031308 else 1.055 * value ** (1 / 2.4) - 0.055


def adapt_icon(image):
    # Preserve rounded-corner coverage and match display-space transmittance over white.
    # Compensate straight RGB so the glyph retains its source contribution over black.
    result = Image.new("RGBA", image.size)
    pixels = []
    for red, green, blue, alpha in image.convert("RGBA").getdata():
        if alpha == 0 or alpha == 255:
            pixels.append((red, green, blue, alpha))
            continue
        original_alpha = alpha / 255
        target_alpha = round((1 - srgb_to_linear(1 - original_alpha)) * 255)
        channels = tuple(round(linear_to_srgb(srgb_to_linear(channel / 255 * original_alpha) /
                                              (target_alpha / 255)) * 255)
                         for channel in (red, green, blue))
        pixels.append((*channels, target_alpha))
    result.putdata(pixels)
    stream = io.BytesIO()
    result.save(__name_paths.write_path(stream), format="PNG")
    return stream.getvalue()


GLYPH_PLATFORM_COMPRESSION = re.compile(
    r"(buildTarget: (?:DefaultTexturePlatform|Standalone|iPhone|Android)\n"
    r"(?:    [^\n]*\n)*?    textureCompression: )([0-9]+)"
)


def glyph_sampling(meta, bilinear):
    updated = GLYPH_PLATFORM_COMPRESSION.sub(r"\g<1>0", meta)
    for key, value in (("filterMode", "1" if bilinear else "0"), ("enableMipMap", "0"), ("userData", "AstralOath.ImportOverride")):
        updated, count = re.subn(r"(?m)^( +)" + key + r":[^\n]*$", r"\g<1>" + key + ": " + value, updated)
        if count != 1:
            raise ValueError(f"Missing battle HUD glyph importer property: {key}")
    settings = GLYPH_PLATFORM_COMPRESSION.findall(updated)
    if len(settings) != 4:
        raise ValueError("Missing required battle HUD glyph platform settings.")
    return native_texture_meta(updated)


def append_manifest(previous, generated):
    """Existing rows/metadata are immutable; append only genuinely new identities."""
    arrays = {"statuses": "kind", "files": "source"}
    for key, value in previous.items():
        if key not in arrays and generated.get(key) != value:
            raise ValueError("Existing status manifest metadata differs: " + key)
    if set(previous) != set(generated):
        raise ValueError("Status manifest schema changed; explicit migration required")
    result = dict(previous)
    for field, identity in arrays.items():
        rows = generated[field]
        indexed = {row[identity]: row for row in rows}
        if len(indexed) != len(rows):
            raise ValueError("Duplicate generated status manifest identity: " + field)
        for old in previous[field]:
            if indexed.pop(old[identity], None) != old:
                raise ValueError("Existing status manifest row differs: " + str(old[identity]))
        result[field] = [*previous[field], *indexed.values()]
    return result


def status_rows():
    # The HUD and details look up sprite keys. Formation controls own several of the files.
    return [{"kind": kind, "group": group,
             "asset": __name_paths.read_path(OUTPUT / (glyph + ".png")).name,
             **({"hideTurns": True} if kind in HIDE_TURNS else {})} for kind, group, glyph in STATUSES]


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--source", type=Path, default=None)
    parser.add_argument("--check", action="store_true")
    args = parser.parse_args()
    source = SOURCE_ORIGINS.resolve("SevenEpicRaw", args.source.absolute() if args.source is not None else None).resolve(strict=True)
    if OUTPUT.resolve().is_relative_to(source):
        raise ValueError("The destination cannot be inside the read-only source.")
    template = (__name_paths.read_path(HUD / "game_hud_bar_split.png.meta")).read_text(encoding="utf-8-sig")
    sources = {f"buff/{glyph}.png": (28, 28) for _, _, glyph in STATUSES}
    sources.update({f"img/itxt_num{digit}.png": (12, 16) for digit in range(10)})
    rows = []
    writes = {}
    for original, dimensions in sources.items():
        raw = (source / original).resolve(strict=True)
        if not raw.is_relative_to(source):
            raise ValueError(f"Source escaped its root: {original}")
        source_bytes = __name_paths.read_path(raw).read_bytes()
        is_icon = original.startswith("buff/")
        with Image.open(__name_paths.read_path(io.BytesIO(source_bytes))) as img:
            if img.format != "PNG" or img.size != dimensions or not img.convert("RGBA").getbbox():
                raise ValueError(f"Unexpected source image: {original}, {img.format}, {img.size}")
            data = adapt_icon(img) if is_icon else source_bytes
        source_digest = hashlib.sha256(source_bytes).hexdigest()
        if not is_icon:
            rows.append({"source": "SevenEpicRaw/" + original, "sourceSha256": source_digest, "font": "BattleStatusDigits.asset"})
            continue
        asset = OUTPUT / raw.name
        rows.append({"source": "SevenEpicRaw/" + original, "asset": __name_paths.read_path(asset).name,
                     "sourceSha256": source_digest, "assetSha256": hashlib.sha256(data).hexdigest()})
        writes[asset] = data

    manifest = {"schemaVersion": 2, "layoutEvidence": ["wnd/hp_bar.csb", "wnd/hp_bar_r.csb"],
                "iconTransfer": "Compensate original display-space transmittance for Unity Linear; preserve soft corners.",
                "digitTransfer": "Byte-identical original PNG pixels packed into BattleStatusDigits.asset.",
                "sampling": "Bilinear for projected overhead status icons and the numeric font; no mipmaps or compression.",
                "statuses": status_rows(),
                "files": rows}
    document = OUTPUT / "source.json"
    previous = __name_paths.read_path(document)
    if previous.is_file():
        manifest = append_manifest(json.loads(previous.read_text(encoding="utf-8-sig")), manifest)
    writes[document] = (json.dumps(manifest, ensure_ascii=False, indent=2) + "\n").encode("utf-8")
    metadata = {OUTPUT.with_suffix(".meta"): f"fileFormatVersion: 2\nguid: {guid(OUTPUT)}\nfolderAsset: yes\nDefaultImporter:\n  externalObjects: {{}}\n",
                document.with_suffix(".json.meta"): f"fileFormatVersion: 2\nguid: {guid(document)}\nTextScriptImporter:\n  externalObjects: {{}}\n"}
    for asset in writes:
        if asset.suffix == ".png":
            meta = asset.with_suffix(".png.meta")
            metadata[meta] = re.sub(r"(?m)^guid: [a-f0-9]+$", "guid: " + guid(asset), template, count=1)
    # These sprites already have source provenance in the HUD / Readiness manifests.
    for asset in sorted(__name_paths.logical_glob(HUD / "Readiness", "stic_*.png", False)):
        meta = asset.with_suffix(".png.meta")
        if not __name_paths.read_path(asset).is_file() or not __name_paths.read_path(meta).is_file():
            raise ValueError(f"Missing existing battle HUD glyph: {asset}")
        metadata[meta] = __name_paths.read_path(meta).read_text(encoding="utf-8-sig")
    if args.check:
        mismatches = [str(path) for path, content in writes.items() if not __name_paths.read_path(path).is_file() or __name_paths.read_path(path).read_bytes() != content]
        mismatches += [str(path) for path in metadata if not __name_paths.read_path(path).is_file()]
        for path in metadata:
            if path.name.endswith(".png.meta") and __name_paths.read_path(path).is_file():
                existing = __name_paths.read_path(path).read_text(encoding="utf-8-sig")
                if native_texture_meta(existing) != glyph_sampling(existing, path.parent == OUTPUT):
                    mismatches.append(str(path))
        if mismatches:
            parser.exit(1, "Missing or changed status assets: " + ", ".join(mismatches) + "\n")
    else:
        __name_paths.write_path(OUTPUT).mkdir(parents=True, exist_ok=True)
        for path, content in writes.items():
            if not __name_paths.read_path(path).is_file() or __name_paths.read_path(path).read_bytes() != content:
                __name_paths.write_path(path).write_bytes(content)
        for path, content in metadata.items():
            if not __name_paths.read_path(path).exists() or path.name.endswith(".png.meta"):
                existing = __name_paths.read_path(path).read_text(encoding="utf-8-sig") if __name_paths.read_path(path).exists() else None
                updated = glyph_sampling(existing or content, path.parent == OUTPUT) if path.name.endswith(".png.meta") else content
                if existing != updated:
                    __name_paths.write_path(path).write_text(updated, encoding="utf-8", newline="\n")
    print(f"{'Verified' if args.check else 'Imported'} {len(rows)} original status HUD inputs.")


if __name__ == "__main__":
    main()
