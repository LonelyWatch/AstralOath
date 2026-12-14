"""E7 v2 sentinel curves and float Bezier target indices (independent wire fixtures)."""
import math, struct, unittest
from unittest.mock import patch
from TestConversion import fixture_v2
import Convert as convert

def translate(block, count=3):
    frames=[value for i in range(count) for value in (i*.5,i*10.,0.)]
    return struct.pack('<3I',2,0,len(frames))+struct.pack('<'+'f'*len(frames),*frames)+block

def bezier(index, controls=(.125,.25,.75,.875)):
    return struct.pack('<B5f',2,index,*controls)

class NativeCurveTests(unittest.TestCase):
    def test_repeated_slot_colors_and_scales_preserve_every_curve_and_key_in_source_order(self):
        def record(kind, frames):
            width = len(frames[0])
            values = [value for frame in frames for value in frame]
            return struct.pack("<3I", kind, 0, len(frames) * width) + struct.pack("<" + "f" * len(values), *values) + struct.pack("<H", 65535)
        primary = record(3, [(0,1,1,1,0), (.75,1,1,1,1)])
        overlay = record(3, [(0,1,1,1,0)])
        scale = record(0, [(0,2,2), (.7,3,2)])
        doc, report = convert.decode_scsp(fixture_v2(primary + scale + overlay + scale, 4, with_slot=True))
        clip = doc["animations"]["idle"]
        self.assertEqual([frame["color"] for frame in clip["slots"]["root"]["color"]], ["FFFFFF00","FFFFFFFF"])
        self.assertEqual(clip[convert.ORDERED_SLOT_COLOR_FIELD]["root"], [[{"time":0,"color":"FFFFFF00"}]])
        self.assertEqual(clip[convert.ORDERED_SCALE_FIELD]["root"], [clip["bones"]["root"]["scale"]])
        self.assertEqual(report["curveTimelines"]["idle"]["tracks"], 4)
        self.assertEqual(report["converterVersion"], "astraloath-scsp/5")

    def test_ffff_is_linear_and_fffe_is_stepped(self):
        for marker,value in ((65535,{}),(65534,{'curve':'stepped'})):
            with self.subTest(marker=marker):
                self.assertEqual(convert._curves_v2(convert.Reader(struct.pack('<H',marker)),3),[value,value])
    def test_compact_stepped_survives_writer_and_has_source_report(self):
        doc,report=convert.decode_scsp(fixture_v2(translate(struct.pack('<H',65534))))
        frames=doc['animations']['idle']['bones']['root']['translate']
        self.assertEqual([f.get('curve') for f in frames],['stepped','stepped',None])
        self.assertEqual(report['converterVersion'],'astraloath-scsp/3')
        self.assertEqual(report['curveTimelines']['idle'],{'tracks':1,'frames':3,'segments':2,'sourceMarkers':{'allLinear':0,'allStepped':1,'explicit':0},'modes':{'linear':0,'stepped':2,'bezier':0}})
    def test_bezier_target_is_float_frame_index_not_record_index(self):
        block=struct.pack('<H',3)+bezier(1)+bytes([0])
        value=convert._curves_v2(convert.Reader(block),3)
        self.assertEqual(value,[{}, {'curve':[.125,.25,.75,.875]}])
    def test_explicit_linear_stepped_and_bezier_keep_wire_order(self):
        block=struct.pack('<H',4)+bezier(2)+bytes([1,0])
        self.assertEqual(convert._curves_v2(convert.Reader(block),4),[{}, {'curve':'stepped'}, {'curve':[.125,.25,.75,.875]}])
    def test_explicit_curve_count_mismatch_fails_closed(self):
        for count in (0,1,2,4):
            with self.subTest(count=count),self.assertRaisesRegex(ValueError,'[Cc]urve'):
                convert._curves_v2(convert.Reader(struct.pack('<H',count)+bytes(4)),3)
    def test_invalid_bezier_indices_fail_closed(self):
        for index in (-1.,.5,2.,float('nan'),float('inf')):
            with self.subTest(index=index),self.assertRaisesRegex(ValueError,'[Cc]urve'):
                convert._curves_v2(convert.Reader(struct.pack('<H',3)+bezier(index)+bytes([0])),3)
    def test_nonfinite_bezier_controls_fail_closed(self):
        for bad in (float('nan'),float('inf')):
            with self.subTest(bad=bad),self.assertRaisesRegex(ValueError,'[Cc]urve'):
                convert._curves_v2(convert.Reader(struct.pack('<H',2)+bezier(0,(bad,0,1,1))),2)
    def test_invalid_curve_type_fails_closed(self):
        with self.assertRaisesRegex(ValueError,'[Cc]urve'):
            convert._curves_v2(convert.Reader(struct.pack('<HB',2,3)),2)
    def test_writer_cannot_drop_curve_or_frame(self):
        original=convert.writer.write_json_data
        for action in ('curve','frame'):
            def damaged(sk):
                doc=original(sk);frames=doc['animations']['idle']['bones']['root']['translate']
                if action=='curve':frames[0].pop('curve',None)
                else:frames.pop()
                return doc
            with self.subTest(action=action),patch.object(convert.writer,'write_json_data',damaged),self.assertRaisesRegex(ValueError,'[Cc]urve'):
                convert.decode_scsp(fixture_v2(translate(struct.pack('<H',65534))))
    def test_writer_cannot_change_bezier_target(self):
        original=convert.writer.write_json_data
        def damaged(sk):
            doc=original(sk);frames=doc['animations']['idle']['bones']['root']['translate']
            frames[0]['curve']=[.125,.25,.75,.875];frames[1].pop('curve',None)
            return doc
        with patch.object(convert.writer,'write_json_data',damaged),self.assertRaisesRegex(ValueError,'[Cc]urve'):
            convert.decode_scsp(fixture_v2(translate(struct.pack('<H',3)+bezier(1)+bytes([0]))))

