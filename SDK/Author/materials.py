"""PMX material inspection. DetectAlphaJob / SampleAlpha ported from UnityMMDTools
db35d9cb80ad57a8b2cbd40ad737a3c7bbe2d6c4, Runtime/PMX/PMXMaterialBuilder.cs.
Copyright (c) 2025-present Candidum Games. MIT, see UnityMMDTools-LICENSE.txt.
Changes: Blender original pixels, NumPy, per-slot unique vertices and centroids,
binary/soft mask separation, bounded batches and explicit author overrides.
"""
import math
from pathlib import Path
import numpy as np

MODES = ('Legacy','Opaque','Cutout','Transparent','TransparentPlastic','Glass','SheerFabric')
def check(v, key):
    if type(v) not in (float,int) or not math.isfinite(v) or not 0<=v<=1:
        raise ValueError('数值应在 0 到 1 之间，请检查 '+key)
    return v

def texture_file(root,name):
    path=(root/name.replace(chr(92),'/')).resolve()
    if not path.is_relative_to(root) or not path.is_file() or path.suffix.lower() not in ('.png','.jpg','.jpeg','.tga','.bmp'):
        raise ValueError('贴图无效 '+name)
    return path

def pixels(path):
    import bpy
    img=bpy.data.images.load(str(path),check_existing=False)
    try:
        w,h=img.size
        if not w*h or w*h>67108864:raise ValueError('贴图尺寸为空或超过 67108864 像素')
        if img.channels<4:return None
        buf=np.empty(w*h*4,dtype=np.float32)
        img.pixels.foreach_get(buf)
        return np.rint(np.clip(buf[3::4],0,1)*255).astype(np.uint8).reshape(h,w)
    finally:
        bpy.data.images.remove(img)

def coverage(alpha,uv,tri):
    if alpha is None or not tri.size:return dict(samples=0,mean=1.0,clear=0.0,soft=0.0,solid=1.0)
    h,w=alpha.shape
    hist=np.zeros(256,dtype=np.int64)
    def sample(points):
        u,v=points.T
        u=u-np.floor(u)
        v=1-v
        v-=np.floor(v)
        x=np.clip((u*w).astype(np.int64),0,w-1)
        y=np.clip((v*h).astype(np.int64),0,h-1)
        hist[:]+=np.bincount(alpha[y,x],minlength=256)
    sample(uv[np.unique(tri)])
    for start in range(0,len(tri),32768):
        sample(uv[tri[start:start+32768]].mean(axis=1))
    n=int(hist.sum())
    return dict(samples=n,mean=float(hist@np.arange(256)/(255*n)),
                clear=float(hist[:9].sum()/n),soft=float(hist[9:247].sum()/n),solid=float(hist[247:].sum()/n))

def resolve(entry,rgba,flags,stats):
    requested=entry.get('surface','Legacy')
    side=entry.get('side','Auto')
    if side not in ('Auto','Double','Front'):raise ValueError('渲染面 side 无效')
    use=entry.get('textureAlpha',True)
    if type(use)!=bool:raise ValueError('textureAlpha 只允许 true 或 false')
    opacity=entry.get('opacity')
    opacity=check(float(rgba[3]) if opacity is None else opacity,'opacity')
    cutoff=check(entry.get('cutoff',.35),'cutoff')
    if cutoff==0:raise ValueError('透明裁切阈值 cutoff 需要大于 0')
    detected='Opaque'
    if opacity<.99999 or (use and stats['soft']>.055 and stats['mean']<.99):
        detected='Transparent'
    elif use and stats['clear']>0:detected='Cutout'
    if detected=='Transparent' and opacity>0:
        label=entry.get('name','').casefold()
        if any(key in label for key in ('pvc','raincoat','雨衣','レインコート','透明塑料')):
            detected='TransparentPlastic'
        elif any(key in label for key in ('glass','ガラス','玻璃')):
            detected='Glass'
        elif any(key in label for key in ('chiffon','薄纱','薄紗','シフォン')):
            detected='SheerFabric'
    mode=detected if requested=='Auto' else requested
    if mode not in MODES:raise ValueError('表面模式无效 '+str(mode))
    return dict(mode=mode,detected=detected,opacity=opacity,cutoff=cutoff,textureAlpha=use,
                doubleSided=bool(flags&1) if side=='Auto' else side=='Double')

def inspect(m,conf,root,scan):
    entries=conf['materials']
    if len(entries)!=len(m.materials):raise ValueError('材质数已变化，请用新 SDK 副本重新扫描')
    uv=np.asarray(m.V,dtype=np.float32)[:,6:8]
    indices=np.asarray(m.indices,dtype=np.int32)
    groups={};rows=[];start=0
    for i,(name,_,rgba,flags,count) in enumerate(m.materials):
        entry=entries[i]
        if entry['index']!=i or entry['name']!=name:raise ValueError('材质名称或索引不匹配 '+str(i))
        rows.append(dict(index=i,name=name,rgba=rgba,flags=flags,**m.material_extra[i]))
        groups.setdefault(entry['texture'] if entry['part']!='skip' else '',[]).append((i,start,count))
        start+=count
    if start!=indices.size:raise ValueError('材质索引范围与三角面不符')
    for tex,items in groups.items():
        alpha=None
        error=None
        if tex:
            try:alpha=pixels(texture_file(root,tex))
            except (ValueError,RuntimeError,OSError) as e:
                error=str(e)
                if not scan and any(entries[i].get('surface','Legacy')!='Legacy' for i,_,_ in items):raise
        for i,start,count in items:
            row=rows[i]
            stats=coverage(alpha,uv,indices[start:start+count].reshape(-1,3))
            row.update(resolve(entries[i],row['rgba'],row['flags'],stats),coverage=stats)
            if error:row['warning']=error
            elif row['opacity']==0 or stats['mean']==0:row['warning']='透明度全为零，请检查隐藏层、遮罩和材质形变。'
    return rows
