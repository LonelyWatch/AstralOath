import importlib.util
import io
import json
from pathlib import Path
import tempfile
import unittest

REPO = Path(__file__).resolve().parents[2]
HELPER = REPO / "Tools/CharacterAssets/NamePaths.py"
MODULE = None
if HELPER.exists():
    spec = importlib.util.spec_from_file_location("tested_name_paths", HELPER)
    MODULE = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(MODULE)


class NonCsPathsTests(unittest.TestCase):
    def setUp(self):
        base = REPO / ".artifacts/naming-audit/noncs-tests"
        base.mkdir(parents=True, exist_ok=True)
        self.temp = tempfile.TemporaryDirectory(dir=base)
        self.root = Path(self.temp.name)
        self.addCleanup(self.temp.cleanup)

    def paths(self, data=None):
        self.assertIsNotNone(MODULE, "Shared project path resolver must be implemented")
        return MODULE.NamePaths(self.root, mapping=data)

    def data(self):
        return {"PathMoves": [{"From": "Assets/old folder", "To": "Assets/NewFolder"},
                              {"From": "Assets/old folder/_white.png", "To": "Assets/NewFolder/White.png"}],
                "SourceNames": [{"Name": "White", "Source": "_white"}]}

    def test_exact_prefix_mixed_and_canonical_paths(self):
        paths = self.paths(self.data())
        target = self.root / "Assets/NewFolder/White.png"
        self.assertEqual(paths.read(self.root / "Assets/old folder/_white.png"), target)
        self.assertEqual(paths.read(self.root / "Assets/NewFolder/_white.png"), target)
        self.assertEqual(paths.read(target), target)
        self.assertEqual(paths.original(target), self.root / "Assets/old folder/_white.png")
        self.assertEqual(paths.read(self.root / "Assets/old folders/Keep.png"), self.root / "Assets/old folders/Keep.png")

    def test_meta_always_maps_through_its_owner(self):
        paths = self.paths(self.data())
        actual = self.root / "Assets/NewFolder/White.png.meta"
        self.assertEqual(paths.read(self.root / "Assets/old folder/_white.png.meta"), actual)
        self.assertEqual(paths.original(actual), self.root / "Assets/old folder/_white.png.meta")

    def test_logical_identity_stays_original_but_only_canonical_output_is_written(self):
        paths = self.paths(self.data())
        logical = self.root / "Assets/old folder/_white.png"
        native = paths.write(logical)
        native.parent.mkdir(parents=True)
        native.write_bytes(b"source rgba")
        self.assertEqual(logical.name, "_white.png")
        self.assertFalse(logical.exists())
        self.assertEqual(paths.read(logical).read_bytes(), b"source rgba")
        self.assertEqual(paths.source_name("White"), "_white")

    def test_external_original_names_are_never_mapped_or_written(self):
        paths = self.paths(self.data())
        original = "D:/sevenepic/原始资源/img/_white.png"
        self.assertEqual(paths.read(original), original)
        with self.assertRaisesRegex(ValueError, "sevenepic|read.only"):
            paths.write(original)
        buffer = io.BytesIO()
        self.assertIs(paths.write(buffer), buffer)

    def test_active_mapping_rejects_unknown_legacy_outputs_and_honors_explicit_contracts(self):
        data = self.data()
        data["PreservedPaths"] = ["Config/Tables/demo_ui.csv"]
        paths = self.paths(data)
        with self.assertRaisesRegex(ValueError, "unmapped|canonical"):
            paths.write(self.root / "Assets/UI/another_old_name.png")
        self.assertEqual(paths.write(self.root / "Config/Tables/demo_ui.csv"), self.root / "Config/Tables/demo_ui.csv")
        self.assertEqual(paths.write(self.root / "Server/LongTypeName.g.cs"), self.root / "Server/LongTypeName.g.cs")

    def test_timestamp_length_and_missing_config_cache(self):
        paths = self.paths()
        logical = self.root / "Assets/old.png"
        self.assertEqual(paths.read(logical), logical)
        config = self.root / "Config/NameMap.json"
        config.parent.mkdir()
        config.write_text(json.dumps({"PathMoves": [{"From": "Assets/old.png", "To": "Assets/Canonical.png"}]}))
        self.assertEqual(paths.read(logical), self.root / "Assets/Canonical.png")
        config.write_text(json.dumps({"PathMoves": [{"From": "Assets/old.png", "To": "Assets/LongerCanonical.png"}]}))
        self.assertEqual(paths.read(logical), self.root / "Assets/LongerCanonical.png")
        config.unlink()
        self.assertEqual(paths.read(logical), logical)

    def test_invalid_and_ambiguous_maps_fail(self):
        for data in [
            {"PathMoves": [{"From": "../Outside", "To": "Assets/New"}]},
            {"PathMoves": [{"From": "Assets/A", "To": "Assets/B"}, {"From": "Assets/A", "To": "Assets/C"}]},
            {"PathMoves": [{"From": "Assets/A", "To": "Assets/C"}, {"From": "Assets/B", "To": "Assets/C"}]},
            {"PathMoves": [], "SourceNames": [{"Name": "White", "Source": "_white"}, {"Name": "White", "Source": "other"}]},
        ]:
            with self.assertRaises(ValueError):
                self.paths(data)

    def test_glob_matches_logical_source_ids_and_returns_logical_paths(self):
        paths = self.paths(self.data())
        directory = self.root / "Assets/NewFolder"
        directory.mkdir(parents=True)
        (directory / "White.png").write_bytes(b"pixels")
        found = list(paths.glob(self.root / "Assets/old folder", "_*.png"))
        self.assertEqual(found, [self.root / "Assets/old folder/_white.png"])
        self.assertEqual(paths.read(found[0]).read_bytes(), b"pixels")

    def test_nested_glob_preserves_path_segment_matching_and_missing_directory(self):
        paths = self.paths(self.data())
        directory = self.root / "Assets/NewFolder/Sub"
        directory.mkdir(parents=True)
        (directory / "White.png").write_bytes(b"pixels")
        found = list(paths.glob(self.root / "Assets/old folder", "*/*.png"))
        self.assertEqual(found, [self.root / "Assets/old folder/Sub/White.png"])
        self.assertEqual(list(paths.glob(self.root / "Assets/Missing", "*.png")), [])

    def test_write_cannot_follow_canonical_junction_or_existing_hardlink(self):
        paths = self.paths(self.data())
        directory = self.root / "Assets/NewFolder"
        directory.mkdir(parents=True)
        target = self.root / "Target"
        target.mkdir()
        import subprocess
        subprocess.run(["pwsh", "-NoProfile", "-Command", f"New-Item -ItemType Junction -Path '{directory / 'Linked'}' -Target '{target}' | Out-Null"], check=True)
        with self.assertRaisesRegex(ValueError, "link|junction"):
            paths.write(directory / "Linked/New.png")
        original = target / "Original.png"
        original.write_bytes(b"source")
        import os
        os.link(original, directory / "White.png")
        with self.assertRaisesRegex(ValueError, "link"):
            paths.write(self.root / "Assets/old folder/_white.png")

    def test_explicit_output_root_maps_isolated_generation_without_changing_source_scope(self):
        paths = self.paths(self.data())
        output = self.root / "Isolated"
        self.assertTrue(callable(getattr(paths, "use_output_root", None)), "isolated output scope required")
        paths.use_output_root(output)
        logical = output / "Assets/old folder/_white.png"
        self.assertEqual(paths.write(logical), output / "Assets/NewFolder/White.png")
        self.assertEqual(paths.read(self.root / "Assets/old folder/_white.png"), self.root / "Assets/NewFolder/White.png")
        self.assertEqual(paths.project_path(logical), "Assets/NewFolder/White.png")
        self.assertEqual(paths.asset_path(output / "Assets/old folder", "_white.png"), "White.png")
        paths.use_output_root(None)
        self.assertEqual(paths.read(logical), logical)

    def test_process_arguments_map_only_reviewed_slots_and_preserve_ids(self):
        paths = self.paths(self.data())
        args = ["dotnet", "build", str(self.root / "Assets/old folder/_white.png"), "event:/model/c1001", "EquipmentResultEffect.dll"]
        self.assertTrue(callable(getattr(paths, "process_args", None)), "reviewed argv slot mapping required")
        actual = paths.process_args(args, reads=(2,))
        self.assertEqual(actual[2], str(self.root / "Assets/NewFolder/White.png"))
        self.assertEqual(actual[:2], args[:2])
        self.assertEqual(actual[3:], args[3:])
        self.assertEqual(args[2], str(self.root / "Assets/old folder/_white.png"))


if __name__ == "__main__":
    unittest.main()
