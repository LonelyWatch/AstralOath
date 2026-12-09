"""Read-only loopback feed for a pinned current release and signed replay archives."""
import argparse
import base64
from contextlib import contextmanager
import hashlib
import hmac
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
import io
import json
import mimetypes
import os
from pathlib import Path
import re
import stat
from types import MappingProxyType

IDENTITY = re.compile(r"[a-f0-9]{32}\Z")
SEGMENT = re.compile(r"[A-Za-z0-9][A-Za-z0-9_.-]*\Z")
DEVICE = re.compile(r"(?:CON|PRN|AUX|NUL|COM[1-9]|LPT[1-9]) *(?:\.|$)", re.I)
MAX_MANIFEST = 1024 * 1024
MAX_PAYLOAD = 8 * 1024 * 1024 * 1024
CHUNK_SIZE = 128 * 1024
DIGEST_INFO = bytes.fromhex("3031300d060960864801650304020105000420")


def no_links(path):
    """Check the lexical absolute path before resolve can traverse a junction."""
    path = Path(os.path.abspath(path))
    for item in [path, *path.parents]:
        try:
            info = os.lstat(item)
        except FileNotFoundError:
            continue
        if stat.S_ISLNK(info.st_mode) or getattr(info, "st_file_attributes", 0) & 0x400:
            raise ValueError("Linked feed paths are refused")
    return path


def read_bytes(path, maximum):
    path = no_links(path)
    info = os.lstat(path)
    if not stat.S_ISREG(info.st_mode) or not 0 <= info.st_size <= maximum:
        raise ValueError("Feed file type/size is invalid")
    with path.open("rb") as stream:
        opened = os.fstat(stream.fileno())
        if (opened.st_dev, opened.st_ino) != (info.st_dev, info.st_ino):
            raise ValueError("Feed file changed during open")
        no_links(path)
        data = stream.read(maximum + 1)
    if len(data) != info.st_size:
        raise ValueError("Feed file changed during read")
    return data


def file_state(info):
    return (info.st_dev, info.st_ino, info.st_mode, info.st_size, info.st_mtime_ns, info.st_ctime_ns)


class Payload:
    """One owned handle, retained from complete SHA verification through sending."""
    def __init__(self, stream, size, sha256, path=None, info=None, path_info=None):
        self.stream, self.size, self.sha256 = stream, size, sha256
        self.path, self.info, self.path_info = path, info, path_info

    def check(self, path=True):
        if self.path is None:
            return
        if file_state(os.fstat(self.stream.fileno())) != file_state(self.info):
            raise ValueError("Signed payload changed on its open handle")
        if path:
            no_links(self.path)
            if file_state(os.lstat(self.path)) != file_state(self.path_info):
                raise ValueError("Signed payload path changed")

    def send(self, output, start, count):
        self.check()
        self.stream.seek(start)
        while count:
            block = self.stream.read(min(CHUNK_SIZE, count))
            if not block:
                raise ValueError("Signed payload was truncated during send")
            self.check(path=False)
            output.write(block)
            count -= len(block)
        self.check()


def unique_object(pairs):
    result = {}
    for key, value in pairs:
        if key in result:
            raise ValueError("Duplicate signed JSON field")
        result[key] = value
    return result


def decode_json(data):
    return json.loads(data.decode("utf-8-sig"), object_pairs_hook=unique_object)


def relative_parts(value):
    if not isinstance(value, str) or not value or len(value) > 4096:
        raise ValueError("Invalid feed path")
    parts = value.split("/")
    for part in parts:
        if not SEGMENT.fullmatch(part) or part in (".", "..") or part.endswith(".") or DEVICE.match(part):
            raise ValueError("Invalid feed segment")
    return parts


def child(root, relative):
    path = no_links(root.joinpath(*relative_parts(relative)))
    if not path.is_relative_to(root):
        raise ValueError("Feed path escaped its owner")
    return path


