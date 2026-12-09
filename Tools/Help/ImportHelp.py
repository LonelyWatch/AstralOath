"""Import only the original help tables, their Chinese keys and referenced pictures."""
from collections import Counter
import argparse
import base64
import hashlib
import importlib.util
import io
import json
from pathlib import Path
import re
import struct
import sys

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "Tools"))
from SourceOrigins import SourceOrigins
TABLES = {"groups": "help_0_group", "shortcuts": "help_0_shortcut", "menus": "help_1_menu",
          "categories": "help_2_category", "contents": "help_3_contents"}
CATALOG = Path("Assets/Game/Modules/Home/Configs/HelpCatalog.json")
ART = Path("Assets/Game/Modules/Home/Res/Help/Pages")
UI = Path("Assets/Game/Modules/Home/Res/Help/UI")
SCROLL_SOURCE = "https://github.com/cocos2d/cocos2d-x/blob/v3/cocos/ui/UIScrollViewBar.cpp"
# The default Cocos ScrollViewBar embeds these source PNGs, rather than naming
# an image in help_base.csb. Do not substitute renew_scroll_bar's different art.
SCROLL_CAP = "iVBORw0KGgoAAAANSUhEUgAAAAwAAAAGCAMAAADAMI+zAAAAJ1BMVEX///////////////////////////////////////////////////9Ruv0SAAAADHRSTlMABgcbbW7Hz9Dz+PmlcJP5AAAAMElEQVR4AUXHwQ2AQAhFwYcLH1H6r1djzDK3ASxUpTBeK/uTCyz7dx54b44m4p5cD1MwAooEJyk3AAAAAElFTkSuQmCC"
SCROLL_BODY = "iVBORw0KGgoAAAANSUhEUgAAAAwAAAABCAMAAADdNb8LAAAAA1BMVEX///+nxBvIAAAACklEQVR4AWNABgAADQABYc2cpAAAAABJRU5ErkJggg=="
UI_IMAGES = (("HelpFrame", "renew_popup_bg_alpha", (54, 54, 54, 54)),
             ("HelpSelection", "_select", (16, 16, 16, 16)),
             ("HelpDim", "_dim", (0, 0, 0, 0)),
             ("HelpRule", "_bar_23", (32, 4, 32, 4)),
             ("HelpArrow", "cm_icon_etcarrow2", (0, 0, 0, 0)),
             ("HelpTriangle", "cm_icon_etccompu", (0, 0, 0, 0)),
             ("HelpDivider", "z_tile_bar", (0, 0, 0, 0)))


def scroll_thumb_png():
    """Pack original cap/body pixels for UGUI slicing; draw no new artwork."""
    from PIL import Image
    cap = Image.open(io.BytesIO(base64.b64decode(SCROLL_CAP))).convert("RGBA")
    body = Image.open(io.BytesIO(base64.b64decode(SCROLL_BODY))).convert("RGBA")
    require(cap.size == (12, 6) and body.size == (12, 1), "Unexpected source scrollbar image dimensions.")
    thumb = Image.new("RGBA", (12, 13))
    thumb.paste(cap, (0, 0))
    thumb.paste(body, (0, 6))
    thumb.paste(cap.transpose(Image.Transpose.FLIP_TOP_BOTTOM), (0, 7))
    result = io.BytesIO()
    thumb.save(result, format="PNG", optimize=False)
    return result.getvalue()


def require(condition, message):
    if not condition:
        raise ValueError(message)


def derive_key(sample):
    data = Path(sample).read_bytes()
    require(len(data) >= 256, "The existing CDBM statistical sample is incomplete.")
    return bytes(Counter(data[i::256]).most_common(1)[0][0] for i in range(256))


