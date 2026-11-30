"""Deduplicate verified old Windows build bundles without changing their paths or contents."""
import argparse
import collections
import hashlib
import json
import os
from pathlib import Path
import re
import shutil
import subprocess
import uuid

ROOT = Path(__file__).resolve().parents[2]
ARCHIVE = ROOT / ".artifacts"
PUBLIC_KEY = ARCHIVE / "keys/foundation-dev/public.pem"
FILE = re.compile(r"yooasset/Foundation/([a-zA-Z0-9_.-]+\.bundle)")
GIB = 1024 ** 3


def signature_valid(release, openssl):
    check = subprocess.run([str(openssl), "dgst", "-sha256", "-verify", str(PUBLIC_KEY),
                            "-signature", str(release / "manifest.sig"), str(release / "manifest.json")],
                           stdin=subprocess.DEVNULL, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
    return check.returncode == 0


def inventory(max_version, openssl):
    items = collections.defaultdict(dict)
    directories = {}
    for pattern in ("*/Win64/*/package.complete.json", "*/*/Win64/*/package.complete.json",
                    "*/*/*/Win64/*/package.complete.json"):
        for receipt in ARCHIVE.glob(pattern):
            if receipt.resolve(strict=True) != receipt:
                continue
            data = json.loads(receipt.read_bytes())
            version = data.get("contentVersion")
            if isinstance(version, int) and 1 <= version <= max_version:
                expected = f"bundles/StandaloneWindows64/Foundation/foundation-{version}"
                if data.get("packageDirectory") == expected:
                    directories.setdefault(receipt.parent.name, []).append(receipt.parent / expected)
    release_cache = ARCHIVE / "releases"
    manifests = sorted(ARCHIVE.glob("windows-r*/release/manifest.json")) + sorted(release_cache.glob("*/manifest.json"))
    for manifest in manifests:
        if manifest.resolve(strict=True) != manifest:
            continue
        release = manifest.parent
        data = json.loads(manifest.read_bytes())
        version = data.get("version")
        if not isinstance(version, int) or not 1 <= version <= max_version or not signature_valid(release, openssl):
            continue
        cached = release.parent == release_cache
        for item in data.get("files", []):
            match = FILE.fullmatch(item["path"])
            if not match or item["size"] < 1024 ** 2 or not re.fullmatch("[0-9a-fA-F]{64}", item["sha256"]):
                continue
            sources = [(release / item["path"], cached)]
            if cached:
                sources.extend((directory / match[1], True) for directory in directories.get(release.name, ()))
            for path, replaceable in sources:
                if path.is_file() and path.resolve(strict=True) == path and path.stat().st_size == item["size"]:
                    items[(item["size"], item["sha256"].lower())][path] = replaceable
    return items


def main():
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument("--max-version", type=int, required=True, choices=range(1, 55), metavar="1..54")
    p.add_argument("--target-free-gib", type=int, default=16)
    p.add_argument("--apply", action="store_true", help="Use only after reviewing the estimate")
    p.add_argument("--receipt", type=Path, required=True)
    args = p.parse_args()
    if args.target_free_gib < 1:
        p.error("target-free-gib must be positive")
    receipt = args.receipt.resolve()
    if not receipt.is_relative_to(ARCHIVE) or receipt.exists():
        p.error("receipt must be a new file under .artifacts")
    git = shutil.which("git")
    openssl = Path(git).resolve().parents[1] / "usr/bin/openssl.exe" if git else None
    if not openssl or not openssl.is_file():
        p.error("Git for Windows OpenSSL is required to verify archived signatures")
    items = inventory(args.max_version, openssl)
    before = shutil.disk_usage(ARCHIVE).free
    projected, count = 0, 0
    linked = []
    for (size, expected), paths in sorted(items.items(), reverse=True):
        files = collections.defaultdict(list)
        for path, replaceable in paths.items():
            stat = path.stat()
            files[(stat.st_dev, stat.st_ino)].append((path, replaceable))
        if len(files) < 2:
            continue
        groups = sorted(files.values(), key=lambda group: (all(edit for _, edit in group), -group[0][0].stat().st_nlink))
        source = groups[0][0][0]
        verified = False
        for group in groups[1:]:
            siblings = [path for path, edit in group if edit]
            if not siblings or len(siblings) != group[0][0].stat().st_nlink:
                continue  # Archives, active work and unobserved hardlinks are never replaced.
            count += len(siblings)
            projected += size
            if not args.apply or shutil.disk_usage(ARCHIVE).free >= args.target_free_gib * GIB:
                continue
            if not verified:
                with source.open("rb") as stream:
                    if hashlib.file_digest(stream, "sha256").hexdigest() != expected:
                        raise ValueError(f"Canonical bundle differs from its verified manifest: {source}")
                verified = True
            for dest in siblings:
                with dest.open("rb") as stream:
                    if hashlib.file_digest(stream, "sha256").hexdigest() != expected:
                        raise ValueError(f"Old bundle differs from its verified manifest: {dest}")
                tmp = dest.with_name(dest.name + "." + uuid.uuid4().hex + ".link")
                try:
                    os.link(source, tmp)
                    if not os.path.samefile(tmp, source):
                        raise OSError("Could not verify staged hardlink")
                    os.replace(tmp, dest)
                finally:
                    tmp.unlink(missing_ok=True)
                if not os.path.samefile(source, dest):
                    raise OSError("Replaced bundle is not linked")
                linked.append(dict(path=str(dest.relative_to(ARCHIVE)), sha256=expected))
    after = shutil.disk_usage(ARCHIVE).free
    receipt.parent.mkdir(parents=True, exist_ok=True)
    receipt.write_text(json.dumps(dict(applied=args.apply, beforeBytes=before, afterBytes=after,
                        possibleBytes=projected, possiblePaths=count, linked=linked), indent=2), encoding="utf8")
    print(f"Available {before/GIB:.2f} -> {after/GIB:.2f} GiB; eligible {projected/GIB:.2f} GiB; linked {len(linked)}")


if __name__ == "__main__":
    main()
