"""CharacterBridge PMX authoring. Only data, never scripts, enter the role bundle."""
import csv, json, math, re, hashlib, unicodedata, collections, gzip
from pathlib import Path

BASE=Path(__file__).resolve().parent
def read(p):return json.loads(p.read_text(encoding='utf-8-sig'))
def write(p,obj):
 p.parent.mkdir(exist_ok=True,parents=True)
 p.write_text(json.dumps(obj,ensure_ascii=False,allow_nan=False,separators=(',',':')),encoding='utf-8')
def key(s):return unicodedata.normalize('NFKC',s).lower().replace(' ','')
def library(name):return read(BASE/'UMT'/('PMX'+name+'.json'))
rename=library('RenameLists')
boneMap={key(x['from']):x['to'] for x in rename['renameList']}
human={key(x['sourceBoneName']):x['humanBone'] for x in library('HumanoidAvatarMappings')['mappings']}
aliases={key(x['from']):x['to'] for x in rename['morphRenameList']}
groups=library('VRMSpringBoneGroups')
types=['组合','顶点','骨骼','UV','扩展UV1','扩展UV2','扩展UV3','扩展UV4','材质','切换','冲量']
def standard(name):
 return human.get(key(boneMap.get(key(name),name)),'')
def group(name):
 s=key(name+' '+boneMap.get(key(name),''))
 for label,pattern in [('Skirt','裙|スカート'),('Fringe','前髪|刘海'),('Side','横髪|侧发'),('Hair','髪|发|辫'),('Tail','尻尾|尾巴'),('Ribbon','リボン|飘带|缎带'),('Coat','披风|コート|cloak|cape'),('Metal','飾|宝石|吊坠|pendant|chain'),('Sleeve','袖|sleeve')]:
  if re.search(pattern,s):return label
 for k,label in [('frontHair','Fringe'),('sideHair','Side'),('shortHair','Side'),('skirt','Skirt'),('ribbon','Ribbon'),('tail','Tail'),('longHair','Hair')]:
  if any(t in s for t in groups[k]):return label
 return 'Strap'
def summarize(m):
 return dict(morphs=[dict(id=r['id'],name=r['name'],english=r['en'],alias=aliases.get(key(r['name']),''),type=types[r['type']],count=len(r['rows'])) for r in m.morphs],
  skeleton=[dict(i=i,name=b[0],human=standard(b[0]),group=group(b[0])) for i,b in enumerate(m.B)],
  rigidBodies=len(m.bodies),jointCount=len(m.constraints),softBodies=m.softCount,extraUV=m.uv)
