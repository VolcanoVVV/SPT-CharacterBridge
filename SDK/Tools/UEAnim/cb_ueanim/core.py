"""Convert one UEAnim into paired Blender Actions and CharacterBridge TCB1 data."""
import json
import math
import re
import struct
import tempfile
from pathlib import Path

import bpy
import numpy as np
from bpy_extras import anim_utils
from mathutils import Matrix, Quaternion, Vector
from .reader import read

HERE = Path(__file__).resolve().parent
BASIS = Matrix(((-1,0,0,0),(0,0,1,0),(0,-1,0,0),(0,0,0,1)))


def load(path):
    return Path(path).read_text(encoding='utf-8-sig')


def dump(obj):
    return json.dumps(obj, ensure_ascii=False, indent=2, allow_nan=False)+'\n'


def target(scene, active):
    if active and active.type == 'MESH':
        active = active.find_armature()
    arms = [o for o in scene.objects if o.type=='ARMATURE' and 'pelvis' in o.data.bones]
    if active not in arms and len(arms)!=1:
        raise ValueError('请打开目标角色的 .blend 并选中骨架')
    rig = active if active in arms else arms[0]
    meshes = [o for o in scene.objects if o.type=='MESH' and o.find_armature()==rig]
    if not meshes:
        raise ValueError('未找到绑定到该骨架的角色网格')
    mesh = max(meshes,key=lambda m:len(m.data.shape_keys.key_blocks) if m.data.shape_keys else 0)
    if 'orig_quat' not in rig.data.bones['pelvis']:
        raise ValueError('骨架缺少 UEFormat 绑定姿态，请使用 Fortnite Porting 导入的原始角色')
    return rig,mesh


def preview(rig, mesh, name):
    # Work on isolated datablocks, including the Key ID holding the face action.
    scene = bpy.data.scenes.new('CB · '+name)
    a = rig.copy()
    a.data = rig.data.copy()
    a.animation_data_clear()
    scene.collection.objects.link(a)
    a.parent = None
    a.matrix_world = Matrix.Identity(4)
    a.hide_viewport = False
    a.show_in_front = False
    a.hide_set(True,view_layer=scene.view_layers[0])
    a.data.display_type = 'WIRE'
    for pb in a.pose.bones:
        pb.rotation_mode = 'QUATERNION'
        pb.matrix_basis = Matrix.Identity(4)
    obj = mesh.copy()
    obj.data = mesh.data.copy()
    obj.animation_data_clear()
    obj.parent = a
    obj.matrix_parent_inverse = Matrix.Identity(4)
    obj.matrix_basis = Matrix.Identity(4)
    obj.hide_viewport = False
    for mod in obj.modifiers:
        if mod.type=='ARMATURE' and mod.object==rig:
            mod.object = a
    scene.collection.objects.link(obj)
    keys = obj.data.shape_keys
    if keys:
        keys.animation_data_clear()
        for k in keys.key_blocks:
            k.value = 0
    scene.view_layers[0].objects.active = obj
    return scene,a,keys


def action(owner, name):
    act = bpy.data.actions.new(name)
    slot = act.slots.new(id_type=owner.id_type, name=name)
    ad = owner.animation_data_create()
    ad.action = act
    ad.action_slot = slot
    act.asset_mark()
    act.asset_data.tags.new('CharacterBridge')
    return anim_utils.action_ensure_channelbag_for_slot(act,slot)


def channel(bag,path,cols):
    if not cols:
        return
    for i in range(len(cols[0])-1):
        fc = bag.fcurves.new(path,index=i)
        fc.keyframe_points.add(len(cols))
        fc.keyframe_points.foreach_set('co',[x for row in cols for x in (row[0]+1,row[i+1])])
        for pt in fc.keyframe_points:
            pt.interpolation='LINEAR'
        fc.update()