class Store:
    def __init__(self, current, archives, trust):
        # One most-recent root per Store: never retain an unbounded archive cache.
        self._index_cache = None
        self.current = no_links(current)
        self.archives = no_links(archives)
        if not self.current.is_dir() or not self.archives.is_dir():
            raise ValueError("Explicit current/archive roots must exist")
        key = decode_json(read_bytes(trust, 8192))
        modulus = base64.b64decode(key["modulus"], validate=True)
        exponent = base64.b64decode(key["exponent"], validate=True)
        self.n = int.from_bytes(modulus, "big")
        self.e = int.from_bytes(exponent, "big")
        self.key_size = (self.n.bit_length() + 7) // 8
        if not 2048 <= self.n.bit_length() <= 8192 or self.n % 2 != 1 or not 3 <= self.e <= 0xffffffff or self.e % 2 != 1:
            raise ValueError("Invalid pinned RSA public key")
        self.index(self.current)  # Fail startup for an incomplete/unsigned current root.

    def verify(self, data, signature):
        if len(signature) != self.key_size or int.from_bytes(signature, "big") >= self.n:
            raise ValueError("Invalid release signature")
        digest = DIGEST_INFO + hashlib.sha256(data).digest()
        padding = self.key_size - len(digest) - 3
        if padding < 8:
            raise ValueError("Invalid PKCS1 signature padding")
        expected = b"\0\1" + b"\xff" * padding + b"\0" + digest
        actual = pow(int.from_bytes(signature, "big"), self.e, self.n).to_bytes(self.key_size, "big")
        if not hmac.compare_digest(actual, expected):
            raise ValueError("Release signature differs from pinned key")

    def index(self, root):
        root = no_links(root)
        root_info = os.lstat(root)
        if not stat.S_ISDIR(root_info.st_mode):
            raise ValueError("Release root is not an ordinary directory")
        identity = (root, root_info.st_dev, root_info.st_ino)
        data = read_bytes(child(root, "manifest.json"), MAX_MANIFEST)
        signature = read_bytes(child(root, "manifest.sig"), self.key_size)
        # Read actual bytes and verify RSA on every request, including cache hits.
        self.verify(data, signature)
        current_root = os.lstat(no_links(root))
        if (current_root.st_dev, current_root.st_ino) != identity[1:]:
            raise ValueError("Release root changed during verification")
        cached = self._index_cache
        if cached is not None and cached[:3] == (identity, data, signature):
            return cached[3]
        manifest = decode_json(data)
        if type(manifest.get("version")) is not int or not 1 <= manifest["version"] <= 9223372036854775807 or type(manifest.get("protocolVersion")) is not int or manifest["protocolVersion"] != 1 or manifest.get("schemaVersion") != 3:
            raise ValueError("Unexpected signed manifest contract")
        rows = manifest.get("files")
        if not isinstance(rows, list) or not 1 <= len(rows) <= 4096:
            raise ValueError("Invalid signed file inventory")
        entries = {}
        folded = set()
        for row in rows:
            name = row.get("path")
            parts = relative_parts(name)
            if name != "ReplayIdentity.json" and not (len(parts) == 3 and parts[0] == "yooasset" and parts[1] in ("Foundation", "ReplayArchive")):
                raise ValueError("Unexpected signed payload namespace")
            if name.casefold() in folded or type(row.get("size")) is not int or not 1 <= row["size"] <= MAX_PAYLOAD or not re.fullmatch(r"[a-f0-9]{64}", row.get("sha256", "")):
                raise ValueError("Invalid or ambiguous signed payload")
            folded.add(name.casefold())
            target = child(root, name)
            info = os.lstat(target)
            if not stat.S_ISREG(info.st_mode) or info.st_size != row["size"]:
                raise ValueError("Signed release is incomplete")
            entries[name] = MappingProxyType(dict(row))
        current_root = os.lstat(no_links(root))
        if (current_root.st_dev, current_root.st_ino) != identity[1:]:
            raise ValueError("Release root changed during preflight")
        # Complete-tree existence checks belong to first selection or changed
        # signed bytes/root. Every requested payload still validates its own
        # ancestry, open identity and complete SHA in open_payload, on every read.
        manifest["files"] = tuple(entries.values())
        result = data, signature, MappingProxyType(manifest), MappingProxyType(entries)
        self._index_cache = identity, data, signature, result
        return result

    @staticmethod
    @contextmanager
    def open_payload(root, name, entry):
        path = child(root, name)
        info = os.lstat(path)
        if not stat.S_ISREG(info.st_mode) or info.st_size != entry["size"] or not 1 <= info.st_size <= MAX_PAYLOAD:
            raise ValueError("Signed payload size/type changed")
        with path.open("rb") as stream:
            opened = os.fstat(stream.fileno())
            # Windows Python can expose creation time via lstat.st_ctime but
            # change time via fstat.st_ctime. Compare each clock to its own
            # baseline; identity/type/size/mtime must agree across both APIs.
            if file_state(opened)[:-1] != file_state(info)[:-1]:
                raise ValueError("Signed payload changed during open")
            payload = Payload(stream, entry["size"], entry["sha256"], path, opened, info)
            payload.check()  # Includes identity and ancestor checks after open.
            digest = hashlib.sha256()
            remaining = payload.size
            while remaining:
                block = stream.read(min(CHUNK_SIZE, remaining))
                if not block:
                    raise ValueError("Signed payload changed during verification")
                digest.update(block)
                remaining -= len(block)
            if stream.read(1) or not hmac.compare_digest(digest.hexdigest(), entry["sha256"]):
                raise ValueError("Signed payload bytes changed")
            payload.check()
            stream.seek(0)
            yield payload

    @staticmethod
    def payload(root, name, entry):
        # Only small signed metadata may be materialized. HTTP always uses open().
        if entry["size"] > MAX_MANIFEST:
            raise ValueError("Use streamed access for signed payloads")
        data = read_bytes(child(root, name), min(MAX_MANIFEST, entry["size"]))
        if len(data) != entry["size"] or not hmac.compare_digest(hashlib.sha256(data).hexdigest(), entry["sha256"]):
            raise ValueError("Signed metadata bytes changed")
        return data

    def archive(self, identity):
        if not IDENTITY.fullmatch(identity):
            raise ValueError("Invalid archive identity")
        direct = self.archives / identity
        candidates = [direct] if os.path.lexists(direct) else []
        pattern = re.compile(r"(?:player|hot)-v[1-9][0-9]{0,18}-" + identity + r"\Z")
        for count, item in enumerate(self.archives.iterdir()):
            if count >= 4096:
                raise ValueError("Archive directory bound exceeded")
            if pattern.fullmatch(item.name):
                candidates.append(item)
        if len(candidates) != 1:
            raise FileNotFoundError("Missing or ambiguous completed archive")
        root = no_links(candidates[0])
        if not root.is_dir():
            raise ValueError("Archive is not an ordinary directory")
        data, signature, manifest, entries = self.index(root)
        if "ReplayIdentity.json" not in entries or entries["ReplayIdentity.json"]["size"] > 4096:
            raise ValueError("Archive lacks signed replay identity")
        source = decode_json(self.payload(root, "ReplayIdentity.json", entries["ReplayIdentity.json"]))
        if source.get("archiveId") != identity or source.get("presentationPackage") != "ReplayArchive" or type(source.get("presentationContract")) is not int or source["presentationContract"] != 1 or source.get("packageVersion") != "foundation-" + str(manifest["version"]):
            raise ValueError("Signed replay identity differs from archive URI")
        return root, (data, signature, manifest, entries)

    @contextmanager
    def open(self, raw_target):
        # Reject encoded forms instead of repeatedly URL-decoding aliases. Real
        # signed metadata/bundle names are ASCII and never require percent escapes.
        if not isinstance(raw_target, str) or not raw_target.startswith("/") or raw_target.startswith("//"):
            raise ValueError("Only canonical origin-form feed paths are allowed")
        parts = relative_parts(raw_target[1:])
        if parts[0] == "archives":
            if len(parts) < 3:
                raise ValueError("Incomplete archive URI")
            root, index = self.archive(parts[1])
            name = "/".join(parts[2:])
        else:
            root = self.current
            index = self.index(root)
            name = "/".join(parts)
        data, signature, manifest, entries = index
        if name == "manifest.json":
            content = data
        elif name == "manifest.sig":
            content = signature
        elif name not in entries:
            raise FileNotFoundError("Only signed payloads can be served")
        else:
            with self.open_payload(root, name, entries[name]) as payload:
                yield payload
            return
        with io.BytesIO(content) as stream:
            yield Payload(stream, len(content), hashlib.sha256(content).hexdigest())

    def read(self, raw_target):
        """Bounded convenience for metadata callers; bundles use open()."""
        with self.open(raw_target) as payload:
            if payload.size > MAX_MANIFEST:
                raise ValueError("Use streamed access for signed payloads")
            data = payload.stream.read(MAX_MANIFEST + 1)
            payload.check()
            if len(data) != payload.size or not hmac.compare_digest(hashlib.sha256(data).hexdigest(), payload.sha256):
                raise ValueError("Signed metadata bytes changed")
            return data


