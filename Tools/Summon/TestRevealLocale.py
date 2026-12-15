"""Check all configured hero details without loading Unity or external source assets."""
import json
import unittest

from ImportReveal import CATALOG, LOCALE, supplement


class RevealLocaleTests(unittest.TestCase):
    def test_all_configured_heroes_have_complete_details(self):
        roster = json.loads(CATALOG.read_bytes())["heroes"]
        rows = json.loads(LOCALE.read_bytes())["rows"]
        lines = {row["key"]: row["text"] for row in rows}
        self.assertTrue(roster)
        self.assertEqual(len(lines), len(rows), "Duplicate locale keys")
        for hero in roster:
            for part in ("line", "intro", "story", "cv"):
                key = f"summon.reveal.{hero}.{part}"
                with self.subTest(key=key):
                    self.assertTrue(lines.get(key, "").strip(), key)

    def test_import_replaces_only_missing_entries_and_preserves_manual_edits(self):
        data = LOCALE.read_bytes()
        field = "summon.reveal.c2049.intro"
        hero = next(row for row in json.loads(data)["rows"] if row["key"] == field)
        expected = {field: hero["text"]}
        line = next(row for row in data.splitlines(keepends=True) if field.encode() in row)
        before = data.replace(line, b"")
        after, added = supplement(before, expected)
        self.assertEqual([hero], added)
        generated = next(row for row in after.splitlines(keepends=True) if field.encode() in row)
        self.assertEqual(before, after.replace(generated, b""))
        self.assertEqual((after, []), supplement(after, expected))
        with self.assertRaisesRegex(ValueError, field):
            supplement(after, {field: "different"})


if __name__ == "__main__":
    unittest.main()
