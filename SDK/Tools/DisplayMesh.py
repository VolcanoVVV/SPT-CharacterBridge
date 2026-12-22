"""Read the same stream as BuildBridge.MakeMesh without launching the Editor."""
import argparse
import hashlib
import json
import math
import mmap
import struct
from pathlib import Path

HEADER = struct.Struct("<Ii")
VERTEX = struct.Struct("<14fB")
WEIGHT = struct.Struct("<if")
INDEX = struct.Struct("<i")


def check_skeleton(bones):
    if not bones:
        raise ValueError("Missing display skeleton")
    seen = set()
    for start, bone in enumerate(bones):
        p, q = bone["p"], bone["q"]
        if (len(p) != 3 or len(q) != 4 or not all(map(math.isfinite, p + q))
                or not any(q) or not bone["name"]):
            raise ValueError(f"Invalid transform at bone {start}")
        chain = set()
        index = start
        while index != -1 and index not in seen:
            if not 0 <= index < len(bones) or index in chain:
                raise ValueError(f"Invalid parent chain at bone {start}")
            chain.add(index)
            index = bones[index]["parent"]
        seen.update(chain)


def inspect(data, source):
    bones = source["bones"]
    check_skeleton(bones)
    materials, shapes = source["materials"], source["shapes"]
    if not materials or not 0 < source["triangles"] or len(set(shapes)) != len(shapes):
        raise ValueError("Invalid display material, triangle or blend shape table")
    if len(data) < HEADER.size:
        raise ValueError("Missing display mesh header")
    magic, count = HEADER.unpack_from(data)
    # Older Blender exports report source points before splitting UV seams.
    # BuildBridge uses the serialized vertex count for all vertex streams.
    if magic != 0x43423031 or count <= 0:
        raise ValueError("Invalid display mesh header")
    offset = HEADER.size
    max_weights = 0
    for index in range(count):
        if offset + VERTEX.size > len(data):
            raise ValueError("Truncated display vertex")
        *values, n = VERTEX.unpack_from(data, offset)
        offset += VERTEX.size
        if not all(map(math.isfinite, values)) or not n or offset + n * WEIGHT.size > len(data):
            raise ValueError(f"Invalid vertex {index}")
        total = 0
        for _ in range(n):
            bone, weight = WEIGHT.unpack_from(data, offset)
            offset += WEIGHT.size
            if not 0 <= bone < len(bones) or not math.isfinite(weight) or weight < 0:
                raise ValueError(f"Invalid influence at vertex {index}")
            total += weight
        max_weights = max(max_weights, n)
        if abs(total - 1) >= 0.0001:
            raise ValueError(f"Invalid total weight at vertex {index}")
    triangles = 0
    for slot in range(len(materials)):
        if offset + INDEX.size > len(data):
            raise ValueError("Missing display indices")
        n, = INDEX.unpack_from(data, offset)
        offset += INDEX.size
        if n < 0 or n % 3 or offset + n * INDEX.size > len(data):
            raise ValueError(f"Invalid index count for material {slot}")
        for _ in range(n):
            vertex, = INDEX.unpack_from(data, offset)
            offset += INDEX.size
            if not 0 <= vertex < count:
                raise ValueError(f"Index outside display mesh for material {slot}")
        triangles += n // 3
    if triangles != source["triangles"] or len(data) - offset != len(shapes) * count * 12:
        raise ValueError("Display triangle or blend shape stream length mismatch")
    # Scan large delta streams in bounded chunks without creating per-shape arrays.
    while offset < len(data):
        chunk = data[offset:offset + 65536]
        if not all(math.isfinite(value) for value, in struct.iter_unpack("<f", chunk)):
            raise ValueError("Non-finite blend shape delta")
        offset += len(chunk)
    return dict(vertices=count, points=source.get("points"), triangles=triangles, bones=len(bones),
                blendShapes=len(shapes), slots=len(materials), maxWeights=max_weights,
                sha256=hashlib.sha256(data).hexdigest())


def validate(folder):
    source = json.loads((folder / "source.json").read_text(encoding="utf-8-sig"))
    with (folder / "source.bin").open("rb") as stream:
        with mmap.mmap(stream.fileno(), 0, access=mmap.ACCESS_READ) as data:
            return inspect(data, source)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("folder", type=Path)
    report = validate(parser.parse_args().folder)
    print(json.dumps(report, indent=2))
