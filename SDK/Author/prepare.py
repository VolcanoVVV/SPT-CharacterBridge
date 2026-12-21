"""PMX -> CharacterBridge. Run inside Blender with factory startup, no add-ons."""
import sys, json, shutil, struct, re, hashlib, unicodedata
from pathlib import Path
import numpy as np
from mathutils import Vector
A=Path(__file__).resolve().parent
W=A.parent
sys.path.insert(0,str(A))
def read(p):return json.loads(p.read_text(encoding='utf-8-sig'))
def save(p,v):
 p.parent.mkdir(parents=True,exist_ok=True)
 p.write_text(json.dumps(v,ensure_ascii=False,indent=2),encoding='utf8')
def require(ok,why):
 if not ok:raise ValueError(why)
args=sys.argv[sys.argv.index('--')+1:]
src=Path(args[0]).resolve(strict=True)
role=args[1]
require(re.fullmatch('[A-Za-z][A-Za-z0-9]{1,29}',role) and role.lower() not in ['actions','characterbridge'],'角色编号限 2 至 30 位字母和数字，以字母开头，如 Nova01')
require(src.suffix.lower()=='.pmx','请选择 .pmx 格式的主模型')
require(not any(p.stem!=role for p in (W/'Profiles').glob('*.json')),'每份 SDK 目录只制作一个角色，请使用新副本')
import pmx as m
import performance as perf
import materials as surfaces
def norm(x):return unicodedata.normalize('NFKC',x).strip().lower()
bones={}
for i,b in enumerate(m.B):bones.setdefault(norm(b[0]),i)
def pick(*names):return next((bones[norm(s)] for s in names if norm(s) in bones),None)
profile=read(A/'binding.json')
axes=read(A/'axes.json')
parent={};names={}
def add(name,p,*aliases):
 parent[name]=p
 names[name]=pick(name,*aliases)
add('pelvis','root','下半身','腰','Hips')
add('spine_01','pelvis','上半身','Spine')
add('spine_03','spine_01','上半身1','Chest')
add('spine_05','spine_03','上半身2','UpperChest')
add('neck_01','spine_05','首','Neck')
add('head','neck_01','頭')
for side,lr in [('l','左'),('r','右')]:
 for keys,jp,p in [(['clavicle','upperarm','lowerarm','hand'],['肩','腕','ひじ','手首'],'spine_05'),(['thigh','calf','foot','ball'],['足','ひざ','足首','つま先'],'pelvis')]:
  for k,j in zip(keys,jp):
   a=k+'_'+side
   extra={'ball':['足先EX','つま先EX'],'calf':['ひざD','膝D','膝'],'thigh':['足D'],'foot':['足首D'],'lowerarm':['肘']}.get(k,[])
   add(a,p,*[lr+t for t in extra+[j]])
   p=a
 for finger,jp in [('thumb','親'),('index','人'),('middle','中'),('ring','薬'),('pinky','小')]:
  p='hand_'+side
  for k in range(1,4):
   a=f'{finger}_0{k}_{side}'
   n=k-1 if finger=='thumb' and pick(lr+'親指0')!=None else k
   add(a,p,lr+jp+'指'+str(n),lr+jp+'差指'+str(n))
   p=a
cfg=W/'Mapping.json'
if not cfg.exists():
 save(cfg,dict(id=role,label=role,namespace="local.characterbridge",scale=0.08,rootLift=None,armReach=0,privateShaders=True,performance=True,bones=names,
  materials=[dict(index=i,name=r[0],texture=r[1],part='auto',face=False,surface='Auto',opacity=None,cutoff=.35,side='Auto',textureAlpha=True) for i,r in enumerate(m.materials)],
  morphs={'L_blink_pose':'まばたき','R_blink_pose':'まばたき','jaw_open_pose':'あ','smile':'笑い'}))
conf=read(cfg)
rich=conf.get('performance',False)
planfile=W/'PerformancePlan.json'
if rich:
 require(conf.get('privateShaders',False),'完整表演需要独立着色器')
 if planfile.exists():
  require(read(planfile).get('source')==hashlib.sha256(src.read_bytes()).hexdigest(),'配方来源不符，已保留原清单。请为新模型创建独立工程。')
 digest=perf.archive(m,W)
 if not planfile.exists():perf.write(planfile,perf.defaults(m,digest))
 plan=read(planfile)
 perf.validate(m,plan)
