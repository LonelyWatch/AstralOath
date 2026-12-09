"""Evaluate real author input boundaries without executing any media writer."""
import argparse
import ast
import copy
import os
import subprocess
from pathlib import Path
import sys
import unittest
from types import SimpleNamespace
from unittest.mock import patch

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT / "Tools"))
from SourceOrigins import SourceOrigins

# source argument remains raw-root, sound-root, or total checkout-root as before.
CASES = (
 ("Tools/Help/ImportHelp.py", "--source-root", "source_root", "SevenEpicRaw", "raw"),
 ("Tools/HeroGrowth/ImportHeroImprints.py", "--source", "source", "SevenEpicRaw", "raw"),
 ("Tools/HeroGrowth/ImportGrowthAudio.py", "--raw", "raw", "SevenEpicRaw", "raw"),
 ("Tools/Common/ImportInventoryAudio.py", "--raw", "raw", "SevenEpicRaw", "raw"),
 ("Tools/Common/UiTouchPulse/BakePulse.py", "--source", "source", "SevenEpicRaw", "raw"),
 ("Tools/Entry/ImportRankUp.py", "--source", "source", "SevenEpicRaw", "raw"),
 ("Tools/Attendance/ImportClaimEffect.py", "--source", "source", "SevenEpicRaw", "raw"),
 ("Tools/Attendance/ImportAudio.py", "--source", "source", "SevenEpicRaw/sound", "sound"),
 ("Tools/Arena/EquipmentResultEffect/Bake.py", "--source", "source", "SevenEpicRaw", "raw"),
 ("Tools/Mail/ImpoSingItRewAssC424.py", None, "RAW", "SevenEpicRaw", "fixed"),
 ("Tools/Mail/ImportMailTooltip.py", None, "RAW", "SevenEpicRaw", "fixed"),
 ("Tools/Mail/ImportMailBadge.py", None, "RAW", "SevenEpicRaw", "fixed"),
 ("Tools/Mail/ImportMailAssets.py", None, "RAW", "SevenEpicRaw", "fixed"),
 ("Tools/Profile/ImporHomHeadAsse91FE.py", None, "RAW", "SevenEpicRaw", "fixed"),
 ("Tools/Home/ImpHNavigatCover48AE.py", None, "SOURCE", "SevenEpicRaw/img/renew_glow_quick.png", "fixed"),
 ("Tools/Arena/ImportReviewArt.py", None, "SOURCE", "SevenEpicRaw/img/icon_menu_extract.png", "fixed"),
 ("Tools/Arena/ImporEnhancDigitB644.py", None, "SOURCE", "SevenEpicRaw/img", "fixed"),
 ("Tools/Shop/ImportCash.py", None, "source", "SevenEpicRaw/img/Fixture.png", "fixed"),
 ("Tools/Attendance/ImportNotice.py", None, "source", "SevenEpicRaw/img/renew_popup_bg_2_alpha.png", "fixed"),
 ("Tools/Summon/ImpoSumPresentat4CF8.py", "--source", "source", "SevenEpicRaw", "total"),
 ("Tools/Arena/InspectDraftLayout.py", "--source", "source", "SevenEpicRaw", "total"),
 ("Tools/Arena/ImportArenaStickers.py", "--source", "source", "SevenEpicRaw/emoticon_chat", "total"),
)


def assignment(node, name):
    return isinstance(node, ast.Assign) and any(isinstance(t, ast.Name) and t.id == name for t in node.targets)


def expression(value):
    # Final strict existence verification belongs to real I/O. Do not require an
    # external checkout just to evaluate the actual source-selection expression.
    value = copy.deepcopy(value)
    if isinstance(value, ast.Call) and isinstance(value.func, ast.Attribute) and value.func.attr == "resolve" and value.keywords and value.keywords[0].arg == "strict":
        value = value.func.value
    return value