def read_table(path, candidate):
    cipher = Path(path).read_bytes()
    require(len(cipher) >= 81, "Truncated CDBM table.")
    rotations = [n for n in range(256)
                 if bytes(cipher[i] ^ candidate[(n + i) % 256] for i in range(5)) == b"PLPcK"]
    require(len(rotations) == 1, "CDBM header is missing or ambiguous.")
    plain = bytes(value ^ candidate[(rotations[0] + i) % 256] for i, value in enumerate(cipher))
    buckets = struct.unpack_from("<I", plain, 0x15)[0]
    offset = 38 + buckets * 5 + 5
    require(offset < len(plain) - 38, "CDBM bucket directory is out of bounds.")
    records = []
    while offset + 15 < len(plain) and plain[offset:offset + 5] != b"PLPcK":
        key_size = plain[offset + 5]
        size = struct.unpack_from("<I", plain, offset + 6)[0]
        begin = offset + 15
        end = begin + key_size + size
        require(1 <= key_size <= 255 and 1 <= size <= 1000000 and end <= len(plain),
                "Invalid CDBM record boundary.")
        records.append((plain[begin:begin + key_size], plain[begin + key_size:end]))
        offset = end
    require(len(plain) - offset == 38 and plain[offset:offset + 5] == b"PLPcK", "CDBM trailer mismatch.")
    schema = {int(key[1:]): value.decode("utf-8", "strict")
              for key, value in records if key.startswith(b"\t") and key[1:].isdigit()}
    require(set(schema) == set(range(len(schema))), "CDBM schema indexes are incomplete.")
    columns = [schema[i] for i in range(len(schema))]
    metadata = {key: value for key, value in records if key in (b"\trows", b"\tcols")}
    require(set(metadata) == {b"\trows", b"\tcols"}, "CDBM row/column declarations are missing.")
    require(all(len(value) == 4 for value in metadata.values()), "Invalid CDBM declaration.")
    require(struct.unpack("<I", metadata[b"\tcols"])[0] == len(columns), "CDBM schema count differs.")
    rows = []
    for key, value in records:
        if key.startswith(b"\t"):
            continue
        key.decode("utf-8", "strict")
        values = value.decode("utf-8", "strict").split("\0")
        if len(values) == len(columns) + 1 and not values[-1]:
            values.pop()
        require(len(values) == len(columns), "CDBM row has a different column count.")
        rows.append(dict(zip(columns, values)))
    require(len(rows) == struct.unpack("<I", metadata[b"\trows"])[0], "CDBM row count differs.")
    require(len({row["id"] for row in rows}) == len(rows), "Duplicate source help row id.")
    return rows


def read_tables(source):
    source = Path(source)
    candidate = derive_key(source / "db/equip_stat.db")
    return {name: read_table(source / "db" / (stem + ".db"), candidate) for name, stem in TABLES.items()}


def display_text(value):
    return value.replace(r"\\n", "\n").replace(r"\n", "\n").replace("\r\n", "\n")


def image_names(ids):
    replacements = (("infoheritage", "Heritage"), ("infounit", "Hero"), ("infoinve", "Equipment"),
                    ("infogrowth", "Growth"), ("infoconstel", "Constel"), ("infosubstory", "Substory"),
                    ("unregistration", "Unregister"), ("registration", "Register"), ("bossportal", "Portal"))
    bases = {}
    for source in ids:
        body = source.removeprefix("help_").removesuffix("_image")
        for old, new in replacements:
            body = body.replace(old, "_" + new + "_")
        name = "Help" + "".join(word[:1].upper() + word[1:] for word in re.findall(r"[A-Za-z]+|[0-9]+", body))
        bases[source] = name
    counts = Counter(bases.values())
    result = {}
    for source, base in bases.items():
        if len(base) > 20 or counts[base] > 1:
            base = base[:15] + hashlib.sha256(source.encode()).hexdigest()[:5].upper()
        require(base + ".png" not in result.values(), "Canonical help image name collision.")
        result[source] = base + ".png"
    return result


