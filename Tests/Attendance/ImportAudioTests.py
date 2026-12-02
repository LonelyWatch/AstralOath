import importlib.util
from pathlib import Path
import struct
import unittest

ROOT=Path(__file__).resolve().parents[2]
SCRIPT=ROOT/'Tools/Attendance/ImportAudio.py'
MODULE=None
if SCRIPT.exists():
    spec=importlib.util.spec_from_file_location('attendance_audio',SCRIPT)
    MODULE=importlib.util.module_from_spec(spec);spec.loader.exec_module(MODULE)


class ImportAudioTests(unittest.TestCase):
    def module(self):
        self.assertIsNotNone(MODULE,'A reproducible original audio importer is required, not copied silent probes.')
        return MODULE

    def test_silent_native_event_probe_is_rejected(self):
        with self.assertRaises(ValueError):self.module().trim_audio(bytes(48000*4),2,48000)

    def test_original_claim_sample_is_split_on_its_four_silence_gaps(self):
        values=[0]*48000
        for start in [2000,14000,26000,38000]:
            values[start:start+1000]=[12000]*1000
        ranges=self.module().split_claim(struct.pack('<'+'h'*len(values),*values),1,8000)
        self.assertEqual(len(ranges),4)
        self.assertEqual(ranges[0],(1920,3160))

    def test_voice_trim_retains_authored_stereo_and_guard_frames(self):
        values=[0]*400+[5000]*800+[0]*400
        raw=struct.pack('<'+'h'*len(values),*values)
        self.assertEqual(self.module().trim_audio(raw,2,1000),(190,620))

    def test_claim_segmentation_rejects_a_different_source_variant_layout(self):
        raw=struct.pack('<'+'h'*1000,*([1000]*1000))
        with self.assertRaises(ValueError):self.module().split_claim(raw,1,8000)

    def test_source_event_ids_and_japanese_bank_remain_explicit(self):
        module=self.module()
        self.assertEqual(module.VOICE_IDS[0],'791c0968-0c9d-4b58-9dae-021011bab5f1')
        self.assertEqual(module.VOICE_BANKS,'voc.event|ja/voc1.audio_ja')
        self.assertEqual(module.CLAIM_SAMPLE,'se_ui_calendar_eff')


if __name__=='__main__':unittest.main()