require(conf['id']==role,'Mapping.json 中的角色编号与本次命令不一致')
report=surfaces.inspect(m,conf,src.parent,'--scan' in args)
save(W/'Inspection.json',dict(surfaces=report,bones=[dict(index=i,name=b[0],parent=b[2]) for i,b in enumerate(m.B)],materials=m.materials,vertexMorphs=[k for k,v in m.shapes.items() if v[0]==1]))
if '--scan' in args:
 print('KIT SCAN',role,'未映射的骨骼',[k for k,v in conf['bones'].items() if v==None]);sys.exit(0)
names=conf['bones']
require(set(names)==set(parent),'请保留全部 52 个标准关节键名')
scale=float(conf['scale']);require(0.001<scale<2,'模型缩放 scale 必须大于 0.001 且小于 2')
factor=np.array([-scale,scale,-scale])
joints={k:np.array(m.B[i][1])*factor for k,i in names.items() if i!=None and type(i)==int and 0<=i<len(m.B)}
if 'spine_03' not in joints and names['spine_03']==None and 'spine_01' in joints and 'spine_05' in joints:
 joints['spine_03']=(joints['spine_01']+joints['spine_05'])*.5
require(len(joints)==52,'请检查 Mapping.json 的骨骼映射 '+str(set(parent)-set(joints)))
ids={v:k for k,v in names.items() if v!=None}
require(len(ids)==sum(v!=None for v in names.values()),'同一个源骨骼被重复映射')
require(joints['upperarm_l'][0]<joints['upperarm_r'][0],'左右手臂方向异常，请核对左臂、右臂和模型坐标轴')
V=np.asarray(m.V,dtype=float)
N=V[:,3:6]*[-1,1,-1];UV=V[:,6:8].copy();UV[:,1]=1-UV[:,1]
V=V[:,:3]*factor
directory=W/'Unity/Assets/Sources'/role;directory.mkdir(exist_ok=True,parents=True)
shutil.copyfile(A/'View.png',directory/'View.png')
tri=[];slots=[];mats=[];partBySlot=[];base=0
textures={}
require(len(m.materials)==len(conf['materials']),'材质数量变化，请在新目录重新扫描')
for i,(n,tex,color,flags,count) in enumerate(m.materials):
 entry=conf['materials'][i];part=entry['part']
 if conf.get('zenless'):
  report[i]['zenEye']=['none','sclera','iris','glint'].index(entry.get('eyeSurface','none'))
 require(entry['index']==i and entry['name']==n and part in ['auto','top','head','bottom','skip'],'材质顺序或分件不符，槽位 '+str(i))
 t=np.array(m.indices[base:base+count],dtype=int).reshape(-1,3);base+=count
 if part=='skip' or not len(t):continue
 target=''
 if entry['texture']:
  f=(src.parent/entry['texture'].replace(chr(92),'/')).resolve()
  require(f.is_relative_to(src.parent) and f.is_file() and f.suffix.lower() in ['.png','.jpg','.jpeg','.tga','.bmp'],str(f))
  if conf.get('shareTextures') and f in textures:
   target=textures[f]
  else:
   target='Tex%03d'%i+f.suffix.lower();textures[f]=target;shutil.copyfile(f,directory/target)
 slots.extend([len(mats)]*len(t));tri.append(t);partBySlot.append(part)
 renderName=entry.get('renderName',n)
 if 'renderName' in entry:require(isinstance(renderName,str) and re.fullmatch(r'[\w .-]{1,64}',renderName),'无效的材质显示名称')
 mats.append(dict(mmd=report[i],name='M%03d_'%i+renderName,lit=target,shade='',normal='',ink='',tint=[1,1,1] if target and report[i]['mode']=='Legacy' else list(color[:3]),brightness=1.04,face=float(entry['face']),guide=0,dark=.79,strength=0))
