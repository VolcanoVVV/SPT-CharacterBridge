"""Read-only consistency checks on the source archive and Unity input stream."""
import argparse, collections, csv, gzip, hashlib, importlib.util, json, math, struct, sys, tempfile
from pathlib import Path
root=Path(__file__).resolve().parents[1]
sys.path.insert(0,str(root/'Author'))
import performance as perf

def load(p):
 return json.loads(p.read_text(encoding='utf-8-sig'))
def verify(project):
 settings=load(project/'Mapping.json')
 folder=project/'Audit'
 plan=load(project/'PerformancePlan.json')
 model=project/'Input'/settings['id']
 raw=gzip.decompress((folder/'Source.pmx.gz').read_bytes())
 if hashlib.sha256(raw).hexdigest()!=plan['source']:raise ValueError('源文件摘要不一致')
 with tempfile.TemporaryDirectory() as cache:
  tmp=Path(cache)/'input.pmx';tmp.write_bytes(raw)
  spec=importlib.util.spec_from_file_location('check_input',root/'Author/pmx.py')
  m=importlib.util.module_from_spec(spec)
  old=sys.argv;sys.argv=['check','--',str(tmp)]
  try:spec.loader.exec_module(m)
  finally:sys.argv=old
 perf.validate(m,plan)
 invalid=dict(plan,period=-1)
 try:perf.validate(m,invalid)
 except ValueError:pass
 else:raise ValueError('未拒绝错误周期')
 data=load(model/'Performance.json')
 src=load(model/'source.json')
 assert len(data['morphs'])==len(m.morphs)
 assert len(data['springs'])==len(load(project/'Profiles'/(settings['id']+'.json'))['secondary'])
 with (folder/'骨骼.csv').open(encoding='utf-8-sig') as f:
  rows=list(csv.DictReader(f))
 assert len(m.B)==len(rows)
 table=[r['展示骨'] for r in rows]
 assert len(table)==len(set(table))
 used=set();base=0
 for material,row in zip(m.materials,settings['materials']):
  if row['part']!='skip':used.update(m.indices[base:base+material[-1]])
  base+=material[-1]
 used=sorted(used);scale=settings['scale']
 floor=min(m.V[i][1] for i in used)*scale
 def delta(expected,actual):
  assert all(abs(x-y)<2e-5 for x,y in zip(expected,actual)),(expected,actual)
 with (model/'source.bin').open('rb') as f:
  def read(fmt):
   r=struct.Struct('<'+fmt)
   return r.unpack(f.read(r.size))
  assert read('ii')==(0x43423031,len(used))
  for i in used:
   v=read('14fB')
   x,y,z,nx,ny,nz,u,w=m.V[i]
   delta([-scale*x,scale*y-floor,-scale*z,-nx,ny,-nz,u,1-w],v)
   actual={src['bones'][j]['name']:a for j,a in (read('if') for _ in range(v[-1]))}
   expected=collections.defaultdict(float)
   for b,a in m.G[i]:expected[table[b]]+=a
   if not expected:expected['pelvis']=1
   total=sum(expected.values())
   assert set(actual)==set(expected),(i,actual,expected)
   delta([expected[k]/total for k in actual],actual.values())
  for _ in src['materials']:f.seek(4*read('i')[0],1)
  for name in src['shapes']:
   blob=f.read(len(used)*12)
   assert len(blob)==len(used)*12
   if not name.startswith('pmx_m'):continue
   row=m.morphs[int(name[5:])]
   assert row['type']==1
   index={v:i for i,v in enumerate(used)}
   combined=collections.defaultdict(lambda:[0.,0.,0.])
   for i,x,y,z in row['rows']:
    if i in index:
     out=combined[index[i]];out[0]-=x*scale;out[1]+=y*scale;out[2]-=z*scale
   for j,value in combined.items():delta(value,struct.unpack_from('<3f',blob,j*12))
  assert not f.read(1)
 print('SOURCE PASS',settings['id'],'vertices',len(used),'bones',len(table),'morphs',len(m.morphs),'bodies',len(m.bodies),'joints',len(m.constraints))
if __name__=='__main__':
 if not __debug__:raise RuntimeError('请勿禁用 Python 断言')
 args=argparse.ArgumentParser();args.add_argument('project',nargs='+',type=Path)
 for folder in args.parse_args().project:verify(folder)
