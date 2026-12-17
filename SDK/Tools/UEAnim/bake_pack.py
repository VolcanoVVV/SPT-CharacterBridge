"""Called by Blender only. Inputs are local JSON, never evaluated as code."""
import sys, json, pathlib
sys.path.insert(0,str(pathlib.Path(__file__).resolve().parent))
from cb_ueanim.core import convert
job = pathlib.Path(sys.argv[sys.argv.index('--')+1])
data = json.loads(job.read_text(encoding='utf-8'))
for row in data['items']:
    report=convert(row['file'], data['out'], clip=row['clip'], title=row['title'],
                   ident=row['id'], keep=False, loop=row['loop'], phase=row['phase'],
                   in_place=data['in_place'], profile=data['profile'])
    print("CB_MOTION",report["clip"],report["duration"],flush=True)