T=np.concatenate(tri);slots=np.array(slots)
ab,ac=V[T[:,1]]-V[T[:,0]],V[T[:,2]]-V[T[:,0]]
if (np.sum(np.cross(ab,ac)*N[T[:,0]],axis=1)>0).mean()<.5:T=T[:,::-1]
used,inv=np.unique(T.flatten(),return_inverse=True)
floor=V[used,1].min()
V[:,1]-=floor
rig=[dict(name='root',parent=-1,p=[0,0,0],q=[0,0,0,1])]
ix={'root':0}
for k,p in parent.items():
 joints[k][1]-=floor;ix[k]=len(rig)
 rig.append(dict(name=k,parent=ix[p],p=joints[k].tolist(),q=axes[k]))
require(.6<joints['head'][1]<2.5,'请检查模型比例，头部位置（米）'+str(joints['head']))
# Only disconnected accessory roots may be pinned. Keep the imported bind positions.
attachments={}
for pin in conf.get('attachRoots',[]):
 i=pin['index'];target=pin['joint']
 require(rich and isinstance(i,int) and 0<=i<len(m.B) and i not in ids and i not in attachments and
         m.B[i][0]==pin['name'] and m.B[i][2]==-1 and target in names,
         '挂件根骨无效，请确认骨名、索引、父级及宿主关节')
 attachments[i]=target
def project(i):
 seen=set()
 while i>=0 and i not in ids:
  require(i<len(m.B) and i not in seen,'PMX 父级索引越界或形成循环')
  if i in attachments:return attachments[i]
  seen.add(i);i=m.B[i][2]
 return ids.get(i,'pelvis')
mapped=[project(i) for i in range(len(m.B))]
G=[]
for weights in m.G:
 d={}
 for i,w in weights:
  k=mapped[i];d[k]=d.get(k,0)+w
 total=sum(d.values())
 G.append({k:v/total for k,v in d.items()} if total>0 else {'pelvis':1.})
# Preserve the source skeleton. Let the host and fixed-length IK handle reach.
require(conf.get('armReach',0)==0 and conf.get('palmScale',1)==1,
        '保持原模型比例，请在 Mapping.json 设置 armReach=0、palmScale=1')
frames=read(A/'upper.json')['bones']
host={b['name']:np.array([b['position'][k] for k in 'xyz']) for b in frames}
driver={r['source']:r['driver'] for r in profile['joints']}
B={k:host[n] for k,n in driver.items()}
lift=joints['pelvis'][1]-B['pelvis'][1] if conf['rootLift']==None else float(conf['rootLift'])
require(np.allclose(V[used],np.asarray(m.V)[used,:3]*factor-[0,floor,0],rtol=0,atol=1e-8),'网格比例发生变化')
for i,key in ids.items():
 require(np.allclose(joints[key],np.asarray(m.B[i][1])*factor-[0,floor,0],rtol=0,atol=1e-8),'关节位置发生变化 '+key)
print('KIT SOURCE LOCK',len(used),'个顶点，关节数',len(ids),'保持原比例')
D=W/'Input'/role;D.mkdir(parents=True,exist_ok=True)
faces={}
for k,shape in conf['morphs'].items():
 if not shape:continue
 if shape not in m.shapes or m.shapes[shape][0]!=1:
  print('KIT 跳过非顶点形变',k,shape);continue
 delta=np.zeros_like(V)
 for i,x,y,z in m.shapes[shape][1]:delta[i]=np.array([x,y,z])*factor
 if k in ('L_blink_pose','R_blink_pose') and conf['morphs'].get('L_blink_pose')==conf['morphs'].get('R_blink_pose'):
  delta[V[:,0]>=0 if k.startswith('L') else V[:,0]<0]=0
 faces[k]=delta
sparse={}
displayWeights=G;secondary=[]
if rich:
 if conf.get('zenless'):
  import zenless
  zenless.compile_plan(m,conf,plan,joints)
  perf.validate(m,plan)
  perf.write(planfile,plan)
 data=perf.rigging(m,conf,plan,ids,rig,ix,factor,floor,used)
 for i,target in attachments.items():
  rig[ix['pmx_b'+str(i)]]['parent']=ix[target]
 displayWeights=data[1];secondary=data[2]
 sparse=perf.compose(m,W,D,used,factor,data,ids,conf,plan,digest)
elif (D/'Performance.json').exists():
 require(False,'旧表演数据仍在 Input，请先备份并移出 Performance.json，再重建普通角色')
