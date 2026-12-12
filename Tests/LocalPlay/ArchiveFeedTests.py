"""Disposable signed fixtures and loopback HTTP only; never starts the actual5392 feed."""
import base64
import hashlib
import http.client
import importlib.util
import io
import json
import os
from pathlib import Path
import shutil
import subprocess
import sys
import tempfile
import threading
import time
import tracemalloc
import unittest
from unittest import mock

REPO = Path(__file__).resolve().parents[2]
ARTIFACTS = REPO / ".artifacts/battle-record-review/FeedLargeFixtures"
SCRIPT = REPO / "Tools/LocalPlay/ArchiveFeed.py"
PREFIX = bytes.fromhex("3031300d060960864801650304020105000420")


class ArchiveFeedTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.module = None
        if not SCRIPT.is_file():
            return
        spec = importlib.util.spec_from_file_location("ArchiveFeed", SCRIPT)
        cls.module = importlib.util.module_from_spec(spec)
        spec.loader.exec_module(cls.module)
        # Generate a disposable signing identity in memory. No real/private project key is read or persisted.
        command = "$r=[Security.Cryptography.RSA]::Create(2048);try{$p=$r.ExportParameters($true);@{n=[Convert]::ToBase64String($p.Modulus);e=[Convert]::ToBase64String($p.Exponent);d=[Convert]::ToBase64String($p.D);pkcs8=[Convert]::ToBase64String($r.ExportPkcs8PrivateKey())}|ConvertTo-Json -Compress}finally{$r.Dispose()}"
        result = subprocess.run([str(REPO / ".tools/powershell/pwsh.exe"), "-NoProfile", "-Command", command], check=True, capture_output=True, text=True, timeout=20)
        cls.key = json.loads(result.stdout)

    def setUp(self):
        self.assertIsNotNone(self.module, "Missing read-only signed ArchiveFeed implementation")
        ARTIFACTS.mkdir(parents=True, exist_ok=True)
        self.temp = tempfile.TemporaryDirectory(prefix="Feed", dir=ARTIFACTS)
        self.root = Path(self.temp.name)
        self.assertTrue(self.root.resolve().is_relative_to(ARTIFACTS.resolve()))
        self.current = self.root / "Current"
        self.archives = self.root / "Releases"
        self.archives.mkdir()
        self.trust = self.root / "Public.json"
        self.trust.write_text(json.dumps({"modulus": self.key["n"], "exponent": self.key["e"]}), encoding="utf-8")
        self.identity = "a" * 32
        self.write_release(self.current, "b" * 32)
        self.history = self.archives / self.identity
        self.write_release(self.history, self.identity)
        self.links = []

    def tearDown(self):
        if hasattr(self, "temp"):
            for link in reversed(self.links):
                if os.path.lexists(link):
                    os.rmdir(link) if link.is_dir() else os.unlink(link)
            self.assertTrue(self.root.resolve().is_relative_to(ARTIFACTS.resolve()))
            self.temp.cleanup()

    def sign(self, data):
        n = int.from_bytes(base64.b64decode(self.key["n"]), "big")
        d = int.from_bytes(base64.b64decode(self.key["d"]), "big")
        size = (n.bit_length() + 7) // 8
        digest = PREFIX + hashlib.sha256(data).digest()
        encoded = b"\0\1" + b"\xff" * (size - len(digest) - 3) + b"\0" + digest
        return pow(int.from_bytes(encoded, "big"), d, n).to_bytes(size, "big")

    def write_release(self, root, identity, version=60):
        root.mkdir(parents=True, exist_ok=True)
        body = {"archiveId": identity, "baselineId": "c" * 32, "platform": "StandaloneWindows64", "architecture": "x64", "presentationContract": 1, "presentationPackage": "ReplayArchive", "packageVersion": "foundation-" + str(version)}
        files = {"ReplayIdentity.json": json.dumps(body).encode(), "yooasset/Foundation/Test.bundle": b"current signed bytes", "yooasset/ReplayArchive/Test.bundle": b"historical signed bytes"}
        rows = []
        for name, data in files.items():
            path = root / name
            path.parent.mkdir(parents=True, exist_ok=True)
            path.write_bytes(data)
            rows.append({"path": name, "size": len(data), "sha256": hashlib.sha256(data).hexdigest()})
        manifest = json.dumps({"version": version, "protocolVersion": 1, "schemaVersion": 3, "files": rows}, separators=(",", ":")).encode()
        (root / "manifest.json").write_bytes(manifest)
        (root / "manifest.sig").write_bytes(self.sign(manifest))

    def store(self):
        return self.module.Store(self.current, self.archives, self.trust)

    def rejects(self, target):
        with self.assertRaises((ValueError, OSError)):
            self.store().read(target)

    def junction(self, link, target):
        env = os.environ.copy()
        env.update(FEED_TEST_LINK=str(link), FEED_TEST_TARGET=str(target))
        subprocess.run([str(REPO / ".tools/powershell/pwsh.exe"), "-NoProfile", "-Command", "$ErrorActionPreference='Stop';New-Item -ItemType Junction -Path $env:FEED_TEST_LINK -Target $env:FEED_TEST_TARGET|Out-Null"], env=env, capture_output=True, check=True, timeout=15)
        self.links.append(link)

    def test_current_manifest_signature_and_signed_payload_are_unchanged(self):
        store = self.store()
        for name in ["manifest.json", "manifest.sig", "ReplayIdentity.json", "yooasset/Foundation/Test.bundle"]:
            self.assertEqual(store.read("/" + name), (self.current / name).read_bytes())

    def test_historical_identity_routes_only_its_signed_tree(self):
        store = self.store()
        for name in ["manifest.json", "manifest.sig", "ReplayIdentity.json", "yooasset/ReplayArchive/Test.bundle"]:
            self.assertEqual(store.read("/archives/" + self.identity + "/" + name), (self.history / name).read_bytes())

    def test_completed_build_directory_is_mapped_by_signed_identity(self):
        target = self.archives / ("hot-v61-" + self.identity)
        self.history.rename(target)
        self.write_release(target, self.identity, 61)
        self.assertEqual(self.store().read("/archives/" + self.identity + "/manifest.json"), (target / "manifest.json").read_bytes())

    def test_duplicate_archive_directories_are_ambiguous(self):
        self.write_release(self.archives / ("player-v60-" + self.identity), self.identity)
        self.rejects("/archives/" + self.identity + "/manifest.json")

    def test_unknown_or_malformed_id_never_falls_back_to_current(self):
        for identity in ["d" * 32, "A" * 32, "a" * 31, "a" * 33, "../Current", "player-v60-" + self.identity]:
            with self.subTest(identity=identity):
                self.rejects("/archives/" + identity + "/manifest.json")

    def test_signed_identity_must_equal_the_requested_archive(self):
        self.write_release(self.history, "e" * 32)
        self.rejects("/archives/" + self.identity + "/manifest.json")

    def test_unsigned_or_modified_signature_is_never_served(self):
        (self.history / "manifest.sig").write_bytes(b"x" * 256)
        self.rejects("/archives/" + self.identity + "/manifest.json")

    def test_payload_size_and_digest_are_checked_on_each_read(self):
        store = self.store()
        target = "/archives/" + self.identity + "/yooasset/ReplayArchive/Test.bundle"
        before = store.read(target)
        (self.history / "yooasset/ReplayArchive/Test.bundle").write_bytes(b"x" * len(before))
        with self.assertRaises((ValueError, OSError)):
            store.read(target)

    def test_unlisted_files_and_directories_are_not_browsable(self):
        (self.current / "Private.json").write_text("must not serve", encoding="utf-8")
        for target in ["/", "/yooasset", "/Private.json", "/manifest.json/", "/archives/" + self.identity + "/", "/archives/" + self.identity + "/Private.json"]:
            with self.subTest(target=target):
                self.rejects(target)

    def test_raw_encoded_and_windows_alias_paths_are_rejected(self):
        invalid = ["//manifest.json", "http://localhost/manifest.json", "/../manifest.json", "/./manifest.json", "/yooasset//Foundation/Test.bundle", "/manifest.json?cache=x", "/manifest.json#x", "/%6danifest.json", "/%2e%2e/manifest.json", "/%252e%252e/manifest.json", "/archives/" + self.identity + "/%2fmanifest.json", "/manifest.json%00", "/manifest.json:secret", "/manifest.json ", "/manifest.json.", "/yooasset\\Foundation\\Test.bundle", "/CON", "/a/COM1.txt", "/a/LPT9 .json"]
        for target in invalid:
            with self.subTest(target=target):
                self.rejects(target)

    def test_archive_directory_junction_is_refused(self):
        outside = self.root / "Outside"
        self.history.rename(outside)
        self.junction(self.history, outside)
        self.rejects("/archives/" + self.identity + "/manifest.json")

    def test_current_payload_ancestor_junction_is_refused(self):
        original = self.current / "yooasset"
        outside = self.root / "Outside"
        original.rename(outside)
        self.junction(original, outside)
        self.rejects("/yooasset/Foundation/Test.bundle")

    def test_configured_root_and_trust_ancestor_junctions_are_refused(self):
        outside = self.root / "Outside"
        self.current.rename(outside)
        self.junction(self.current, outside)
        with self.assertRaises((ValueError, OSError)):
            self.store()

    def test_independent_dotnet_pkcs1_signature_is_accepted(self):
        env = os.environ.copy()
        env.update(FEED_TEST_PRIVATE=self.key["pkcs8"], FEED_TEST_MANIFEST=str(self.current / "manifest.json"))
        command = "$r=[Security.Cryptography.RSA]::Create();try{$used=0;$r.ImportPkcs8PrivateKey([Convert]::FromBase64String($env:FEED_TEST_PRIVATE),[ref]$used);[Convert]::ToBase64String($r.SignData([IO.File]::ReadAllBytes($env:FEED_TEST_MANIFEST),[Security.Cryptography.HashAlgorithmName]::SHA256,[Security.Cryptography.RSASignaturePadding]::Pkcs1))}finally{$r.Dispose()}"
        result = subprocess.run([str(REPO / ".tools/powershell/pwsh.exe"), "-NoProfile", "-Command", command], env=env, capture_output=True, check=True, text=True, timeout=15)
        (self.current / "manifest.sig").write_bytes(base64.b64decode(result.stdout.strip(), validate=True))
        self.assertEqual(self.store().read("/manifest.json"), (self.current / "manifest.json").read_bytes())

    def test_trust_parent_junction_is_refused(self):
        trust_folder = self.root / "Trust"
        trust_folder.mkdir()
        self.trust.rename(trust_folder / "Public.json")
        outside = self.root / "Outside"
        trust_folder.rename(outside)
        self.junction(trust_folder, outside)
        self.trust = trust_folder / "Public.json"
        with self.assertRaises((ValueError, OSError)):
            self.store()

    def test_foreign_key_and_incomplete_release_are_refused(self):
        trust = json.loads(self.trust.read_text(encoding="utf-8"))
        trust["exponent"] = "Aw=="
        self.trust.write_text(json.dumps(trust), encoding="utf-8")
        with self.assertRaises((ValueError, OSError)):
            self.store()
        self.trust.write_text(json.dumps({"modulus": self.key["n"], "exponent": self.key["e"]}), encoding="utf-8")
        (self.history / "yooasset/ReplayArchive/Test.bundle").unlink()
        self.rejects("/archives/" + self.identity + "/manifest.json")

    def test_signed_invalid_inventory_is_not_a_path_bypass(self):
        path = self.current / "manifest.json"
        original = json.loads(path.read_bytes())
        for name in ["../Private.json", "yooasset/ReplayArchive/../Private.json", "yooasset/ReplayArchive/CON.txt", "/yooasset/ReplayArchive/Test.bundle"]:
            changed = json.loads(json.dumps(original))
            changed["files"][1]["path"] = name
            data = json.dumps(changed).encode()
            path.write_bytes(data)
            (self.current / "manifest.sig").write_bytes(self.sign(data))
            with self.subTest(name=name):
                with self.assertRaises((ValueError, OSError)):
                    self.store()

    def test_http_get_head_range_and_read_only_methods(self):
        server = self.module.make_server(self.current, self.archives, self.trust, ("127.0.0.1", 0))
        thread = threading.Thread(target=server.serve_forever, daemon=True)
        thread.start()
        try:
            connection = http.client.HTTPConnection(*server.server_address, timeout=3)
            connection.request("GET", "/manifest.json")
            response = connection.getresponse()
            self.assertEqual(response.status, 200)
            self.assertEqual(response.read(), (self.current / "manifest.json").read_bytes())
            connection.close()
            for method, target, headers, status, expected in [("HEAD", "/manifest.sig", {}, 200, b""), ("GET", "/yooasset/Foundation/Test.bundle", {"Range": "bytes=3-7"}, 206, b"rent "), ("GET", "/%6danifest.json", {}, 404, None), ("GET", "//manifest.json", {}, 404, None), ("GET", "/manifest.json", {"Range": "bytes=0-1,3-4"}, 416, None), ("POST", "/manifest.json", {}, 405, None)]:
                connection = http.client.HTTPConnection(*server.server_address, timeout=3)
                connection.request(method, target, headers=headers)
                response = connection.getresponse()
                self.assertEqual(response.status, status)
                content = response.read()
                if expected is not None:
                    self.assertEqual(content, expected)
                connection.close()
        finally:
            server.shutdown()
            server.server_close()
            thread.join(timeout=3)
            self.assertFalse(thread.is_alive())

    def sparse_payload(self, size):
        """A real signed 256MiB+ file with only its two edge blocks allocated."""
        path = self.current / "yooasset/ReplayArchive/Test.bundle"
        with path.open("wb"):
            pass
        if os.name == "nt":
            subprocess.run(["fsutil", "sparse", "setflag", str(path)], check=True, capture_output=True, timeout=10)
        with path.open("r+b") as stream:
            stream.write(b"signed head")
            stream.truncate(size)
            stream.seek(size - 11)
            stream.write(b"signed tail")
        digest = hashlib.sha256()
        with path.open("rb") as stream:
            for block in iter(lambda: stream.read(1024 * 1024), b""):
                digest.update(block)
        manifest_path = self.current / "manifest.json"
        manifest = json.loads(manifest_path.read_bytes())
        entry = next(row for row in manifest["files"] if row["path"] == "yooasset/ReplayArchive/Test.bundle")
        entry.update(size=size, sha256=digest.hexdigest())
        data = json.dumps(manifest).encode()
        manifest_path.write_bytes(data)
        (self.current / "manifest.sig").write_bytes(self.sign(data))
        return path, entry

    def test_large_signed_payload_get_head_and_ranges_use_bounded_memory(self):
        # Catches both the old 256MiB rejection and whole-file read/slice copies.
        size = 256 * 1024 * 1024 + 17
        path, entry = self.sparse_payload(size)
        with mock.patch.object(self.module.Path, "read_bytes", side_effect=AssertionError("No whole-file path reads")):
            try:
                server = self.module.make_server(self.current, self.archives, self.trust, ("127.0.0.1", 0))
            except ValueError as error:
                self.fail(f"A valid signed 256MiB+17 payload must be admitted: {error}")
        thread = threading.Thread(target=server.serve_forever, daemon=True)
        thread.start()
        peak = 0
        try:
            for method, headers, expected_status, expected_length in [
                ("GET", {}, 200, size), ("HEAD", {}, 200, size),
                ("GET", {"Range": f"bytes={size - 11}-"}, 206, 11),
                ("GET", {"Range": "bytes=0-10"}, 206, 11),
            ]:
                connection = http.client.HTTPConnection(*server.server_address, timeout=30)
                tracemalloc.start()
                try:
                    connection.request(method, "/yooasset/ReplayArchive/Test.bundle", headers=headers)
                    response = connection.getresponse()
                    self.assertEqual(response.status, expected_status)
                    self.assertEqual(int(response.getheader("Content-Length")), expected_length)
                    self.assertEqual(response.getheader("ETag"), '"' + entry["sha256"] + '"')
                    digest = hashlib.sha256()
                    received = 0
                    edges = b""
                    while block := response.read(128 * 1024):
                        digest.update(block)
                        received += len(block)
                        if expected_length == 11:
                            edges += block
                    self.assertEqual(received, 0 if method == "HEAD" else expected_length)
                    if method == "GET" and not headers:
                        self.assertEqual(digest.hexdigest(), entry["sha256"])
                    if headers:
                        expected_start = size - 11 if headers["Range"].endswith("-") else 0
                        self.assertEqual(response.getheader("Content-Range"), f"bytes {expected_start}-{expected_start + 10}/{size}")
                        self.assertEqual(edges, b"signed tail" if expected_start else b"signed head")
                    peak = max(peak, tracemalloc.get_traced_memory()[1])
                    self.assertLess(peak, 16 * 1024 * 1024, "Feed and client must not buffer a payload")
                finally:
                    tracemalloc.stop()
                    connection.close()
        finally:
            server.shutdown()
            server.server_close()
            thread.join(timeout=3)

            self.assertFalse(thread.is_alive())
        self.assertTrue(path.exists())
        self.__class__.large_peak_bytes = peak

    def test_same_size_mutation_after_hashing_first_block_is_refused(self):
        path, entry = self.sparse_payload(2 * 1024 * 1024 + 17)
        original_open = Path.open

        class MutatingReader:
            def __init__(self, stream):
                self.stream, self.changed = stream, False

            def __enter__(self):
                return self

            def __exit__(self, *args):
                self.stream.close()

            def __getattr__(self, name):
                return getattr(self.stream, name)

            def read(self, count=-1):
                block = self.stream.read(count)
                if block and not self.changed:
                    self.changed = True
                    # Change bytes already hashed, so the hash alone cannot see
                    # this race. Keep the signed length exactly the same.
                    with original_open(path, "r+b") as writer:
                        writer.write(b"X")
                return block

        def opening(target, *args, **kwargs):
            stream = original_open(target, *args, **kwargs)
            return MutatingReader(stream) if target == path and args == ("rb",) else stream

        with mock.patch.object(Path, "open", opening):
            with self.assertRaises((OSError, ValueError)):
                with self.store().open("/yooasset/ReplayArchive/Test.bundle"):
                    self.fail("Changed files must fail before response headers")

    def test_opened_handle_identity_and_post_verify_mutation_are_checked(self):
        path = self.current / "yooasset/Foundation/Test.bundle"
        replacement = self.root / "Replacement.bundle"
        replacement.write_bytes(path.read_bytes())
        original_open = Path.open

        def opening(target, *args, **kwargs):
            return original_open(replacement if target == path else target, *args, **kwargs)

        with mock.patch.object(Path, "open", opening):
            with self.assertRaises((OSError, ValueError)):
                self.store().read("/yooasset/Foundation/Test.bundle")
        with self.store().open("/yooasset/Foundation/Test.bundle") as payload:
            with original_open(path, "r+b") as writer:
                writer.write(b"X")
            with self.assertRaises((OSError, ValueError)):
                payload.send(io.BytesIO(), 0, payload.size)

    def test_small_metadata_never_returns_bytes_changed_after_verification(self):
        path = self.current / "ReplayIdentity.json"
        expected = path.read_bytes()
        entry = {"size": len(expected), "sha256": hashlib.sha256(expected).hexdigest()}
        original_open = Path.open

        class ChangingOnRewind:
            def __init__(self, stream):
                self.stream = stream

            def __enter__(self):
                return self

            def __exit__(self, *args):
                self.stream.close()

            def __getattr__(self, name):
                return getattr(self.stream, name)

            def seek(self, *args):
                result = self.stream.seek(*args)
                # Validation has completed when the stream rewinds for a caller.
                with original_open(path, "r+b") as writer:
                    writer.write(b"X")
                return result

        def opening(target, *args, **kwargs):
            stream = original_open(target, *args, **kwargs)
            return ChangingOnRewind(stream) if target == path and args == ("rb",) else stream

        for api in ("payload", "read"):
            with self.subTest(api=api):
                path.write_bytes(expected)
                store = self.store()
                with mock.patch.object(Path, "open", opening):
                    try:
                        actual = store.payload(self.current, "ReplayIdentity.json", entry) if api == "payload" else store.read("/ReplayIdentity.json")
                    except (OSError, ValueError):
                        continue  # Failing closed also preserves the contract.
                self.assertEqual(actual, expected, "Only bytes that were actually hashed may be returned")

    def test_signed_payload_above_eight_gib_is_refused_before_open(self):
        path = self.current / "manifest.json"
        manifest = json.loads(path.read_bytes())
        manifest["files"][1]["size"] = 8 * 1024 * 1024 * 1024 + 1
        data = json.dumps(manifest).encode()
        path.write_bytes(data)
        (self.current / "manifest.sig").write_bytes(self.sign(data))
        with self.assertRaises((ValueError, OSError)):
            self.store()

    def test_stream_verifies_complete_file_before_returning_range(self):
        path, entry = self.sparse_payload(2 * 1024 * 1024 + 17)
        with path.open("r+b") as stream:
            stream.seek(1024 * 1024)
            stream.write(b"corrupted outside requested range")
        server = self.module.make_server(self.current, self.archives, self.trust, ("127.0.0.1", 0))
        thread = threading.Thread(target=server.serve_forever, daemon=True)
        thread.start()
        try:
            connection = http.client.HTTPConnection(*server.server_address, timeout=5)
            connection.request("GET", "/yooasset/ReplayArchive/Test.bundle", headers={"Range": "bytes=0-10"})
            response = connection.getresponse()
            self.assertEqual(response.status, 404)
            response.read()
            connection.close()
        finally:
            server.shutdown()
            server.server_close()
            thread.join(timeout=3)

    def test_metadata_requests_do_not_restat_the_complete_signed_inventory(self):
        manifest_path = self.current / "manifest.json"
        manifest = json.loads(manifest_path.read_bytes())
        for number in range(1040):
            name = f"yooasset/Foundation/Index{number:04}.bundle"
            (self.current / name).write_bytes(b"x")
            manifest["files"].append({"path": name, "size": 1, "sha256": hashlib.sha256(b"x").hexdigest()})
        data = json.dumps(manifest, separators=(",", ":")).encode()
        manifest_path.write_bytes(data)
        signature = self.sign(data)
        (self.current / "manifest.sig").write_bytes(signature)
        server = self.module.make_server(self.current, self.archives, self.trust, ("127.0.0.1", 0))
        thread = threading.Thread(target=server.serve_forever, daemon=True)
        thread.start()
        counts, milliseconds = [], []
        try:
            original_stat = os.lstat
            for _ in range(3):
                with mock.patch.object(self.module.os, "lstat", wraps=original_stat) as stat_calls:
                    connection = http.client.HTTPConnection(*server.server_address, timeout=5)
                    started = time.perf_counter()
                    connection.request("GET", "/manifest.sig")
                    response = connection.getresponse()
                    self.assertEqual(response.status, 200)
                    self.assertEqual(response.read(), signature)
                    milliseconds.append((time.perf_counter() - started) * 1000)
                    connection.close()
                    counts.append(stat_calls.call_count)
            self.__class__.index_stat_counts = counts
            self.__class__.index_elapsed_ms = milliseconds
            self.assertLess(max(counts), 200, "A metadata response must check its own paths, not all 1043 payloads")
        finally:
            server.shutdown()
            server.server_close()
            thread.join(timeout=3)
            self.assertFalse(thread.is_alive())

    def test_cached_metadata_changes_are_rejected_even_with_original_size_and_mtime(self):
        for name in ("manifest.json", "manifest.sig"):
            with self.subTest(name=name):
                path = self.current / name
                original, info = path.read_bytes(), path.stat()
                store = self.store()
                self.assertEqual(store.read("/" + name), original)
                changed = bytearray(original)
                changed[-1] ^= 1
                path.write_bytes(changed)
                os.utime(path, ns=(info.st_atime_ns, info.st_mtime_ns))
                try:
                    with self.assertRaises((OSError, ValueError)):
                        store.read("/" + name)
                finally:
                    path.write_bytes(original)

    def test_changed_signed_manifest_requires_a_new_complete_preflight(self):
        store = self.store()
        path = self.current / "manifest.json"
        original = path.read_bytes()
        manifest = json.loads(original)
        manifest["files"][1]["path"] = "yooasset/Foundation/Lost.bundle"
        data = json.dumps(manifest, separators=(",", ":")).encode()
        self.assertEqual(len(data), len(original))
        info = path.stat()
        path.write_bytes(data)
        os.utime(path, ns=(info.st_atime_ns, info.st_mtime_ns))
        (self.current / "manifest.sig").write_bytes(self.sign(data))
        with self.assertRaises((OSError, ValueError)):
            store.read("/manifest.json")

    def test_cached_payload_still_hashes_bytes_when_size_and_mtime_are_unchanged(self):
        store = self.store()
        path = self.current / "yooasset/Foundation/Test.bundle"
        info = path.stat()
        original = path.read_bytes()
        self.assertEqual(store.read("/yooasset/Foundation/Test.bundle"), original)
        path.write_bytes(b"x" * len(original))
        os.utime(path, ns=(info.st_atime_ns, info.st_mtime_ns))
        with self.assertRaises((OSError, ValueError)):
            store.read("/yooasset/Foundation/Test.bundle")

    def test_cached_corrupt_payload_is_refused_for_get_head_and_range(self):
        server = self.module.make_server(self.current, self.archives, self.trust, ("127.0.0.1", 0))
        thread = threading.Thread(target=server.serve_forever, daemon=True)
        thread.start()
        try:
            connection = http.client.HTTPConnection(*server.server_address, timeout=5)
            connection.request("GET", "/manifest.json")
            response = connection.getresponse()
            self.assertEqual(response.status, 200)
            response.read()
            connection.close()
            path = self.current / "yooasset/Foundation/Test.bundle"
            info = path.stat()
            original = path.read_bytes()
            path.write_bytes(bytes([original[0] ^ 255]) + original[1:])
            os.utime(path, ns=(info.st_atime_ns, info.st_mtime_ns))
            for method, headers in (("GET", {}), ("HEAD", {}), ("GET", {"Range": "bytes=0-2"})):
                with self.subTest(method=method, headers=headers):
                    connection = http.client.HTTPConnection(*server.server_address, timeout=5)
                    connection.request(method, "/yooasset/Foundation/Test.bundle", headers=headers)
                    response = connection.getresponse()
                    self.assertEqual(response.status, 404)
                    response.read()
                    connection.close()
        finally:
            server.shutdown()
            server.server_close()
            thread.join(timeout=3)
            self.assertFalse(thread.is_alive())

    def test_cached_root_replacement_requires_a_new_complete_preflight(self):
        store = self.store()
        before = self.root / "Before"
        self.current.rename(before)
        shutil.copytree(before, self.current)
        (self.current / "yooasset/Foundation/Test.bundle").unlink()
        with self.assertRaises((OSError, ValueError)):
            store.read("/manifest.json")

    def test_root_replaced_during_metadata_verification_is_refused(self):
        store = self.store()
        replacement = self.root / "Replacement"
        shutil.copytree(self.current, replacement)
        original_verify = store.verify

        def replace_after_verifying(data, signature):
            original_verify(data, signature)
            self.current.rename(self.root / "Before")
            replacement.rename(self.current)

        with mock.patch.object(store, "verify", side_effect=replace_after_verifying):
            with self.assertRaises((OSError, ValueError)):
                store.read("/manifest.json")

    def test_cached_root_and_later_requested_payload_junctions_are_refused(self):
        store = self.store()
        original = self.current / "yooasset"
        outside = self.root / "Outside"
        original.rename(outside)
        self.junction(original, outside)
        with self.assertRaises((OSError, ValueError)):
            store.read("/yooasset/Foundation/Test.bundle")
        os.rmdir(original)
        outside.rename(original)
        self.current.rename(outside)
        self.junction(self.current, outside)
        with self.assertRaises((OSError, ValueError)):
            store.read("/manifest.json")

    def test_cached_inventory_never_admits_an_unsigned_file(self):
        store = self.store()
        (self.current / "yooasset/Foundation/Unsigned.bundle").write_bytes(b"not signed")
        with self.assertRaises((OSError, ValueError)):
            store.read("/yooasset/Foundation/Unsigned.bundle")

    def test_cached_archive_selection_still_refuses_new_ambiguity(self):
        store = self.store()
        target = "/archives/" + self.identity + "/manifest.json"
        self.assertEqual(store.read(target), (self.history / "manifest.json").read_bytes())
        self.write_release(self.archives / ("hot-v60-" + self.identity), self.identity)
        with self.assertRaises((OSError, ValueError)):
            store.read(target)

    def test_cached_index_does_not_allow_callers_to_change_the_signed_inventory(self):
        store = self.store()
        _, _, manifest, entries = store.index(self.current)
        with self.assertRaises(TypeError):
            entries["yooasset/Foundation/Test.bundle"]["sha256"] = "0" * 64
        with self.assertRaises(TypeError):
            manifest["files"][0]["size"] = 1

    def test_cached_signed_generation_is_replaced_as_one_complete_index(self):
        store = self.store()
        manifest_path = self.current / "manifest.json"
        manifest = json.loads(manifest_path.read_bytes())
        new_path = self.current / "yooasset/Foundation/Next.bundle"
        new_path.write_bytes(b"next signed bytes")
        manifest["files"][1] = {"path": "yooasset/Foundation/Next.bundle", "size": new_path.stat().st_size,
                                "sha256": hashlib.sha256(new_path.read_bytes()).hexdigest()}
        data = json.dumps(manifest, separators=(",", ":")).encode()
        manifest_path.write_bytes(data)
        (self.current / "manifest.sig").write_bytes(self.sign(data))
        self.assertEqual(store.read("/yooasset/Foundation/Next.bundle"), b"next signed bytes")
        with self.assertRaises((OSError, ValueError)):
            store.read("/yooasset/Foundation/Test.bundle")


