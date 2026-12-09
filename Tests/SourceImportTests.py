"""Pure writer imports do not require the external source checkout."""
from pathlib import Path
import os
import subprocess
import sys
import unittest

ROOT = Path(__file__).resolve().parents[1]
MODULES = (
    "Tools/Chat/ImportChatAssets.py",
    "Tools/Profile/ImportProfileAssets.py",
    "Tools/Arena/ImportFilterSets.py",
    "Tools/Arena/ImportFilterStar.py",
)


def child(*arguments):
    environment = os.environ.copy()
    environment.pop("ASTRAL_SOURCE_ROOT", None)
    return subprocess.run([sys.executable, "-X", "utf8", "-B", *arguments], cwd=ROOT,
                          env=environment, text=True, encoding="utf-8", capture_output=True, timeout=20)


class SourceImportTests(unittest.TestCase):
    def test_pure_modules_import_without_external_root(self):
        for relative in MODULES:
            with self.subTest(module=relative):
                code = ("import importlib.util; from pathlib import Path; "
                        f"p=Path({relative!r}).absolute(); "
                        "s=importlib.util.spec_from_file_location('source_import_contract',p); "
                        "m=importlib.util.module_from_spec(s); s.loader.exec_module(m)")
                result = child("-c", code)
                self.assertEqual(0, result.returncode, result.stderr)

    def test_readiness_help_does_not_resolve_profile_source(self):
        result = child("Tools/BattleScene/ImportReadinessHud.py", "--help")
        self.assertEqual(0, result.returncode, result.stderr)
        self.assertIn("--source", result.stdout)

    def test_writers_without_root_fail_before_any_media_io(self):
        for relative in MODULES:
            with self.subTest(module=relative):
                code = ("import importlib.util; from pathlib import Path; "
                        f"p=Path({relative!r}).absolute(); "
                        "s=importlib.util.spec_from_file_location('source_import_contract',p); "
                        "m=importlib.util.module_from_spec(s); s.loader.exec_module(m); "
                        "import sys; from unittest.mock import patch; "
                        "sys.argv=[str(p)]; "
                        "guard=patch.object(Path,'mkdir',side_effect=AssertionError('Unexpected output directory write')); "
                        "guard.start(); m.main()")
                result = child("-c", code)
                self.assertNotEqual(0, result.returncode)
                self.assertIn("An explicit source root or its configured environment value is required", result.stderr)
                self.assertNotIn("Unexpected output directory write", result.stderr)


if __name__ == "__main__":
    unittest.main()
