"""Measure imported bind poses. Never edit a profile or assume the topmost vertex is the skull."""
import argparse
import csv
import json
import math
import struct
import sys
from pathlib import Path

def read(path):
    return json.loads(path.read_text(encoding='utf-8-sig'))

def soles(path, bones, count):
    foot = {side: {i for i, b in enumerate(bones)
                   if b['name'].lower() in ('foot_'+side, 'ball_'+side, 'toe_'+side)}
            for side in ('l','r')}
    samples = {k: [] for k in foot}
    vertex, influence = struct.Struct('<14fB'), struct.Struct('<if')
    top = -math.inf
    with path.open('rb') as f:
        magic, vertices = struct.unpack('<ii', f.read(8))
        if magic != 0x43423031 or not 0 < vertices <= path.stat().st_size // vertex.size:
            raise ValueError(f'不支持的 source.bin 文件头，位置 {path}')
        for _ in range(vertices):
            v = vertex.unpack(f.read(vertex.size))
            y = v[1]
            if not math.isfinite(y):
                raise ValueError('顶点数据无效')
            top = max(top,y)
            weights = list(influence.iter_unpack(f.read(influence.size*v[-1])))
            if len(weights)!=v[-1] or any(not 0<=i<len(bones) for i,_ in weights) or abs(sum(w for _,w in weights)-1)>.001:
                raise ValueError(f'顶点权重无效，位置 {path}')
            for side, group in foot.items():
                if sum(w for i,w in weights if i in group) >= .5:
                    samples[side].append(y)
    # Suppress isolated points while keeping soles and heels. Flag uneven feet.
    values = [sorted(a)[int((len(a)-1)*.01)] for a in samples.values() if len(a)>=20]
    if len(values)!=2:
        raise ValueError(f'请手动复核脚部权重，位置 {path}')
    return min(values),top,abs(values[0]-values[1]),vertices!=count

def measure(path, target_eye=None, crown=None, target_height=None):
    data = read(path)
    project, role = path.parents[2], path.parent.name
    profile = read(project/'Profiles'/(role+'.json'))
    factor = float(profile['scale'])
    bones = data['bones']
    coords = {b['name'].lower(): b['p'] for b in bones}
    floor,top,delta,mismatch = soles(path.with_suffix('.bin'), bones, data['points'])
    def pair(k):
        pts = [coords.get(k+'_'+side,coords.get(side+'_'+k)) for side in ('l','r')]
        if None in pts:
            return None
        return (pts[0][1]+pts[1][1])*.5
    def height(y):
        return (y-floor)*100*factor if y is not None else None
    def rounded(v):
        return '' if v is None else round(v,2)
    eye = height(pair('eye'))
    shoulder = height(pair('upperarm'))
    note = ['check metadata vertex count'] if mismatch else []
    if delta*factor>.02:
        note.append('check foot levels')
    if eye is None or shoulder is None or not shoulder<eye<height(top):
        note.append('check eye mapping')
    scale = None
    if target_eye is not None:
        if note:
            raise ValueError(f'{role} 需要人工复核定位点')
        scale = target_eye/eye
    if target_height is not None:
        if crown is None or crown<=floor or crown>top or (eye and height(crown)<=eye):
            raise ValueError('请提供原模型头顶的 Y 坐标（米），需在眼睛之上且位于网格内')
        scale = target_height/height(crown)
    mapping = project/'Mapping.json'
    author = None
    if scale is not None and mapping.exists() and factor==1:
        unit = read(mapping).get('scale')
        if unit:
            author = round(float(unit)*scale,7)
    return dict(project=project.name,role=role,profile_scale=factor,sole_y_m=round(floor,5),
                foot_gap_cm=rounded(delta*factor*100),shoulder_cm=rounded(shoulder),eye_cm=rounded(eye),
                mesh_top_cm=rounded(height(top)),crown_cm=rounded(height(crown)),
                uniform_multiplier='' if scale is None else round(scale,6),
                proposed_mapping_scale='' if author is None else author,
                review=', '.join(note))

def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('root',type=Path,nargs='+',help='One project or a parent of projects')
    parser.add_argument('--csv',type=Path)
    mode=parser.add_mutually_exclusive_group()
    mode.add_argument('--eye-cm',type=float,help='Desired shod eye level')
    mode.add_argument('--height-cm',type=float,help='Desired height in matching footwear, excluding hair')
    parser.add_argument('--crown-y-m',type=float,help='Manual skull crown landmark, source coordinates')
    a=parser.parse_args()
    files=sorted({p for root in a.root for p in (sorted(root.glob('Input/*/source.json')) or sorted(root.glob('*/Input/*/source.json')))})
    if not files:
        parser.error('No Input/<id>/source.json found')
    if any(x is not None and (not math.isfinite(x) or x<=0) for x in [a.eye_cm,a.height_cm,a.crown_y_m]):
        parser.error('Measurements must be finite and positive')
    if (a.eye_cm or a.height_cm or a.crown_y_m) and len(files)!=1:
        parser.error('Set a target for one project at a time')
    if bool(a.height_cm)!=bool(a.crown_y_m):
        parser.error('Use --height-cm and --crown-y-m together')
    rows=[measure(p,a.eye_cm,a.crown_y_m,a.height_cm) for p in files]
    if a.csv and a.csv.suffix.lower()!='.csv':
        parser.error('Use a .csv output path')
    out=a.csv.open('w',encoding='utf-8-sig',newline='') if a.csv else sys.stdout
    try:
        writer=csv.DictWriter(out,fieldnames=rows[0].keys(),lineterminator='\n')
        writer.writeheader()
        writer.writerows(rows)
    finally:
        if a.csv:
            out.close()
if __name__=='__main__':
    main()