def animate(rig,name,tracks,n,indices):
    bag = action(rig,name)
    for pb in rig.pose.bones:
        bone = pb.bone
        row = tracks.get(pb.name.casefold())
        if not row or pb.name=='faceAttach' or any(p.name=='faceAttach' for p in pb.parent_recursive):
            continue
        loc,rot,scale = row
        origin = Vector(bone.get('orig_loc',(0,0,0)))
        bind = Quaternion(bone.get('orig_quat',(1,0,0,0)))
        post = Quaternion(bone.get('post_quat',(1,0,0,0)))
        inv = post.conjugated()
        def remap(rows):
            if not rows or indices is None or len(rows)==1:
                return rows
            seq=np.array(rows,dtype=float)
            vals=[np.interp(indices,seq[:,0],col) for col in seq.T[1:]]
            return list(zip(range(n),*vals))
        xyz = [(f,*(inv@(Vector((x,-y,z))*.01-origin))) for f,x,y,z in loc]
        channel(bag,pb.path_from_id('location'),remap(xyz))
        channel(bag,pb.path_from_id('scale'),remap(scale))
        quats = []
        prev = None
        for f,x,y,z,w in rot:
            q = inv @ Quaternion((-w,x,-y,z)) @ bind @ post
            if q.magnitude < .01:
                raise ValueError('无效旋转 '+pb.name)
            q.normalize()
            if prev is not None and prev.dot(q)<0:
                q.negate()
            quats.append((f,*q))
            prev = q
        channel(bag,pb.path_from_id('rotation_quaternion'),remap(quats))


def facial(keys,name,curves,n,report,indices):
    available = {k.name.casefold():k.name for k in keys.key_blocks if k.name.endswith('_pose')} if keys else {}
    aliases = json.loads(load(HERE/'aliases.json'))
    weights = {}
    skipped, remapped = [], {}
    for src,points in curves.items():
        dst = available.get(src)
        if dst is None and src in aliases:
            dst = available.get(aliases[src].casefold())
            if dst:
                remapped[src]=dst
        if not dst or not points:
            skipped.append(src)
            continue
        # Dense UE curves can end at N while the rotation keys end at N-1.
        # Their sample order is authoritative. Sparse curves retain their timing.
        times = [f for f,v in points]
        if len(points)==n and times[0]==0 and times[-1] in (n,n-1):
            times = range(n)
        elif times[-1]==n:
            times = [f*(n-1)/n for f in times]
        vals = np.interp(np.arange(n),times,[v for f,v in points]).clip(0,1)
        if indices is not None:
            vals = vals[indices]
        weights[dst] = np.maximum(weights.get(dst,0),vals)
    if weights:
        bag=action(keys,name+'_Face')
        for dst,vs in weights.items():
            channel(bag,keys.key_blocks[dst].path_from_id('value'),list(enumerate(vs)))
    report.update(source_curves=len(curves),matched=len(weights),unmatched=skipped,aliases=remapped,
                  dynamic=sum(float(np.ptp(v))>.001 for v in weights.values()),
                  constant=[k for k,v in weights.items() if np.ptp(v)<=.001])
    if not report['dynamic']:
        report['warnings'].append('未检测到动态表情，请核对曲线和目标角色形态键')
    if remapped:
        report['warnings'].append('使用了近似表情映射，详见 aliases')
    return {k:v*100 for k,v in weights.items()}


