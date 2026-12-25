"""Run with python -B SDK/Tests/TestSemantics.py. No Blender or game needed."""
import sys
import unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / 'Author'))
import semantics as s


class SemanticTests(unittest.TestCase):
    def test_mixed_sources(self):
        labels = ['mixamorig:LeftArm', 'right_lower_arm', '左親指０', '左親指１',
                  'LeftIndexProximal', 'RightHandPinky3', '左目', 'Eye_R', 'Hips']
        rows = [(k, (), -1) for k in labels]
        parents, mapping, eyes, clashes = s.skeleton(rows)
        self.assertEqual(len(parents), 52)
        self.assertEqual([mapping[k] for k in ('upperarm_l', 'lowerarm_r', 'thumb_01_l',
                          'thumb_02_l', 'index_01_l', 'pinky_03_r')], list(range(6)))
        self.assertEqual(eyes, [6, 7])
        self.assertEqual(clashes, {})
        self.assertEqual([b[0] for b in rows], labels)

    def test_order_by_parent(self):
        rows = [('上半身', (), -1), ('上半身3', (), 0), ('上半身2', (), 1)]
        def standard(label):
            return {'上半身2':'Chest', '上半身3':'UpperChest'}.get(label, '')
        bones = s.skeleton(rows, standard)[1]
        self.assertEqual([bones['spine_03'], bones['spine_05']], [1, 2])
        self.assertIsNone(s.skeleton([rows[0], ('上半身2', (), 0)], standard)[1]['spine_03'])

    def test_ambiguous(self):
        _, m, eyes, conflicts = s.skeleton([('HEAD', (), -1), ('Head', (), -1)])
        self.assertIsNone(m['head'])
        self.assertEqual(conflicts, {'head':[0,1]})
        self.assertEqual(eyes, [-1,-1])

    def test_vowels(self):
        labels = ['あ','mouthI','う','Ｅ','Mouth_O','まばたき','笑い','口角上げ','口角上げ']
        data = [dict(id=i, type=1, name=k, en='') for i,k in enumerate(labels)]
        errors = {}
        mapped = s.expressions(data, errors)
        self.assertEqual([mapped[k] for k in ('jaw_open_pose','mouth_i','mouth_u','mouth_e','mouth_o')], labels[:5])
        self.assertEqual(mapped['L_blink_pose'], mapped['R_blink_pose'])
        self.assertEqual(mapped['smile_pose'], '')
        self.assertEqual(errors['smile_pose'], [7,8])

    def test_bad_sources(self):
        conf = dict(bones={'head':0, 'spine_03':None}, morphs={'mouth_i':'test'})
        morph = dict(name='test', type=1)
        for row in [[], [(0,0,0,0)], [(0,float('nan'),0,0)], [(1,1,0,0)]]:
            morph['rows'] = row
            self.assertTrue(s.inspect(conf, [()], [morph], 1))
        morph['rows'] = [(0,.1,0,0)]
        self.assertEqual(s.inspect(conf, [()], [morph], 1), [])
        conf['bones'].update(hand_l=0, hand_r=-1)
        self.assertEqual(len(s.inspect(conf, [()], [morph], 1)), 2)


if __name__ == '__main__':
    unittest.main()
