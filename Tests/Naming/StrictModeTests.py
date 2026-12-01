"""Real PowerShell naming helper under the signing caller's strict mode."""
import json
from pathlib import Path
import subprocess
import tempfile
import unittest


ROOT = Path(__file__).resolve().parents[2]
HELPER = ROOT / "Tools/Naming/NonCsRewrite.ps1"
PWSH = ROOT / ".tools/powershell/pwsh.exe"


def literal(value):
    return "'" + str(value).replace("'", "''") + "'"


class StrictModeTests(unittest.TestCase):
    def setUp(self):
        base = ROOT / ".artifacts/naming-audit/StrictModeRuns"
        base.mkdir(parents=True, exist_ok=True)
        self.temp = tempfile.TemporaryDirectory(dir=base)
        self.root = Path(self.temp.name)
        self.addCleanup(self.temp.cleanup)

    def registry(self, data):
        folder = self.root / "Config"
        folder.mkdir()
        (folder / "NameMap.json").write_text(json.dumps(data), encoding="utf-8")

    def run_helper(self, body, root=None):
        script = ("$ErrorActionPreference='Stop'\nSet-StrictMode -Version Latest\n"
                  f". {literal(HELPER)} -NameRepositoryRoot {literal(root or self.root)}\n" + body + "\nexit 0")
        result = subprocess.run([str(PWSH), "-NoProfile", "-NonInteractive", "-Command", script],
                                cwd=ROOT, text=True, encoding="utf-8", capture_output=True, timeout=30)
        self.assertEqual(result.returncode, 0, result.stdout + result.stderr)
        return result.stdout.strip()

    def test_real_registry_cache_write_with_missing_preserved_paths(self):
        data = json.loads((ROOT / "Config/NameMap.json").read_text(encoding="utf-8-sig"))
        self.assertNotIn("PreservedPaths", data, "Reproduce the real omitted field, without adding it")
        output = ROOT / ".artifacts/naming-audit/StrictModeRuns/cache-output.zip"
        actual = self.run_helper(f"Resolve-NamePath -Path {literal(output)} -Write", ROOT)
        self.assertEqual(Path(actual), output)

    def test_omitted_optional_arrays_allow_cache_write(self):
        self.registry({"PathMoves": [], "SourceNames": []})
        output = self.root / ".artifacts/legacy-output.zip"
        self.assertEqual(Path(self.run_helper(f"Resolve-NamePath {literal(output)} -Write")), output)

    def test_omitted_node_preserved_allows_canonical_prefab(self):
        self.registry({"PathMoves": [], "SourceNames": [], "PreservedPaths": []})
        output = self.root / "Assets/Ui/Panel.prefab"
        self.assertEqual(Path(self.run_helper(f"Resolve-NamePath {literal(output)} -Write")), output)

    def test_omitted_source_names_keep_original_identity(self):
        self.registry({"PathMoves": []})
        self.assertEqual(self.run_helper("Get-NameSourceName 'Original'"), "Original")

    def test_explicit_optional_contracts_still_allow_exact_paths(self):
        self.registry({"PathMoves": [], "SourceNames": [],
                       "PreservedPaths": ["Config/Tables/legacy_table.csv"],
                       "NodePreserved": ["ThisIsAnExistingLongCSharpViewName"]})
        for relative in ("Config/Tables/legacy_table.csv",
                         "Assets/Ui/ThisIsAnExistingLongCSharpViewName.prefab"):
            with self.subTest(path=relative):
                output = self.root / relative
                self.assertEqual(Path(self.run_helper(f"Resolve-NamePath {literal(output)} -Write")), output)

    def test_omission_does_not_allow_unknown_noncanonical_write(self):
        self.registry({"PathMoves": [], "SourceNames": []})
        output = self.root / "Assets/Ui/legacy_name.png"
        self.run_helper(f"try {{ Resolve-NamePath {literal(output)} -Write; throw 'Write unexpectedly allowed' }} "
                        "catch { if ($_.Exception.Message -notlike 'Unmapped noncanonical*') { throw } }")

    def test_entry_junction_and_descendant_write_boundaries_remain(self):
        self.registry({"PathMoves": [], "SourceNames": [], "PreservedPaths": [], "NodePreserved": []})
        target = self.root / "Target"
        target.mkdir()
        link = self.root / "Link"
        self.run_helper(
            f"New-Item -ItemType Junction -Path {literal(link)} -Target {literal(target)} | Out-Null\n"
            "try {\n"
            f"  try {{ Resolve-NamePath {literal(link)} -Write; throw 'Junction unexpectedly allowed' }} "
            "catch { if ($_.Exception.Message -notlike 'Write refuses symlink or junction:*') { throw } }\n"
            f"  $entry=Resolve-NamePath {literal(link)} -Write -Entry\n"
            f"  if ($entry -cne {literal(link)}) {{ throw 'Entry path changed' }}\n"
            f"  try {{ Resolve-NamePath {literal(link / 'Child.png')} -Write -Entry; throw 'Ancestor unexpectedly allowed' }} "
            "catch { if ($_.Exception.Message -notlike 'Write refuses symlink or junction:*') { throw } }\n"
            f"}} finally {{ Remove-Item -LiteralPath {literal(link)} -Force }}")

    def test_external_source_write_remains_refused(self):
        self.run_helper("try { Resolve-NamePath 'D:/sevenepic/img/source.png' -Write; throw 'Source write allowed' } "
                        "catch { if ($_.Exception.Message -notlike 'D:/sevenepic is a read-only source.*') { throw } }")


if __name__ == "__main__":
    unittest.main()
