"""Bake the active Blender timeline as one independent CharacterBridge action pack."""
import argparse
import io
import json
import math
from pathlib import Path
import re
import struct
import sys
import bpy
from mathutils import Matrix, Vector

root = Path(__file__).resolve().parents[1]
parser = argparse.ArgumentParser(description=__doc__)
parser.add_argument("--pack", required=True)
parser.add_argument("--profile", required=True, help="SDK profile ID, including case")
parser.add_argument("--id", required=True, type=int, choices=range(1, 255), metavar="1..254")
parser.add_argument("--name", required=True)
parser.add_argument("--rig", help="armature object name if several match")
parser.add_argument("--face", help="mesh object with animated *_pose keys")
parser.add_argument("--face-only", action="store_true")
parser.add_argument("--shared", action="store_true", help="target other compatible skeletons")
parser.add_argument("--travel", action="store_true", help="also include horizontal visual translation, total up to 0.5 m")
parser.add_argument("--start", type=int)
parser.add_argument("--end", type=int)
args = parser.parse_args(sys.argv[sys.argv.index("--") + 1:])
if not re.fullmatch("[a-z0-9][a-z0-9_-]{0,47}", args.pack) or not args.name.strip():
    parser.error("Use a lowercase pack slug and a nonempty display name")
if not re.fullmatch("[a-zA-Z0-9]+", args.profile):
    parser.error("Use an SDK profile ID")
if args.face_only and (not args.face or args.travel):
    parser.error("--face-only requires --face and excludes --travel")
dest = root / "ActionPacks" / args.pack
if dest.exists():
    raise FileExistsError(f"Keep existing pack intact. Choose a new slug: {dest}")
profile = json.loads((root / "Profiles" / (args.profile + ".json")).read_text(encoding="utf-8-sig"))
if profile["id"] != args.profile:
    parser.error("Profile ID must match the JSON exactly")
scene = bpy.context.scene
a = scene.frame_start if args.start is None else args.start
b = scene.frame_end if args.end is None else args.end
duration = (b - a) * scene.render.fps_base / scene.render.fps
if not (0 < duration <= 120 and 2 <= b - a + 1 <= 7201):
    parser.error("Select 2..7201 frames and at most 120 seconds")
joints = [] if args.face_only else [j["source"] for j in profile["joints"]]
if not args.face_only:
    rigs = [o for o in scene.objects if o.type == 'ARMATURE' and
            (args.rig is None or o.name == args.rig) and all(n in o.data.bones for n in joints)]
    if len(rigs) != 1 or not 1 <= len(joints) <= 255 or len(set(joints)) != len(joints):
        parser.error("Expected one compatible rig with 1..255 unique mapped bones. Check --rig and profile")
    armature = rigs[0]
    rest = armature.data.bones
keys = {}
if args.face:
    mesh = scene.objects.get(args.face)
    if not mesh or mesh.type != "MESH" or not mesh.data.shape_keys:
        parser.error("--face must name a mesh with shape keys")
    keys = {k.name: k for k in mesh.data.shape_keys.key_blocks if k.name.endswith("_pose") and not k.mute}
    if not keys:
        parser.error("No *_pose shape keys found")
# Same local basis and mapped ancestors as the SDK's export_idle.py.
M = Matrix(((-1,0,0,0),(0,0,1,0),(0,-1,0,0),(0,0,0,1)))
rotation = {n: [] for n in joints}
weights = {n: [] for n in keys}
travel = []
for frame in range(a, b + 1):
    scene.frame_set(frame)
    if joints:
        pose = armature.pose.bones
        for n in joints:
            parent = rest[n].parent
            base = parent
            while base and base.name not in rotation:
                base = base.parent
            local = parent.matrix_local.inverted() if parent else Matrix.Identity(4)
            if base:
                local = local @ base.matrix_local @ pose[base.name].matrix.inverted()
            q = (M @ local @ pose[n].matrix @ M.transposed()).to_quaternion().normalized()
            if rotation[n] and rotation[n][-1].dot(q) < 0:
                q.negate()
            rotation[n].append(q)
        travel.append((M @ pose[profile["root"]].matrix).translation.copy())
    for name, key in keys.items():
        if not math.isfinite(key.value) or not -0.0001 <= key.value <= 1.0001:
            raise ValueError(f"Shape key out of range at {frame}: {name}")
        weights[name].append(max(0, min(100, key.value * 100)))
weights = {n: v for n, v in weights.items() if max(v) > 0.0001}
if args.face and not 1 <= len(weights) <= 255:
    parser.error("Expected 1..255 active *_pose keys in the selected range")
travel = [v - travel[0] for v in travel]
if travel and not args.travel:
    low, high = min(v.y for v in travel), max(v.y for v in travel)
    center = (low + high) * .5 if max(-low, high) > .5 else 0
    if high - low > 1:
        print("WARNING: vertical range exceeds 1 m. Using client foot support without airborne height.")
        travel = []
    elif high - low <= 1e-6:
        travel = []
    else:
        travel = [Vector((0, v.y - center, 0)) for v in travel]
        if center:
            print("WARNING: vertical track recentered. Requires CharacterBridge 0.8.3 or newer.")
if travel and max(v.length for v in travel) > 0.5:
    parser.error("Root travel exceeds 0.5 m. Omit --travel for an in-place action")
buf = io.BytesIO()
def put(text):
    raw = text.encode("utf-8")
    count = len(raw)
    while count >= 128:
        buf.write(bytes([(count & 127) | 128]))
        count >>= 7
    buf.write(bytes([count]) + raw)
buf.write(b"TCB1\x01")
put(args.pack)
buf.write(struct.pack("<fiBB", duration, b-a+1, len(rotation), len(weights)))
for n, values in rotation.items():
    put(n)
    for q in values:
        buf.write(struct.pack("<ffff", q.x, q.y, q.z, q.w))
for n, values in weights.items():
    put(n)
    buf.write(struct.pack(f"<{len(values)}f", *values))
for v in travel:
    buf.write(struct.pack("<fff", *v))
info = {"profile": "*" if args.shared else args.profile, "items": [
    {"id": args.id, "name": args.name, "clip": args.pack, "icon": "idle" if args.face_only else "dance"}]}
dest.mkdir(parents=True, exist_ok=False)
(dest / (args.pack + ".motion")).write_bytes(buf.getvalue())
(dest / "Emotes.json").write_text(json.dumps(info, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
print("CB EXPORT PASS", dest, b-a+1, "frames", len(rotation), "bones", len(weights), "shapes")
