using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using M=CharacterBridge.MotionMath;

namespace CharacterBridge {
 // Reused by the benchmark and SDK. No clock reads during ordinary playback.
 internal sealed class MotionProfile {
  long mark;
  public double Setup,Chains,Fit,Panels,Contacts,Arms,Write;
  public double Before,After,Upper,Hem;
  public long FitCycles;
  internal Func<long> ReadCycles {get;set;}
  public int Nodes,Candidates,Pushes,Sweeps,Pairs,Passes;
  public void Begin(int nodes){
   Nodes=nodes;Setup=Chains=Fit=Panels=Contacts=Arms=Write=0;
   Before=After=Upper=Hem=0;FitCycles=0;
   Candidates=Pushes=Sweeps=Pairs=Passes=0;
   mark=Now();
  }
  public static long Now()=>System.Diagnostics.Stopwatch.GetTimestamp();
  public static double Ms(long ticks)=>ticks*1000d/System.Diagnostics.Stopwatch.Frequency;
  public double Lap(){
   long next=Now();double cost=Ms(next-mark);mark=next;
   return cost;
  }
 }
[Serializable] public class MotionNode { public string bone,group;public float[] tip;public string guide;public float follow; }

// One instance per displayed outfit. Input is the final animated body, never the game skeleton.
public sealed class SecondaryMotion {
 enum Group { Hair,Side,Fringe,Skirt,Coat,Strap,Metal,Sleeve,Ear,Tail,Ribbon }
 sealed class BoundBall {
  public Transform t;
  public Vector3 local,center,relative;
  public PmxPerformance.Ball data;
 }
 readonly BoundBall[] balls=Array.Empty<BoundBall>();
 // Shared only inside this rig. Recompute once per tuning per step, after
 // extensions supply the actual dt, frequency and damping for this frame.
 sealed class Coefficients {
  public float omega,drag,k,d,decay,c,s;
  public void Update(float dt,float frequencyScale,float dampingScale){
   k=omega*frequencyScale;
   d=k*(dampingScale==1?drag:Mathf.Clamp(drag*dampingScale,.01f,.999f));
   float w=Mathf.Sqrt(k*k-d*d);
   decay=Mathf.Exp(-d*dt);c=Mathf.Cos(w*dt);s=Mathf.Sin(w*dt)/w;
  }
 }
 readonly Coefficients[] tunings;
 // Resolve each parent at first use *after* its ancestors have moved.
 // A full pre-step snapshot would give children last frame's rotations.
 sealed class RotationSample {
  public Transform bone;
  Quaternion value;
  long stamp=-1;
  public Quaternion Read(long step){
   if(stamp!=step){value=bone.rotation;stamp=step;}
   return value;
  }
 }
 long generation;
 sealed class JointState {
  public RotationSample parent,reference;
  public BoundBall[] tests=Array.Empty<BoundBall>();
  public bool scalpChild;
  public float limitCos;
  public string name;
  public PmxPerformance.Spring pmx;
  public Transform bone,guide,frame;
  public JointState parentHair;
  public bool hair;
  public Quaternion relative;
  public float cone,gravity,windDegrees,windDelay;
  public Vector3 local,guidePoint;
  public Quaternion guideRotation;
  public float follow;
  public void Restore(){
   bone.localRotation=rest;
   if(guide)bone.localPosition=local;
  }
  public Quaternion rest;
  public Group group;
  public float gearWeight;
  public Vector3 tip,offset,velocity,lastAnchor;
  public float omega,drag,limit,inertia,ear;
  public float length;
  public Coefficients coefficients;
  public void Tune(float frequency,float damping,float degrees,float coupling){
   omega=frequency*2*Mathf.PI;drag=damping;limit=degrees*Mathf.Deg2Rad;inertia=coupling;
  }
 }
 struct Capsule {
  public Vector3 a,b;
  public float radius;
  public void Push(ref Vector3 p)=>MotionMath.Push(ref p,a,b,radius);
 }
 internal bool ReducePasses;
 public bool FitClothing {get;set;}=true;
 public MotionContacts.Quality CollisionQuality {get;set;}=MotionContacts.Quality.High;
 public RoleMotion Extension=>rig.motion;
 readonly MotionContacts clothContacts;
 public MotionContacts Contacts=>rig.motion?.Contacts??clothContacts;
 static MotionContacts BindPanels(Rig r,PmxPerformance data,Dictionary<string,Transform> map){
  var solver=new MotionContacts(r);
  var authored=r.P.secondary.ToDictionary(s=>s.bone);
  Vector3 Point(float[] a)=>new Vector3(a[0],a[1],a[2]);
  foreach(var v in data.volumes)
   solver.Capsule(1,map[v.a],Point(v.start),map[v.b],Point(v.end),v.radius);
  foreach(var panel in data.panels){
   Transform[] previous=null;int prior=-1;
   for(int i=0;i<panel.bones.Length;i+=panel.rows){
    var chain=new Transform[panel.rows];
    for(int j=0;j<chain.Length;j++){
     var name=panel.bones[i+j];
     // The solver moves non-root points. Guided nodes reset their local
     // positions before every solve, on sleep and when the rig is removed.
     if(!authored.TryGetValue(name,out var row)||(j>0&&string.IsNullOrEmpty(row.guide)))
      throw new ArgumentException("Panel requires guided springs: "+name);
     chain[j]=map[name];
    }
    int current=solver.Strand("panel",1,chain,panel.radius,panel.cone,2,panel.travel);
    if(previous!=null)for(int j=1;j<chain.Length;j++){
     float width=Vector3.Distance(solver.Rest(chain[j]),solver.Rest(previous[j]));
     solver.Pair(prior,j,current,j,width*panel.minWidth,width*panel.maxWidth,2,1,panel.radius);
    }
    prior=current;previous=chain;
   }
  }
  return solver;
 }
 readonly Rig rig;
 readonly BodyResponse body;
 Vector3 slip;
 public float BodyGain=1,HairDrag=1;

