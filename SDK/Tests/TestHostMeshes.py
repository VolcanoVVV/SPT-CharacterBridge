import math
import struct
import sys
import unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "Tools"))
import HostMeshes as host
import DisplayMesh as display


def mesh(extended=False, *, bone=0, weight=1.0, slot=0, last=2):
    attrs = 16 if extended else 10
    row = struct.pack(f"<{attrs}f4i4f", *([0.0] * attrs), bone, 0, 0, 0, weight, 0, 0, 0)
    return struct.pack("<ii", 3, 1) + row * 3 + struct.pack("<4i", slot, 0, 1, last)


class MeshTests(unittest.TestCase):
    def test_standard_or_extended(self):
        for extended in False, True:
            source = mesh(extended)
            result, report = host.normalize(source, 1, 1, extended=extended)
            self.assertEqual(result, source)
            self.assertEqual(report["stride"], 96 if extended else 72)
            self.assertRaises(ValueError, host.normalize, source, 1, 1, extended=not extended)
            self.assertRaises(ValueError, host.normalize, source[:-1], 1, 1, extended=extended)

    def test_rest_conversion(self):
        base = mesh()
        rest = struct.pack("<6f", 1, 2, 3, 0, 1, 0) * 3
        raw = base + rest
        modern = base + b"CBH1" + struct.pack("<i", 3) + rest
        data, report = host.normalize(raw, 1, 1, hands=True, legacy_rest=True)
        self.assertEqual(data, modern)
        self.assertEqual(report["restVertices"], 3)
        self.assertEqual(host.normalize(data, 1, 1, hands=True)[0], modern)
        self.assertRaises(ValueError, host.normalize, data, 1, 1, hands=True, legacy_rest=True)
        self.assertRaises(ValueError, host.normalize, raw, 1, 1, hands=True)
        self.assertRaises(ValueError, host.normalize, data, 1, 1)
        for broken in (raw[:-1], raw + b"x", raw[:-4] + struct.pack("<f", math.nan)):
            self.assertRaises(ValueError, host.normalize, broken, 1, 1, hands=True, legacy_rest=True)
        for broken in (modern.replace(b"CBH1", b"CBH2"), base + b"CBH1" + struct.pack("<i", 2) + rest):
            self.assertRaises(ValueError, host.normalize, broken, 1, 1, hands=True)

    def test_bad_geometry(self):
        for extended in False, True:
            for args in (dict(bone=-1), dict(bone=1), dict(weight=0.75), dict(weight=math.inf),
                         dict(weight=-1), dict(slot=1), dict(last=3), dict(last=-1)):
                with self.subTest(layout=extended, **args):
                    self.assertRaises(ValueError, host.normalize, mesh(extended, **args),
                                      1, 1, extended=extended)
        for data in (b"", struct.pack("<ii", 2**31 - 1, 1), struct.pack("<ii", -1, 1)):
            self.assertRaises(ValueError, host.normalize, data, 1, 1)


class DisplayTests(unittest.TestCase):
    def setUp(self):
        self.source = dict(bones=[dict(name="root", p=[0, 0, 0], q=[0, 0, 0, 1], parent=-1)],
                           points=2, materials=[{}], shapes=["blink"], triangles=1)
        self.row = struct.pack("<14fBif", *([0.0] * 14), 1, 0, 1.0)
        self.base = struct.pack("<Ii", 0x43423031, 3)
        self.indices = struct.pack("<4i", 3, 0, 1, 2)
        self.shapes = bytes(36)
        self.data = self.base + self.row * 3 + self.indices + self.shapes

    def test_binary_vertex_count(self):
        info = display.inspect(self.data, self.source)
        self.assertEqual((info["vertices"], info["points"], info["blendShapes"]), (3, 2, 1))

    def test_inconsistent_streams(self):
        prefix = self.base + self.row * 3
        for data in (self.data[1:], self.data[:-1], self.data + b"x",
                     self.data[:-4] + struct.pack("<f", math.nan),
                     prefix + struct.pack("<4i", 3, 0, 1, 3) + self.shapes,
                     self.base + self.row[:-8] + struct.pack("<if", 1, 1) + self.row * 2 + self.indices + self.shapes,
                     self.base + self.row[:-4] + struct.pack("<f", 0.5) + self.row * 2 + self.indices + self.shapes):
            self.assertRaises(ValueError, display.inspect, data, self.source)
        for parent in (0, 1, -2):
            self.source["bones"][0]["parent"] = parent
            self.assertRaises(ValueError, display.inspect, self.data, self.source)


if __name__ == "__main__":
    unittest.main()