def make_server(current, archives, trust, address):
    if address[0] != "127.0.0.1":
        raise ValueError("Local archive feed must bind only127.0.0.1")
    store = Store(current, archives, trust)

    class Handler(BaseHTTPRequestHandler):
        server_version = "AstralArchive/1"
        sys_version = ""

        def log_message(self, fmt, *args):
            # Do not record attacker-controlled URL/query/header/body values.
            pass

        def serve(self, head=False):
            try:
                target = self.requestline.split(" ")[1]  # Preserve raw // before BaseHTTPRequestHandler normalizes it.
                # ExitStack is unnecessary: the same context owns validation,
                # headers, transfer and handle cleanup on every early return.
                with store.open(target) as payload:
                    self.respond(target, payload, head)
            except (OSError, ValueError, KeyError, TypeError, UnicodeError):
                if getattr(self, "response_started", False):
                    # Headers cannot be retracted. A truncated response fails the
                    # declared length/client SHA check; never send a second status.
                    self.close_connection = True
                else:
                    self.send_error(404, "Signed content unavailable")

        def respond(self, target, payload, head):
            start, end, status = 0, payload.size - 1, 200
            requested = self.headers.get("Range")
            if requested:
                match = re.fullmatch(r"bytes=([0-9]+)-([0-9]*)", requested)
                if not match:
                    self.send_error(416, "Unsupported range")
                    return
                start = int(match[1])
                end = min(end, int(match[2])) if match[2] else end
                if start > end or start >= payload.size:
                    self.send_error(416, "Range outside signed file")
                    return
                status = 206
            payload.check()
            self.response_started = True
            self.send_response(status)
            self.send_header("Content-Type", mimetypes.guess_type(target)[0] or "application/octet-stream")
            self.send_header("Content-Length", str(end - start + 1))
            self.send_header("Accept-Ranges", "bytes")
            self.send_header("ETag", '"' + payload.sha256 + '"')
            self.send_header("Cache-Control", "no-store")
            self.send_header("Connection", "close")
            if status == 206:
                self.send_header("Content-Range", f"bytes {start}-{end}/{payload.size}")
            self.end_headers()
            if not head:
                try:
                    payload.send(self.wfile, start, end - start + 1)
                except (BrokenPipeError, ConnectionResetError):
                    # A cancelled download owns no persistent server-side state.
                    return

        def do_GET(self):
            self.serve()

        def do_HEAD(self):
            self.serve(head=True)

        def do_POST(self):
            self.send_error(405, "Read only")

        do_PUT = do_POST
        do_DELETE = do_POST
        do_PATCH = do_POST
        do_OPTIONS = do_POST
        do_TRACE = do_POST
        do_CONNECT = do_POST

    server = ThreadingHTTPServer(address, Handler)
    server.daemon_threads = True
    return server


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--bind", choices=["127.0.0.1"], default="127.0.0.1")
    parser.add_argument("--port", type=int, default=5392)
    parser.add_argument("--current-root", required=True)
    parser.add_argument("--archive-root", required=True)
    parser.add_argument("--trust", required=True)
    args = parser.parse_args()
    if not 1 <= args.port <= 65535:
        parser.error("Port must be1..65535")
    with make_server(args.current_root, args.archive_root, args.trust, (args.bind, args.port)) as server:
        print("ArchiveFeed ready: read-only signed current/history routes", flush=True)
        try:
            server.serve_forever()
        except KeyboardInterrupt:
            return


if __name__ == "__main__":
    main()
