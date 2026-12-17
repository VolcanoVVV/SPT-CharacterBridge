from pathlib import Path
import bpy,sys
sys.path.insert(0,str(Path(__file__).resolve().parents[1]))
from cb_ueanim.core import convert
old=bpy.context.scene
orig=len(bpy.data.actions)
files=list(Path(sys.argv[-1]).rglob("*.ueanim"))
assert files
for p in sorted(files):
 try:
  v=convert(p,Path('testout/batch'),replace=True,keep=False)
  print('PASS',p.stem,v['dynamic'],v['bones'],round(v['max_travel_m'],4),flush=True)
 except Exception as e:
  print('FAIL',p.stem,e,flush=True)
  raise
 assert bpy.context.scene==old and len(bpy.data.actions)==orig

