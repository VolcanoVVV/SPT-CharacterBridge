"""Validate the release notices before any archive is opened. No network access."""
from pathlib import Path
import argparse
import hashlib
import zipfile

SDK = Path(__file__).resolve().parents[1]
PREFIX = "CharacterBridge-Licenses/"
MANIFEST = "SHA256SUMS.txt"
ORIGINALS = {
    "Original/UMT-LICENSE.md": "Author/UMT/LICENSE.md",
    "Original/UnityMMDTools-LICENSE.txt": "Author/UnityMMDTools-LICENSE.txt",
    "Original/EZSoftBone-LICENSE.txt": "Unity/Assets/Runtime/EZ/LICENSE.txt",
    "Original/JigglePhysics-LICENSE.md": "Unity/Packages/com.naelstrof.jigglephysics/LICENSE.md",
    "Original/lilToon-LICENSE.txt": "Unity/Assets/lilToon-LICENSE.txt",
    "Original/EndfieldRain-LICENSE.txt": "Unity/Assets/EndfieldRain-LICENSE.txt",
    "Original/Endfield-MIT.txt": "Docs/Endfield-MIT.txt",
}
RAIN = {
    "Original/EndfieldRain/ASSET_LICENSE_BOUNDARY_CN.md": "6306aa05e570c1ab9fe707e8dbf240da06193e50f7ed64476a010676fc3fbffe",
    "Original/EndfieldRain/THIRD_PARTY_NOTICES.md": "9a524cf4538f4d0156e3b10ae26222e51ab019a020d017be8554630e1abc5837",
}


def sha(data):
    return hashlib.sha256(data).hexdigest()


def source_bytes(path):
    # Old working copies may retain CRLF even after switching to eol=lf.
    # Match Git's LF originals, never normalize the pinned distribution copies.
    return path.read_bytes().replace(b"\r\n", b"\n")


def entries(root=SDK, *, sync=False):
    """sync is for a maintainer after manual review, never called by packers."""
    folder = root / PREFIX
    original = root.parent / "LICENSE"
    if not original.is_file():
        original = folder / "LICENSE.md"
    license_text = source_bytes(original)
    if b"GNU GENERAL PUBLIC LICENSE" not in license_text or b"Version 3" not in license_text:
        raise ValueError(original)
    files = {"LICENSE.md": license_text,
             "THIRD_PARTY_NOTICES.md": (folder / "THIRD_PARTY_NOTICES.md").read_bytes()}
    for path, src in ORIGINALS.items():
        files[path] = source_bytes(root / src)
        if b"MIT License" not in files[path] or b"Copyright" not in files[path]:
            raise ValueError(src)
    for path, checksum in RAIN.items():
        files[path] = (folder / path).read_bytes()
        if sha(files[path]) != checksum:
            raise ValueError(path)
    if not all(files.values()):
        raise ValueError("Empty notice")
    files[MANIFEST] = "".join(f"{sha(v)}  {k}\n" for k, v in sorted(files.items())).encode("ascii")
    if sha(files[MANIFEST]).upper() != "112ED77109B856C71471A966F7EFE46FC4F0396D83E7FFA59AE46EC34EEC1155":
        raise ValueError("License inventory changed. Review the original terms and update all pinned manifests.")
    copies = [(folder / name, data) for name, data in files.items()]
    for path, data in copies:
        if sync and (not path.exists() or path.read_bytes() != data):
            path.write_bytes(data)
        if path.read_bytes() != data:
            raise ValueError("License mismatch: " + str(path))
    if {p.relative_to(folder).as_posix() for p in folder.rglob("*") if p.is_file()} != set(files):
        raise ValueError("Unregistered notice in " + str(folder))
    return {PREFIX + k: data for k, data in files.items()}


def include(files):
    notices = entries()
    result = files.copy()
    for name in files:
        if name.replace("\\", "/").casefold().startswith(PREFIX.casefold()):
            if name not in notices or files[name] != notices[name]:
                raise ValueError("Conflicting notice: " + name)
    result.update(notices)
    return result


def verify(archive):
    expected = entries()
    with zipfile.ZipFile(archive) as z:
        names = [s for s in z.namelist() if s.replace("\\", "/").casefold().startswith(PREFIX.casefold()) and not s.endswith("/")]
        if sorted(names) != sorted(expected) or any(z.read(k) != v for k, v in expected.items()):
            raise ValueError(f"Missing, duplicate or modified notices in {archive}")


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("--sync", action="store_true", help="Refresh copies after reviewing the original licenses")
    parser.add_argument("archives", nargs="*", type=Path)
    args = parser.parse_args()
    expected = entries(sync=args.sync)
    for path in args.archives:
        verify(path)
    print("CharacterBridge notices verified:", len(expected), "files,", len(args.archives), "archives")