def build_catalog(tables, texts, image_root):
    from PIL import Image
    groups = [{"id": row["id"], "type": row["type"], "sort": int(row["sort"]), "nameKey": row["name"]}
              for row in tables["groups"]]
    menus = [{"id": row["id"], "type": row["type"], "subType": row["sub_type"], "groupId": row["group_id"],
              "sort": int(row["sort"] or "0"), "sourceSort": row["sort"], "nameKey": row["name"], "sourceImage": row["image"]}
             for row in tables["menus"]]
    menu_ids = {row["id"] for row in menus}
    categories = [{"id": row["id"], "menuId": row["id"].rsplit("_", 1)[0],
                   "sort": int(row["id"].rsplit("_", 1)[1]), "nameKey": row["name"]}
                  for row in tables["categories"]]
    category_ids = {row["id"] for row in categories}
    ids = sorted({row["image"] for row in tables["contents"]})
    require(all(re.fullmatch(r"[A-Za-z0-9_]+", value) for value in ids), "Invalid original help image id.")
    names = image_names(ids)
    images = []
    for source_id in ids:
        path = Path(image_root) / (source_id + ".png")
        if not path.is_file():
            continue
        with Image.open(path) as image:
            require(image.format == "PNG", "The original help picture must be a PNG.")
            width, height = image.size
        images.append({"id": source_id, "fileName": names[source_id], "assetPath": (ART / names[source_id]).as_posix(),
                       "address": "home/help-image/" + source_id, "sourcePath": "tutorial/" + source_id + ".png",
                       "sourceSha256": hashlib.sha256(path.read_bytes()).hexdigest(), "width": width, "height": height})
    available = {row["id"] for row in images}
    contents = [{"id": row["id"], "categoryId": row["id"].rsplit("_", 1)[0],
                 "sort": int(row["id"].rsplit("_", 1)[1]), "nameKey": row["name"], "descriptionKey": row["desc"],
                 "imageId": row["image"], "imageAddress": "home/help-image/" + row["image"] if row["image"] in available else "",
                 "sourceMove": row["move"], "systemLock": row["system_lock"]} for row in tables["contents"]]
    keys = sorted({row[key] for name in ("groups", "menus", "categories", "contents") for row in tables[name]
                   for key in ("name", "desc") if row.get(key)} | {"prev_text", "next_text", "page_text", "close_text"})
    localized = [{"key": key, "text": display_text(texts[key]), "sourceText": texts[key]} for key in keys if key in texts]
    return {"schemaVersion": 1, "locale": "zh-CN", "defaultCategory": "contents_1", "groups": groups,
            "menus": menus, "categories": categories, "contents": contents,
            "shortcuts": [{"id": row["id"], "categoryId": row["help_category_id"] or row["id"]}
                          for row in tables["shortcuts"]], "texts": localized, "images": images,
            "issues": {"missingTexts": [key for key in keys if key not in texts],
                       "missingImages": [value for value in ids if value not in available],
                       "orphanCategories": [row["id"] for row in categories if row["menuId"] not in menu_ids],
                       "orphanContents": [row["id"] for row in contents if row["categoryId"] not in category_ids]}}


