import struct,collections
from pathlib import Path
W=Path(__file__).resolve().parent
import sys
F=Path(sys.argv[sys.argv.index('--')+1]).resolve()
f=F.open('rb')
def read(fmt):
 fmt='<'+fmt
 return struct.unpack(fmt,f.read(struct.calcsize(fmt)))
def one(fmt='i'):return read(fmt)[0]
def count(limit=4000000):
 n=one()
 if not 0<=n<=limit:raise ValueError(f'PMX 数量越界 {n} @ {f.tell()-4}')
 return n
def string():return f.read(count(16777216)).decode(enc)
def names():return string(),string()
if f.read(4)!=b'PMX ':raise ValueError('需要 PMX 文件')
ver=one('f')
if round(ver,3) not in (2,2.1) or one('B')!=8:raise ValueError('仅支持 PMX 2.0 和 2.1')
enc,uv,vi,ti,mi,bi,si,ri=read('8B')
if enc>1 or uv>4 or any(i not in (1,2,4) for i in [vi,ti,mi,bi,si,ri]):raise ValueError('无效 PMX 索引宽度')
enc=['utf-16le','utf8'][enc]
vi,ti,mi,bi,si,ri=[' bh i'[i] for i in [vi,ti,mi,bi,si,ri]]
vi=vi.upper()
title,comment=names(),names()
V=[];G=[];extraUV=[];deforms=[];sdef={};edges=[]
for vertex in range(count()):
 V.append(read('8f'))
 if uv:extraUV.append(read(str(4*uv)+'f'))
 t=one('B'); n=[1,2,4,2,4][t]
 ids=read(bi*n)
 if n==1:w=[1.]
 elif n==2:
  a=one('f');w=[a,1-a]
 else:w=read('4f')
 deforms.append(t)
 if t==3:sdef[vertex]=read('9f')
 edges.append(one('f'))
 G.append([(i,a) for i,a in zip(ids,w) if i>=0 and a>0])
indices=read(str(count(12000000))+vi)
textures=[string() for _ in range(one())]
materials=[];material_extra=[]
for _ in range(one()):
 name=names()[0];col=read('11f');flag=one('B');edge=read('5f')
 tex,env,mode=read(ti+ti+'B')
 shared=one('B');toon=one('B' if shared else ti);string()
 material_extra.append(dict(sphere=textures[env] if env>=0 else '',sphereMode=mode,
  toonShared=bool(shared),toon=toon if shared else (textures[toon] if toon>=0 else ''),
  specular=col[4:7],power=col[7],ambient=col[8:11],edge=edge))
 materials.append((name,textures[tex] if tex>=0 else '',col[:4],flag,one()))
B=[];boneInfo=[]
for _ in range(count(65535)):
 name,en=names();pos=read('3f');parent=one(bi);layer,flags=read('iH')
 info=dict(en=en,layer=layer,flags=flags)
 end=one(bi) if flags&1 else read('3f')
 if flags&768:info['inherit']=read(bi+'f')
 if flags&1024:info['axis']=read('3f')
 if flags&2048:info['local']=read('6f')
 if flags&8192:info['external']=one()
 if flags&32:
  info['ik']=read(bi+'if');info['links']=[]
  for j in range(count(65535)):
   link=one(bi);info['links'].append((link,read('6f') if one('B') else None))
 boneInfo.append(info)
 B.append((name,pos,parent,end))
shapes={};morphs=[]
for idx in range(count(65535)):
 name,en=names();panel,t=read('BB');n=count()
 fmt=[si+'f',vi+'3f',bi+'7f']+[vi+'4f']*5+[mi+'B28f',si+'f',ri+'B6f']
 if t>=len(fmt):raise ValueError('未知形变类型 '+str(t))
 rows=[read(fmt[t]) for i in range(n)]
 morphs.append(dict(id=idx,name=name,en=en,panel=panel,type=t,rows=rows))
 shapes.setdefault(name,(t,rows))
frames=[]
for _ in range(count(65535)):
 label=names();special=one('B');items=[]
 for j in range(count()):
  kind=one('B');items.append((kind,one(si if kind else bi)))
 frames.append(dict(names=label,special=special,items=items))
bodies=[];constraints=[]
for i in range(count(65535)):
 label=names();bone,group,mask,shape=read(bi+'BHB')
 size,pos,rot=read('3f'),read('3f'),read('3f')
 mass,drag,angular,bounce,friction,mode=read('5fB')
 bodies.append(dict(id=i,names=label,bone=bone,group=group,mask=mask,shape=shape,size=size,pos=pos,rotation=rot,
  mass=mass,drag=drag,angular=angular,bounce=bounce,friction=friction,mode=mode))
for i in range(count(65535)):
 label=names();kind=one('B');a,b=read(ri*2)
 constraints.append(dict(id=i,names=label,type=kind,a=a,b=b,pos=read('3f'),rotation=read('3f'),
  lo=read('3f'),hi=read('3f'),angularLo=read('3f'),angularHi=read('3f'),spring=read('3f'),torsion=read('3f')))
# Keep 2.1 soft-body records verbatim. They are not rigid-body chains.
tail=f.read();f.close()
softCount=struct.unpack_from('<i',tail)[0] if ver>2.05 and len(tail)>=4 else 0
if __name__=='__main__':
 print(title,comment,len(V),len(indices)//3)
 for i,m in enumerate(materials):print(i,*m)
 counts=collections.Counter(i for gs in G for i,a in gs)
 for i,(name,p,parent,end) in enumerate(B):
  print(i,name,parent,counts[i],*(round(x,2) for x in p))
 print([(k,t,len(v)) for k,(t,v) in shapes.items()])