def sample(scene,rig,n,names,root,report,in_place):
    # Collapse non-driven ancestors into the next mapped joint, as in export_idle.py.
    rotations = {k:[] for k in names}
    bindings = []
    for k in names:
        parent = rig.data.bones[k].parent
        base = parent
        while base and base.name not in rotations:
            base = base.parent
        mat = parent.matrix_local.inverted() if parent else Matrix.Identity(4)
        if base:
            mat = mat @ base.matrix_local
        bindings.append((k,mat,base.name if base else None))
    roots=[]
    for f in range(1,n+1):
        scene.frame_set(f)
        pose = rig.pose.bones
        for k,mat,base in bindings:
            local = mat@pose[base].matrix.inverted() if base else mat
            q = (BASIS @ local @ pose[k].matrix @ BASIS.transposed()).to_quaternion().normalized()
            seq=rotations[k]
            if seq and seq[-1].dot(q)<0:
                q.negate()
            seq.append(q)
        roots.append((BASIS@pose[root].matrix).translation.copy())
    scene.frame_set(1)
    travel = [v-roots[0] for v in roots]
    report['source_max_travel_m']=max(v.length for v in travel)
    if in_place:
        # Keep crouches and jumps. Recenter only if the relative track won't fit.
        low,high=min(v.y for v in travel),max(v.y for v in travel)
        center=(low+high)*.5 if max(-low,high)>.5 else 0
        if high-low>1:
            report['warnings'].append('垂直跨度超过 1 米，改用客户端脚底补偿。双脚腾空高度无法还原。')
            travel=[Vector((0,0,0)) for _ in roots]
        else:
            travel=[Vector((0,v.y-center,0)) for v in travel]
            if center:
                report['warnings'].append('为适配位移范围，已将垂直轨道居中。请使用 0.8.3 或更高版本客户端。')
    peak=max(v.length for v in travel)
    report['vertical_span_m']=max(v.y for v in travel)-min(v.y for v in travel)
    report.update(max_travel_m=peak,seam_m=travel[-1].length,
                  seam_degrees=max(math.degrees(2*math.acos(min(1,abs(v[0].dot(v[-1]))))) for v in rotations.values()))
    if peak>.5:
        raise ValueError(f'位移 {peak:.3f} m 超出运行时 0.5 m 限制，可选择原地模式')
    if report['seam_degrees']>5 or travel[-1].length>.02:
        report['warnings'].append('动作首尾差异较大，可能是非循环片段')
    return rotations, (travel if peak>1e-6 else [])


def encode(name,n,seconds,body,face,travel):
    def string(s):
        raw=s.encode('utf8')
        if not 0<len(raw)<128:
            raise ValueError('动作或通道名过长 '+s)
        return bytes([len(raw)])+raw
    data=bytearray(b'TCB1\x01'+string(name)+struct.pack('<fiBB',seconds,n,len(body),len(face)))
    for k,seq in body.items():
        data.extend(string(k))
        for q in seq:
            if not math.isfinite(q.magnitude) or abs(q.magnitude-1)>.001:
                raise ValueError('无效四元数 '+k)
            data.extend(struct.pack('<4f',q.x,q.y,q.z,q.w))
    for k,seq in face.items():
        data.extend(string(k))
        data.extend(struct.pack('<%df'%n,*seq))
    for p in travel:
        data.extend(struct.pack('<3f',*p))
    return data