def import_metadata(destination, logical, importer, check):
    """Keep existing GUIDs and use the logical project path for an isolated mirror."""
    from ImportArenaArt import guid
    path = destination.with_name(destination.name + ".meta")
    old = path.read_text(encoding="utf-8-sig") if path.is_file() else ""
    match = re.search(r"(?m)^guid: ([0-9a-f]{32})$", old)
    require(not old or match is not None, "Existing help metadata has no GUID.")
    if check:
        require(match is not None and importer.split(":", 1)[0] in old, "Help metadata is missing.")
        border = re.search(r"(?m)^  spriteBorder: .*", importer)
        require(border is None or border[0] in old, "Help source slice differs.")
        require(all(value == "0" for value in re.findall(r"(?m)^\s+textureCompression: (\d+)$", old)),
                "Help source images must not be texture-compressed.")
    elif not old:
        path.write_text(f"fileFormatVersion: 2\nguid: {guid(logical)}\n{importer}", encoding="utf-8")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--source-root", type=Path, default=None)
    parser.add_argument("--locale", type=Path, help="Existing decoded Chinese key/value export, never fetched online.")
    parser.add_argument("--output-root", type=Path, default=ROOT)
    parser.add_argument("--check", action="store_true")
    args = parser.parse_args()
    if args.source_root is None:
        args.source_root = SourceOrigins(project=ROOT).resolve("SevenEpicRaw")
    output = args.output_root.resolve()
    require(output == ROOT or output.is_relative_to(ROOT / ".artifacts"), "Output must stay inside this project or its artifacts.")
    sys.path.insert(0, str(ROOT / "Tools/Arena"))
    from ImportArenaArt import texture_importer, UNCOMPRESSED_UI
    target = output / CATALOG
    if args.locale:
        text = json.loads(args.locale.read_text(encoding="utf-8-sig"))
    else:
        existing = json.loads(target.read_text(encoding="utf-8-sig"))
        text = {row["key"]: row["sourceText"] for row in existing["texts"]}
    catalog = build_catalog(read_tables(args.source_root), text, args.source_root / "tutorial")
    catalog["sources"] = [{"path": "db/" + stem + ".db", "sha256": hashlib.sha256((args.source_root / "db" / (stem + ".db")).read_bytes()).hexdigest()}
                          for stem in TABLES.values()]
    catalog["uiImages"] = [{"id": source, "assetPath": (UI / (name + ".png")).as_posix(),
                            "sourcePath": "img/" + source + ".png", "border": list(border),
                            "sourceSha256": hashlib.sha256((args.source_root / "img" / (source + ".png")).read_bytes()).hexdigest()}
                           for name, source, border in UI_IMAGES]
    catalog["uiImages"].append({"id": "cocos_scrollview_bar", "assetPath": (UI / "HelpScrollThumb.png").as_posix(),
                               "sourcePath": SCROLL_SOURCE, "sourceSha256": hashlib.sha256(scroll_thumb_png()).hexdigest(),
                               "border": [0, 6, 0, 6], "sourceKind": "upstream-engine-embedded-pngs",
                               "sourceFragments": [{"name": name, "sha256": hashlib.sha256(base64.b64decode(value)).hexdigest()}
                                                   for name, value in (("HALF_CIRCLE_IMAGE", SCROLL_CAP),
                                                                       ("BODY_IMAGE_1_PIXEL_HEIGHT", SCROLL_BODY))]})
    data = (json.dumps(catalog, ensure_ascii=False, indent=2) + "\n").encode()
    if args.check:
        require(target.read_bytes() == data, "Generated help catalog differs.")
    else:
        target.parent.mkdir(parents=True, exist_ok=True)
        if not target.is_file() or target.read_bytes() != data:
            target.write_bytes(data)
    import_metadata(target, ROOT / CATALOG, "TextScriptImporter:\n  externalObjects: {}\n", args.check)
    for image in catalog["images"] + catalog["uiImages"]:
        destination = output / image["assetPath"]
        content = scroll_thumb_png() if image["id"] == "cocos_scrollview_bar" else (args.source_root / image["sourcePath"]).read_bytes()
        if args.check:
            require(destination.is_file() and destination.read_bytes() == content, "Imported original help image differs: " + image["id"])
        else:
            destination.parent.mkdir(parents=True, exist_ok=True)
            if not destination.is_file() or destination.read_bytes() != content:
                destination.write_bytes(content)
        UNCOMPRESSED_UI.add(destination.stem)
        importer = texture_importer(ROOT / image["assetPath"], sprite=True)
        border = image.get("border", (0, 0, 0, 0))
        importer = re.sub(r"(?m)^  spriteBorder: .*", "  spriteBorder: {x: %s, y: %s, z: %s, w: %s}" % tuple(border), importer)
        import_metadata(destination, ROOT / image["assetPath"], importer, args.check)
    print(f"Help: {len(catalog['groups'])} groups, {len(catalog['categories'])} categories, "
          f"{len(catalog['contents'])} pages, {len(catalog['images'])} original images; explicit source gaps retained.")


if __name__ == "__main__":
    main()
