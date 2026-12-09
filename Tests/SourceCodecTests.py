"""Pure source-identity contracts; fixture directories stay ASCII and on D:."""
from pathlib import Path
import json
import os
import stat
import sys
import tempfile
import unittest
from unittest.mock import patch
from urllib.parse import unquote


ROOT = Path(__file__).resolve().parents[1]
sys.dont_write_bytecode = True
sys.path.insert(0, str(ROOT / "Tools"))
try:
    from SourceOrigins import SourceOrigins
except ModuleNotFoundError:
    SourceOrigins = None

FIXTURE = ROOT / ".artifacts/PathReview/SourceFixture"
MANIFEST = ROOT / "Config/SourceOrigins.json"


class SourceCodecTests(unittest.TestCase):
    def setUp(self):
        FIXTURE.mkdir(parents=True, exist_ok=True)
        self.temporary = tempfile.TemporaryDirectory(prefix="Codec", dir=FIXTURE)
        self.base = Path(self.temporary.name)
        self.mapping = json.loads(MANIFEST.read_text(encoding="utf-8-sig"))

    def tearDown(self):
        self.base.resolve().relative_to(FIXTURE.resolve())
        self.temporary.cleanup()

    def codec(self, mapping=None):
        self.assertIsNotNone(SourceOrigins, "The source identity codec must exist.")
        if mapping is None:
            return SourceOrigins(project=ROOT)
        manifest = self.base / "Origins.json"
        manifest.write_text(json.dumps(mapping, ensure_ascii=True), encoding="ascii")
        return SourceOrigins(project=ROOT, manifest=manifest)

    def physical(self, origin):
        row = next(item for item in self.mapping["origins"] if item["id"] == origin)
        return self.base.joinpath(*unquote(row["relativeDirectory"]).split("/"))

    def test_four_registered_roots_resolve_without_creating_source_directories(self):
        codec = self.codec()
        for origin in ("SevenEpic", "SevenEpicRaw", "SevenEpicExtra/Startup", "SevenEpicExtra/Online"):
            with self.subTest(origin=origin):
                self.assertEqual(self.physical(origin), codec.resolve(origin, self.base))
        self.assertEqual([], list(self.base.iterdir()))

    def test_relative_legacy_roots_become_exact_logical_ids(self):
        codec = self.codec()
        for row in self.mapping["origins"]:
            if not row["relativeDirectory"]:
                continue
            source = unquote(row["relativeDirectory"]) + "/img/native_name.png"
            self.assertEqual(row["id"] + "/img/native_name.png", codec.logical(source))

    def test_absolute_source_is_relative_to_explicit_base(self):
        codec = self.codec()
        original = self.physical("SevenEpicRaw") / "model/ras.scsp"
        self.assertEqual("SevenEpicRaw/model/ras.scsp", codec.logical(original, self.base))
        self.assertEqual(original, codec.resolve(codec.logical(original, self.base), self.base))

    def test_root_file_uses_dump_root_identity(self):
        codec = self.codec()
        self.assertEqual("SevenEpic/manifest.json", codec.logical(self.base / "manifest.json", self.base))

    def test_suffix_unicode_and_space_round_trip_as_canonical_utf8_percent(self):
        codec = self.codec()
        encoded = "%E7%B4%A0%E6%9D%90%20voice.png"
        original = self.physical("SevenEpicRaw") / unquote(encoded)
        logical = "SevenEpicRaw/" + encoded
        self.assertEqual(logical, codec.logical(original, self.base))
        self.assertTrue(logical.isascii())
        self.assertEqual(original, codec.resolve(logical, self.base))
        self.assertEqual(unquote(encoded), codec.relative(logical, "SevenEpicRaw"))

    def test_existing_logical_id_is_idempotent_and_preserves_native_case(self):
        codec = self.codec()
        logical = "SevenEpicRaw/effect/Native_Name.scsp"
        self.assertEqual(logical, codec.logical(logical))
        self.assertEqual("effect/Native_Name.scsp", codec.relative(logical, "SevenEpicRaw"))
        self.assertEqual("", codec.relative("SevenEpicRaw", "SevenEpicRaw"))

    def test_relative_requires_exact_origin_not_another_registered_root(self):
        codec = self.codec()
        with self.assertRaises(ValueError):
            codec.relative("SevenEpicExtra/Online/title.png", "SevenEpicExtra/Startup")
        with self.assertRaises(ValueError):
            codec.relative("SevenEpicRaw/model/ras.scsp", "SevenEpic")

    def test_unknown_or_non_ascii_logical_root_is_rejected(self):
        codec = self.codec()
        for value in ("Unknown/model.scsp", "SevenEpicRawOther/model.scsp", unquote("%E5%8E%9F") + "/model.scsp"):
            with self.subTest(value=value), self.assertRaises(ValueError):
                codec.resolve(value, self.base)

    def test_traversal_absolute_ads_and_unc_suffixes_are_rejected(self):
        codec = self.codec()
        for suffix in ("../x", "./x", "/x", "C:/x", "x:stream", "x\\y", "%2E%2E/x", "%2Fetc", "%5Cetc", "x//y", "x/", "%00x"):
            with self.subTest(suffix=suffix), self.assertRaises(ValueError):
                codec.resolve("SevenEpicRaw/" + suffix, self.base)

    def test_noncanonical_percent_and_raw_space_are_rejected(self):
        codec = self.codec()
        for suffix in ("%61.png", "%e7%b4%a0.png", "%GG.png", "%FF.png", "a b.png", "file%2Fname.png"):
            with self.subTest(suffix=suffix), self.assertRaises(ValueError):
                codec.resolve("SevenEpicRaw/" + suffix, self.base)

    def test_explicit_empty_or_relative_base_does_not_fall_back_to_environment(self):
        codec = self.codec()
        with patch.dict(os.environ, {"ASTRAL_SOURCE_ROOT": str(self.base)}):
            for base in ("", " ", "relative"):
                with self.subTest(base=base), self.assertRaises(ValueError):
                    codec.resolve("SevenEpicRaw", base)

    def test_missing_environment_fails_without_machine_default(self):
        codec = self.codec()
        with patch.dict(os.environ, {}, clear=True):
            with self.assertRaises(ValueError):
                codec.resolve("SevenEpicRaw/model/ras.scsp")
            with self.assertRaises(ValueError):
                codec.logical(self.base / "manifest.json")

    def test_environment_root_matches_explicit_resolution(self):
        codec = self.codec()
        with patch.dict(os.environ, {"ASTRAL_SOURCE_ROOT": str(self.base)}):
            self.assertEqual(codec.resolve("SevenEpicRaw", self.base), codec.resolve("SevenEpicRaw"))

    def test_outside_absolute_source_and_legacy_traversal_are_rejected(self):
        codec = self.codec()
        for value in (self.base.parent / "Outside/file.png", str(self.physical("SevenEpicRaw")) + "/../other.png"):
            with self.subTest(value=value), self.assertRaises(ValueError):
                codec.logical(value, self.base)

    def test_manifest_rejects_ambiguous_ids_or_noncanonical_mapping(self):
        for change in (lambda m: m["origins"].append(dict(m["origins"][1])),
                       lambda m: m["origins"][1].update(relativeDirectory="%2e%2e"),
                       lambda m: m["origins"][1].update(relativeDirectory="../outside")):
            data = json.loads(json.dumps(self.mapping))
            change(data)
            with self.subTest(change=change), self.assertRaises(ValueError):
                self.codec(data)

    def test_reparse_ancestor_is_rejected_before_resolution(self):
        codec = self.codec()
        actual = Path.lstat
        base = self.base

        def metadata(path, *args, **kwargs):
            if path == base:
                class Reparse:
                    st_mode = stat.S_IFDIR
                    st_file_attributes = getattr(stat, "FILE_ATTRIBUTE_REPARSE_POINT", 1024)
                return Reparse()
            return actual(path, *args, **kwargs)

        with patch.object(Path, "lstat", metadata), self.assertRaises(ValueError):
            codec.resolve("SevenEpicRaw/model/ras.scsp", self.base)


if __name__ == "__main__":
    unittest.main()
