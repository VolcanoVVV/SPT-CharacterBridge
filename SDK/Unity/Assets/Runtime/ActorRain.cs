using System;
using System.Runtime.CompilerServices;
using UnityEngine;

namespace com.volcano.characterbridge {

// A single live pool per skinned renderer, shared by all of its cameras.
// Only the immutable rest graph is shared by instances of the same asset.
internal sealed class ActorRain : IDisposable {
 const int Width=1024, Buckets=8192, Limit=3072;
 const int Ticks=20;
 const float Step=1f/Ticks, Cell=40;
 static readonly int State=Shader.PropertyToID("_CBRainState"), Drops=Shader.PropertyToID("_CBRainDrops"),
  Points=Shader.PropertyToID("_CBSurfacePoints"), Grid=Shader.PropertyToID("_CBSurfaceGrid");
 static readonly ConditionalWeakTable<Texture2D,Graph> graphs=new ConditionalWeakTable<Texture2D,Graph>();
 sealed class Graph {
  public readonly Color[] data;
  public Graph(Texture2D t){data=t.GetPixels();}
 }
 struct Region {
  public int first,last,count,retiring,excess;
  public bool facial;
  public float moving;
  public float area,rate,size,flow,variation,clock,credit;
  public Vector4 small,medium,large;
  public Vector3 gravity,down;
 }
 struct Drop {
  public int id,slot,face,key;
  public bool retiring;
  public Vector3 bary,previous,point;
  public float radius,shine,speed,age,life,burst;
 }
 readonly Material[] mats;
 readonly Color[] graph;
 readonly int nv;
 readonly Region[] regions;
 readonly Drop[] drops;
 readonly int[] heads=new int[Buckets],next;
 readonly Color[] pixels;
 Texture2D live;
 int count,serial;
 // All face slots in this renderer share one runner and one quiet interval.
 float faceWeight,faceDelay;
 Vector3 drift;
 // In mesh bind coordinates. Setting the air vector never moves a pinned bead.
 internal void Air(Vector3 horizontal){drift=horizontal;}

