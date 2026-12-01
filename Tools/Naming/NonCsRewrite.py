"""Read-only Python AST boundary patch planner. It never executes importers."""
import argparse
import ast
import hashlib
import json
import os
from pathlib import Path

MARKER = "# AstralOath naming I/O boundary"
ALIAS = "__name_paths"


def plan(file, root, data):
    raw = Path(file).read_bytes()
    source = raw.decode("utf-8-sig")
    tree = ast.parse(source, filename=str(file))
    relative = Path(file).relative_to(root).as_posix()
    if MARKER in source:
        return {"Path": relative, "Hash": hashlib.sha256(raw).hexdigest(), "Rewritten": source, "Edits": [], "Review": [{"Reason": "AlreadyInstrumentedReviewOnly"}]}
    lines = source.splitlines(keepends=True)
    starts = [0]
    for line in lines:
        starts.append(starts[-1] + len(line))

    def offsets(node):
        start = starts[node.lineno - 1] + len(lines[node.lineno - 1].encode("utf-8")[:node.col_offset].decode("utf-8"))
        end = starts[node.end_lineno - 1] + len(lines[node.end_lineno - 1].encode("utf-8")[:node.end_col_offset].decode("utf-8"))
        return start, end

    def text(node):
        start, end = offsets(node)
        return source[start:end]

    edits, review = [], []

    def replace(node, replacement, reason):
        start, end = offsets(node)
        edits.append({"Start": start, "End": end, "Before": source[start:end], "After": replacement, "Reason": reason, "Line": node.lineno})

    def wrap(node, write=False):
        replace(node, f"{ALIAS}.{'write_path' if write else 'read_path'}({text(node)})", "ProjectIOBoundary")

    modules = {}
    for node in ast.walk(tree):
        if isinstance(node, ast.Import):
            for item in node.names:
                modules[item.asname or item.name] = item.name
        elif isinstance(node, ast.ImportFrom) and node.module:
            for item in node.names:
                modules[item.asname or item.name] = node.module + "." + item.name

    def qualified(node):
        if isinstance(node, ast.Name):
            return modules.get(node.id, node.id)
        if isinstance(node, ast.Attribute):
            return qualified(node.value) + "." + node.attr
        return ""

    for node in ast.walk(tree):
        if not isinstance(node, ast.Call):
            continue
        func = qualified(node.func)
        if func == "wave.open" and node.args:
            mode = node.args[1] if len(node.args) > 1 else next((item.value for item in node.keywords if item.arg == "mode"), ast.Constant("rb"))
            if isinstance(mode, ast.Constant) and isinstance(mode.value, str):
                wrap(node.args[0], any(flag in mode.value for flag in "wax+"))
            else:
                review.append({"Line": node.lineno, "Reason": "DynamicWaveOpenMode", "Expression": text(node)})
            continue
        if func in {"sys.path.insert", "sys.path.append"} and node.args:
            argument = node.args[1] if func.endswith("insert") and len(node.args) > 1 else node.args[0]
            replace(argument, f"str({ALIAS}.read_path({text(argument)}))", "NativePythonModuleSearchRoot")
            continue
        if func in {"os.stat", "os.listdir", "os.scandir", "PIL.Image.open", "numpy.load"} and node.args:
            wrap(node.args[0])
            continue
        if func in {"os.makedirs", "os.mkdir", "os.remove", "os.unlink"} and node.args:
            wrap(node.args[0], True)
            continue
        if func.startswith("os.path.") and func.rsplit(".", 1)[-1] in {"exists", "isfile", "isdir", "getsize"} and node.args:
            wrap(node.args[0])
            continue
        if isinstance(node.func, ast.Attribute):
            method, receiver = node.func.attr, node.func.value
            if method in {"glob", "rglob", "iterdir"}:
                pattern = text(node.args[0]) if node.args else '"*"'
                replace(node, f"{ALIAS}.logical_glob({text(receiver)}, {pattern}, {method == 'rglob'})", "LogicalSourceGlob")
                continue
            if method in {"write_bytes", "write_text", "mkdir", "unlink", "rmdir", "touch", "rename", "replace"}:
                # str.replace and dataclass.replace are not filesystem operations.
                if method in {"replace", "rename"}:
                    review.append({"Line": node.lineno, "Reason": "AmbiguousRenameOrReplaceReceiver", "Expression": text(node)})
                    continue
                wrap(receiver, True)
            elif method in {"read_bytes", "read_text", "exists", "is_file", "is_dir", "stat"}:
                wrap(receiver)
            elif method == "open" and not func.startswith(("io.", "gzip.", "bz2.", "lzma.")):
                mode = node.args[0] if node.args else next((item.value for item in node.keywords if item.arg == "mode"), ast.Constant("r"))
                if isinstance(mode, ast.Constant) and isinstance(mode.value, str):
                    wrap(receiver, any(flag in mode.value for flag in "wax+"))
                else:
                    review.append({"Line": node.lineno, "Reason": "DynamicOpenMode", "Expression": text(node)})
            elif method == "save" and node.args:
                wrap(node.args[0], True)  # BytesIO/file objects pass through without path mutation.
        if func == "open" and node.args:
            mode = node.args[1] if len(node.args) > 1 else next((item.value for item in node.keywords if item.arg == "mode"), ast.Constant("r"))
            if isinstance(mode, ast.Constant) and isinstance(mode.value, str):
                wrap(node.args[0], any(flag in mode.value for flag in "wax+"))
            else:
                review.append({"Line": node.lineno, "Reason": "DynamicOpenMode", "Expression": text(node)})
        if func in {"shutil.copy", "shutil.copy2", "shutil.copyfile", "shutil.copytree", "shutil.move"} and len(node.args) >= 2:
            wrap(node.args[0], func == "shutil.move")
            wrap(node.args[1], True)
    # A narrow import module rewrite: from X import f leaves imported symbols/IDs
    # unchanged; imports whose search root is not unique remain explicit review.
    moves = {row["From"]: row["To"] for row in data.get("PathMoves", [])}
    module_moves = {}
    for before, after in moves.items():
        if before.startswith("Tools/") and before.endswith(".py"):
            module_moves.setdefault(Path(before).stem, []).append(Path(after).stem)
    for node in tree.body:
        if isinstance(node, ast.ImportFrom) and node.module and node.module != "__future__":
            candidate = str(Path(relative).parent / (node.module.replace(".", "/") + ".py")).replace("\\", "/")
            if candidate in moves:
                target = Path(moves[candidate])
                old = text(node)
                # Local module imports have a unique sibling; package search paths
                # and dynamic sys.path changes are not guessed here.
                if target.parent == Path(moves.get(relative, relative)).parent and "." not in node.module:
                    replace(node, old.replace("from " + node.module + " import", "from " + target.stem + " import", 1), "LocalPythonModuleSpecifier")
                else:
                    review.append({"Line": node.lineno, "Reason": "PackageModuleSearchNeedsReview", "Expression": old})
            elif "." not in node.module and node.module in module_moves:
                candidates = set(module_moves[node.module])
                if len(candidates) == 1:
                    replace(node, text(node).replace("from " + node.module + " import", "from " + next(iter(candidates)) + " import", 1), "UniqueProjectPythonModule")
                else:
                    review.append({"Line": node.lineno, "Reason": "AmbiguousProjectModuleName", "Expression": text(node)})
        elif isinstance(node, ast.Import):
            for item in node.names:
                if "." not in item.name and item.name in module_moves:
                    candidates = set(module_moves[item.name])
                    if len(candidates) == 1:
                        target = next(iter(candidates))
                        replace(item, target + " as " + (item.asname or item.name), "UniqueProjectPythonModule")
                    else:
                        review.append({"Line": node.lineno, "Reason": "AmbiguousProjectModuleName", "Expression": text(node)})
    # These expressions are intentionally retained. They may name external game
    # IDs, manifest fields, or generated filenames; the consumer must be reviewed.
    for node in ast.walk(tree):
        if isinstance(node, ast.Dict):
            for key, value in zip(node.keys, node.values):
                if isinstance(key, ast.Constant) and key.value == "asset":
                    base = value
                    if isinstance(value, ast.Call) and isinstance(value.func, ast.Attribute) and value.func.attr == "as_posix":
                        base = value.func.value
                    if isinstance(base, ast.Call) and isinstance(base.func, ast.Attribute) and base.func.attr == "relative_to":
                        wrap(base.func.value)
                    elif isinstance(value, ast.Attribute) and value.attr == "name":
                        wrap(value.value)
                    else:
                        review.append({"Line": value.lineno, "Reason": "ManifestAssetPathNeedsReview", "Expression": text(value)})
        if isinstance(node, ast.Attribute) and node.attr in {"name", "stem"}:
            review.append({"Line": node.lineno, "Reason": "LogicalIdentityRetained", "Expression": text(node)})
        elif isinstance(node, ast.Call) and qualified(node.func) in {"subprocess.run", "subprocess.Popen", "os.system", "importlib.import_module"}:
            review.append({"Line": node.lineno, "Reason": "ProcessArgumentsOrDynamicModuleNeedsReview", "Expression": text(node)})
    # Reject overlapping replacements instead of silently dropping inner I/O.
    ordered = sorted(edits, key=lambda row: (row["Start"], row["End"]))
    rejected = set()
    for first, second in zip(ordered, ordered[1:]):
        if first["End"] > second["Start"]:
            rejected.add(id(first)); rejected.add(id(second))
            review.append({"Line": second["Line"], "Reason": "OverlappingBoundaryEdits", "Expression": second["Before"]})
    edits = [row for row in edits if id(row) not in rejected]
    if edits:
        current_target = Path(moves.get(relative, relative))
        helper = Path("Tools/CharacterAssets/NamePaths.py")
        helper_relative = os.path.relpath(helper, current_target.parent).replace("\\", "/")
        insertion = 0
        for index, node in enumerate(tree.body):
            if index == 0 and isinstance(node, ast.Expr) and isinstance(node.value, ast.Constant) and isinstance(node.value.value, str):
                insertion = starts[node.end_lineno]
            elif isinstance(node, ast.ImportFrom) and node.module == "__future__":
                insertion = starts[node.end_lineno]
            else:
                break
        newline = "\r\n" if "\r\n" in source else "\n"
        bootstrap = (f"{MARKER}\nimport importlib.util as __names_import\nimport pathlib as __names_pathlib\nimport sys as __names_sys\n"
                     f"__names_file = (__names_pathlib.Path(__file__).resolve().parent / {helper_relative!r}).resolve()\n"
                     f"{ALIAS} = __names_sys.modules.get('astraloath_name_paths')\n"
                     f"if {ALIAS} is None or __names_pathlib.Path({ALIAS}.__file__).resolve() != __names_file:\n"
                     f"    __names_spec = __names_import.spec_from_file_location('astraloath_name_paths', __names_file)\n"
                     f"    {ALIAS} = __names_import.module_from_spec(__names_spec)\n"
                     f"    __names_sys.modules['astraloath_name_paths'] = {ALIAS}\n"
                     f"    __names_spec.loader.exec_module({ALIAS})\n"
                     f"{ALIAS}.install_modules()\n").replace("\n", newline)
        edits.append({"Start": insertion, "End": insertion, "Before": "", "After": bootstrap, "Reason": "ExplicitHelperBootstrap", "Line": 1})
    rewritten = source
    for edit in sorted(edits, key=lambda row: row["Start"], reverse=True):
        rewritten = rewritten[:edit["Start"]] + edit["After"] + rewritten[edit["End"]:]
    ast.parse(rewritten, filename=str(file))
    if raw.startswith(b"\xef\xbb\xbf"):
        rewritten = "\ufeff" + rewritten
    return {"Path": relative, "Hash": hashlib.sha256(raw).hexdigest(), "Rewritten": rewritten, "Edits": edits, "Review": review}


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("--file", required=True)
    parser.add_argument("--root", required=True)
    parser.add_argument("--map", required=True)
    args = parser.parse_args()
    print(json.dumps(plan(args.file, Path(args.root), json.loads(Path(args.map).read_text(encoding="utf-8-sig"))), ensure_ascii=False))
