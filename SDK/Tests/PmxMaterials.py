"""Run from SDK root: blender -b --factory-startup --disable-autoexec --python-exit-code 2 --python Tests/PmxMaterials.py"""
from pathlib import Path
import sys
import numpy as np
sys.path.insert(0,str(Path(__file__).resolve().parents[1]/'Author'))
from materials import coverage,resolve
atlas=np.array([[0,255,255,255],[255,255,255,255]],dtype=np.uint8)
uv=np.array([[.01,.8],[.14,.9],[.27,.9],[.6,.9],[.7,.9],[.8,.8]])
tri=np.array([[0,1,2],[3,4,5]])
left=coverage(atlas,uv,tri[:1])
right=coverage(atlas,uv,tri[1:])
assert left['clear']==.75 and right['solid']==1
assert coverage(atlas,uv+[1,-1],tri[:1])==left
def apply(stats=right,alpha=1,flags=0,**kw):
    return resolve(dict(surface='Auto',**kw),[1,1,1,alpha],flags,stats)
assert apply(left)['mode']=='Cutout'
assert apply(right)['mode']=='Opaque'
assert apply(left,textureAlpha=False)['mode']=='Opaque'
assert apply(alpha=.25,flags=1)['doubleSided']
assert not apply(alpha=.25,flags=1,side='Front')['doubleSided']
assert apply(alpha=.25)['mode']=='Transparent'
assert apply(alpha=.25,name='PVC 雨衣')['mode']=='TransparentPlastic'
assert apply(alpha=1,name='PVC 雨衣')['mode']=='Opaque'
assert apply(alpha=.25,opacity=0)['opacity']==0
assert resolve({},[1,1,1,.4],0,left)['mode']=='Legacy'
assert apply(coverage(np.full((2,4),155,dtype=np.uint8),uv,tri))['mode']=='Transparent'
for args in [dict(opacity=-1),dict(opacity=2),dict(opacity=float('nan')),dict(side='bad'),dict(cutoff=0),dict(textureAlpha=1)]:
    try:apply(**args)
    except ValueError:continue
    raise AssertionError(args)
print('PMX UV, wrap, flags, override and legacy tests passed')
