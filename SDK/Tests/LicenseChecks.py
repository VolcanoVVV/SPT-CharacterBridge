"""Offline smoke tests. All mutation tests use in-memory archives or isolated fixtures."""
import importlib.util
import io
import json
from pathlib import Path
import sys
import tempfile
import unittest
import zipfile

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT / "Tools"))
import cb_licenses as nc


def archive(entries):
    blob = io.BytesIO()
    with zipfile.ZipFile(blob, "w") as out:
        for path, data in entries:
            out.writestr(path, data)
    return blob


class NoticeTests(unittest.TestCase):
    def test_raw(self):
        notices = nc.entries()
        for name, src in nc.ORIGINALS.items():
            self.assertEqual(notices[nc.PREFIX + name], nc.source_bytes(ROOT / src))
        self.assertEqual(notices[nc.PREFIX + "LICENSE.md"], nc.source_bytes(ROOT.parent / "LICENSE"))

    def test_legacy_checkout(self):
        with tempfile.TemporaryDirectory() as temp:
            stage = Path(temp) / "SDK"
            for path in [*nc.ORIGINALS.values(), *nc.entries()]:
                target = stage / path
                target.parent.mkdir(exist_ok=True, parents=True)
                data = (ROOT / path).read_bytes()
                if path in nc.ORIGINALS.values():
                    data = nc.source_bytes(ROOT / path).replace(b"\n", b"\r\n", 1)
                target.write_bytes(data)
            (stage.parent / "LICENSE").write_bytes(nc.source_bytes(ROOT.parent / "LICENSE").replace(b"\n", b"\r\n"))
            self.assertEqual(nc.entries(stage), nc.entries())
            # Distribution copies still have to match exactly.
            pinned = stage / nc.PREFIX / "LICENSE.md"
            pinned.write_bytes(pinned.read_bytes().replace(b"\n", b"\r\n"))
            with self.assertRaises(ValueError):
                nc.entries(stage)

    def test_archive(self):
        source = {"data.bundle": b"role"}
        files = nc.include(source)
        self.assertEqual(source, {"data.bundle": b"role"})
        self.assertEqual(nc.include(files), files)
        nc.verify(archive(files.items()))
        for key in nc.entries():
            missing = files.copy()
            missing.pop(key)
            with self.assertRaises(ValueError):
                nc.verify(archive(missing.items()))
            changed = dict(files, **{key: b"modified"})
            with self.assertRaises(ValueError):
                nc.include(changed)
            with self.assertRaises(ValueError):
                nc.verify(archive(changed.items()))
        with self.assertRaises(ValueError):
            nc.verify(archive([*files.items(), (key.lower(), b"collision")]))

    def test_source(self):
        with tempfile.TemporaryDirectory() as temp:
            stage = Path(temp)
            for path in [*nc.ORIGINALS.values(), *nc.entries()]:
                target = stage / path
                target.parent.mkdir(exist_ok=True, parents=True)
                target.write_bytes((ROOT / path).read_bytes())
            self.assertEqual(nc.entries(stage), nc.entries())
            target = stage / nc.ORIGINALS["Original/Endfield-MIT.txt"]
            target.write_bytes(target.read_bytes() + b"bad")
            with self.assertRaises(ValueError):
                nc.entries(stage)
            target.unlink()
            with self.assertRaises(FileNotFoundError):
                nc.entries(stage)

    def test_actions(self):
        spec = importlib.util.spec_from_file_location("test_actions", ROOT / "Tools/UEAnim/pack.py")
        actions = importlib.util.module_from_spec(spec)
        spec.loader.exec_module(actions)
        with tempfile.TemporaryDirectory() as td:
            actions.HERE = Path(td)
            (actions.HERE / "Builder.zip").write_bytes(archive(nc.entries().items()).getvalue())
            prefix = "SPT_Runtime/user/mods/CB-Actions-sample/"
            key = "characterbridge/actions/cb-actions-sample.bundle"
            assets = {prefix + "bundles.json": json.dumps({"manifest": [{"key": key}]}).encode(),
                      prefix + "CB-Actions-sample.dll": b"metadata", prefix + "bundles/" + key: b"example"}
            path = actions.HERE / "test.zip"
            out = actions.HERE / "Output"
            out.mkdir()
            for files in (assets, nc.include(assets)):
                path.write_bytes(archive(files.items()).getvalue())
                actions.publish(path, out, "sample")
                nc.verify(out / path.name)
                with zipfile.ZipFile(out / path.name) as z:
                    self.assertEqual({k: z.read(k) for k in z.namelist()}, nc.include(assets))
            for bad in (nc.PREFIX + "LICENSE.md", "unlisted.dll"):
                path.write_bytes(archive([*assets.items(), (bad, b"bad")]).getvalue())
                with self.assertRaises(ValueError):
                    actions.publish(path, out, "sample")


if __name__ == "__main__":
    unittest.main(verbosity=2)
