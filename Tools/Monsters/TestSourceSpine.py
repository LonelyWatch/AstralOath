"""Opt-in read-only conversion regression for selected original monsters."""
import os
from pathlib import Path
import sys
import unittest

ROOT=Path(__file__).resolve().parents[2]
sys.path[:0]=[str(ROOT/'Tools'),str(ROOT/'Tools/CharacterAssets')]
from SourceOrigins import SourceOrigins
import Convert

class MonsterSourceSpineTests(unittest.TestCase):
    @unittest.skipUnless(os.environ.get('ASTRAL_SOURCE_ROOT'),'Requires explicit read-only original source root.')
    def test_original_ice_skeleton_ik_keeps_bones_target_bend_and_mix(self):
        root=SourceOrigins(ROOT).resolve('SevenEpicRaw',os.environ['ASTRAL_SOURCE_ROOT'])
        document,report=Convert.decode_scsp((root/'model/skeleton_ice.scsp').read_bytes())
        self.assertEqual(report['binaryBytes'],report['consumedBytes'])
        self.assertEqual('2.1.27',report['spineVersion'])
        ik=next(i for i in document['ik'] if i['name']=='two')
        self.assertEqual(['left_upperarm_two','left_forearm_two'],ik['bones'])
        self.assertEqual('weapon_two2',ik['target'])
        self.assertFalse(ik['bendPositive'])
        self.assertEqual(1,ik.get('mix',1))

if __name__=='__main__':unittest.main()
