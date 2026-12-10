"""Validate the squad authoring source and its deterministic migration seed."""
from pathlib import Path
import argparse
import json
import unicodedata
import unittest

ROOT = Path(__file__).resolve().parents[2]
SOURCE = ROOT / 'Config/Dungeons/Squads.json'
MIGRATION = ROOT / 'Server/Host/Foundation/Migrations/055DungeonSquads.sql'
MARKER = '-- Generated from Config/Dungeons/Squads.json by Tools/Dungeons/TestSquads.py.\n'


def validate_rules(document):
    if not isinstance(document, dict) or set(document) != {'squadCount', 'namePattern'}:
        raise ValueError('Squad rules require only squadCount and namePattern.')
    count, pattern = document['squadCount'], document['namePattern']
    if type(count) is not int or not 1 <= count <= 65535:
        raise ValueError('Squad count must fit a positive SQL SMALLINT UNSIGNED.')
    if not isinstance(pattern, str) or not 1 <= len(pattern.encode('utf-16-le')) // 2 <= 96 or '{number}' not in pattern:
        raise ValueError('A bounded namePattern must contain {number}.')
    if any(unicodedata.category(c) == 'Cc' or c in '{}<>' for c in pattern.replace('{number}', '')):
        raise ValueError('Unsupported namePattern character or placeholder.')
    return count, pattern


def render_seed(document):
    count, pattern = validate_rules(document)
    encoded = pattern.encode('utf-8').hex().upper()
    return "INSERT INTO dungeon_squad_rule(realm_id,squad_count,name_pattern) VALUES('undying-memory'," + str(count) + ",CONVERT(0x" + encoded + " USING utf8mb4));\n"


class SquadSourceTests(unittest.TestCase):
    def test_current_source_renders_the_migration_seed_from_the_single_author(self):
        document = json.loads(SOURCE.read_text(encoding='utf-8-sig'))
        validate_rules(document)
        migration = MIGRATION.read_text(encoding='utf-8-sig').replace('\r\n', '\n')
        self.assertEqual(1, migration.count(MARKER))
        self.assertEqual(render_seed(document), migration.split(MARKER)[1])

    def test_invalid_counts_and_patterns_are_rejected_before_seed_output(self):
        for count in [0, -1, 65536, True, 1.5]:
            with self.subTest(count=count), self.assertRaises(ValueError):
                render_seed({'squadCount': count, 'namePattern': '队伍{number}'})
        for pattern in ['', 'no-placeholder', '{other}', '{number}<b>', '{number}\n', 'x' * 96 + '{number}']:
            with self.subTest(pattern=pattern), self.assertRaises(ValueError):
                render_seed({'squadCount': 5, 'namePattern': pattern})

    def test_name_pattern_is_utf8_hex_and_positive_count_is_configurable(self):
        sql = render_seed({'squadCount': 7, 'namePattern': '副本队伍{number}'})
        self.assertTrue(sql.isascii())
        self.assertIn(",7,CONVERT(0x", sql)
        self.assertIn('副本队伍{number}'.encode('utf-8').hex().upper(), sql)


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--sync-seed', action='store_true', help='Regenerate only the owned 055 seed from Squads.json; preserve DDL.')
    options = parser.parse_args()
    if options.sync_seed:
        document = json.loads(SOURCE.read_text(encoding='utf-8-sig'))
        raw = MIGRATION.read_text(encoding='utf-8-sig').replace('\r\n', '\n')
        if raw.count(MARKER) != 1:
            raise ValueError('Expected one bounded migration seed marker.')
        MIGRATION.write_text(raw.split(MARKER)[0] + MARKER + render_seed(document), encoding='utf-8', newline='\n')
    unittest.main(argv=[__file__])