 readonly Transform head,hip,spine,neck,left,right,kneeL,kneeR;
 readonly JointState[] joints;
 readonly int[] eyes;
 readonly Vector3 headAxis,headUp;
 readonly System.Random random;
 Vector3 lastRoot;
 bool reset=true,dead;
 float blinkClock,earClock;
 public float Blink {get;private set;}
 public float Twitch {get;private set;}
 public int Count=>joints.Length;
 public bool LastReset{get;private set;}
 public float LastSeconds{get;private set;}
 public float LastFrequencyScale{get;private set;}=1;
 public float LastDampingScale{get;private set;}=1;
 public SecondaryMotion(Rig r,int seed){
  rig=r;
  var p=r.P;
  random=new System.Random(seed);
  var bones=r.Skin.bones;
  var map=bones.ToDictionary(t=>t.name);
  Transform Get(string name)=>map.TryGetValue(name,out var t)?t:null;
  var anchors=p.outfit?.anchors; if(anchors!=null&&anchors.Length==7){head=Get(anchors[0]);hip=Get(p.root);spine=Get(anchors[1]);neck=Get(anchors[2]);left=Get(anchors[3]);right=Get(anchors[4]);kneeL=Get(anchors[5]);kneeR=Get(anchors[6]);}else{
  head=Get("head");hip=Get(p.root);spine=Get("spine_03");neck=Get("neck_01");
  left=Get("thigh_l");right=Get("thigh_r");kneeL=Get("calf_l");kneeR=Get("calf_r");}
  if(!hip)throw new Exception("No motion pivot");
  if(head)headUp=r.Skin.sharedMesh.bindposes[Array.IndexOf(bones,head)].MultiplyVector(Vector3.up).normalized;
  if(head)headAxis=r.Skin.sharedMesh.bindposes[Array.IndexOf(bones,head)].MultiplyVector(Vector3.forward).normalized;
  var reserved=new HashSet<string>(p.joints.Select(j=>j.source));
  var performance=p.art?.role?.performance;
  if(performance!=null){
   var bindposes=r.Skin.sharedMesh.bindposes;
   balls=performance.colliders.Select(c=>{
    var bone=Get(c.bone);
    return new BoundBall{data=c,t=bone,local=bindposes[Array.IndexOf(bones,bone)].MultiplyVector(new Vector3(c.offset[0],c.offset[1],c.offset[2]))};
   }).ToArray();
  }
  var fit=EquipmentProfile.Get(p,r.Skin);
  var gearBinds=r.Skin.sharedMesh.bindposes;
  var list=new List<JointState>();
  foreach(var row in p.secondary??Array.Empty<MotionNode>()){
   if(p.outfit!=null&&(row.group=="Ear" || (row.group=="Skirt" && p.outfit.skirtRoots?.Length>2)))continue;
   if(!reserved.Add(row.bone)||!Get(row.bone)||row.tip.Length!=3||row.tip.Any(v=>float.IsNaN(v)||float.IsInfinity(v)))throw new Exception("Invalid motion node "+row.bone);
   var t=Get(row.bone);
   var j=new JointState{name=row.bone,bone=t,rest=t.localRotation,group=(Group)Enum.Parse(typeof(Group),row.group),tip=new Vector3(row.tip[0],row.tip[1],row.tip[2])*r.VisualScale};
   // Attenuate only fabric or straps within the chest envelope.
   if((j.group==Group.Strap||j.group==Group.Coat)&&fit.halfSpan>.045f){
    var pos=(Vector3)gearBinds[Array.IndexOf(bones,t)].inverse.GetColumn(3)*p.scale;
    j.gearWeight=fit.Chest(pos);
   }
   if(!string.IsNullOrEmpty(row.guide)){
    j.guide=Get(row.guide);
    if(!j.guide||!p.joints.Any(x=>x.source==row.guide)||!(row.follow>0&&row.follow<=1))throw new Exception("Invalid secondary guide");
    var poses=r.Skin.sharedMesh.bindposes;
    var frame=poses[Array.IndexOf(bones,j.guide)]*poses[Array.IndexOf(bones,t)].inverse;
    j.follow=row.follow;j.local=t.localPosition;j.guidePoint=frame.GetColumn(3);j.guideRotation=frame.rotation;
   }
   if(j.tip.magnitude<.001f||j.tip.magnitude>.8f)throw new Exception("Invalid length "+row.bone);
   var preset=p.outfit?.springs?.FirstOrDefault(s=>s.group==row.group);
   if(preset!=null)j.Tune(preset.frequency,preset.damping,preset.maxDegrees,preset.inertia);
   else switch(j.group){
    case Group.Hair:j.Tune(3.35f,.73f,9,.34f);break;
    case Group.Side:j.Tune(4.15f,.76f,8,.30f);break;
    case Group.Fringe:j.Tune(5.9f,.85f,4,.14f);break;
    case Group.Skirt:j.Tune(4.25f,.79f,12,.38f);break;
    case Group.Coat:j.Tune(4.5f,.79f,7,.28f);break;
    case Group.Strap:j.Tune(3.55f,.65f,13,.46f);break;
    case Group.Sleeve:j.Tune(5.3f,.84f,5,.30f);break;
    case Group.Metal:j.Tune(4.6f,.57f,17,.54f);break;
    case Group.Ear:
     if(!head)throw new Exception("Missing ear parent");
     j.ear=RoleModule.Find(p.id)?.MotionGain(row)??1;
     break;
   }
   if(performance!=null&&performance.springMap.TryGetValue(row.bone,out var spring)){
    j.pmx=spring;j.Tune(spring.frequency,spring.damping,spring.degrees,spring.inertia);
   }
   list.Add(j);
  }
  // Parent-first traversal matters even when the source bone indices are unordered.
  int Depth(Transform t){int n=0;while(t){n++;t=t.parent;}return n;}
  joints=list.OrderBy(j=>Depth(j.bone)).ToArray();
  var strands=new Dictionary<Transform,JointState>();
  foreach(var j in joints){
   j.hair=j.group==Group.Hair||j.group==Group.Side||j.group==Group.Fringe;
   if(!j.hair)continue;
   if(j.bone.parent)strands.TryGetValue(j.bone.parent,out j.parentHair);
   strands.Add(j.bone,j);
  }
  var module=RoleModule.Find(p.id);
  if(module!=null){
   rig.motion=module.CreateMotion(r,map);
   var bp=r.Skin.sharedMesh.bindposes;
   var dynamicBones=new HashSet<Transform>(joints.Select(j=>j.bone));
   var rows=(p.secondary??Array.Empty<MotionNode>()).ToDictionary(row=>row.bone);
   foreach(var j in joints){
    var settings=new JointSettings();
    module.Tune(rows[j.bone.name],settings);
    j.windDegrees=settings.windDegrees;j.windDelay=settings.windDelay;
    if(settings.custom)j.Tune(settings.frequency,settings.damping,settings.degrees,settings.inertia);
    if(!settings.limitChain)continue;
    var frame=j.bone.parent;
    while(frame.parent&&dynamicBones.Contains(frame))frame=frame.parent;
    int parent=Array.IndexOf(bones,frame);
    if(parent<0)continue;
    j.frame=frame;
    j.relative=bp[parent].rotation*Quaternion.Inverse(bp[Array.IndexOf(bones,j.bone)].rotation);
    j.cone=settings.cone;j.gravity=settings.gravity;
   }
  }
  // Group only after both the authored PMX settings and role overrides.
  var sampled=new Dictionary<Transform,RotationSample>();
  RotationSample Sample(Transform t){
   if(!sampled.TryGetValue(t,out var slot))sampled.Add(t,slot=new RotationSample{bone=t});
   return slot;
  }
  var tuned=new Dictionary<(float,float),Coefficients>();
  foreach(var j in joints){
   j.parent=Sample(j.bone.parent);
   if(j.group==Group.Ear)continue;
   if(j.frame)j.reference=Sample(j.frame);
   j.scalpChild=j.parent.bone==head;
   j.limitCos=Mathf.Cos(j.limit);
   if(j.pmx!=null&&balls.Length!=0){
    var a=j.pmx;
    j.tests=Array.FindAll(balls,ball=>ball.t!=j.bone&&
     (a.mask&(1<<ball.data.group))==0&&(ball.data.mask&(1<<a.group))==0);
   }
   j.length=j.tip.magnitude;
   var key=(j.omega,j.drag);
   if(!tuned.TryGetValue(key,out j.coefficients)){
    j.coefficients=new Coefficients{omega=j.omega,drag=j.drag};
    tuned.Add(key,j.coefficients);
   }
  }
  tunings=tuned.Values.ToArray();
  if(rig.motion?.Contacts==null&&performance?.panels?.Length>0)
   clothContacts=BindPanels(r,performance,map);
  body=new BodyResponse(p,r.Skin,map);
  rig.contact=UpperContactSolver.Bind(r,map);
  rig.hem=SkirtSupport.Create(r,map);
  eyes=(p.blinkKeys??Array.Empty<string>()).Select(s=>r.Skin.sharedMesh.GetBlendShapeIndex(s)).ToArray();
  if(eyes.Any(i=>i<0))throw new Exception("Missing blink shape");
  blinkClock=-Range(1.2f,3.9f);earClock=-Range(3.5f,8.5f);
 }
 float Range(float a,float b)=>a+(b-a)*(float)random.NextDouble();
 static float Ease(float a,float b,float t)=>Mathf.SmoothStep(0,1,Mathf.InverseLerp(a,b,t));
 static float Flick(float t){
  if(t<=0)return 0;
  if(t<.06f)return -5*Ease(0,.06f,t);
  if(t<.15f)return -5+18*Ease(.06f,.15f,t);
  if(t<.24f)return 13-17*Ease(.15f,.24f,t);
  if(t<.33f)return -4+8*Ease(.24f,.33f,t);
  return 4*(1-Ease(.33f,.51f,t));
 }
 void Expressions(float dt,bool blink,bool ears){
  blinkClock+=dt;earClock+=dt;
  if(blinkClock>.206f)blinkClock=-Range(2.35f,5.85f);
  if(earClock>.51f)earClock=-Range(6.5f,15);
  Blink=blink?Ease(0,.062f,blinkClock)*(1-Ease(.092f,.206f,blinkClock)):0;
  Twitch=ears?Flick(earClock):0;
  foreach(int eye in eyes)rig.Skin.SetBlendShapeWeight(eye,Blink*100);
 }
 // UpdatePose restores skirt corrections each frame. Retain the thigh
 // clearance even when expensive springs and accessory contacts are asleep.
 public void ReducedPose(bool sleep,bool visible){
  if(dead)return;
  if(sleep&&!reset){
   body.Clear();slip=Vector3.zero;
   rig.contact?.Reset();
   Contacts?.Begin(MotionContacts.Quality.Legacy,true);
   reset=true;
   foreach(var j in joints)if(j.bone)j.Restore();
  }
  if(visible&&FitClothing){rig.motion?.BeforeSprings(0,1,sleep);rig.motion?.AfterSprings(false);if(!sleep)rig.contact?.Solve(0,false,rig.contactDance);rig.hem?.Fit();}
  if(visible)rig.UpdateForearms();
 }
 public void Stop(){
  body.Clear();
  rig.contact?.Reset();rig.contact=null;rig.contactDance=0;
  Contacts?.Restore();
  dead=true;rig.hem?.Restore();rig.hem=null;rig.motion?.Restore();rig.motion=null;
  foreach(var j in joints)if(j.bone)j.Restore();
  if(rig.Skin)foreach(int eye in eyes)rig.Skin.SetBlendShapeWeight(eye,0);
 }
 public void Step(float dt,float hair,float cloth,float ornaments,bool blink,bool ears)=>
  Step(dt,hair,cloth,ornaments,blink,ears,null);
 internal void Step(float dt,float hair,float cloth,float ornaments,bool blink,bool ears,MotionProfile trace){
  if(dead||dt<=0)return;
  trace?.Begin(joints.Length);
  var center=hip.position;
  var travel=center-lastRoot;
  bool jump=reset||dt>.12f||(center-lastRoot).sqrMagnitude>.36f;
  lastRoot=center;reset=false;
  float frequencyScale=1,dampingScale=1;
#if CB_CLIENT
  bool customSpring=API.Foundation.HasSpring(rig.P.id);
  if(API.Foundation.HasPhysics(rig.P.id)){
   var step=new API.Dynamics(dt,jump,joints.Length,hair,cloth,ornaments);
   if(API.Foundation.Simulate(rig.ExtensionActor,ref step)){
    hair=step.Hair;cloth=step.Cloth;ornaments=step.Accessories;
    frequencyScale=step.FrequencyScale;dampingScale=step.DampingScale;
   }
  }
#endif
  LastReset=jump;LastSeconds=dt;LastFrequencyScale=frequencyScale;LastDampingScale=dampingScale;
  if(jump)body.Clear();
  body.Tick(dt,BodyGain*(rig.P.art?.tissue??0),rig.GearDamping,FitClothing?rig.contact?.Compression??0:0);
  // Filter air velocity in world space. This moves the equilibrium of the
  // existing solver, keeping collisions, angular limits and authored wind.
  if(jump||hair<=0||HairDrag<=0)slip=Vector3.zero;
  else slip=Vector3.Lerp(slip,Vector3.ClampMagnitude(-travel/dt,8),1-Mathf.Exp(-14*dt));
  Contacts?.Begin(FitClothing?CollisionQuality:MotionContacts.Quality.Legacy,jump);
  long beforeStart=trace==null?0:MotionProfile.Now();
  if(FitClothing)rig.motion?.BeforeSprings(dt,cloth,jump);
  if(trace!=null)trace.Before=MotionProfile.Ms(MotionProfile.Now()-beforeStart);
  if(rig.P.outfit==null)Expressions(Mathf.Min(.05f,dt),blink,ears);
  var earAxis=head?head.rotation*headAxis:Vector3.forward;
  float scale=rig.VisualScale;
  var chest=new Capsule();var legL=new Capsule();var legR=new Capsule();
  var contacts=rig.P.art?.role?.contacts;
  if(spine&&neck)chest=new Capsule{a=MotionSpace.Offset(hip,spine),b=MotionSpace.Offset(hip,neck),radius=(contacts?.chestRadius??.114f)*scale};
  if(left&&right&&kneeL&&kneeR){
   legL=new Capsule{a=left.position,b=kneeL.position,radius=(contacts?.thighRadius??.084f)*scale};
   legR=new Capsule{a=right.position,b=kneeR.position,radius=(contacts?.thighRadius??.084f)*scale};
  }
  var skull=new Capsule();
  var scalp=head?MotionSpace.Offset(hip,head):Vector3.zero;
  if(head && contacts?.headRadius>0){
   var up=head.rotation*headUp;
   skull=new Capsule{a=scalp,b=scalp+up*(.064f*scale),radius=contacts.headRadius*scale};
  }
  foreach(var sphere in balls){
   sphere.center=sphere.t.TransformPoint(sphere.local);
   sphere.relative=MotionSpace.Offset(hip,sphere.t)+sphere.t.TransformVector(sphere.local);
  }
  if(!jump)foreach(var tuning in tunings)tuning.Update(dt,frequencyScale,dampingScale);
  float hairCarry=Mathf.Lerp(.84f,.946f,HairDrag);
  if(trace!=null)trace.Setup=trace.Lap();
  ++generation;
  foreach(var j in joints){
   var t=j.bone;
   var parent=j.parent.bone;
   var rotation=j.parent.Read(generation);
   if(j.group==Group.Ear){
    t.rotation=M.Compose(M.Compose(Quaternion.AngleAxis(Twitch*j.ear,earAxis),rotation),j.rest);continue;
   }
   bool locks=j.hair;
   float strength=locks?hair:(j.group==Group.Strap||j.group==Group.Ribbon||j.group==Group.Metal)?ornaments:cloth;
   strength*=1-j.gearWeight*rig.GearDamping;
   var bind=M.Compose(rotation,j.rest);
   // Blend from the uncorrected local pivot each step, never the previous simulation.
   if(j.follow>0){
    t.position=Vector3.Lerp(parent.TransformPoint(j.local),j.guide.TransformPoint(j.guidePoint),j.follow);
    bind=Quaternion.Slerp(bind,M.Compose(j.guide.rotation,j.guideRotation),j.follow);
   }
   // Store hair anchors relative to the hips. A solved parent's anchor
   // is already available on this frame (parent-first order).
   var origin=!locks?t.position:j.parentHair!=null?
    M.Add(j.parentHair.lastAnchor,parent.TransformVector(t.localPosition)):
    j.scalpChild?M.Add(scalp,head.TransformVector(t.localPosition)):MotionSpace.Offset(hip,t);
   var target=M.Rotate(bind,j.tip);
   bool hasFrame=j.reference!=null;
   var reference=hasFrame?M.Compose(j.reference.Read(generation),j.relative):bind;
   if(j.gravity>0){
    // Gravity is applied once in attachment space, not once per ancestor.
    var axis=M.Rotate(reference,j.tip);
    var down=Vector3.Slerp(axis,M.Mul(Vector3.down,axis.magnitude),j.gravity);
    var hanging=M.Compose(Quaternion.FromToRotation(axis,down),reference);
    bind=Quaternion.Slerp(bind,hanging,.48f);
    target=M.Rotate(bind,j.tip);
   }
   if(j.windDegrees!=0&&rig.motion!=null&&strength>0&&FitClothing&&!jump){
    var air=rig.motion.Airflow(j.windDelay);
    var axis=M.Cross(target.normalized,air);
    bind=M.Compose(Quaternion.AngleAxis(j.windDegrees*axis.magnitude,axis),bind);
    target=M.Rotate(bind,j.tip);
   }
   var move=M.Sub(origin,j.lastAnchor);
   if(locks)move=M.Add(move,travel);
   j.lastAnchor=origin;
   if(jump||strength<=0||M.Dot(move,move)>.16f){
    j.velocity=default;j.offset=target;t.rotation=bind;continue;
   }
   // Solve a damped tip spring analytically, preserving length and limiting local bend.
   var coeff=j.coefficients;
   // Most root translation follows the actor. Rapid turns still move the chain pivots.
   // Remove the root component only when airflow models it. Counting
   // both drives saturates short locks even at walking speed.
   float carry=locks?hairCarry:.84f;
   var drive=MotionMath.Drive(move,travel,carry,dt);
   Vector3 drag=default;
   if(locks&&HairDrag>0){
    float amount=j.group==Group.Fringe ? .004f : j.group==Group.Side ? .012f : .024f;
    drag=M.Mul(Vector3.ProjectOnPlane(slip,target),amount*HairDrag*j.length*M.Unit(j.inertia*2));
    drag=M.Limit(drag,j.length*j.limit*.62f);
   }
   var delta=M.Spring(ref j.velocity,j.offset,target,drag,drive,j.inertia,coeff.decay,coeff.c,coeff.d,coeff.s,coeff.k);
   var point=M.Add(M.Add(M.Add(origin,target),drag),delta);
#if CB_CLIENT
   if(customSpring){
    var tip=M.Add(M.Add(target,drag),delta);
    var edit=new API.SpringTip(j.name,dt,j.length,target.x,target.y,target.z,
     tip.x,tip.y,tip.z,j.velocity.x,j.velocity.y,j.velocity.z);
    if(API.Foundation.SolveSpring(rig.ExtensionActor,ref edit)){
     point=origin+new Vector3(edit.X,edit.Y,edit.Z);
     j.velocity=new Vector3(edit.Vx,edit.Vy,edit.Vz);
    }
   }
#endif
   if(locks&&skull.radius>0)skull.Push(ref point);
   if(j.group==Group.Hair||j.group==Group.Side)chest.Push(ref point);
   if(j.group==Group.Tail||j.group==Group.Ribbon||j.group==Group.Skirt||j.group==Group.Strap||j.group==Group.Coat){legL.Push(ref point);legR.Push(ref point);}
   if(CollisionQuality!=MotionContacts.Quality.Legacy)foreach(var ball in j.tests){
    var a=j.pmx;var b=ball.data;
    var centerOfBall=locks?ball.relative:ball.center;
    var diff=M.Sub(point,centerOfBall);float len=M.Dot(diff,diff),radius=(a.radius+b.radius)*scale;
    if(len>1e-10f&&len<radius*radius)point=M.Add(centerOfBall,M.Mul(diff,radius/MathF.Sqrt(len)));
   }
   var free=M.Sub(point,origin);
   if(M.Dot(free,free)<1e-9f)free=target;
   float limit=j.limit*Math.Max(1f,strength);
   float cos=locks&&strength>1?Mathf.Cos(limit):j.limitCos;
   var bend=locks?MotionSpace.Bend(target,free,limit,cos):Vector3.RotateTowards(target,free,limit,0);
   j.offset=bend;
   // Keep Unity's projection. Last-bit differences here feed back into later frames.
   j.velocity=M.Limit(Vector3.ProjectOnPlane(j.velocity,bend),coeff.k*j.length*limit*1.7f);
   var mix=Vector3.LerpUnclamped(target,bend,strength);
   var actual=locks?(strength==1?bend:MotionSpace.Bend(target,mix,limit,cos)):
    Vector3.RotateTowards(target,mix,limit,0);
   var result=M.Compose(locks?MotionSpace.Swing(target,actual):Quaternion.FromToRotation(target,actual),bind);
   if(hasFrame)result=Quaternion.RotateTowards(reference,result,j.cone);
   t.rotation=result;
  }
  if(trace!=null)trace.Chains=trace.Lap();
  if(FitClothing){
   var cycles=trace?.ReadCycles;
   long startCycles=cycles?.Invoke()??0;
   rig.motion?.AfterSprings(true);
   if(trace!=null)trace.After=trace.Lap();
   rig.contact?.Solve(dt,jump,rig.contactDance);
   if(trace!=null)trace.Upper=trace.Lap();
   rig.hem?.Fit();
   if(trace!=null){
    trace.Hem=trace.Lap();
    trace.Fit=trace.After+trace.Upper+trace.Hem;
    if(startCycles>0)trace.FitCycles=Math.Max(0,(cycles?.Invoke()??0)-startCycles);
   }
   Contacts?.Solve(dt,trace,ReducePasses);
  }
  rig.UpdateForearms();
  if(trace!=null)trace.Arms=trace.Lap();
 }
}
}