 bool faceActive;
 uint random;
 double time=double.NaN;
 bool active;
 float Unit(){
  random^=random<<13;random^=random>>17;random^=random<<5;
  return (random>>8)*(1f/16777216f);
 }
 static Vector3 XYZ(Color c)=>new Vector3(c.r,c.g,c.b);
 Color Face(int i)=>graph[nv+2*i];
 Color Edge(int i)=>graph[nv+2*i+1];
 Vector3 Point(int f,Vector3 bary){
  var t=Face(f);
  return XYZ(graph[(int)t.r])*bary.x+XYZ(graph[(int)t.g])*bary.y+XYZ(graph[(int)t.b])*bary.z;
 }
 static float Scalar(Material m,string name,float fallback=1)=>m.HasProperty(name)?m.GetFloat(name):fallback;
 static Vector4 Vector(Material m,string name,Vector4 fallback)=>m.HasProperty(name)?m.GetVector(name):fallback;
 // Contacts per square metre at full rain. Match the shader's dry
 // exclusions before budgeting; layered hair includes many hidden faces.
 static float Rate(Material m){
  var layout=Vector(m,"_EF25Layout",Vector4.zero);
  if(m.GetTag("CBEndfieldVersion",false)=="4.3"){
   float region=Vector(m,"_EFRegion",Vector4.zero).x;
   if(region==4||region==5||region==9||layout.y==10)return 0;
   if(layout.x==3)return 1330;
   if(layout.x==1)return 185;
   if(layout.x==2)return 155;
   if(layout.x==7||layout.y==3)return 655;
   return 330;
  }
  if(Vector(m,"_CBPaintMode",Vector4.zero).y>.5f)return 0;
  Vector4 parts=Vector(m,"_CBPart",Vector4.zero);
  if(parts.x>.5f)return 185;
  if(parts.w>.5f)return 155;
  if(parts.y>.5f)return 1330;
  if(parts.z>.5f)return 655;
  return 330;
 }
 public static ActorRain Create(Material[] materials,int seed){
  if(materials.Length==0||!materials[0].HasProperty(State)||!materials[0].HasProperty(Grid))return null;
  var g=materials[0].GetVector(Grid);
  if(g.w!=3)return null;
  var tex=materials[0].GetTexture(Points) as Texture2D;
  try{
   if(materials.Length>1023||!tex||tex.width!=Width||tex.height>8192||!tex.isReadable||tex.format!=TextureFormat.RGBAFloat||
      !(g.x>0&&g.y>0&&g.x+2*g.y<=tex.width*tex.height))throw new InvalidOperationException("Invalid rain graph");
   return new ActorRain(materials,tex,(int)g.x,(int)g.y,seed);
  }catch(Exception e){Debug.LogWarning("CharacterBridge rain disabled for "+materials[0].name+": "+e.Message);return null;}
 }
 ActorRain(Material[] materials,Texture2D tex,int vertices,int faces,int seed){
  mats=materials;random=unchecked((uint)seed*2654435761u)|1u;
  graph=graphs.GetValue(tex,t=>new Graph(t)).data;
  nv=vertices;
  regions=new Region[mats.Length];
  int cursor=0;
  float capacity=0;
  for(int i=0;i<mats.Length;i++){
   var m=mats[i];
   var grid=m.GetVector(Grid);
   if(m.GetTexture(Points)!=tex||grid!=new Vector4(nv,faces,i+1,3))
    throw new InvalidOperationException("Inconsistent rain graph at "+i);
   ref Region r=ref regions[i];
   r.first=cursor;
   int lo=cursor,hi=faces;
   while(lo<hi){
    int mid=(lo+hi)/2;
    if(Face(mid).a<=i)lo=mid+1;else hi=mid;
   }
   r.last=cursor=lo;
   if(r.last==r.first)continue;
   r.area=Edge(cursor-1).a;
   Vector4 cfg=Vector(m,"_CBWater",Vector4.one);
   if(!(r.area>0&&r.area<100)||cfg.x<=0||Scalar(m,"_WetResponse")<=0)continue;
   r.small=Vector(m,"_SmallDroplets",new Vector4(.62f,.92f,.75f,7));
   r.medium=Vector(m,"_MediumDroplets",new Vector4(1.36f,.74f,1,37));
   r.large=Vector(m,"_LargeDroplets",new Vector4(2.68f,.46f,1.16f,73));
   r.small.y=Mathf.Max(0,r.small.y*.05f);
   r.medium.y=Mathf.Max(0,r.medium.y*.78f);
   r.large.y=Mathf.Max(0,r.large.y*.86f);
   r.size=Scalar(m,"_DropletSize")*Mathf.Max(.4f,cfg.z);
   if(r.small.y+r.medium.y+r.large.y<=0||r.size<=0)continue;
   r.variation=Mathf.Clamp01(Scalar(m,"_DropletSizeVariation"));
   r.flow=Mathf.Clamp(Scalar(m,"_FlowSpeed")*cfg.y,0,2);
   r.clock=Mathf.Clamp(cfg.w,0,3);
   r.gravity=((Vector3)Vector(m,"_FlowDirection",Vector3.down)).normalized;
   float density=Mathf.Clamp(Scalar(m,"_DropletDensity"),0,2);
   var optics=Vector(m,"_CBRainOptics",Vector4.zero);
   float rate=Rate(m);
   if(rate<=0||density<=0)continue;
   r.moving=.19f;
   if(optics.x>0){
    var spawn=Vector(m,"_CBRainSpawn",Vector4.zero);
    if(optics.x==3||!(spawn.x>0&&spawn.y>0))continue;
    if(r.gravity.sqrMagnitude<.001f)r.gravity=Vector3.down;
    r.size*=Mathf.Clamp(spawn.y,.1f,2);
    r.moving=Mathf.Clamp01(spawn.z);
    r.flow*=Mathf.Clamp(spawn.w,0,2)*Mathf.Clamp(Scalar(m,"_StreakAmount"),0,2);
    r.facial=optics.x==2;
    if(r.facial){
     if(r.flow>0&&r.clock>0){
      r.rate=r.area*density;
      faceWeight+=r.rate;
     }
     continue;
    }
    rate=Mathf.Clamp(spawn.x,0,3000);
   }
   r.rate=rate*r.area*density;
   capacity+=r.rate;
  }
  if(cursor!=faces)throw new InvalidOperationException("Missing rain graph material");
  float budget=Mathf.Min(1,(Limit-mats.Length)/Mathf.Max(1,capacity));
  for(int i=0;i<mats.Length;i++)if(!regions[i].facial)regions[i].rate*=budget;
  int cap=Mathf.Clamp(Mathf.CeilToInt(capacity)+mats.Length,16,Limit);
  drops=new Drop[cap];next=new int[cap];
  // Each swept footprint overlaps at most two cells per axis.
  int rows=(Buckets+11*cap+Width-1)/Width;
  pixels=new Color[rows*Width];
  live=new Texture2D(Width,rows,TextureFormat.RGBAFloat,false,true){
   name="CharacterBridge rain",hideFlags=HideFlags.HideAndDontSave,filterMode=FilterMode.Point,wrapMode=TextureWrapMode.Clamp};
  foreach(var mat in mats)mat.SetTexture(Drops,live);
 }
 bool Spawn(int slot,bool warm,float amount){
  if(count==drops.Length)return false;
  ref Region r=ref regions[slot];
  int lo=r.first,hi=r.last;
  float area=Unit()*r.area;
  while(lo<hi){
   int mid=(lo+hi)/2;
   if(Edge(mid).a<=area)lo=mid+1;else hi=mid;
  }
  if(lo>=r.last)return false;
  float a=Mathf.Sqrt(Unit()),b=Unit();
  var bary=new Vector3(1-a,a*(1-b),a*b);
  float pick=Unit()*(r.small.y+r.medium.y+r.large.y);
  var band=pick<r.small.y?r.small:pick<r.small.y+r.medium.y?r.medium:r.large;
  if(band.x<=0)return false;
  Vector3 p=Point(lo,bary);
  // Stagger arrivals and departures even at maximum rainfall. The
  // last part of the lifetime is reserved for the optical fade.
  float lifetime=Mathf.Lerp(6.6f,2.25f,amount)+Unit()*Mathf.Lerp(5.8f,2.65f,amount);
  float speed=Unit()<r.moving?r.flow*(.0009f+.0042f*Unit()):0;
  if(r.facial){
   lifetime=2.1f+Unit()*1.3f;
   speed=Mathf.Min(.030f,r.flow*(.009f+.009f*Unit()));
   // Reject flat areas and isolated triangles that immediately trap
   // the bead. Probe a copy so the actual start stays on its owner.
   var probe=new Drop{slot=slot,face=lo,bary=bary,point=p};
   if(!Walk(ref probe,r.down,.002f)||Vector3.Dot(probe.point-p,r.down)<.00055f)return false;
  }
  drops[count++]=new Drop{id=++serial,slot=slot,face=lo,bary=bary,point=p,previous=p,
   key=(int)graph[(int)Face(lo).r].a+16384*(slot+1),
   radius=Mathf.Clamp(.001f*band.x*r.size*(1+r.variation*(Unit()-.5f)*.62f),.00042f,.0036f),
   shine=band.z*(.85f+.53f*Unit()),age=warm?Unit()*(lifetime-1):0,life=lifetime,
   speed=speed,burst=!r.facial&&speed>0&&Unit()<.09f?1+Unit()*(lifetime-2):-1};
  r.count++;return true;
 }
 static Vector3 Weights(Vector3 v,Vector3 e,Vector3 f,Vector3 dual){
  float y=Vector3.Dot(Vector3.Cross(v,f),dual),z=Vector3.Dot(Vector3.Cross(e,v),dual);
  return new Vector3(1-y-z,y,z);
 }
 // Integrate on indexed triangles. Crossing an open edge pins the bead.
 // Never project a runner to a nearby separate lock, seam or back layer.
 bool Walk(ref Drop d,Vector3 gravity,float left){
  for(int hop=0;hop<6&&left>1e-7f;hop++){
   Color t=Face(d.face);
   var a=XYZ(graph[(int)t.r]);
   var e=XYZ(graph[(int)t.g])-a;
   var f=XYZ(graph[(int)t.b])-a;
   Vector3 n=Vector3.Cross(e,f);
   if(n.sqrMagnitude<1e-20f)return false;
   if(hop>0){
    var q=Vector3.Max(Vector3.zero,Weights(d.point-a,e,f,n/n.sqrMagnitude));
    d.bary=q/(q.x+q.y+q.z);
   }
   var dual=n/n.sqrMagnitude;
   Vector3 step=gravity-n*Vector3.Dot(gravity,dual);
   if(step.sqrMagnitude<.012f)return false;
   Vector3 start=d.bary;
   Vector3 target=Weights(d.point+step*left-a,e,f,dual);
   int edge=-1;float travel=1;
   for(int k=0;k<3;k++)if(target[k]<-1e-6f){
    float v=Mathf.Max(0,start[k]);
    float frac=v/(v-target[k]);
    if(frac<travel){travel=frac;edge=k;}
   }
   Vector3 b=Vector3.Max(Vector3.zero,Vector3.Lerp(start,target,travel));
   d.bary=b/(b.x+b.y+b.z);
   d.point=Point(d.face,d.bary);
   if(edge<0)return true;
   int other=(int)Edge(d.face)[edge];
   left*=1-travel;
   if(other<regions[d.slot].first||other>=regions[d.slot].last||hop==5||left<=1e-7f)return false;
   d.face=other;
  }
  return true;
 }
 static int Hash(int x,int y,int z,int key){
  unchecked{return (x*73856093^y*19349663^z*83492791^key*265443577)&(Buckets-1);}
 }
 static int CellOf(float v)=>Mathf.FloorToInt(v*Cell);
 bool Merge(int i,int bucket){
  ref Drop b=ref drops[i];
  // The surviving anchor carries the combined footprint. Limit merges to one face
  // or its immediate neighbours, even when the garment is folded over.
  for(int j=heads[bucket]-1;j>=0;j=next[j]){
   ref Drop a=ref drops[j];
   if(a.retiring||b.retiring||a.key!=b.key||a.life-a.age<1||b.life-b.age<1)continue;
   float d=.67f*(a.radius+b.radius);
   if((a.point-b.point).sqrMagnitude>d*d)continue;
   var n=Edge(a.face);
   if(a.face!=b.face&&n.r!=b.face&&n.g!=b.face&&n.b!=b.face)continue;
   a.radius=Mathf.Min(.0038f,Mathf.Sqrt(a.radius*a.radius+b.radius*b.radius));
   a.speed=Mathf.Max(a.speed,b.speed);
   a.life=Mathf.Max(a.life,a.age+2);
   return true;
  }
  return false;
 }
 void FaceRunner(float amount,float dt,bool warm){
  if(faceActive||faceWeight<=0)return;
  if(warm){faceDelay=2+4*Unit();return;}
  faceDelay-=dt*amount;
  if(faceDelay>0)return;
  float pick=Unit()*faceWeight;
  for(int i=0;i<regions.Length;i++){
   ref Region r=ref regions[i];
   if(!r.facial||r.rate<=0)continue;
   pick-=r.rate;
   if(pick>0)continue;
   for(int attempt=0;attempt<5;attempt++){
    if(!Spawn(i,false,amount))continue;
    faceActive=true;
    return;
   }
   break;
  }
  faceDelay=1;
 }
 void Simulate(float amount,float dt,bool warm){
  for(int i=0;i<regions.Length;i++){
   ref Region r=ref regions[i];
   if(r.rate<=0)continue;
   r.down=r.gravity+drift*(r.facial ? .23f : 1f);
   if(r.down.sqrMagnitude<.001f)r.down=r.gravity;
   if(r.facial)continue;
   float target=amount*r.rate;
   int running=r.count-r.retiring;
   // Retire surplus drops in place. Avoid killing by array order or respawning
   // all of them on a weather transition. Never accrue a catch-up burst.
   r.excess=r.clock>0?Mathf.Max(0,running-Mathf.CeilToInt(target)):0;
   if(warm)r.credit=Unit()+target;
   else{
    float meanLife=Mathf.Lerp(9.5f,3.575f,amount);
    float incoming=target/meanLife+Mathf.Max(0,target-running)*2.2f;
    r.credit=Mathf.Min(Mathf.Max(0,target+1-running),r.credit+dt*r.clock*incoming);
   }
   while(r.credit>=1){
    r.credit-=1;
    if(!Spawn(i,warm,amount))break;
   }
  }
  FaceRunner(amount,dt,warm);
  Array.Clear(heads,0,heads.Length);
  for(int i=0;i<count;){
   ref Drop d=ref drops[i];
   ref Region r=ref regions[d.slot];
   d.previous=d.point;
   float delta=dt*r.clock;
   d.age+=delta;
   if(r.excess>0&&!d.retiring&&Unit()<.22f){
    d.retiring=true;r.retiring++;r.excess--;
    d.life=Mathf.Min(d.life,d.age+.85f+.48f*Unit());
   }
   if(d.speed>0&&delta>0&&d.age>.45f){
    float speed=d.speed;
    if(d.burst>0&&d.age>=d.burst&&d.age-d.burst<.24f)speed*=9;
    if(!Walk(ref d,r.down,Mathf.Min(.004f,speed*delta))){
     d.speed=0;
     if(r.facial)d.life=Mathf.Min(d.life,d.age+.48f);
    }
   }
   int x=CellOf(d.point.x),y=CellOf(d.point.y),z=CellOf(d.point.z);
   int bucket=Hash(x,y,z,d.key);
   if(d.age>=d.life||Merge(i,bucket)){
    if(r.facial){faceActive=false;faceDelay=6+Unit()*9;}
    if(d.retiring)r.retiring--;
    r.count--;drops[i]=drops[--count];continue;
   }
   next[i]=heads[bucket]-1;heads[bucket]=i+1;
   i++;
  }
 }
 // Index the swept area, so interpolation is continuous across hash boundaries.
 // Layout: bucket headers, contiguous particle records, then bucket references.
 int end;
 void Upload(){
  Array.Clear(pixels,0,Buckets);
  int cursor=Buckets+3*count;
  for(int pass=0;pass<2;pass++){
   for(int i=0;i<count;i++){
    ref Drop d=ref drops[i];
    int addr=Buckets+3*i;
    if(pass==0){
     var a=d.previous;var b=d.point;
     pixels[addr]=new Color(a.x,a.y,a.z,d.key);
     pixels[addr+1]=new Color(b.x,b.y,b.z,d.shine);
     pixels[addr+2]=new Color(d.radius,d.age,d.life-d.age,d.id%100000);
    }
    var pad=Vector3.one*(d.radius*1.61f);
    var low=Vector3.Min(d.previous,d.point)-pad;
    var high=Vector3.Max(d.previous,d.point)+pad;
    for(int x=CellOf(low.x);x<=CellOf(high.x);x++)
     for(int y=CellOf(low.y);y<=CellOf(high.y);y++)
      for(int z=CellOf(low.z);z<=CellOf(high.z);z++){
       int bucket=Hash(x,y,z,d.key);
       if(pass==0)pixels[bucket].g++;
       else pixels[heads[bucket]++].r=addr;
      }
   }
   if(pass==0){
    for(int i=0;i<Buckets;i++){
     if(pixels[i].g==0)continue;
     heads[i]=cursor;pixels[i].r=cursor;cursor+=(int)pixels[i].g;
    }
   }
  }
  end=cursor;
  live.SetPixels(pixels);live.Apply(false,false);
 }
 void Publish(float elapsed){
  var state=new Vector4(elapsed,Mathf.Clamp01(elapsed/Step),count>0?1:0,end);
  foreach(var mat in mats)mat.SetVector(State,state);
 }
 public void Tick(float rain,float clock){
  if(!(rain>0)){
   if(active){
    faceActive=false;faceDelay=0;
    count=0;time=double.NaN;active=false;
    for(int i=0;i<regions.Length;i++){regions[i].count=regions[i].retiring=regions[i].excess=0;regions[i].credit=0;}
    Publish(0);
   }
   return;
  }
  bool warm=!active;
  // Keep the tick accumulator in double precision. Even on a long raid,
  // repeated cameras may interpolate but never advance an interval twice.
  double elapsed=clock-time;
  bool reset=warm||elapsed<-.000001||elapsed>.25;
  int steps=reset?1:Math.Min(5,(int)(elapsed*Ticks+.000001));
  if(steps>0){
   // Discard loading-screen backlog rather than replaying stale simulation.
   float intensity=Mathf.Clamp01(rain);
   float amount=Mathf.Lerp(intensity,Mathf.Sqrt(intensity),.24f);
   for(int i=0;i<steps;i++)Simulate(amount,warm?0:Step,warm);
   time=reset?clock:time+(double)steps/Ticks;
   Upload();active=true;
  }
  Publish(Mathf.Max(0,(float)(clock-time)));
 }
 public void Dispose(){
  if(!live)return;
  foreach(var m in mats)if(m){m.SetVector(State,Vector4.zero);m.SetTexture(Drops,null);}
  if(Application.isPlaying)UnityEngine.Object.Destroy(live);
  else UnityEngine.Object.DestroyImmediate(live);
  live=null;
 }
}
}
