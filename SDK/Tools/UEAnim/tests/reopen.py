import bpy,sys,os
from pathlib import Path
sys.path.insert(0,str(Path(__file__).resolve().parents[1]))
from cb_ueanim.core import convert
scene=bpy.context.scene
print(scene.name,scene.frame_start,scene.frame_end)
assert scene.name.startswith('CB')
mesh=next(o for o in scene.objects if o.type=='MESH')
def snap(f):
 scene.frame_set(f)
 geo=mesh.evaluated_get(bpy.context.evaluated_depsgraph_get()).data
 return [v.co.copy() for v in list(geo.vertices)[::60]]
change=max((x-y).length for x,y in zip(snap(40),snap(120)))
assert change>.1
print('mesh delta',change)
print('unpacked',[i.name for i in bpy.data.images if i.source=='FILE' and not i.packed_file])
src=sys.argv[-1]
out=Path('testout/Panel')
catalog=(out/'Emotes.json').read_bytes()
for args in [dict(clip='DestroyOnMe'),dict(clip='Elsewhere',ident=4),dict(clip='../escape')]:
 try: convert(src,out,keep=False,**args)
 except (FileExistsError,ValueError) as e: print('expected',e)
 else:raise AssertionError()
assert catalog==(out/'Emotes.json').read_bytes()
