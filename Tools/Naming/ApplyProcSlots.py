"""Apply only independently reviewed Python subprocess argv indices."""
import ast
import hashlib
import json
from pathlib import Path
import re

ROOT = Path(__file__).resolve().parents[2]
review = json.loads((ROOT / ".artifacts/naming-audit/ProcessReview.json").read_text(encoding="utf-8"))
changes = []
for file in sorted({row["sourcePath"] for row in review["records"] if row["commandKind"] == "PythonSubprocess" and row["map"]}):
    path = ROOT / file
    raw = path.read_bytes()
    source = raw.decode("utf-8-sig")
    tree = ast.parse(source)
    lines = source.splitlines(keepends=True)
    starts = [0]
    for line in lines:
        starts.append(starts[-1] + len(line))
    edits = []
    for row in (row for row in review["records"] if row["sourcePath"] == file and row["commandKind"] == "PythonSubprocess" and row["map"]):
        expected = ast.dump(ast.parse(row["expression"]).body[0].value, include_attributes=False)
        matches = [node for node in ast.walk(tree) if isinstance(node, ast.Call) and ast.dump(node, include_attributes=False) == expected]
        if len(matches) != 1:
            raise ValueError(f"Reviewed process expression is missing/ambiguous: {file}#{row['reviewIndex']}")
        arg = matches[0].args[0]
        begin = starts[arg.lineno - 1] + len(lines[arg.lineno - 1].encode("utf-8")[:arg.col_offset].decode("utf-8"))
        end = starts[arg.end_lineno - 1] + len(lines[arg.end_lineno - 1].encode("utf-8")[:arg.end_col_offset].decode("utf-8"))
        reads, writes = [], []
        for slot in row["map"]:
            found = re.search(r"\[(\d+)\]", slot["slot"])
            if not found:
                raise ValueError("No exact reviewed argv index: " + slot["slot"])
            (writes if slot["mode"].startswith("Write") else reads).append(int(found[1]))
        after = f"__name_paths.process_args({source[begin:end]}, reads={tuple(reads)!r}, writes={tuple(writes)!r})"
        edits.append((begin, end, after))
        changes.append({"Path": file, "ReviewIndex": row["reviewIndex"], "Reads": reads, "Writes": writes, "BeforeSha256": hashlib.sha256(raw).hexdigest()})
    for begin, end, text in sorted(edits, reverse=True):
        source = source[:begin] + text + source[end:]
    ast.parse(source)
    path.write_bytes(("\ufeff" if raw.startswith(b"\xef\xbb\xbf") else "").encode("utf-8") + source.encode("utf-8"))
(ROOT / ".artifacts/naming-audit/ProcessAppliedPy.json").write_text(json.dumps(changes, ensure_ascii=False, indent=2), encoding="utf-8")
print(json.dumps({"ProcessCalls": len(changes), "Files": len({row['Path'] for row in changes})}))
