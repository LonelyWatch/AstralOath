"""Validate the squad authoring source and its deterministic migration seed."""
from pathlib import Path
import argparse
import json
import unicodedata
import unittest

ROOT = Path(__file__).resolve().parents[2]
SOURCE = ROOT / 'Config/Dungeons/Squads.json'
MIGRATION = ROOT / 'Server/Host/Foundation/Migrations/057DungeonSquadEdit.sql'
MARKER = '-- Generated from Config/Dungeons/Squads.json by Tools/Dungeons/TestSquads.py.\n'


def validate_rules(document):
    if not isinstance(document, dict) or set(document) != {'squadCount', 'maxSquadCount', 'namePattern'}:
        raise ValueError('Squad rules require only squadCount, maxSquadCount and namePattern.')
    count, maximum, pattern = document['squadCount'], document['maxSquadCount'], document['namePattern']
    if type(count) is not int or not 1 <= count <= 65535:
        raise ValueError('Squad count must fit a positive SQL SMALLINT UNSIGNED.')
    if type(maximum) is not int or not count <= maximum <= 65535:
        raise ValueError('Maximum squad count must contain the initial count and fit SQL storage.')
    if not isinstance(pattern, str) or not 1 <= len(pattern.encode('utf-16-le')) // 2 <= 96 or '{number}' not in pattern:
        raise ValueError('A bounded namePattern must contain {number}.')
    if any(unicodedata.category(c) == 'Cc' or c in '{}<>' for c in pattern.replace('{number}', '')):
        raise ValueError('Unsupported namePattern character or placeholder.')
    return count, maximum, pattern


def render_seed(document):
    count, maximum, pattern = validate_rules(document)
    encoded = pattern.encode('utf-8').hex().upper()
    return ('UPDATE dungeon_squad_rule SET max_count=GREATEST(squad_count,' + str(maximum) + ');\n' +
        'UPDATE dungeon_squad_rule SET squad_count=' + str(count) + ',max_count=' + str(maximum) +
        ",name_pattern=CONVERT(0x" + encoded + " USING utf8mb4) WHERE realm_id='undying-memory';\n")


def render_migration(document):
    return ('ALTER TABLE dungeon_squad_rule ADD COLUMN max_count SMALLINT UNSIGNED NULL;\n\n' +
        MARKER + render_seed(document) + '\n' +
        'ALTER TABLE dungeon_squad_rule MODIFY COLUMN max_count SMALLINT UNSIGNED NOT NULL;\n' +
        'ALTER TABLE dungeon_squad_selected ADD COLUMN squad_count SMALLINT UNSIGNED NULL;\n' +
        'INSERT IGNORE INTO dungeon_squad_selected(player_id,realm_id,number)\n' +
        'SELECT DISTINCT player_id,realm_id,1 FROM dungeon_squad;\n' +
        'UPDATE dungeon_squad_selected p JOIN dungeon_squad_rule r ON r.realm_id=p.realm_id\n' +
        'SET p.squad_count=GREATEST(r.squad_count,p.number,COALESCE((SELECT MAX(s.number) FROM dungeon_squad s\n' +
        'WHERE s.player_id=p.player_id AND s.realm_id=p.realm_id),0));\n' +
        'ALTER TABLE dungeon_squad_selected MODIFY COLUMN squad_count SMALLINT UNSIGNED NOT NULL;\n' +
        'ALTER TABLE dungeon_squad ADD COLUMN name VARCHAR(64) NULL;\n')


class SquadSourceTests(unittest.TestCase):
    def test_initial_and_maximum_counts_are_separate_configurable_rules(self):
        document={'squadCount':5,'maxSquadCount':20,'namePattern':'队伍{number}'}
        self.assertEqual((5,20,'队伍{number}'),validate_rules(document))

    def test_maximum_never_precedes_initial_count_or_exceeds_storage(self):
        for maximum in [0,4,65536,True,1.5]:
            with self.subTest(maximum=maximum),self.assertRaises(ValueError):
                validate_rules({'squadCount':5,'maxSquadCount':maximum,'namePattern':'队伍{number}'})

    def test_current_source_renders_the_migration_seed_from_the_single_author(self):
        document = json.loads(SOURCE.read_text(encoding='utf-8-sig'))
        validate_rules(document)
        migration = MIGRATION.read_text(encoding='utf-8-sig').replace('\r\n', '\n')
        self.assertEqual(1, migration.count(MARKER))
        self.assertEqual(render_migration(document), migration)

    def test_invalid_counts_and_patterns_are_rejected_before_seed_output(self):
        for count in [0, -1, 65536, True, 1.5]:
            with self.subTest(count=count), self.assertRaises(ValueError):
                render_seed({'squadCount': count, 'maxSquadCount':20, 'namePattern': '队伍{number}'})
        for pattern in ['', 'no-placeholder', '{other}', '{number}<b>', '{number}\n', 'x' * 96 + '{number}']:
            with self.subTest(pattern=pattern), self.assertRaises(ValueError):
                render_seed({'squadCount': 5, 'maxSquadCount':20, 'namePattern': pattern})

    def test_name_pattern_is_utf8_hex_and_positive_count_is_configurable(self):
        sql = render_seed({'squadCount': 7, 'maxSquadCount':30, 'namePattern': '副本队伍{number}'})
        self.assertTrue(sql.isascii())
        self.assertIn('squad_count=7,max_count=30,name_pattern=CONVERT(0x', sql)
        self.assertIn('副本队伍{number}'.encode('utf-8').hex().upper(), sql)


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--sync-seed', action='store_true', help='Generate only new 057 from Squads.json; never rewrite applied 055.')
    options = parser.parse_args()
    if options.sync_seed:
        document = json.loads(SOURCE.read_text(encoding='utf-8-sig'))
        MIGRATION.write_text(render_migration(document), encoding='utf-8', newline='\n')
    unittest.main(argv=[__file__])
