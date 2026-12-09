"""Portable provenance IDs. Physical source locations are explicit configuration."""
from pathlib import Path
import json
import os
import re
import stat
from urllib.parse import quote, unquote_to_bytes


class SourceOrigins:
    def __init__(self, project=None, manifest=None):
        project = Path(project) if project is not None else Path(__file__).resolve().parents[1]
        path = Path(manifest) if manifest is not None else project / "Config/SourceOrigins.json"
        data = json.loads(path.read_text(encoding="utf-8-sig"))
        if data.get("schemaVersion") != 1 or not isinstance(data.get("origins"), list):
            raise ValueError("Unsupported source-origin manifest.")
        self.environment = data.get("environment", "")
        if not re.fullmatch(r"[A-Z][A-Z0-9_]*", self.environment):
            raise ValueError("Invalid source-root environment name.")
        self.origins = {}
        physical = set()
        folded_ids = set()
        for row in data["origins"]:
            origin, encoded = row.get("id"), row.get("relativeDirectory")
            if not isinstance(origin, str) or not re.fullmatch(r"[A-Za-z][A-Za-z0-9]*(?:/[A-Za-z][A-Za-z0-9]*)*", origin):
                raise ValueError("Invalid logical source origin.")
            decoded = self._decode(encoded, empty=True)
            if origin.casefold() in folded_ids or decoded.casefold() in physical:
                raise ValueError("Duplicate or ambiguous source origin.")
            folded_ids.add(origin.casefold())
            physical.add(decoded.casefold())
            self.origins[origin] = decoded
        if not self.origins:
            raise ValueError("No source origins were configured.")

    @staticmethod
    def _safe_segment(value):
        if (not value or value in (".", "..") or value.endswith((".", " ")) or
                any(ord(char) < 32 or char in "/\\:" for char in value) or
                re.fullmatch(r"(?:CON|PRN|AUX|NUL|COM[0-9]|LPT[0-9])(?:\..*)?", value, re.IGNORECASE)):
            raise ValueError("Unsafe source path segment.")

    @classmethod
    def _decode(cls, encoded, *, empty=False):
        if not isinstance(encoded, str) or not encoded.isascii():
            raise ValueError("Source identities require ASCII UTF-8 percent encoding.")
        if encoded == "" and empty:
            return ""
        result = []
        for segment in encoded.split("/"):
            try:
                decoded = unquote_to_bytes(segment).decode("utf-8", errors="strict")
            except UnicodeError as error:
                raise ValueError("Invalid source-path UTF-8.") from error
            cls._safe_segment(decoded)
            if quote(decoded, safe="-._~", encoding="utf-8", errors="strict") != segment:
                raise ValueError("Noncanonical source-path percent encoding.")
            result.append(decoded)
        return "/".join(result)

    @classmethod
    def _encode(cls, relative):
        if relative == "":
            return ""
        for segment in relative.split("/"):
            cls._safe_segment(segment)
        return "/".join(quote(segment, safe="-._~", encoding="utf-8", errors="strict") for segment in relative.split("/"))

    def _parse(self, logical):
        if not isinstance(logical, str) or not logical.isascii():
            raise ValueError("Expected an ASCII logical source identity.")
        for origin in sorted(self.origins, key=len, reverse=True):
            if logical == origin:
                return origin, ""
            if logical.startswith(origin + "/"):
                return origin, self._decode(logical[len(origin) + 1:])
        raise ValueError("Unknown source origin.")

    @staticmethod
    def _no_reparse(path):
        current = Path(path)
        while True:
            try:
                attributes = current.lstat()
            except FileNotFoundError:
                pass
            else:
                if (stat.S_ISLNK(attributes.st_mode) or
                        getattr(attributes, "st_file_attributes", 0) & getattr(stat, "FILE_ATTRIBUTE_REPARSE_POINT", 1024)):
                    raise ValueError("Source roots and paths must not traverse reparse points.")
            if current.parent == current:
                return
            current = current.parent

    def _base(self, root):
        configured = os.environ.get(self.environment) if root is None else os.fspath(root)
        if not isinstance(configured, str) or not configured.strip():
            raise ValueError("An explicit source root or its configured environment value is required.")
        path = Path(configured)
        if not path.is_absolute() or any(part in (".", "..") for part in configured.replace("\\", "/").split("/")):
            raise ValueError("The source root must be an absolute path without traversal.")
        self._no_reparse(path)
        return path.resolve()

    def resolve(self, logical, root=None):
        origin, suffix = self._parse(logical)
        base = self._base(root)
        components = [part for part in (self.origins[origin], suffix) if part]
        path = base.joinpath(*"/".join(components).split("/")) if components else base
        self._no_reparse(path)
        resolved = path.resolve()
        try:
            resolved.relative_to(base)
        except ValueError as error:
            raise ValueError("Source path escaped its configured root.") from error
        return resolved

    def relative(self, logical, origin):
        actual, suffix = self._parse(logical)
        if origin not in self.origins or actual != origin:
            raise ValueError("Source identity belongs to a different origin.")
        return suffix

    def logical(self, value, root=None):
        value = os.fspath(value)
        if not isinstance(value, str) or not value:
            raise ValueError("Expected a source path or logical identity.")
        if any(value == origin or value.startswith(origin + "/") for origin in self.origins):
            self._parse(value)
            return value
        normalized = value.replace("\\", "/")
        parts = normalized.split("/")
        if any(part in (".", "..") for part in parts):
            raise ValueError("Legacy source paths must not contain traversal.")
        path = Path(value)
        absolute = path.is_absolute()
        if absolute:
            base = self._base(root)
            self._no_reparse(path)
            try:
                normalized = path.resolve().relative_to(base).as_posix()
            except ValueError as error:
                raise ValueError("Legacy source path escaped its configured root.") from error
        elif normalized.startswith("/") or re.match(r"[A-Za-z]:", normalized):
            raise ValueError("Invalid absolute legacy source path.")
        for origin, directory in sorted(self.origins.items(), key=lambda item: len(item[1]), reverse=True):
            if directory and (normalized == directory or normalized.startswith(directory + "/")):
                suffix = normalized[len(directory):].lstrip("/")
                return origin + ("/" + self._encode(suffix) if suffix else "")
            if not directory and absolute:
                if normalized == ".":
                    return origin
                return origin + "/" + self._encode(normalized)
        raise ValueError("Legacy path has no registered source origin.")
