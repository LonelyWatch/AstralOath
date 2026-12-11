"""The original dreamer material's single-channel SCT mask, plus malformed boundaries."""
from pathlib import Path
import hashlib,struct,sys,unittest,os
import lz4.block
ROOT=Path(__file__).resolve().parents[2]
sys.path[:0]=[str(ROOT/'Tools'),str(ROOT/'Tools/CharacterAssets')]
from SourceOrigins import SourceOrigins
from Convert import decode_sct

def encoded(width,height,raw,kind=102,decoded=None):
    payload=lz4.block.compress(raw,store_size=False)
    return b'SCT'+struct.pack('<BBHHII',1,kind,width,height,len(raw) if decoded is None else decoded,len(payload))+payload

class SctMaskTests(unittest.TestCase):
    def test_original_dark_spirit_mask_is_losslessly_decoded_to_its_red_channel(self):
        if not os.environ.get('ASTRAL_SOURCE_ROOT'):self.skipTest('The fixed original mask needs an explicit read-only source root.')
        source=SourceOrigins(ROOT).resolve('SevenEpicRaw')/'model/spirit_dark_am.sct';raw=source.read_bytes()
        self.assertEqual('fb417f5d09b18b6452ce60ade353b3fb6845c4cf12a6ea7ffef0cd58f3822ff4',hashlib.sha256(raw).hexdigest())
        try:image,report=decode_sct(raw)
        except ValueError as error:self.fail('The verified original shader mask must decode: '+str(error))
        self.assertEqual((1105,512),image.size);self.assertEqual('SCT1:L8',report['encoding'])
        self.assertEqual(255,image.getpixel((60,170))[0]);self.assertEqual(0,image.getpixel((700,200))[0])
        original=lz4.block.decompress(raw[17:],uncompressed_size=1105*512)
        self.assertEqual(original,image.getchannel('R').tobytes())
    def test_small_mask_keeps_every_byte_and_opaque_channel_semantics(self):
        raw=bytes([0,1,70,128,254,255]);image,report=decode_sct(encoded(3,2,raw))
        self.assertEqual(raw,image.getchannel('R').tobytes());self.assertEqual(raw,image.getchannel('G').tobytes())
        self.assertEqual(bytes([255])*6,image.getchannel('A').tobytes())
    def test_malformed_mask_dimensions_lengths_or_unknown_formats_are_rejected(self):
        good=encoded(2,2,b'\0\xff\x44\x88')
        bad=[good[:-1],encoded(0,2,b'\0\xff'),encoded(2,2,b'\0\xff'),
             encoded(2,2,b'\0\xff\x44\x88',decoded=5),encoded(2,2,b'\0\xff\x44\x88',kind=103),
             encoded(8193,8193,b'\0',decoded=8193*8193),good[:17]+b'\xff'*len(good[17:])]
        for value in bad:
            with self.subTest(header=value[:17].hex()),self.assertRaises(ValueError):decode_sct(value)

if __name__=='__main__':unittest.main()
