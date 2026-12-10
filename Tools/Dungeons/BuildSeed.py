"""Export a deterministic dungeon_config INSERT to an explicitly chosen artifact."""
import argparse
import hashlib
import json
import os
import sys
import uuid
from pathlib import Path

from Validate import ROOT, CATALOG, validate


def render_seed(catalog, enemies):
    errors = validate(catalog, enemies=enemies)
    if errors:
        raise ValueError("Invalid dungeon sources: " + "; ".join(errors))
    encoded = []
    for document in [catalog, enemies]:
        compact = json.dumps(document, ensure_ascii=False, sort_keys=True, separators=(",", ":"))
        encoded.append("CAST(CONVERT(0x" + compact.encode("utf-8").hex().upper() + " USING utf8mb4) AS JSON)")
    return "INSERT INTO dungeon_config(realm_id,revision,catalog,enemies) VALUES('undying-memory',1," + ",".join(encoded) + ");\n"


def checked_output(path):
    """Only repository artifacts, or an explicit absolute D-drive output on Windows."""
    path = Path(path)
    if not str(path).isascii() or ".." in path.parts:
        raise ValueError("Output must use an ASCII path without parent traversal")
    lexical = Path(os.path.abspath(path if path.is_absolute() else ROOT / path))
    resolved = lexical.resolve()
    artifacts = ROOT / ".artifacts"
    if resolved.is_relative_to(ROOT) and not resolved.is_relative_to(artifacts.resolve()):
        raise ValueError("Resolved output must not target a product file")
    if lexical.is_relative_to(ROOT):
        if not lexical.is_relative_to(artifacts) or not resolved.is_relative_to(artifacts.resolve()):
            raise ValueError("Repository outputs must stay within .artifacts")
    elif not path.is_absolute() or os.name != "nt" or resolved.drive.upper() != "D:":
        raise ValueError("External outputs require an explicitly selected absolute D-drive path on Windows")
    if not str(resolved).isascii():
        raise ValueError("Resolved output path must remain ASCII")
    if os.name == "nt":
        if max(len(str(resolved)), len(str(resolved.parent / ("SeedTmp" + "0" * 12 + ".sql")))) >= 260:
            raise ValueError("Output or its temporary file exceeds the native Windows path limit")
        if any(":" in part for part in resolved.parts[1:]):
            raise ValueError("Alternate-stream output paths are forbidden")
    if any(len(part) > 255 for part in resolved.parts[1:]):
        raise ValueError("Output component exceeds the native file-name limit")
    return resolved


def write_seed(output):
    output = checked_output(output)
    documents, pins = [], []
    for source in [CATALOG, CATALOG.with_name("Enemies.json")]:
        resolved = source.resolve()
        if not str(resolved).isascii() or not resolved.is_relative_to(ROOT):
            raise ValueError("Authoring sources must remain ASCII paths within the repository")
        raw = resolved.read_bytes()
        documents.append(json.loads(raw.decode("utf-8-sig")))
        pins.append(hashlib.sha256(raw).hexdigest())
    sql = "-- Catalog SHA256 " + pins[0] + "\n-- Enemies SHA256 " + pins[1] + "\n" + render_seed(*documents)
    output.parent.mkdir(parents=True, exist_ok=True)
    temporary = output.with_name("SeedTmp" + uuid.uuid4().hex[:12] + ".sql")
    created = False
    try:
        with temporary.open("xb") as handle:
            created = True
            handle.write(sql.encode("ascii"))
            handle.flush()
            os.fsync(handle.fileno())
        os.replace(temporary, output)
    finally:
        if created:
            temporary.unlink(missing_ok=True)
    return {"output": str(output), "catalogSha256": pins[0], "enemiesSha256": pins[1],
            "bytes": len(sql), "sqlSha256": hashlib.sha256(sql.encode("ascii")).hexdigest()}


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--output", required=True, type=Path, help="Explicit ASCII .artifacts or absolute D-drive output; never a product migration")
    args = parser.parse_args()
    try:
        result = write_seed(args.output)
        print(json.dumps({"valid": True, **result}, ensure_ascii=True, indent=2))
        return 0
    except (ValueError, OSError) as error:
        print(json.dumps({"valid": False, "errors": [str(error)]}, ensure_ascii=True, indent=2))
        return 1


if __name__ == "__main__":
    sys.exit(main())
