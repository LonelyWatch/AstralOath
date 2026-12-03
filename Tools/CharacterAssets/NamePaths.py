"""Map project I/O at its boundary; logical paths and retail source IDs stay intact.

Config/NameMap.json is a persistent origin registry, not a disposable current diff.
External input paths are returned unchanged. Every write into D:/sevenepic is refused.
"""
import fnmatch
import importlib.abc
import importlib.util
import json
import os
from pathlib import Path
import re
import sys

_FIXED = {"AGENTS.md", "README.md", "LICENSE", "Dockerfile", "NuGet.config", "__init__.py",
          "global.json", "launchSettings.json", "manifest.json", "package.json", "package-lock.json",
          "packages-lock.json", "packages.lock.json", "link.xml", "csc.rsp", "mcs.rsp", "boot.config",
          "Directory.Build.props", "Directory.Build.targets", "Directory.Packages.props"}
_SPECIAL = {"Assets", "Editor", "Resources", "StreamingAssets", "Gizmos", "Plugins", "Editor Default Resources",
            "EditorDefaultResources", "Android", "iOS", "WSA", "WebGLTemplates", ".github", "workflows"}
_CACHE = {".artifacts", ".tools", "Library", "Temp", "Logs", "obj", "bin", "__pycache__"}


def _relative(value):
    if not isinstance(value, str) or not value or value.startswith(("/", "\\")):
        raise ValueError("NameMap requires a project-relative path")
    value = value.replace("\\", "/").rstrip("/")
    if ":" in value or any(part in ("", ".", "..") for part in value.split("/")):
        raise ValueError("NameMap path cannot escape the project")
    return value


def _lookup(mapping, value):
    if value in mapping:
        return mapping[value]
    parts = value.split("/")
    for length in range(len(parts) - 1, 0, -1):
        prefix = "/".join(parts[:length])
        if prefix in mapping:
            return mapping[prefix] + "/" + "/".join(parts[length:])
    return value


def _retail(value):
    text = str(value).replace("\\", "/").rstrip("/").casefold()
    return text == "d:/sevenepic" or text.startswith("d:/sevenepic/")