class OrderedTranslateTests(unittest.TestCase):
    @staticmethod
    def track(frames, marker=0xffff, bone=0):
        return (struct.pack('<3I', 2, bone, len(frames) * 3)
                + b''.join(struct.pack('<3f', *frame) for frame in frames)
                + struct.pack('<H', marker))

    def test_same_bone_tracks_keep_source_order_times_coordinates_and_curves(self):
        first = self.track([(0, 0, 8), (.5, 0, -4), (1, 0, 0)], 0xfffe)
        later = self.track([(.75, 0, -4)])
        repeated = self.track([(.75, 0, -4)])
        doc, report = convert.decode_scsp(fixture_v2(first + later + repeated, 3))
        animation = doc['animations']['idle']
        self.assertEqual(animation['bones']['root']['translate'], [
            {'time': 0, 'y': 8, 'curve': 'stepped'},
            {'time': .5, 'y': -4, 'curve': 'stepped'}, {'time': 1}])
        self.assertEqual(animation['astralOathTranslateTracks'], {
            'root': [[{'time': .75, 'y': -4}], [{'time': .75, 'y': -4}]]})
        self.assertEqual(report['curveTimelines']['idle']['tracks'], 3)
        self.assertEqual(report['curveTimelines']['idle']['frames'], 5)
        self.assertEqual(report['binaryBytes'], report['consumedBytes'])

    def test_ordered_rotation_preserves_keys_overlays_and_version(self):
        first = struct.pack('<IIIffH', 1, 0, 2, 0, 0, 0xffff)
        later = struct.pack('<IIIffH', 1, 0, 2, .25, 0, 0xffff)
        last = struct.pack('<IIIffffH', 1, 0, 4, .5, 30, .75, 60, 0xfffe)
        doc, report = convert.decode_scsp(fixture_v2(first + later + last, 3))
        clip = doc['animations']['idle']
        self.assertEqual(clip['bones']['root']['rotate'], [{'time': 0, 'angle': 0}])
        self.assertEqual(clip['astralOathRotateTracks']['root'], [
            [{'time': .25, 'angle': 0}],
            [{'time': .5, 'angle': 30, 'curve': 'stepped'}, {'time': .75, 'angle': 60}]])
        self.assertEqual(report['converterVersion'], 'astraloath-scsp/6')
        self.assertEqual(report['curveTimelines']['idle']['tracks'], 3)
        self.assertEqual(report['curveTimelines']['idle']['frames'], 4)
        plain, old = convert.decode_scsp(fixture_v2(first))
        self.assertEqual(old['converterVersion'], 'astraloath-scsp/3')
        self.assertNotIn('astralOathRotateTracks', plain['animations']['idle'])

    def test_repeated_rotation_rejects_invalid_source(self):
        first = struct.pack('<IIIffH', 1, 0, 2, 0, 0, 0xffff)
        for bad in (struct.pack('<IIIffffH', 1, 0, 4, .75, 0, .25, 20, 0xffff),
                    struct.pack('<IIIffH', 1, 0, 2, 0, float('nan'), 0xffff),
                    struct.pack('<IIIffH', 1, 0, 2, -.2, 0, 0xffff),
                    struct.pack('<IIIffH', 1, 1, 2, 0, 0, 0xffff),
                    struct.pack('<IIIffH', 1, 0, 3, 0, 0, 0xffff)):
            with self.subTest(bad=bad), self.assertRaises(ValueError):
                convert.decode_scsp(fixture_v2(first + bad, 2))

    def test_malformed_translate_fails(self):
        invalid_tracks = (self.track([(0, float('nan'), 0)]),
                          self.track([(1, 0, 0), (.5, 0, 0)]),
                          self.track([(0, 0, 0)], bone=1))
        for bad_track in invalid_tracks:
            with self.subTest(track=bad_track), self.assertRaisesRegex(ValueError, 'translate'):
                convert.decode_scsp(fixture_v2(self.track([(0, 0, 0)]) + bad_track, 2))

    def test_standard_translate_omits_extension(self):
        document, _ = convert.decode_scsp(fixture_v2(self.track([(0, 0, 8)])))
        self.assertNotIn('astralOathTranslateTracks', document['animations']['idle'])