def selected(case, supplied=None):
    relative, flag, target, origin, kind = case
    tree = ast.parse((ROOT / relative).read_text(encoding="utf-8-sig"))
    scope = dict(Path=Path, ROOT=ROOT, REPO=ROOT, PROJECT=ROOT, root=ROOT, repo=ROOT,
                 SourceOrigins=SourceOrigins, SOURCE_ORIGINS=SourceOrigins(project=ROOT), original="Fixture.png")
    for node in tree.body:
        if assignment(node, "SOURCE_ID"):
            exec(compile(ast.Module([node], type_ignores=[]), relative, "exec"), scope)
    if flag:
        call = next(n for n in ast.walk(tree) if isinstance(n, ast.Call) and isinstance(n.func, ast.Attribute)
                    and n.func.attr == "add_argument" and n.args and isinstance(n.args[0], ast.Constant) and n.args[0].value == flag)
        parser = argparse.ArgumentParser(add_help=False)
        call = copy.deepcopy(call)
        call.func.value = ast.Name(id="parser", ctx=ast.Load())
        scope["parser"] = parser
        exec(compile(ast.fix_missing_locations(ast.Module([ast.Expr(call)], type_ignores=[])), relative, "exec"), scope)
        scope["args"] = parser.parse_args([] if supplied is None else [flag, str(supplied)])
        # Execute only the author's real None-fallback branch, if present.
        for node in ast.walk(tree):
            if isinstance(node, ast.If) and isinstance(node.test, ast.Compare) and isinstance(node.test.left, ast.Attribute) and isinstance(node.test.left.value, ast.Name) and node.test.left.value.id == "args" and node.test.left.attr == target and any(isinstance(c, ast.Constant) and c.value is None for c in node.test.comparators):
                exec(compile(ast.fix_missing_locations(ast.Module([node], type_ignores=[])), relative, "exec"), scope)
                break
        if kind != "total":
            return getattr(scope["args"], target)
    node = next(n for n in ast.walk(tree) if assignment(n, target))
    value = expression(node.value)
    return eval(compile(ast.fix_missing_locations(ast.Expression(value)), relative, "eval"), scope)


class SourceWriterTests(unittest.TestCase):
    def test_configured_default_uses_registry_for_all_twenty_two_authors(self):
        base = ROOT / ".artifacts/PathReview/VirtualSource"
        with patch.dict(os.environ, {"ASTRAL_SOURCE_ROOT": str(base)}):
            codec = SourceOrigins(project=ROOT)
            for case in CASES:
                with self.subTest(author=case[0]):
                    self.assertEqual(codec.resolve(case[3]), selected(case))

    def test_explicit_raw_sound_and_total_root_semantics_are_preserved(self):
        supplied = ROOT / ".artifacts/PathReview/ExplicitSource"
        with patch.dict(os.environ, {"ASTRAL_SOURCE_ROOT": str(ROOT / ".artifacts/PathReview/OtherSource")}):
            codec = SourceOrigins(project=ROOT)
            for case in CASES:
                if not case[1]:
                    continue
                with self.subTest(author=case[0]):
                    expected = codec.resolve(case[3], supplied) if case[4] == "total" else supplied
                    self.assertEqual(expected, selected(case, supplied))

    def test_guarded_modules_import_without_source_environment(self):
        environment = os.environ.copy()
        environment.pop("ASTRAL_SOURCE_ROOT", None)
        for case in CASES:
            # This legacy script intentionally generates media at top level.
            if case[0] == "Tools/Shop/ImportCash.py":
                continue
            with self.subTest(author=case[0]):
                code = ("import importlib.util,sys; from pathlib import Path; "
                        f"p=Path({case[0]!r}).absolute(); sys.path.insert(0,str(p.parent)); "
                        "s=importlib.util.spec_from_file_location('source_writer_contract',p); "
                        "m=importlib.util.module_from_spec(s); s.loader.exec_module(m)")
                result = subprocess.run([sys.executable, "-X", "utf8", "-B", "-c", code],
                                        cwd=ROOT, env=environment, capture_output=True, text=True, encoding="utf-8", timeout=20)
                self.assertEqual(0, result.returncode, result.stderr)

    def test_source_cli_help_without_external_root(self):
        environment = os.environ.copy()
        environment.pop("ASTRAL_SOURCE_ROOT", None)
        for case in CASES:
            if not case[1]:
                continue
            with self.subTest(author=case[0]):
                result = subprocess.run([sys.executable, "-X", "utf8", "-B", case[0], "--help"],
                                        cwd=ROOT, env=environment, capture_output=True, text=True, encoding="utf-8", timeout=20)
                self.assertEqual(0, result.returncode, result.stderr)
                self.assertIn(case[1], result.stdout)

    def test_missing_root_is_rejected_before_actual_source_io(self):
        with patch.dict(os.environ):
            os.environ.pop("ASTRAL_SOURCE_ROOT", None)
            for case in CASES:
                with self.subTest(author=case[0]):
                    with self.assertRaisesRegex(ValueError, "explicit source root"):
                        selected(case)


if __name__ == "__main__":
    unittest.main()