def convert(source,output,clip='',title='',ident=0,fps=0,replace=False,in_place=False,profile='',keep=True,loop='AUTO',phase=0):
    src,n,hz,tracks,curves=read(source)
    cycle=loop=='LOOP' or (loop=='AUTO' and 'loop' in src.casefold().split('_'))
    if phase and not cycle:
        raise ValueError('只有循环动作可设置起始相位')
    indices=(np.arange(n)+phase)%(n-1) if cycle else None
    name=clip.strip() or src
    if not re.fullmatch('[A-Za-z0-9_][A-Za-z0-9_-]{0,95}',name) or name.lower().endswith('_face'):
        raise ValueError('轨道名只能包含英文字母、数字、下划线和短横线，不能以 _Face 结尾')
    if name.upper() in {'CON','PRN','AUX','NUL',*(f'{p}{i}' for p in ('COM','LPT') for i in range(1,10))}:
        raise ValueError('轨道名不能使用系统保留文件名')
    if not profile: raise ValueError('请指定目标角色的骨骼配置 JSON')
    cfg=json.loads(load(profile))
    names=[j['source'] for j in cfg['joints']]
    out=Path(output).resolve()
    catalog=out/'Emotes.json'
    data=json.loads(load(catalog)) if catalog.exists() else dict(profile=cfg['id'],items=[])
    if not 1<=len(names)<=255 or len(set(names))!=len(names) or cfg['root'] not in names:
        raise ValueError('角色配置中的关节或根骨骼无效')
    if data['profile']!=cfg['id']:
        raise ValueError('输出目录与角色不匹配')
    hits=[x for x in data['items'] if x['clip'].casefold()==name.casefold()]
    prev=hits[0] if hits else {}
    if prev and (prev['clip']!=name or (ident and ident!=prev['id'])):
        raise ValueError('已有同名动作，请沿用原编号和大小写')
    used={x['id'] for x in data['items'] if x!=prev}
    ident=ident or prev.get('id') or next((i for i in range(3,255) if i not in used),0)
    if not 1<=ident<=254 or ident in used:
        raise ValueError(f'动作编号 {ident} 冲突或越界')
    files=[out/(name+suffix) for suffix in ('.motion','_Face.motion','.report.json')]
    if not replace and (hits or any(p.exists() for p in files)):
        raise FileExistsError('同名动作已存在，请改名或勾选覆盖')
    entry={**prev,'id':ident,'clip':name,'name':title.strip() or prev.get('name') or name,'icon':prev.get('icon','dance')}
    if src.casefold().endswith('_idle') or src.casefold() in ('idle','lobbyidle'):
        entry.update(characterIdle=True, icon='idle')
    data['items']=sorted([x for x in data['items'] if x!=prev]+[entry],key=lambda e:e['id'])
    rate=hz*(n-1)/n
    if not fps:
        fps=next((v for v in (24,25,30,48,50,60,90,120) if abs(rate-v)<.005),hz)
    seconds=(n-1)/fps
    if not 0<seconds<=120 or not 1<=fps<=240:
        raise ValueError('时长应在 120 秒内，帧率应在 1–240 之间')
    report=dict(source=Path(source).name,clip=name,id=ident,frames=n,loop=cycle,phase=phase,header_fps=hz,fps=fps,
                duration=seconds,bones=len(names),in_place=in_place,warnings=[])
    ctx=bpy.context
    old=ctx.scene
    rig,mesh=target(old,ctx.view_layer.objects.active)
    missing=[k for k in names if k not in rig.data.bones or k.casefold() not in tracks]
    if missing:
        raise ValueError('骨架或动画缺少必要骨骼 '+', '.join(missing))
    scene,arm,keys=preview(rig,mesh,name)
    success=False
    try:
        ctx.window.scene=scene
        scene.render.fps=round(fps)
        scene.render.fps_base=round(fps)/fps
        scene.frame_start=1
        scene.frame_end=n-1 if cycle else n
        animate(arm,name,tracks,n,indices)
        weights=facial(keys,name,curves,n,report,indices)
        for obj in scene.objects:
            if obj.type=='MESH':obj.hide_viewport=True
        body,delta=sample(scene,arm,n,names,cfg['root'],report,in_place)
        for obj in scene.objects:
            if obj.type=='MESH':obj.hide_viewport=False
        report['face_seam_percent']=max((abs(float(v[-1]-v[0])) for v in weights.values()),default=0)
        if report['face_seam_percent']>3:
            report['warnings'].append('表情首尾存在跳变')
        out.mkdir(parents=True,exist_ok=True)
        outputs={files[0]:encode(name,n,seconds,body,{},delta),
                 files[2]:dump(report).encode(),catalog:dump(data).encode()}
        if weights:
            outputs[files[1]]=encode(name+'_Face',n,seconds,{},weights,[])
        # Stage every output before publishing the catalog. Restore on file lock errors.
        with tempfile.TemporaryDirectory(dir=out) as tmp:
            for p,value in outputs.items():
                (Path(tmp)/p.name).write_bytes(value)
            backup={p:p.read_bytes() if p.exists() else None for p in [*files,catalog]}
            try:
                for p in files:
                    if p in outputs:
                        (Path(tmp)/p.name).replace(p)
                    elif p.exists():
                        p.unlink()
                (Path(tmp)/catalog.name).replace(catalog)
            except OSError:
                for p,content in backup.items():
                    if content is None:
                        p.unlink(missing_ok=True)
                    else:
                        p.write_bytes(content)
                raise
        success=True
        return report
    finally:
        if not success or not keep:
            ctx.window.scene=old
            objects=list(scene.objects)
            actions=[owner.animation_data.action for owner in (arm,keys) if owner and owner.animation_data and owner.animation_data.action]
            bpy.data.scenes.remove(scene)
            for ob in objects:
                datablock=ob.data
                bpy.data.objects.remove(ob,do_unlink=True)
                if not datablock.users:
                    (bpy.data.meshes if isinstance(datablock,bpy.types.Mesh) else bpy.data.armatures).remove(datablock)
            for act in actions:
                bpy.data.actions.remove(act,do_unlink=True)