if __name__ == "__main__":
    receipt = None
    if "--receipt" in sys.argv:
        index = sys.argv.index("--receipt")
        receipt = Path(sys.argv[index + 1])
        del sys.argv[index:index + 2]
    suite = unittest.defaultTestLoader.loadTestsFromTestCase(ArchiveFeedTests)
    result = unittest.TextTestRunner(verbosity=2).run(suite)
    if receipt:
        receipt = receipt.absolute()
        if not receipt.is_relative_to(REPO / ".artifacts"):
            raise ValueError("Receipt must remain in project artifacts")
        receipt.parent.mkdir(parents=True, exist_ok=True)
        receipt.write_text(json.dumps({"tests": result.testsRun, "failures": len(result.failures), "errors": len(result.errors), "skipped": len(result.skipped), "realMainServices": 0, "realDatabaseCalls": 0, "largePayloadBytes": 256 * 1024 * 1024 + 17, "pythonPeakBytes": getattr(ArchiveFeedTests, "large_peak_bytes", None), "peakScope": "tracemalloc: HTTP server and streaming test client, per request; excludes native allocations and OS file cache", "testSha256": hashlib.sha256(Path(__file__).read_bytes()).hexdigest(), "sourceSha256": hashlib.sha256(SCRIPT.read_bytes()).hexdigest() if SCRIPT.exists() else None}, indent=2), encoding="utf-8")
    sys.exit(not result.wasSuccessful())