save(D/'source.json',dict(fabricSlot=-1,bones=rig,materials=mats,shapes=list(faces)+list(sparse),lobes=[.68,.58,1,.2,.79,.43],triangles=len(T),points=len(used)))
with (D/'source.bin').open('wb') as f:
 f.write(struct.pack('<ii',0x43423031,len(used)))
 for j in used:
  g=displayWeights[j]
  f.write(struct.pack('<14fB',*V[j],*N[j],*UV[j],0,0,1,1,1,0,len(g)))
  for k,w in sorted(g.items(),key=lambda a:-a[1]):f.write(struct.pack('<if',ix[k],w))
 for i in range(len(mats)):
  t=inv.reshape(-1,3)[slots==i];f.write(struct.pack('<i',t.size));f.write(t.astype('<i4').tobytes())
 for delta in faces.values():f.write(delta[used].astype('<f4').tobytes())
 for pts in sparse.values():
  delta=np.zeros((len(used),3),dtype='<f4')
  for j,x,y,z in pts:delta[j]+=factor*[x,y,z]
  f.write(delta.tobytes())
# Drive fallback meshes from the same source.
require(abs(lift)<.35,'骨盆高度修正超出范围，请检查整体比例 scale。')
if conf.get('zenless'):
 profile['studioGain']=float(conf['zenless'].get('gain',1.01))
 require(.5<=profile['studioGain']<=1.5,'Zenless gain')
if conf.get('renderPreset')=='StarRail':profile['studioGain']=.968
if conf.get('renderPreset')=='Honkai3':
 profile['studioGain']=float(conf.get('honkai3Gain',.96))
 require(.5<=profile['studioGain']<=1.5,'Honkai3 gain')
profile.update(id=role,firstPerson=role+'_hands',selectors=[role+'_'+s for s in ['head','top','bottom']],scale=1.,rootLift=lift,secondary=secondary,blinkKeys=[k for k in faces if k.endswith('_blink_pose')])
for chain in profile['chains']:
 if chain['end'].startswith('foot'):chain['tipLift']=min(.149,max(-.149,joints[chain['end']][1]-B[chain['end']][1]))
# Re-exporting a model keeps the contact envelope authored in this model's profile.
target_profile=W/'Profiles'/(role+'.json')
if target_profile.is_file():
 previous_contact=read(target_profile).get('upperContact')
 if previous_contact is not None:profile['upperContact']=previous_contact
save(target_profile,profile)
def rot(k):
 children=[n for n,p in parent.items() if p==k]
 if k.startswith('hand_'):children=['middle_01_'+k[-1]]
 if not children or k=='pelvis':return np.eye(3)
 n=children[0];a=joints[n]-joints[k];b=B[n]-B[k]
 if min(np.linalg.norm(a),np.linalg.norm(b))<1e-5:return np.eye(3)
 return np.array(Vector(a).rotation_difference(Vector(b)).to_matrix())
R={k:rot(k) for k in joints}
for k in joints:
 if k.startswith('ball_') or '_03_' in k:R[k]=R[parent[k]]
Y=np.zeros_like(V);NN=np.zeros_like(N)
parts=[];arm=[]
for i,g in enumerate(G):
 for k,w in g.items():
  Y[i]+=w*(B[k]+R[k]@(V[i]-joints[k]))
  NN[i]+=w*(R[k]@N[i])
 parts.append(max(g,key=g.get))
 arm.append(sum(w for k,w in g.items() if k.startswith(('upperarm','lowerarm','hand','thumb','index','middle','ring','pinky')))>.6)
NN/=np.maximum(np.linalg.norm(NN,axis=1,keepdims=True),1e-9)
tag=np.array([partBySlot[s] for s in slots],dtype=object)
for i in np.flatnonzero(tag=='auto'):
 labels=[parts[k] for k in T[i]]
 tag[i]='head' if sum(n in ['head','neck_01'] for n in labels)>=2 else 'bottom' if sum(n.startswith(('calf','thigh','foot','ball')) for n in labels)>=2 else 'top'
