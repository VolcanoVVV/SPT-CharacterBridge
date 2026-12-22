"""Validate offline host meshes before handing them to the Unity importer.

The extended format is for role-owned exporters. Its extra color and mask
attributes must never be interpreted as bone indices by StarterHost.
"""
import argparse
import hashlib
import json
import math
from pathlib import Path
import struct

HEADER = struct.Struct("<ii")
BASE = struct.Struct("<10f4i4f")
EXTENDED = struct.Struct("<16f4i4f")
TRIANGLE = struct.Struct("<4i")
REST = struct.Struct("<6f")
PARTS = ("head", "top", "bottom", "hands")


def normalize(data, bones, slots, *, hands=False, extended=False, legacy_rest=False):
    if min(bones, slots) < 1 or len(data) < HEADER.size:
        raise ValueError("Missing skeleton, material slots or mesh header")
    if legacy_rest and (extended or not hands):
        raise ValueError("The untagged rest stream belongs to standard hands only")
    vertices, triangles = HEADER.unpack_from(data)
    row = EXTENDED if extended else BASE
    first = HEADER.size + vertices * row.size
    end = first + triangles * TRIANGLE.size
    if min(vertices, triangles) < 1 or end > len(data):
        raise ValueError("Bad vertex/triangle counts or truncated mesh")
    header = struct.pack("<4si", b"CBH1", vertices)
    rest = memoryview(data)[end:]
    if legacy_rest:
        if len(rest) != vertices * REST.size:
            raise ValueError("Expected exactly one untagged position/normal pair per vertex")
    elif rest:
        if not hands or extended or len(rest) != len(header) + vertices * REST.size or rest[:8] != header:
            raise ValueError("Unexpected data or invalid CBH1 header")
        rest = rest[8:]
    for index, values in enumerate(row.iter_unpack(memoryview(data)[8:first])):
        if not all(map(math.isfinite, values)):
            raise ValueError(f"Non-finite vertex {index}")
        indices, weights = values[-8:-4], values[-4:]
        if min(indices) < 0 or max(indices) >= bones:
            raise ValueError(f"Bone index outside skeleton at vertex {index}")
        if min(weights) < 0 or abs(sum(weights) - 1) > 0.0001:
            raise ValueError(f"Invalid skin weights at vertex {index}")
    for index, (slot, a, b, c) in enumerate(TRIANGLE.iter_unpack(memoryview(data)[first:end])):
        if not 0 <= slot < slots or min(a, b, c) < 0 or max(a, b, c) >= vertices:
            raise ValueError(f"Invalid material or vertex at triangle {index}")
    for index, frame in enumerate(REST.iter_unpack(rest)):
        if not all(map(math.isfinite, frame)):
            raise ValueError(f"Non-finite rest vertex {index}")
    output = data[:end] + header + data[end:] if legacy_rest else data
    return output, dict(vertices=vertices, triangles=triangles, stride=row.size,
                        restVertices=len(rest) // REST.size,
                        restSHA256=hashlib.sha256(rest).hexdigest() if rest else None,
                        sourceSHA256=hashlib.sha256(data).hexdigest(),
                        outputSHA256=hashlib.sha256(output).hexdigest())


def prepare(source, target, author, slots, extended=False, legacy_rest=False):
    if extended and legacy_rest:
        raise ValueError("Incompatible mesh formats")
    report = {}
    for part in PARTS:
        table = "hand" if part == "hands" else "upper"
        paths = (author / (table + ".paths")).read_text(encoding="utf-8-sig").splitlines()
        if not paths or any(not p for p in paths) or len(set(paths)) != len(paths):
            raise ValueError(f"Invalid {table} path table")
        name = part + ".meshdata"
        data = (source / name).read_bytes()
        output, report[part] = normalize(data, len(paths), slots, hands=part == "hands",
                                         extended=extended, legacy_rest=legacy_rest and part == "hands")
        with (target / name).open("xb") as file:
            file.write(output)
        if hashlib.sha256((target / name).read_bytes()).hexdigest() != report[part]["outputSHA256"]:
            raise IOError(f"Mesh copy failed: {name}")
    with (target / "host-meshes.json").open("x", encoding="utf-8") as file:
        json.dump(report, file, indent=2)
    for part, info in report.items():
        print(f"{part} vertices={info['vertices']} triangles={info['triangles']} "
              f"stride={info['stride']} rest={info['restVertices']}")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("source", type=Path)
    parser.add_argument("target", type=Path)
    parser.add_argument("author", type=Path)
    parser.add_argument("slots", type=int)
    layout = parser.add_mutually_exclusive_group()
    layout.add_argument("--legacy-rest", action="store_true")
    layout.add_argument("--extended", action="store_true")
    prepare(**vars(parser.parse_args()))
