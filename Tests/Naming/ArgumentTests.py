"""Exercise production PowerShell expressions and a tiny signed release."""
import hashlib
import json
from pathlib import Path
import re
import subprocess
import tempfile
import unittest

ROOT = Path(__file__).resolve().parents[2]
PWSH = ROOT / ".tools/powershell/pwsh.exe"
HELPER = ROOT / "Tools/Naming/NonCsRewrite.ps1"
RELEASE = ROOT / "Tools/Content/Release.ps1"
SITES = (
    ("Tools/Content/Release.ps1", "GetDirectoryName", "target"),
    ("Tools/Config/Generate.ps1", "GetDirectoryName", "target"),
    ("Tools/LocalPlay/CopyR58TrialBackend.ps1", "GetDirectoryName", "file"),
    ("Tools/LocalPlay/CopyR59TrialBackend.ps1", "GetDirectoryName", "file"),
    ("Tools/LocalPlay/TesMSProceIdentiADC4.ps1", "GetFullPath", "ReportPath"),
)


def literal(value):
    return "'" + str(value).replace("'", "''") + "'"


class ArgumentTests(unittest.TestCase):
    def setUp(self):
        folder = ROOT / ".artifacts/naming-audit/ArgumentRuns"
        folder.mkdir(parents=True, exist_ok=True)
        self.temp = tempfile.TemporaryDirectory(dir=folder)
        self.root = Path(self.temp.name)
        self.addCleanup(self.temp.cleanup)

    def run_ps(self, body):
        script = ("$ErrorActionPreference='Stop'\nSet-StrictMode -Version Latest\n"
                  f". {literal(HELPER)}\n" + body + "\nexit 0")
        result = subprocess.run([str(PWSH), "-NoProfile", "-NonInteractive", "-Command", script],
                                cwd=ROOT, text=True, encoding="utf-8", capture_output=True, timeout=30)
        self.assertEqual(result.returncode, 0, result.stdout + result.stderr)
        return result.stdout.strip()

    def test_all_tool_static_path_arguments_are_expression_wrapped(self):
        bad = []
        for file in (ROOT / "Tools").rglob("*.ps1"):
            for number, line in enumerate(file.read_text(encoding="utf-8-sig").splitlines(), 1):
                if re.search(r"Resolve-NamePath\s+(?:-Path\s+)?\[[A-Za-z0-9_.]+\]::", line):
                    bad.append(f"{file.relative_to(ROOT)}:{number}")
        self.assertEqual(bad, [])

    def test_instance_method_argument_already_preserves_value(self):
        text = (ROOT / "Tools/SyncUnityGenerated.ps1").read_text(encoding="utf-8-sig")
        expression = re.search(r"Resolve-NamePath -Path \$target\.Substring\(0, \$target\.Length - 5\)", text)
        self.assertIsNotNone(expression)
        target = self.root / "Source.png.meta"
        actual = self.run_ps(f"$target={literal(target)}\n" + expression.group())
        self.assertEqual(Path(actual), self.root / "Source.png")

    def test_actual_release_round_trip_tamper_and_dependency(self):
        payload = self.root / "Input/yooasset/demo.bytes"
        payload.parent.mkdir(parents=True)
        payload.write_bytes(b"tiny payload\x00")
        source = self.root / "Source/Assets/Source.txt"
        source.parent.mkdir(parents=True)
        source.write_bytes(b"source identity")
        provenance = self.root / "Provenance.json"
        row = {"path": "yooasset/demo.bytes", "origin": "project", "sourcePath": "Assets/Source.txt",
               "sourceSha256": hashlib.sha256(source.read_bytes()).hexdigest(), "dependencies": []}
        provenance.write_text(json.dumps({"files": [row]}), encoding="utf-8")
        keys = self.root / "DevKeys"
        release = self.root / "Release"
        self.run_ps(
            f"& {literal(RELEASE)} -Action NewDevKey -Key {literal(keys)}\n"
            f"& {literal(RELEASE)} -Action Build -Key {literal(keys / 'private.key')} "
            f"-PayloadRoot {literal(self.root / 'Input')} -SourceRoot {literal(self.root / 'Source')} "
            f"-Provenance {literal(provenance)} -Release {literal(release)} -Version 1\n"
            f"& {literal(RELEASE)} -Action Verify -Key {literal(keys / 'public.pem')} -Release {literal(release)}")
        copied = release / row["path"]
        self.assertEqual(copied.read_bytes(), payload.read_bytes())
        manifest = json.loads((release / "manifest.json").read_text())
        self.assertEqual(manifest["files"][0]["sha256"], hashlib.sha256(payload.read_bytes()).hexdigest())
        copied.write_bytes(b"tampered")
        self.run_ps(f"try {{ & {literal(RELEASE)} -Action Verify -Key {literal(keys / 'public.pem')} "
                    f"-Release {literal(release)}; throw 'Tamper accepted' }} "
                    "catch { if ($_.Exception.Message -notlike 'Payload hash or size mismatch*') { throw } }")
        row["dependencies"] = ["missing.bytes"]
        provenance.write_text(json.dumps({"files": [row]}), encoding="utf-8")
        self.run_ps(f"try {{ & {literal(RELEASE)} -Action Build -Key {literal(keys / 'private.key')} "
                    f"-PayloadRoot {literal(self.root / 'Input')} -SourceRoot {literal(self.root / 'Source')} "
                    f"-Provenance {literal(provenance)} -Release {literal(self.root / 'Rejected')} -Version 2; "
                    "throw 'Dependency accepted' } catch { if ($_.Exception.Message -notlike '*missing dependency*') { throw } }")
        self.assertFalse((self.root / "Rejected").exists())


def production_case(relative, method, variable):
    def test(self):
        source = (ROOT / relative).read_text(encoding="utf-8-sig")
        pattern = r"Resolve-NamePath -Path \(?\[IO\.Path\]::" + method + r"\(\$" + variable + r"\)\)? -Write"
        match = re.search(pattern, source)
        self.assertIsNotNone(match, "Exercise the real production expression rather than a substitute")
        target = self.root / "Input/Report.json"
        actual = self.run_ps(f"${variable}={literal(target)}\n" + match.group())
        self.assertEqual(Path(actual), target.parent if method == "GetDirectoryName" else target)
    return test


for relative, method, variable in SITES:
    setattr(ArgumentTests, "test_production_" + Path(relative).stem, production_case(relative, method, variable))


if __name__ == "__main__":
    unittest.main()