def validate(m,plan):
 def check(condition,what):
  if not condition:raise ValueError('请检查 PerformancePlan.json 中的'+what)
 check(plan['version']==1 and .1<=plan['period']<=300,'版本或周期')
 n=len(m.morphs)
 check(n<=1024 and -1<=plan['blink']<n,'形变数量或眨眼编号')
 check(len(plan['materials'])==len(m.materials) and all(r['index']==i and r['name']==m.materials[i][0] for i,r in enumerate(plan['materials'])),'材质顺序')
 check(len(plan['eyes'])<=4 and all(type(i) is int and -1<=i<len(m.B) for i in plan['eyes']),'眼骨编号')
 check(len(plan['effects'])<=32 and len(plan.get('emitters',[]))<=8,'特效数量')
 check(len(plan['emotions'])<=24 and len(plan['tracks'])<=96,'表情或动画层数')
 check(isinstance(plan['physics'],bool),'物理开关')
 ids=[r['body'] for r in plan['overrides']]+plan['excludeBodies']
 check(len(set(ids))==len(ids) and all(type(i) is int and 0<=i<len(m.bodies) for i in ids),'刚体覆盖与排除列表')
 for row in plan['overrides']:
  check(row.get('group','Hair') in ('Hair','Fringe','Side','Skirt','Strap','Ribbon','Metal','Coat','Sleeve','Tail'),'物理组')
  for k,a,z in [('frequency',.1,14),('damping',.01,.99),('degrees',.1,80),('inertia',0,2)]:
   if k in row:check(a<=row[k]<=z,'刚体 '+str(row['body'])+' 的 '+k)
 reserved=set('index weight fade blink gaze breath motion pace surface fx'.split())
 for row in plan['emotions']:
  code=row['id'].lower()
  check(re.fullmatch('[a-z][a-z0-9_]{0,30}',code) and code not in reserved,'表情配置键 '+code)
  reserved.add(code)
  check(len(row['targets'])>0 and all(0<=v['index']<n and -8<=v['gain']<=8 for v in row['targets']),'表情分量 '+code)
 for row in plan['tracks']:
  keys=row['keys']
  check(len(keys)>=4 and len(keys)%2==0 and keys[0]==0 and keys[-2]==1 and keys[1]==keys[-1] and
   all(a<b for a,b in zip(keys[::2],keys[2::2])) and all(abs(v)<=70 for v in keys[1::2]),'曲线 '+str(row['target']))
  if str(row['target']).startswith('em_'):
   check(row['target'][3:] in [e['id'] for e in plan['emotions']] and all(0<=x<=1 for x in keys[1::2]),'表情曲线')
 for i,r in enumerate(m.morphs):
  if r['type'] in (0,9):check(all(0<=j<n for j,a in r['rows']),'组合形变 '+str(i))
  elif r['type'] in (1,3,4,5,6,7):check(all(0<=item[0]<len(m.V) for item in r['rows']),'形变顶点 '+str(i))
  elif r['type']==2:check(all(0<=item[0]<len(m.B) for item in r['rows']),'形变骨骼 '+str(i))
  elif r['type']==8:check(all(-1<=item[0]<len(m.materials) and item[1] in (0,1) for item in r['rows']),'形变材质 '+str(i))
def archive(m,root):
 # Exact PMX round-trip is deliberately separate from the public role package.
 out=root/'Audit';out.mkdir(exist_ok=True)
 raw=m.F.read_bytes()
 (out/'Source.pmx.gz').write_bytes(gzip.compress(raw,compresslevel=3,mtime=0))
 digest=hashlib.sha256(raw).hexdigest()
 write(out/'Source.json',dict(sha256=digest,**summarize(m),bones=m.boneInfo,frames=m.frames,bodies=m.bodies,joints=m.constraints,
    materials=m.material_extra,weightModes=dict(collections.Counter(m.deforms))))
 return digest
def defaults(m,digest):
 # Entries refer to source indices. Duplicate PMX labels stay independently addressable.
 lookup={}
 for r in m.morphs:
  for token in [r['name'],r['en'],aliases.get(key(r['name']),'')]:
   if token:lookup.setdefault(key(token),r['id'])
 def find(*tokens):return next((lookup[key(x)] for x in tokens if key(x) in lookup),-1)
 emotions=[]
 for id,label,items in [
 ('joy','微笑',[('にこり','にこりA','笑い','smile'),('口角上げ','口角上','mouthSmile')]),
 ('anger','生气',[('怒り','怒りA','angry'),('じと目','じと目2')]),
 ('sad','委屈',[('困る','困るA','sad'),('口角下げ','口角下')]),
 ('surprise','惊讶',[('びっくり','見開く','surprised'),('お','mouthO')]),
 ('blush','脸红',[('赤面','頬染め','照れ','blush')]),
 ('squint','眯眼',[('なごみ','細目','笑い')]),
 ('pupil','瞳孔收缩',[('瞳小','瞳孔縮小','pupilSmall')]),
 ('talk','开口',[('あ','mouthA','a')])]:
  indexes=list(dict.fromkeys(x for x in (find(*v) for v in items) if x>=0))
  if indexes:emotions.append(dict(id=id,name=label,targets=[dict(index=j,gain=1 if n==0 else .45) for n,j in enumerate(indexes)]))
 eyes=[next((i for i,b in enumerate(m.B) if key(b[0]) in (key(names[0]),names[1]) or standard(b[0]).lower()==names[1]),-1) for names in [('左目','lefteye'),('右目','righteye')]]
 style=[]
 for i,row in enumerate(m.materials):
  name=row[0]
  mode='基础'
  for k,pat in [('眼睛','瞳|虹膜|iris|eye_ball|eye[0-9]|^目$'),('头发','髪|发|hair'),('面部','顔|脸|face|^面$'),('皮肤','肌|皮肤|skin'),('丝袜','丝袜|ストッキング|hosiery|tights'),('金属','金属|metal'),('织物','布|裙|服|衣|cloth')]:
   if re.search(pat,name,re.I):mode=k;break
  style.append(dict(index=i,name=name,kind=mode,power=.45 if mode!='基础' else 0,flow=0))
 return dict(version=1,source=digest,physics=True,excludeBodies=[],overrides=[],eyes=eyes,emotions=emotions,
  materials=style,blink=find('まばたき','blink','瞬き'),period=7.5,
  tracks=[dict(target='chest',axis=[1,0,0],keys=[0,0,.22,1.1,.5,0,.74,.85,1,0],action=0),
          dict(target='head',axis=[0,1,0],keys=[0,0,.27,1.8,.48,1.4,.82,-1.4,1,0],action=0)],
  emitters=[],effects=[dict(slot=-1,color=[.35,.65,1],speed=1,wave=.11,spark=.5,action=0)])
