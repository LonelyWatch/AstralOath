"""Selective CLEAR neutral-white precision, without changing default HUD collection."""
from pathlib import Path
from io import BytesIO
import importlib.util,json,sys,unittest,os
from PIL import Image
ROOT=Path(__file__).resolve().parents[2]
sys.path[:0]=[str(ROOT/'Tools'),str(ROOT/'Tools/BattleScene')]
from SourceOrigins import SourceOrigins
REGIONS={'flash':(41,940,210,1109),'star_back_1':(2,378,238,689),'star_back_2':(2,2,427,376)}

def difference(image,box):
    return max(abs(c-p[3]) for p in image.convert('RGBA').crop(box).getdata() for c in p[:3])

class WaveGlowTests(unittest.TestCase):
    def source(self):
        if not os.environ.get('ASTRAL_SOURCE_ROOT'):self.skipTest('The original CLEAR requires an explicit read-only source root.')
        return SourceOrigins(ROOT).resolve('SevenEpicRaw')
    def test_formal_dungeon_wave_export_keeps_the_three_reviewed_white_glows_at_source_alpha_precision(self):
        import ImportDungeonWaves as wave
        payload=wave.build(self.source());image=Image.open(BytesIO(payload['ClearIntroPage.png']))
        for name,box in REGIONS.items():
            with self.subTest(region=name):self.assertEqual(0,difference(image,box),'CLEAR neutral white RGB must retain A8 precision instead of RGB565 contour bands.')
    def test_default_hud_collection_still_keeps_unrequested_source_bytes(self):
        import ImportHudEffects as hud
        payload=hud.collect(self.source(),roots=('effect/uieff_stageclear.cfx',))
        image=Image.open(BytesIO(payload['uieff_stageclear.png']))
        self.assertEqual(7,difference(image,REGIONS['star_back_2']),'The optional dungeon repair must not silently change default HUD exports.')

if __name__=='__main__':unittest.main()