for part in ('head','top','bottom','hands'):
 paths=(A/('hand.paths' if part=='hands' else 'upper.paths')).read_text(encoding='utf-8-sig').splitlines()
 table={s.split('/')[-1]:i for i,s in enumerate(paths)}
 mask=(tag=='top')&np.array(arm)[T].all(axis=1) if part=='hands' else tag==part
 require(mask.any(),'分件为空，请核对权重和分件映射 '+part)
 verts,inv=np.unique(T[mask].flatten(),return_inverse=True)
 ts=np.column_stack([slots[mask],inv.reshape(-1,3)]).astype('<i4')
 with (W/(part+'.meshdata')).open('wb') as f:
  f.write(struct.pack('<ii',len(verts),len(ts)))
  for j in verts:
   pairs=[(table[driver[k]],w) for k,w in G[j].items() if driver[k] in table]
   pairs.sort(key=lambda x:-x[1]);total=sum(w for _,w in pairs)
   require(total>0 and len(pairs)<=4,part+' 权重总和或影响骨骼数量异常')
   pairs.extend([(0,0)]*(4-len(pairs)))
   f.write(struct.pack('<10f4i4f',*Y[j],*NN[j],*UV[j],0,0,*[k for k,w in pairs],*[w/total for k,w in pairs]))
  f.write(ts.tobytes())
  if part=='hands':
   # Preserve the source bind pose before per-joint host fitting. Order is
   # identical to the mesh prefix, including split UV and normal vertices.
   rest=np.column_stack((V[verts],N[verts])).astype('<f4')
   require(np.isfinite(rest).all(),'Invalid hand rest pose')
   f.write(struct.pack('<4sI',b'CBH1',len(verts)))
   f.write(rest.tobytes())
 print('KIT PART',part,len(verts),len(ts))
# Generate WTT data from a stable per-project namespace.
author=conf.get('namespace','local.characterbridge')
require(re.fullmatch(r'[a-z][a-z0-9.]{2,64}',author),'namespace')
prefix=hashlib.sha256((author+'.'+role.lower()).encode()).hexdigest()[:23]
target=W/'ServerTemplates'/role/('Volcano-'+role)
for srcfile in (W/'ServerTemplate').rglob('*'):
 if not srcfile.is_file():continue
 rel=srcfile.relative_to(W/'ServerTemplate')
 if rel.parts[0] in ('bin','obj') or srcfile.suffix not in {'.json','.cs','.csproj'}:continue
 out=target/rel.relative_to('Data') if rel.parts[0]=='Data' else W/'Server'/rel
 out=out.with_name(out.name.replace('__RoleID__',role).replace('__roleid__',role.lower()))
 text=srcfile.read_text(encoding='utf-8-sig').replace('__RecordPrefix__',prefix).replace('__RoleGuid__',author+'.'+role.lower()+'.outfit').replace('__RoleID__',role).replace('__roleid__',role.lower())
 if srcfile.suffix=='.json':
  text=text.replace('__RoleLabel__',json.dumps(conf['label'],ensure_ascii=False)[1:-1]);json.loads(text)
 out.parent.mkdir(exist_ok=True,parents=True);out.write_text(text,encoding='utf8')
recipe=W/'Unity/Assets/Recipes'/role
recipe.mkdir(exist_ok=True,parents=True)
if conf.get("privateShaders",False):
 local=recipe/'Private'
 local.mkdir(exist_ok=True)
 for f in (W/'Unity/Assets').iterdir():
  if f.name in ['Toon.shader','Portrait.shader'] or f.suffix=='.cginc':
   if not (local/f.name).exists():
    s=f.read_text(encoding='utf-8-sig').replace('Shader "CharacterBridge/', 'Shader "CharacterBridge/Role/'+role+'/')
    (local/f.name).write_text(s,encoding='utf8')
 if conf.get('zenless'):
  require(rich,'Zenless requires PMX performance')
  zenless.finish(W/'Unity/Assets',local)
 if not (recipe/'RoleSettings.json').exists():save(recipe/'RoleSettings.json',dict(version=1,label=role))
save(D/'renderer.json',dict(embedded=bool(conf.get('privateShaders',False))))
print('KIT PREP PASS' ,role,'材质数',len(mats),'高度（米）',V[used,1].max(),'骨盆修正',lift,'IDs',prefix)
