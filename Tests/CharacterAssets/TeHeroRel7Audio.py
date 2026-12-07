import copy,importlib.util,os,sys,unittest
from pathlib import Path
from unittest.mock import patch

MAIN=next(p for p in Path(__file__).resolve().parents if (p/'Tools/CharacterAssets/Convert.py').is_file())
ROOT=Path(__file__).parent
sys.path.insert(0,str(MAIN/'Tools/CharacterAssets'))
SOURCE=Path(os.environ.get('ASTRAL_B07_AUDIO_IMPORTER',MAIN/'Tools/CharacterAssets/ImportCharacters.py'))
spec=importlib.util.spec_from_file_location('b07_audio_importer',SOURCE)
importer=importlib.util.module_from_spec(spec);spec.loader.exec_module(importer)
RAW=Path(os.environ.get('ASTRAL_CHARACTER_SOURCE','D:/sevenepic/原始资源'))
EVENT='event:/voc/skill/c_magicbook_fire_c_skill_03'
OTHER='event:/voc/skill/c_magicbook_fire_c_skin01_skill_03'
PAIRS=tuple((f'voc_c4041_skill3_{n}',f'voc_c4041_skill3_{n}(J)') for n in range(1,4))

class MascotHazelJapaneseAliasesTests(unittest.TestCase):
    def fixture(self,real=False):
        if real:
            required=('sound/voc.event.yml','sound/@master.yml','sound/ja/voc2.audio_ja.yml')
            if not all((RAW/name).is_file() for name in required):
                self.skipTest('Original read-only Japanese audio source is unavailable; semantic alias guards still run.')
            read=lambda name:(RAW/name).read_text(encoding='utf-8-sig')
            audio=importer.audio_events(read('sound/voc.event.yml'))
            master=importer.audio_events(read('sound/@master.yml'))
            bank=importer.voice_keys(read('sound/ja/voc2.audio_ja.yml'))
        else:
            # Protocol-shaped source fields, matching the existing alias-guard tests.
            audio={EVENT:[key for pair in PAIRS for key in pair]}
            master={EVENT:tuple('assets\\voc\\ja_2\\'+sample+'.wav' for _,sample in PAIRS)}
            bank={sample for _,sample in PAIRS}
        return audio,bank,master

    def test_registered_exact_event_aliases_resolve_all_three_semantic_source_pairs(self):
        audio,bank,master=self.fixture()
        self.assertEqual(importer.verified_japanese_aliases({EVENT},audio,bank,master),{(EVENT,key):sample for key,sample in PAIRS})

    def test_real_source_registers_exact_three_same_event_japanese_aliases(self):
        audio,bank,master=self.fixture(real=True)
        self.assertEqual(importer.verified_japanese_aliases({EVENT},audio,bank,master),{(EVENT,key):sample for key,sample in PAIRS})

    def test_guard_rejects_sample_missing_from_loaded_japanese_bank(self):
        audio,bank,master=self.fixture();bank.remove(PAIRS[0][1])
        with patch.dict(importer.JAPANESE_PROGRAMMER_ALIASES,{EVENT:PAIRS}),self.assertRaisesRegex(ValueError,'Invalid source Japanese alias'):
            importer.verified_japanese_aliases({EVENT},audio,bank,master)

    def test_guard_rejects_sample_without_exact_event_japanese_master_path(self):
        audio,bank,master=self.fixture();master[EVENT]=[p for p in master[EVENT] if '\\ja_' not in p]
        with patch.dict(importer.JAPANESE_PROGRAMMER_ALIASES,{EVENT:PAIRS}),self.assertRaisesRegex(ValueError,'Invalid source Japanese alias'):
            importer.verified_japanese_aliases({EVENT},audio,bank,master)

    def test_guard_rejects_requested_key_missing_from_exact_event(self):
        audio,bank,master=self.fixture();audio[EVENT]=[key for key in audio[EVENT] if importer.canonical_programmer_key(key)!=PAIRS[0][0]]
        with patch.dict(importer.JAPANESE_PROGRAMMER_ALIASES,{EVENT:PAIRS}),self.assertRaisesRegex(ValueError,'Invalid source Japanese alias'):
            importer.verified_japanese_aliases({EVENT},audio,bank,master)

    def test_guard_rejects_japanese_sample_missing_from_exact_event(self):
        audio,bank,master=self.fixture();audio[EVENT].remove(PAIRS[0][1])
        with patch.dict(importer.JAPANESE_PROGRAMMER_ALIASES,{EVENT:PAIRS}),self.assertRaisesRegex(ValueError,'Invalid source Japanese alias'):
            importer.verified_japanese_aliases({EVENT},audio,bank,master)

    def test_other_skin_event_cannot_inherit_exact_event_aliases(self):
        audio,bank,master=self.fixture();audio[OTHER]=list(audio[EVENT]);master[OTHER]=list(master[EVENT])
        with patch.dict(importer.JAPANESE_PROGRAMMER_ALIASES,{EVENT:PAIRS}):
            self.assertEqual(importer.verified_japanese_aliases({OTHER},audio,bank,master),{})

if __name__=='__main__':unittest.main(verbosity=2)