def rigging(m,conf,plan,ids,rig,ix,factor,floor,used):
 # Append the authored local chains after the host's 52 drivers.
 import numpy as np
 states=set();mapped=dict(ids)
 def add(i):
  if i==-1:return 'root'
  if i in mapped:return mapped[i]
  if i in states or not 0<=i<len(m.B):raise ValueError('无效 PMX 父链 '+str(i))
  states.add(i)
  name,pos,parent,end=m.B[i];par=add(parent)
  states.remove(i);token='pmx_b'+str(i);mapped[i]=token;ix[token]=len(rig)
  rig.append(dict(name=token,parent=ix[par],p=(np.asarray(pos)*factor-[0,floor,0]).tolist(),q=[0,0,0,1]))
  return token
 for i in range(len(m.B)):add(i)
 weights=[]
 for gs in m.G:
  w=collections.defaultdict(float)
  for i,v in gs:w[mapped[i]]+=float(v)
  total=sum(w.values());weights.append({k:v/total for k,v in w.items()} if total>0 else {'pelvis':1.})
 cnt=collections.Counter(k for i in used for k in weights[i])
 nodes=[];params=[];decisions=[];done=set()
 links=collections.defaultdict(list)
 for j in m.constraints:
  for i in [j['a'],j['b']]:links[i].append(j)
 custom={t['body']:t for t in plan['overrides']}
 colliders=[]
 for b in m.bodies:
  i=b['bone'];j=b['id'];status='无绑定'
  if i in mapped:
   status='静态碰撞体'
   if b['mode']==0:
    delta=(np.array(b['pos'])-np.array(m.B[i][1]))*factor
    size=np.array(b['size'])*abs(factor[1])
    radius=float(size[0] if b['shape']!=1 else min(size))
    if .001<radius<.35:
     colliders.append(dict(bone=mapped[i],offset=delta.tolist(),radius=radius,group=b['group'],mask=b['mask']))
   elif i in ids:status='标准驱动优先'
   elif i in done:status='同骨附加刚体'
   elif j in plan['excludeBodies'] or not plan['physics']:status='已禁用'
   else:
    name,pos,parent,end=m.B[i]
    tip=np.array(m.B[end][1])-pos if isinstance(end,int) and 0<=end<len(m.B) else np.array(end if not isinstance(end,int) else (0,0,0))
    if np.linalg.norm(tip)<.001:tip=np.array(b['pos'])-pos
    if np.linalg.norm(tip)<.001 and parent>=0:tip=np.array(pos)-m.B[parent][1]
    tip=tip*factor
    if np.linalg.norm(tip)<.001:tip=np.array([0,-.02,0])
    if np.linalg.norm(tip)>.65:tip*=.65/np.linalg.norm(tip)
    tag=group(name+' '+b['names'][0])
    # PMX limits are radians. Prefer the link to the parent, then the first incident link.
    link=next((x for x in links[j] if x['b']==j),next(iter(links[j]),None))
    limit=max(map(abs,link['angularLo']+link['angularHi'])) if link else .35
    spring=max(map(abs,link['torsion'])) if link else 0
    mass=max(.001,b['mass'])
    def clip(v,a,z):return float(min(z,max(a,v)))
    row=dict(bone=mapped[i],body=j,frequency=clip(3.5+math.sqrt(spring/mass)/6.28-.42*math.log10(mass),1,10),
     damping=clip(.36+.58*b['angular']+.12*b['drag'],.18,.97),degrees=clip(math.degrees(limit),1,48),
     inertia=clip(.28+.2*math.log10(1+mass),.15,.8),radius=clip(abs(factor[1])*b['size'][0],.001,.08),group=b['group'],mask=b['mask'])
    tweak=custom.get(j,{})
    for field in ('frequency','damping','degrees','inertia'):row[field]=float(tweak.get(field,row[field]))
    nodes.append(dict(bone=mapped[i],tip=tip.tolist(),group=tweak.get('group',tag)))
    # The existing motion solver accepts a positional guide in bind space.
    # Keep its assignment in the authored role plan, including for transparent seams.
    if 'guide' in tweak or 'follow' in tweak:
     # The synthesized middle spine is a valid host joint without a source PMX index.
     if tweak.get('guide') not in conf['bones'] or tweak['guide'] not in ix or not 0<tweak.get('follow',0)<=1:
      raise ValueError('无效的跟随骨或跟随权重 '+str(j))
     nodes[-1].update(guide=tweak['guide'],follow=tweak['follow'])
    params.append(row);done.add(i);status='弹簧近似'
  decisions.append([j,b['names'][0],i,b['mode'],len(links[j]),status])
 return mapped,weights,nodes,params,colliders,decisions,cnt
