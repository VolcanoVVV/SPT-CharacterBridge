from pathlib import Path
import argparse, sys, bpy, json
sys.path.insert(0,str(Path(__file__).resolve().parent))
from cb_ueanim.core import convert

p=argparse.ArgumentParser(description='UEAnim → CharacterBridge')
p.add_argument('source', nargs='+')
p.add_argument('--output',required=True)
p.add_argument('--clip',default='')
p.add_argument('--title',default='')
p.add_argument('--id',dest='ident',type=int,default=0)
p.add_argument('--fps',type=float,default=0)
p.add_argument('--replace',action='store_true')
p.add_argument('--in-place',action='store_true')
p.add_argument('--profile',default='')
p.add_argument('--loop',choices=['AUTO','LOOP','ONCE'],default='AUTO')
p.add_argument('--phase',type=int,default=0)
p.add_argument('--preview',help='保存新 .blend 预览文件')
args=vars(p.parse_args(sys.argv[sys.argv.index('--')+1:]))
paths=args.pop('source')
preview=args.pop('preview')
if len(paths)>1 and (args['clip'] or args['title'] or args['ident'] or preview):
    p.error('多文件模式自动命名和编号，不接受单个预览路径')
if preview and (Path(preview).suffix.lower()!='.blend' or Path(preview).exists()):
    p.error('请选择未使用的 .blend 预览路径')
errors=[]
for path in paths:
    try:
        report=convert(path,keep=bool(preview),**args)
        print('CB_EXPORT',json.dumps(report,ensure_ascii=False))
    except Exception as exc:
        print('CB_ERROR',path,str(exc),flush=True)
        errors.append(path)
if errors:
    raise RuntimeError(f"{len(errors)} 个文件转换失败，详见 CB_ERROR")
if preview:
    bpy.ops.wm.save_as_mainfile(filepath=str(Path(preview).resolve()),compress=True)