class NamePaths:
    def __init__(self, root, mapping=None):
        self.root = Path(root).resolve()
        self.config = self.root / "Config/NameMap.json"
        self.fixed = mapping is not None
        self.stamp = None
        self.active = False
        self.forward, self.reverse, self.names = {}, {}, {}
        self.preserved = set()
        self.node_preserved = set()
        self.data = None
        self.output = None
        if self.fixed:
            self._install(mapping)

    def _install(self, data):
        if not isinstance(data, dict) or not isinstance(data.get("PathMoves"), list):
            raise ValueError("NameMap must contain PathMoves array")
        forward, reverse, seen_from, seen_to = {}, {}, set(), set()
        for row in data["PathMoves"]:
            source, target = _relative(row.get("From")), _relative(row.get("To"))
            if source.casefold() in seen_from or target.casefold() in seen_to:
                raise ValueError("NameMap paths are ambiguous")
            seen_from.add(source.casefold())
            seen_to.add(target.casefold())
            forward[source], reverse[target] = target, source
        self.forward, self.reverse = forward, reverse
        names = {}
        for row in data.get("SourceNames", []):
            name, source = row.get("Name"), row.get("Source")
            if not isinstance(name, str) or not name or not isinstance(source, str) or not source or name in names:
                raise ValueError("NameMap source names are invalid or ambiguous")
            names[name] = source
        self.names = names
        self.preserved = set(data.get("PreservedPaths", []))
        self.node_preserved = set(data.get("NodePreserved", []))
        self.data = data
        self.active = True

    def _load(self):
        if self.fixed:
            return
        try:
            info = self.config.stat()
        except FileNotFoundError:
            self.forward, self.reverse, self.names = {}, {}, {}
            self.preserved, self.node_preserved, self.active, self.stamp = set(), set(), False, None
            return
        stamp = (info.st_mtime_ns, info.st_size)
        if stamp != self.stamp:
            self._install(json.loads(self.config.read_text(encoding="utf-8-sig")))
            self.stamp = stamp

    def _inside(self, value):
        if not isinstance(value, (str, bytes, os.PathLike)):
            return None
        if _retail(os.fsdecode(value)):
            return None
        native = Path(os.fsdecode(value)).absolute()
        try:
            return native.relative_to(self.root).as_posix()
        except ValueError:
            return None

    def _map(self, value, original=False):
        if self.output is not None and self.output._inside(value) is not None:
            return self.output._map(value, original)
        self._load()
        relative = self._inside(value)
        if relative is None or relative == ".":
            return value
        relative = _relative(relative)
        meta = relative.endswith(".meta")
        owner = relative[:-5] if meta else relative
        logical = _lookup(self.reverse, owner)
        mapped = logical if original else _lookup(self.forward, logical)
        return self.root / (mapped + (".meta" if meta else ""))

    def read(self, value):
        return self._map(value)

    def original(self, value):
        return self._map(value, original=True)

    def _contract(self, relative):
        owner = relative[:-5] if relative.endswith(".meta") else relative
        name = owner.rsplit("/", 1)[-1]
        if owner in self.preserved or name in _FIXED or re.search(r"\.(cs|csproj|sln|asmdef|asmref|dll|pdb)(\.bytes)?$", name, re.I):
            return True
        if "/Migrations/" in owner and owner.endswith(".sql"):
            return True
        if owner == "Config/luban.conf" or owner.startswith("Config/Schema/"):
            return True
        return owner.endswith(".prefab") and name[:-7] in self.node_preserved

    def write(self, value, entry_only=False):
        if self.output is not None and self.output._inside(value) is not None:
            return self.output.write(value, entry_only)
        if _retail(value) or (isinstance(value, (str, bytes, os.PathLike)) and _retail(Path(os.fsdecode(value)).resolve())):
            raise ValueError("D:/sevenepic is a read-only source")
        result = self._map(value)
        if isinstance(result, (str, bytes, os.PathLike)):
            native = Path(os.fsdecode(result)).absolute()
            current = Path(native.anchor)
            for segment in native.parts[1:]:
                current /= segment
                try:
                    info = current.lstat()
                except FileNotFoundError:
                    break
                if current.is_symlink() or getattr(info, "st_file_attributes", 0) & 0x400 or current == native and info.st_nlink > 1 and not entry_only:
                    raise ValueError("Write refuses a symlink, junction or hardlink: " + str(current))
            if _retail(native.resolve()):
                raise ValueError("D:/sevenepic is a read-only source")
        relative = self._inside(result)
        if relative and self.active and not any(part in _CACHE for part in relative.split("/")) and not self._contract(relative):
            owner = relative[:-5] if relative.endswith(".meta") else relative
            parts = owner.split("/")
            basename = Path(parts[-1]).stem
            if not re.fullmatch(r"[A-Z][A-Za-z0-9]{0,19}", basename) or any(not re.fullmatch(r"[A-Z][A-Za-z0-9]{0,19}", part) and part not in _SPECIAL and "/".join(parts[:index + 1]) not in self.preserved for index, part in enumerate(parts[:-1])):
                raise ValueError("Unmapped noncanonical project output; extend the persistent NameMap first: " + relative)
        return result

    def source_name(self, value):
        self._load()
        return self.names.get(value, value)

    def use_output_root(self, root):
        self._load()
        self.output = None if root is None or Path(root).resolve() == self.root else NamePaths(root, mapping=self.data or {"PathMoves": []})

    def process_args(self, values, reads=(), writes=()):
        result = list(values)
        for indices, action in ((reads, self.read), (writes, self.write)):
            for index in indices:
                original = result[index]
                mapped = action(original)
                result[index] = str(mapped) if isinstance(original, str) else mapped
        return result

    def project_path(self, value):
        """Physical project-relative provenance, separate from source IDs/addresses."""
        path = Path(value)
        if not path.is_absolute():
            path = self.root / path
        if self.output is not None and self.output._inside(path) is not None:
            return self.output.project_path(path)
        mapped = Path(self.read(path))
        try:
            return mapped.relative_to(self.root).as_posix()
        except ValueError:
            raise ValueError("Asset provenance must stay inside the project")

    def asset_path(self, directory, value):
        """Map a manifest member relative to its explicitly owned output folder."""
        base = Path(directory)
        if not base.is_absolute():
            base = self.root / base
        owner = Path(os.path.abspath(base / value))
        return Path(os.path.relpath(self.read(owner), self.read(base))).as_posix()

    def logical_asset_path(self, directory, value):
        base = Path(directory)
        if not base.is_absolute():
            base = self.root / base
        return Path(os.path.relpath(self.original(Path(os.path.abspath(base / value))), self.original(base))).as_posix()

    def glob(self, directory, pattern, recursive=False):
        native = self.read(directory)
        if not isinstance(native, Path):
            native = Path(native)
        if not native.exists():
            return
        # Match original path segments. fnmatch('*') alone would incorrectly
        # consume '/', while matching physical names would lose source IDs.
        patterns = pattern.replace("\\", "/").split("/")
        if recursive:
            patterns.insert(0, "**")

        def matches(parts, expressions):
            if not expressions:
                return not parts
            if expressions[0] == "**":
                return matches(parts, expressions[1:]) or bool(parts) and matches(parts[1:], expressions)
            return bool(parts) and fnmatch.fnmatchcase(parts[0], expressions[0]) and matches(parts[1:], expressions[1:])

        for candidate in native.rglob("*") if len(patterns) > 1 or "**" in pattern else native.iterdir():
            logical = self.original(candidate)
            base = self.original(native)
            relative = Path(logical).relative_to(Path(base)).as_posix()
            if matches(relative.split("/"), patterns):
                yield logical