def table(path,head,rows):
 with path.open('w',encoding='utf-8-sig',newline='') as f:
  out=csv.writer(f);out.writerow(head)
  for row in rows:out.writerow(["'"+v if isinstance(v,str) and v.startswith(('=','+','-','@')) else v for v in row])
def compose(m,root,D,used,factor,rigdata,ids,conf,plan,digest):
 import numpy as np
 if plan['version']!=1 or plan['source']!=digest:raise ValueError('表演配方与源文件不匹配，请检查源哈希')
 mapping,weights,nodes,params,colliders,decisions,cnt=rigdata
 out=root/'Audit';old={int(v):i for i,v in enumerate(used)}
 slots={};k=0
 for i,mat in enumerate(conf['materials']):
  if mat['part']!='skip' and m.materials[i][-1]:slots[i]=k;k+=1
 table(out/'骨骼.csv',['索引','原名','原父骨','展示骨','类型','保留影响点'],([i,b[0],b[2],mapping[i],'标准' if i in ids else '附加',cnt[mapping[i]]] for i,b in enumerate(m.B)))
 table(out/'物理.csv',['刚体','原名','骨','模式','约束数','处理'],decisions)
 records=[];sparse={};ledger=[]
 for r in m.morphs:
  i,t,rows=r['id'],r['type'],r['rows']
  rec=dict(name=r['name'],type=t,shape='',links=[],bones=[],ids=[],values=[],materials=[])
  if 'lids' in plan:rec['lids']=plan['lids'].get(str(i),0)
  status='已转换';retained=0
  if t==1:
   rec['shape']='pmx_m'+str(i)
   pts=[(old[j],a,b,c) for j,a,b,c in rows if j in old]
   retained=len(pts)
   if not pts:rec['shape']='';status='无可见顶点'
   else:sparse[rec['shape']]=pts
  elif t in (0,9):
   rec['links']=[dict(index=v,gain=w) for v,w in rows];retained=len(rows)
   if t==9:status='按权重组合近似'
  elif t==2:
   for j,x,y,z,a,b,c,d in rows:
    rec['bones'].append(dict(bone=mapping[j],offset=(factor*[x,y,z]).tolist(),rotation=[-a,b,-c,d]))
   retained=len(rows)
  elif t==3:
   for j,u,v,x,y in rows:
    if j in old:rec['ids'].append(old[j]);rec['values'].extend([u,-v])
   retained=len(rec['ids']);status='UV0 的 XY 位移'
  elif t==8:
   for j,op,*vals in rows:
    if j==-1 or j in slots:rec['materials'].append(dict(slot=slots.get(j,-1),op=op,v=vals))
   retained=len(rec['materials']);status='颜色、透明、边线、反光近似'
  else:status='仅归档，未参与渲染'
  records.append(rec);ledger.append([i,r['name'],types[t],len(rows),retained,status])
 table(out/'形变.csv',['索引','原名','类型','源条数','转换条数','状态'],ledger)
 # Reject cycles before construction. Duplicate paths contribute additively.
 checked=set()
 def check(i,seen):
  if i in checked:return
  if i in seen or not 0<=i<len(records) or len(seen)>16:raise ValueError('组合形变引用无效或循环 '+str(i))
  for edge in records[i]['links']:check(edge['index'],seen|{i})
  checked.add(i)
 for i in range(len(records)):check(i,set())
 surfaces=[]
 kinds=['基础','面部','头发','眼睛','皮肤','丝袜','金属','织物']
 for s in plan['materials']:
  i=s['index']
  if i in slots:surfaces.append(dict(slot=slots[i],kind=kinds.index(s['kind']),power=s['power'],flow=s['flow']))
 effects=[]
 for fx in plan['effects']:
  i=fx['slot']
  if i==-1:continue
  if i not in slots:raise ValueError('流光引用未导出的材质 '+str(i))
  effects.append(dict(fx,slot=slots[i]))
 tracks=[]
 for track in plan['tracks']:
  t=track['target']
  if isinstance(t,int):t=mapping[t]
  tracks.append(dict(track,target={'chest':'spine_03'}.get(t,t)))
 eyes=[mapping[i] for i in plan['eyes'] if i>=0]
 controls=[]
 def slider(id,name,category,value,lo,hi):
  controls.append(dict(id=id,name=name,group=category,value=value,min=lo,max=hi))
 for e in plan['emotions']:slider(e['id'],e['name'],'表情',0,0,1)
 if records:
  slider('index','形变编号','调试',0,0,max(1,len(records)-1))
  slider('weight','单项强度','调试',0,0,1)
 for code,label,initial,maximum in [('fade','表情过渡秒',.16,1),('blink','自动眨眼',1,1),('gaze','眼神跟随',.6,1),('breath','呼吸与待机',1,2),('motion','动作层',1,2),('pace','播放速度',1,3),('surface','高级材质',1,2),('fx','流光粒子',1,2)]:
  slider(code,label,'表演',initial,0,maximum)
 emitters=[]
 for row in plan.get('emitters',[]):
  anchor=row['anchor']
  emitters.append(dict(row,anchor=mapping[anchor] if isinstance(anchor,int) else anchor))
 data=dict(version=1,source=digest,panels=plan.get('panels',[]),volumes=plan.get('volumes',[]),emitters=emitters,sliders=controls,vertices=len(used),morphs=records,springs=params,colliders=colliders,eyes=eyes,
  emotions=plan['emotions'],blink=plan['blink'],period=plan['period'],tracks=tracks,effects=effects,surfaces=surfaces)
 write(D/'Performance.json',data)
 stats=dict(source=digest,vertices=[len(m.V),len(used)],bones=[len(m.B),len(mapping)],morphs=len(records),
  vertexShapes=len(sparse),rigids=len(m.bodies),simulated=len(nodes),colliders=len(colliders),constraints=len(m.constraints),
  materials=[len(m.materials),len(slots)],skippedSlots=[i for i in range(len(m.materials)) if i not in slots],
  unweighted=sum(not m.G[i] for i in used),softBodies=m.softCount,notes=['宿主另用 52 关节投影','SDEF/QDEF 采用线性蒙皮','扩展 UV、冲量和软体原数据仅归档','物理采用角度、质量及阻尼近似'])
 write(out/'Loss.json',stats)
 print('KIT PMX+',stats)
 return sparse
