using System;
using System.Collections.Generic;
using UnityEngine;
using M=CharacterBridge.MotionMath;

namespace CharacterBridge {
// One solver per display rig. All shape positions supplied by the local role
// are in mesh bind space, metres. There are no scene colliders or physics layers.
public sealed partial class MotionContacts {
 public Quality Level {get;private set;}
 public int Candidates {get;private set;}
 public int Pushes {get;private set;}
 public int Sweeps {get;private set;}
 public int PairPushes {get;private set;}
 public bool Active=>Level!=Quality.Legacy;
 readonly Dictionary<Transform,Matrix4x4> bind=new Dictionary<Transform,Matrix4x4>();
 readonly float scale;
 readonly List<Shape> bodies=new List<Shape>();
 readonly List<Strip> strips=new List<Strip>();
 readonly List<Brace> braces=new List<Brace>();
 readonly List<Cluster> clusters=new List<Cluster>();
 bool continuous,reuse;
 struct Pin {
  public Transform bone;
  public Vector3 local,rest;
  public Vector3 Read()=>bone.TransformPoint(local);
 }
 Pin Attach(Transform t,Vector3 p)=>new Pin{bone=t,local=bind[t].MultiplyPoint3x4(p),rest=p*scale};
 public Vector3 Rest(Transform t)=>bind[t].inverse.GetColumn(3);
 public MotionContacts(Rig rig){
  var bones=rig.Skin.bones;var pose=rig.Skin.sharedMesh.bindposes;
  for(int i=0;i<bones.Length;i++)bind[bones[i]]=pose[i];
  scale=rig.VisualScale;
 }
 sealed class Shape {
  public int mask,tier;public bool attached;
  public Pin a,b;
  public float radius,inv;
  public Vector3 start,axis,oldStart,oldAxis,lo,hi,sweepLo,sweepHi;
  public void Read(bool refresh=false){
   if(!refresh){oldStart=start;oldAxis=axis;}
   start=a.Read();var end=b.Read();axis=M.Sub(end,start);inv=1/Math.Max(1e-10f,M.Dot(axis,axis));
   var end0=M.Add(oldStart,oldAxis);
   Bounds(start.x,end.x,oldStart.x,end0.x,out lo.x,out hi.x,out sweepLo.x,out sweepHi.x);
   Bounds(start.y,end.y,oldStart.y,end0.y,out lo.y,out hi.y,out sweepLo.y,out sweepHi.y);
   Bounds(start.z,end.z,oldStart.z,end0.z,out lo.z,out hi.z,out sweepLo.z,out sweepHi.z);
  }
  void Bounds(float a,float b,float prevA,float prevB,out float min,out float max,out float sweptMin,out float sweptMax){
   min=Math.Min(a,b)-radius;max=Math.Max(a,b)+radius;
   sweptMin=Math.Min(min,Math.Min(prevA,prevB)-radius);
   sweptMax=Math.Max(max,Math.Max(prevA,prevB)+radius);
  }
 }
 public void Capsule(int mask,Transform a,Vector3 start,Transform b,Vector3 end,float radius,int tier=1){
  bodies.Add(new Shape{mask=mask,a=Attach(a,start),b=Attach(b,end),radius=radius*scale,tier=tier});
 }
 struct Test {
  public Shape body;
  public float distance;
 }
 sealed class Point {
  public Pin pin;
  public Vector3 input,p,previous,memory;
  // Immutable for all constraint passes in a phase, including animated panels.
  public Vector3 segment;
  public float segmentLength;
  public float radius;
  public Test[] tests;
  public bool Free;
 }
 Point Make(int mask,Pin pin,float radius,bool free){
  var list=new List<Test>();
  radius*=scale;
  foreach(var body in bodies){
   if((body.mask&mask)==0)continue;
   var axis=body.b.rest-body.a.rest;var d=pin.rest-body.a.rest;
   var spacing=(d-axis*Mathf.Clamp01(Vector3.Dot(d,axis)/Mathf.Max(1e-10f,axis.sqrMagnitude))).magnitude;
   // Preserve deliberate overlaps at seams without allowing deeper compression.
   float clearance=Mathf.Min(body.radius+radius,spacing);
   if(clearance>.0001f)list.Add(new Test{body=body,distance=clearance});
  }
  return new Point{pin=pin,radius=radius,tests=list.ToArray(),Free=free};
 }
 sealed class Strip {
  public Point[] points;
  public Quaternion[] rotation;
  public int tier;
  public float cone,travel,frameLimit;
  public Quaternion[] reference;
  public bool panel,changed;
  public string label;
 }
 // A panel is authored procedurally each step. A strand only rotates its original joints.
 public int Strand(string group,int mask,Transform[] bones,float radius,float cone,int tier=1,float panelTravel=0,float frameLimit=0){
  var a=new Strip{tier=tier,label=group,points=new Point[bones.Length],rotation=new Quaternion[bones.Length],
   frameLimit=frameLimit,reference=frameLimit>0?new Quaternion[bones.Length]:null,
   cone=cone*Mathf.Deg2Rad,panel=panelTravel>0,travel=panelTravel*scale};
  for(int i=0;i<bones.Length;i++){
   if(i>0&&bones[i].parent!=bones[i-1])throw new ArgumentException("Broken contact chain "+bones[i].name);
   if(frameLimit>0)a.reference[i]=bind[bones[0].parent].rotation*Quaternion.Inverse(bind[bones[i]].rotation);
   a.points[i]=Make(mask,Attach(bones[i],Rest(bones[i])),radius,i>0);
  }
  strips.Add(a);return strips.Count-1;
 }
 struct Brace {
  public Strip a,b;
  public Point x,y;
  public float min,max;public Point bridge;
  public int tier;
 }
 // Sparse neighboring links preserve openings and supply local self-contact.
 public void Pair(int a,int i,int b,int j,float min,float max=0,int tier=3,int bridgeMask=0,float radius=0){
  var x=strips[a].points[i];var y=strips[b].points[j];
  float distance=(x.pin.rest-y.pin.rest).magnitude;
  var mid=new Pin{rest=.5f*(x.pin.rest+y.pin.rest)};
  braces.Add(new Brace{bridge=bridgeMask==0?null:Make(bridgeMask,mid,radius,true),a=strips[a],b=strips[b],x=x,y=y,min=Mathf.Min(distance,min*scale),
   max=max<=0?float.PositiveInfinity:Mathf.Max(distance,max*scale),tier=tier});
 }
 sealed class Cluster {
  public string label;
  public Transform root;
  public Vector3 original;
  public float travel;
  public Point[] points;
  public bool moved;
 }
 // Multiple contact samples move a rigid ornament together, leaving child poses intact.
 public void Ornament(string label,int mask,Transform root,Transform[] bones,Vector3[] centers,float[] radii,float travel){
  var c=new Cluster{label=label,root=root,points=new Point[centers.Length],travel=travel*scale};
  for(int i=0;i<centers.Length;i++)c.points[i]=Make(mask,Attach(bones[i],centers[i]),radii[i],true);
  foreach(var s in bodies)if(s.a.bone.IsChildOf(root)||s.b.bone.IsChildOf(root))s.attached=true;
  clusters.Add(c);
 }
 public void Restore(){
  foreach(var c in clusters)if(c.moved){
   if(c.root)c.root.localPosition=c.original;
   c.moved=false;
  }
 }
 internal void Begin(Quality quality,bool jump){
  Restore();reuse=!jump&&Level==quality;continuous=!jump&&Level==Quality.Ultra&&quality==Level;
  Level=quality;Candidates=Pushes=Sweeps=PairPushes=0;
 }
 static Vector3 Gap(Shape body,Vector3 p){
  var v=M.Sub(p,body.start);
  return M.Sub(v,M.Mul(body.axis,M.Unit(M.Dot(v,body.axis)*body.inv)));
 }
 Vector3 Correction(Point node,bool sweep){
  var p=node.p;
  float r=node.radius;
  var from=node.previous;
  foreach(var test in node.tests){
   var s=test.body;if(s.tier>(int)Level)continue;
   bool outside=p.x<s.lo.x-r||p.y<s.lo.y-r||p.z<s.lo.z-r||p.x>s.hi.x+r||p.y>s.hi.y+r||p.z>s.hi.z+r;
   if(outside){
    if(!sweep)continue;
    var low=s.sweepLo;var high=s.sweepHi;
    if((p.x<low.x-r&&from.x<low.x-r)||(p.x>high.x+r&&from.x>high.x+r)||
       (p.y<low.y-r&&from.y<low.y-r)||(p.y>high.y+r&&from.y>high.y+r)||
       (p.z<low.z-r&&from.z<low.z-r)||(p.z>high.z+r&&from.z>high.z+r))continue;
   }
   Candidates++;
   float limit=test.distance;
   var delta=Gap(s,p);float q=M.Dot(delta,delta);
   if(sweep){
    // Sweep in the moving capsule frame. Only catch a crossing from an
    // initially clear point. Limit discontinuities after teleports or cuts.
    var prior=M.Sub(node.previous,s.oldStart);
    var old=M.Sub(prior,M.Mul(s.oldAxis,M.Unit(M.Dot(prior,s.oldAxis)/Math.Max(1e-10f,M.Dot(s.oldAxis,s.oldAxis)))));
    var travel=M.Sub(delta,old);var len=M.Dot(travel,travel);
    if(len>limit*limit*.25f&&len<.25f*scale*scale&&M.Dot(old,old)>=limit*limit*.94f&&M.Dot(old,delta)<0){
     float t=M.Unit(-M.Dot(old,travel)/len);
     var closest=M.Add(old,M.Mul(travel,t));
     if(M.Dot(closest,closest)<limit*limit){
      var n=old.normalized;
      p=M.Add(p,M.Mul(n,Math.Min(.032f*scale,limit-M.Dot(n,delta))));Sweeps++;continue;
     }
    }
   }
   if(q>=limit*limit)continue;
   if(q<1e-12f){delta=Gap(s,node.input);if(M.Dot(delta,delta)<1e-12f)delta=Vector3.up;}
   p=M.Add(p,M.Mul(delta.normalized,limit-Mathf.Sqrt(q)));Pushes++;
  }
  return M.Sub(p,node.p);
 }
 void Resolve(Brace b){
  // Contact between neighboring edge samples (e.g. the open mouth of a sleeve).
  if(b.bridge!=null&&Level>=Quality.High){
   var mid=b.bridge;mid.input=mid.p=M.Mul(M.Add(b.x.p,b.y.p),.5f);
   var offset=M.Mul(Vector3.ClampMagnitude(Correction(mid,false),.018f*scale),.75f);
   if(M.Dot(offset,offset)>1e-12f){
    if(b.x.Free)b.x.p=M.Add(b.x.p,offset);
    if(b.y.Free)b.y.p=M.Add(b.y.p,offset);
    b.a.changed=b.b.changed=true;
   }
  }
  var d=M.Sub(b.y.p,b.x.p);float q=M.Dot(d,d);
  if(q>=b.min*b.min&&q<=b.max*b.max)return;
  var length=Mathf.Sqrt(q);
  if(length<1e-6f)d=M.Sub(b.y.input,b.x.input);
  var move=M.Mul(M.Mul(d.normalized,Math.Max(b.min,Math.Min(b.max,length))-length),.7f);
  if(b.x.Free&&b.y.Free)move=M.Mul(move,.5f);
  if(b.x.Free)b.x.p=M.Sub(b.x.p,move);
  if(b.y.Free)b.y.p=M.Add(b.y.p,move);
  b.a.changed=b.b.changed=true;PairPushes++;
 }
 static void Lengths(Strip strip){
  var a=strip.points;
  // Carry corrections toward the root before the pinned forward pass.
  for(int i=a.Length-1;i>1;i--){
   var u=a[i-1];var v=a[i];var d=M.Sub(v.p,u.p);
   float length=d.magnitude;
   if(length>1e-6f)u.p=M.Add(u.p,M.Mul(M.Mul(d,.62f),1-v.segmentLength/length));
  }
  for(int i=1;i<a.Length;i++){
   var u=a[i-1];var v=a[i];var d=v.segment;
   var desired=M.Sub(v.p,u.p);
   v.p=M.Add(u.p,M.Dot(desired,desired)<1e-10f?d:Vector3.RotateTowards(d,desired,strip.cone,0));
   if(strip.panel)v.p=M.Add(v.input,Vector3.ClampMagnitude(M.Sub(v.p,v.input),strip.travel));
  }
 }
 float damping;
 void Phase(bool panel,int passes,MotionProfile profile){
  foreach(var s in strips)if(s.panel==panel&&s.tier<=(int)Level){
   s.changed=false;
   for(int i=0;i<s.points.Length;i++){
    var n=s.points[i];
    if(panel)n.input=n.pin.bone.position;
    else n.pin.bone.GetPositionAndRotation(out n.input,out s.rotation[i]);
    n.p=n.input;
    if(i>0){n.segment=M.Sub(n.input,s.points[i-1].input);n.segmentLength=n.segment.magnitude;}
    if(i>0&&damping>0&&M.Dot(n.memory,n.memory)>1e-10f){n.p=M.Add(n.p,M.Mul(n.memory,damping));s.changed=true;}
    else n.memory=default;
   }
  }
  for(int k=0;k<passes;k++){
   foreach(var s in strips)if(s.panel==panel&&s.tier<=(int)Level){
    // No movement in the preceding pass implies identical point tests.
    // Braces still run below and can wake either strip for the next pass.
    // A swept first pass uses different tests, so always repeat it once.
    if(k>(continuous?1:0)&&!s.changed)continue;
    for(int i=1;i<s.points.Length;i++){
     var n=s.points[i];var change=Correction(n,continuous&&k==0);
     if(M.Dot(change,change)>1e-12f){n.p=M.Add(n.p,change);s.changed=true;}
    }
   }
   if(Level>=Quality.Medium)foreach(var b in braces)
    if(b.tier<=(int)Level&&b.a.panel==panel&&b.a.tier<=(int)Level&&b.b.tier<=(int)Level)Resolve(b);
   foreach(var s in strips)if(s.changed&&s.panel==panel&&s.tier<=(int)Level)Lengths(s);
  }
  long start=profile==null?0:MotionProfile.Now();
  foreach(var s in strips)if(s.panel==panel&&s.tier<=(int)Level){
   var a=s.points;
   bool dirty=false;
   for(int i=1;i<a.Length;i++){
    var u=a[i-1];var v=a[i];v.previous=v.p;
    v.memory=M.Sub(v.p,v.input);
    dirty|=M.Dot(v.memory,v.memory)>1e-12f;
    if(!dirty)continue;
    if(panel)v.pin.bone.position=v.p;
    else{
     var q=M.Compose(Quaternion.FromToRotation(v.segment,M.Sub(v.p,u.p)),s.rotation[i-1]);
     if(s.frameLimit>0)q=Quaternion.RotateTowards(M.Compose(a[0].pin.bone.parent.rotation,s.reference[i-1]),q,s.frameLimit);
     u.pin.bone.rotation=q;
     if(s.frameLimit>0){v.previous=v.pin.bone.position;v.memory=M.Sub(v.previous,v.input);}
    }
   }
  }
  if(profile!=null)profile.Write+=MotionProfile.Ms(MotionProfile.Now()-start);
 }
 internal void Solve(float dt,MotionProfile profile=null,bool reducePasses=false){
  damping=reuse?Mathf.Exp(-dt*38):0;
  if(!Active)return;
  int passes=reducePasses&&Level==Quality.High?2:(int)Level;
  if(profile!=null)profile.Passes=passes;
  foreach(var s in bodies)s.Read();
  if(Level>=Quality.Medium){
   Phase(true,passes,profile);
   foreach(var s in bodies)s.Read(true);
  }
  if(profile!=null)profile.Panels=profile.Lap();
  foreach(var c in clusters){
   c.original=c.root.localPosition;
   foreach(var n in c.points)n.input=n.p=n.pin.Read();
   var total=M.Mul(c.points[0].memory,damping);
   for(int k=0;k<passes;k++){
    Vector3 move=default;
    foreach(var n in c.points){
     n.p=M.Add(n.input,total);
     var correction=Correction(n,continuous&&k==0);
     if(M.Dot(correction,correction)>M.Dot(move,move))move=correction;
    }
    total=Vector3.ClampMagnitude(M.Add(total,move),c.travel);
   }
   if(M.Dot(total,total)>1e-12f){c.root.position+=total;c.moved=true;}
   foreach(var n in c.points){n.previous=M.Add(n.input,total);n.memory=total;}
  }
  foreach(var s in bodies)if(s.attached)s.Read(true);
  Phase(false,passes,profile);
  if(profile!=null){
   profile.Contacts=profile.Lap();
   profile.Candidates=Candidates;profile.Pushes=Pushes;profile.Sweeps=Sweeps;profile.Pairs=PairPushes;
  }
 }
 // Re-read the actual transforms for offline QA. Never bake a mesh in the player.
 public void Inspect(Action<string,float> record){
  foreach(var s in bodies)s.Read();
  void Read(string group,Point node){
   float worst=0;var p=node.pin.Read();
   foreach(var test in node.tests)worst=Mathf.Max(worst,test.distance-Gap(test.body,p).magnitude);
   record(group,worst);
  }
  foreach(var strip in strips)foreach(var n in strip.points)if(n.Free)Read(strip.label,n);
  foreach(var c in clusters)foreach(var n in c.points)Read(c.label,n);
 }
}
}