_default = NamePaths(Path(__file__).resolve().parents[2])


def read_path(value):
    return _default.read(value)


def write_path(value):
    return _default.write(value)


def entry_path(value):
    """Rename/unlink a directory entry without writing shared hardlink bytes."""
    return _default.write(value, entry_only=True)


def original_path(value):
    return _default.original(value)


def source_name(value):
    return _default.source_name(value)


def project_path(value):
    return _default.project_path(value)


def asset_path(directory, value):
    return _default.asset_path(directory, value)


def logical_asset_path(directory, value):
    return _default.logical_asset_path(directory, value)


def configure_project(root):
    """One explicit secondary output scope for CLI --project, replaceable/resettable."""
    _default.use_output_root(root)


def process_args(values, reads=(), writes=()):
    return _default.process_args(values, reads, writes)


class _ToolModules(importlib.abc.MetaPathFinder):
    """Resolve renamed owned Python modules across the staged workspace move.

    The canonical module identity remains fixed; only its explicitly registered
    file is consulted. Third-party/package names and arbitrary source IDs never
    enter this finder. Once a physical move occurs the canonical file wins.
    """
    def find_spec(self, fullname, path=None, target=None):
        if "." in fullname:
            return None
        _default._load()
        candidates = [(old, new) for old, new in _default.forward.items()
                      if old.startswith("Tools/") and old.endswith(".py") and Path(new).stem == fullname]
        if len(candidates) != 1:
            return None
        old, new = candidates[0]
        actual = _default.root / new
        if not actual.is_file():
            actual = _default.root / old
        return importlib.util.spec_from_file_location(fullname, actual) if actual.is_file() else None


_tool_modules = _ToolModules()


def install_modules():
    if _tool_modules not in sys.meta_path:
        sys.meta_path.append(_tool_modules)


def reset_modules():
    if _tool_modules in sys.meta_path:
        sys.meta_path.remove(_tool_modules)


def logical_glob(directory, pattern, recursive=False):
    return _default.glob(directory, pattern, recursive)
