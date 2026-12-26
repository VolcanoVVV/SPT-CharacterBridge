using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using CharacterBridge;
using Object=UnityEngine.Object;

// Tools/TestUnity6Interactions.ps1 supplies the isolated Unity project, runtime,
// client bindings, test fixtures, host paths and verified role bundles.
public static class InteractionTests {
 static void Check(bool ok,string message){if(!ok)throw new Exception(message);}
 public static void Run()=>Run(false);
 static void CheckAnimator(){
  var root=new GameObject("Preview animation test");
  var controller=new UnityEditor.Animations.AnimatorController();
  var other=new GameObject("Pooled animation test");
  var first=root.AddComponent<Animator>();
  var second=other.AddComponent<Animator>();
  var typeKey=Animator.StringToHash("weapon");
  var operationKey=Animator.StringToHash("operation");
  try{
   controller.AddParameter("weapon",AnimatorControllerParameterType.Int);
   controller.AddParameter("operation",AnimatorControllerParameterType.Bool);
   controller.AddLayer("Preview");
   var graph=controller.layers[0].stateMachine;
   graph.defaultState=graph.AddState("Idle");
   using var lease=new PreviewAnimator();
   HoldMotion Sample(){
    PreviewAnimator.Read(lease.Current,typeKey,operationKey,out var type,out var moving);
    return PreviewGrip.Motion(type,7,8,9,10,moving);
   }
   Check(Sample()==HoldMotion.Shared,"missing animator reused an operation");
   foreach(var animator in new[]{first,second}){
    animator.runtimeAnimatorController=controller;
    animator.Rebind();animator.Update(0);
    Check(animator.isInitialized,"preview controller did not initialize");
    animator.SetInteger(typeKey,7);
   }
   // No callbacks. Join mid-operation, see a delayed idle, then cancellation.
   first.SetBool(operationKey,true);
   lease.Bind(first);
   Check(Sample()==HoldMotion.Inspect&&Sample()==HoldMotion.Inspect,"joined or delayed operation");
   first.SetBool(operationKey,false);
   Check(Sample()==HoldMotion.Firearm,"operation did not settle");
   first.SetBool(operationKey,true);first.SetBool(operationKey,false);
   Check(Sample()==HoldMotion.Firearm,"same-frame cancellation");
   first.SetBool(operationKey,true);
   lease.Bind(second);
   Check(Sample()==HoldMotion.Firearm,"operation leaked across animators");
   second.SetInteger(typeKey,9);second.SetBool(operationKey,true);
   Check(Sample()==HoldMotion.Melee,"gesture changed item category");
   second.SetInteger(typeKey,8);
   Check(Sample()==HoldMotion.Inspect,"one-handed operation");
   second.SetBool(operationKey,false);
   for(int i=0;i<64;i++)Sample();
   long start=GC.GetAllocatedBytesForCurrentThread();
   for(int i=0;i<1000;i++)Check(Sample()==HoldMotion.Firearm,"unstable operation");
   long bytes=GC.GetAllocatedBytesForCurrentThread()-start;
   Check(bytes==0,"animator sample allocated "+bytes);
   lease.Bind(null);
   Check(Sample()==HoldMotion.Shared,"stale controller");
   Debug.Log("ANIMATOR STATE PASS reads=1000 bytes="+bytes);
  }finally{Object.DestroyImmediate(root);Object.DestroyImmediate(other);Object.DestroyImmediate(controller);}
 }
 public static void Rifles(){CheckMotionMath();CheckPmxMaterials();CheckAnimator();Run(true);}
 static void CheckPmxMaterials(){
  var rng=new System.Random(48391);
  float Next()=>(float)(rng.NextDouble()*5-1);
  var v=new float[28];
  Vector4 actual=Vector4.one,edge=Vector4.one,gloss=Vector4.zero;
  Vector4 t=actual,e=edge,g=gloss;
  for(int n=0;n<8192;n++){
   if(n%8==0){
    t=actual=PmxMaterialMath.Four(Next(),Next(),Next(),Next());
    e=edge=Vector4.one;g=gloss=Vector4.zero;
   }
   for(int j=0;j<v.Length;j++)v[j]=Next();
   bool mul=(n&1)==0;
   float a=n%5==0?1:n%7==0?0:(float)(rng.NextDouble()*2-1);
   float Blend(float x,float value)=>mul?x*Mathf.LerpUnclamped(1,value,a):x+value*a;
   for(int i=0;i<4;i++){
    t[i]=Mathf.Clamp(Blend(Blend(t[i],v[i]),v[16+i]),0,4);
    e[i]=Mathf.Clamp(Blend(e[i],v[11+i]),0,4);
    g[i]+=a*((mul?v[20+i]-1:v[20+i])+.25f*(mul?v[4+i]-1:v[4+i]));
   }
   PmxMaterialMath.Apply(ref actual,ref edge,ref gloss,v,mul,a);
   if(!actual.Equals(t)||!edge.Equals(e)||!gloss.Equals(g))
    throw new Exception($"PMX material sample {n} actual={actual:R}/{edge:R}/{gloss:R} expected={t:R}/{e:R}/{g:R}");
  }
  Check(!PmxMaterialMath.Equal(Vector4.zero,new Vector4(0,0,0,1e-8f)),"Small alpha change lost");
  Debug.Log("PMX MATERIAL MATH PASS samples=8192");
 }
 static void CheckMotionMath(){
  CheckHandMath();
  var rng=new System.Random(7391);
  float Unit()=>(float)rng.NextDouble();
  Vector3 RandomPoint()=>new Vector3(Unit()-.5f,Unit()-.5f,Unit()-.5f);
  float peak=0;
  void Compare(Vector3 a,Vector3 b){
   float error=(a-b).magnitude;
   Check(error<=1e-6f,"motion kernel mismatch");
   peak=Mathf.Max(peak,error);
  }
  foreach(int rate in new[]{30,60,120}){
   float dt=1f/rate;
   for(int i=0;i<4096;i++){
    var original=RandomPoint();
    var offset=RandomPoint()*.03f;
    var axis=i%17==0?Vector3.zero:RandomPoint().normalized;
    float sin2=i%3==0?1:Unit(),blend=i%5==0?1:Unit(),limit=.006f/(.3f+Unit());
    var radial=offset-axis*Vector3.Dot(offset,axis);
    float gain=1/Mathf.Sqrt(Mathf.Max(.36f,1-blend*sin2))-1;
    var expected=original+Vector3.ClampMagnitude(radial*gain,limit);
    var point=original;
    bool written=MotionMath.Knuckle(ref point,original,offset,axis,sin2,blend,limit);
    Check(written==((expected-original).sqrMagnitude>1e-12f),"knuckle dirty flag");
    Compare(point,written?expected:original);
    Check(!MotionMath.Knuckle(ref point,original,offset,axis,sin2,blend,limit),"stable hand upload");

    var a=RandomPoint();var b=i%7==0?a:RandomPoint();
    point=i%13==0?a:a+offset;
    var dir=b-a;
    var line=a+dir*Mathf.Clamp01(Vector3.Dot(point-a,dir)/Mathf.Max(.00001f,dir.sqrMagnitude));
    var diff=point-line;float q=diff.sqrMagnitude,radius=Unit()*.04f;
    expected=q<radius*radius&&q>1e-9f?line+diff*(radius/Mathf.Sqrt(q)):point;
    MotionMath.Push(ref point,a,b,radius);
    Compare(point,expected);

    var move=RandomPoint()*.04f;var travel=RandomPoint()*.03f;
    float carry=.84f+.1f*Unit();
    var drive=Vector3.ClampMagnitude(move-carry*travel,dt*.75f);
    Compare(MotionMath.Drive(move,travel,carry,dt),drive);
    var velocity=RandomPoint();var drag=RandomPoint()*.01f;var target=RandomPoint()*.2f;
    float inertia=Unit(),k=5+Unit()*45,d=k*.7f,w=Mathf.Sqrt(k*k-d*d);
    float decay=Mathf.Exp(-d*dt),c=Mathf.Cos(w*dt),s=Mathf.Sin(w*dt)/w;
    var err=offset-target-drag-drive*inertia;
    var delta=decay*((c+d*s)*err+s*velocity);
    var next=decay*((c-d*s)*velocity-k*k*s*err);
    Compare(MotionMath.Spring(ref velocity,offset,target,drag,drive,inertia,decay,c,d,s,k),delta);
    Compare(velocity,next);
    Compare(MotionMath.Cross(move,axis),Vector3.Cross(move,axis));
    Compare(MotionMath.Scale(target,offset),Vector3.Scale(target,offset));
    var frame=Matrix4x4.TRS(move,Quaternion.Euler(axis*90),Vector3.one+offset);
    Compare(MotionMath.Point(frame,target),frame.MultiplyPoint3x4(target));
    Compare(MotionMath.Divide(offset,dt),offset/dt);
    Compare(MotionMath.Mix(move,target,sin2),Vector3.Lerp(move,target,sin2));
   }
  }
  Debug.Log($"MOTION MATH peak={peak:R}");
  Debug.Log("MOTION MATH PASS samples=12288");
 }
 static void CheckHandMath(){
  var rng=new System.Random(45102);
  float Signed()=>(float)(rng.NextDouble()*2-1);
  Vector3 Point()=>new Vector3(Signed(),Signed(),Signed());
  for(int i=0;i<4096;i++){
   var a=Quaternion.Euler(Point()*180);
   var b=Quaternion.Euler(Point()*180);
   var p=Point();var delta=Point()*.04f;
   float scale=.4f+.6f*(1+Signed());
   var q=MotionMath.Compose(a,b);
   Check(q.Equals(a*b),"rotation product");
   Check(MotionMath.Place(p,q,delta,scale).Equals(p+q*(delta*scale)) &&
         MotionMath.Origin(p,q,delta,scale).Equals(p-q*(delta*scale)),"hand pivot");
   if(i%16==0)q=Quaternion.identity;
   MotionMath.Bend(q,out var axis,out float sin2);
   var v=new Vector3(q.x,q.y,q.z);
   float sq=Mathf.Clamp01(v.sqrMagnitude);
   Check(sq==sin2&&axis.Equals(sq>1e-8f?v/Mathf.Sqrt(sq):Vector3.zero),"knuckle axis");
   var wrist=p-delta;
   Vector3 direction=Point().normalized;
   var local=MotionMath.Probe(a,p,wrist,scale,direction,out float contact);
   var expected=a*(p-wrist)/scale;
   float u=Vector3.Dot(expected,direction);
   float factor=Mathf.InverseLerp(.065f,.032f,u)*Mathf.InverseLerp(-.085f,-.025f,u);
   var basis=Point().normalized;
   float clearance=Signed()*.012f;
   float pressure=factor*Mathf.Clamp01((Vector3.Dot(expected,basis)-clearance)/.022f);
   Check(local.Equals(expected)&&contact==factor&&MotionMath.Pressure(local,basis,clearance,contact)==pressure,"cuff pressure");
  }
  Debug.Log("HAND MATH PASS samples=4096");
 }
 public static void Props()=>Run(false,true);
 public static void Wrists()=>Run(false,false,true);
 public static void WristBaseline()=>Run(false,false,true,true);
 static void Run(bool rifles,bool props=false,bool wrists=false,bool baseline=false){
  var mods=Path.Combine(Environment.GetEnvironmentVariable("CB_GAME"),"SPT_Runtime/user/mods");
  int count=0;
  foreach(string dir in Directory.GetDirectories(mods,"Volcano-*").OrderBy(x=>x)){
   string id=Path.GetFileName(dir).Substring("Volcano-".Length);
   if(!File.Exists(Path.Combine(dir,"bundles/characterbridge",id.ToLowerInvariant()+".bundle")))continue;
   Test(id,rifles,props,wrists,baseline);count++;
  }
  Check(count>0,"no installed test roles");

  if(!rifles&&!props&&!wrists){SizingChecks();GearVisibilityTests.Run();GearPassTests.Run();MeleeGripTests.Run();}
  Debug.Log("INTERACTION complete");
 }
 static void SizingChecks(){
  var body=new GameObject("size").transform;
  var anchor=new GameObject("eye").transform;
  var weapon=new GameObject("weapon").transform;
  var lift=new ViewLift();
  try{
   anchor.SetParent(body,false);weapon.SetParent(anchor,false);
   anchor.localPosition=Vector3.up*1.8f;
   using(var fit=new NativeSize(body)){
    Check(!fit.Apply(.3f)&&fit.Apply(.8f)&&fit.Includes(weapon),"stature validation");
    Check(Mathf.Abs(anchor.position.y-1.44f)<1e-5f,"world scaling");
    Check(fit.Apply(.8f)&&Mathf.Abs(anchor.position.y-1.44f)<1e-5f,"compounding size");
   }
   Check(body.localScale==Vector3.one,"unreleased native size");
   using(var fit=new NativeSize(body)){
    Check(fit.Apply(1.1f),"native rebind");
    body.localScale=Vector3.one*1.03f;
    Check(!fit.Apply(.8f),"overwrote foreign owner");
   }
   Check(body.localScale==Vector3.one*1.03f,"overwrote foreign scale on release");
   body.localScale=Vector3.one;
   lift.Add(weapon);lift.Add(anchor);lift.Add(weapon);
   lift.Move(BodySize.EyeShift(anchor.position.y,.8f));
   Check(Mathf.Abs(weapon.position.y-1.44f)<1e-5f,"nested view lift applied twice");
   body.position=Vector3.right;
   lift.Restore();
   Check(anchor.localPosition==Vector3.up*1.8f&&weapon.localPosition==Vector3.zero,"view lift restore");
   Debug.Log("SIZE PASS native/view/restore/ownership");
  }finally{lift.Restore();Object.DestroyImmediate(body.gameObject);}
 }
 // Use the three native forearm segments, including a continuous crossing
 // of the half-turn. Pure endpoint IK tests cannot see wrist collapse.
 static void CheckWrist(string id,Rig rig,Func<string,Transform> host,Func<string,Transform> display,
                        Transform item,HandValues settings,Action<bool,Vector3> setArm,bool baseline){
  var fore=display("LForearm1");var palm=display("LPalm");
  Check(palm.parent==fore,id+" unexpected wrist topology");
  var axis=palm.localPosition.normalized;
  var bones=rig.Skin.bones;
  var rest=bones.Select(t=>Quaternion.Inverse(t.rotation)*fore.rotation).ToArray();
  var at=Array.IndexOf(bones,palm);
  var seam=new List<BoneWeight>();
  foreach(var v in rig.Skin.sharedMesh.boneWeights){
   bool Palm(int i,float w)=>i==at&&w>.03f;
   bool Arm(int i,float w)=>w>.03f&&bones[i].IsChildOf(fore)&&!bones[i].IsChildOf(palm);
   if((Palm(v.boneIndex0,v.weight0)||Palm(v.boneIndex1,v.weight1)||Palm(v.boneIndex2,v.weight2)||Palm(v.boneIndex3,v.weight3))&&
      (Arm(v.boneIndex0,v.weight0)||Arm(v.boneIndex1,v.weight1)||Arm(v.boneIndex2,v.weight2)||Arm(v.boneIndex3,v.weight3)))seam.Add(v);
  }
  // RMS length of two initially orthogonal unit radii under the actual
  // linear blend weights. Zero is a pinched seam, one a rigid rotation.
  float Retention(){
   var x=Vector3.Cross(axis,Mathf.Abs(axis.y)<.8f?Vector3.up:Vector3.right).normalized;
   var y=Vector3.Cross(axis,x);
   var rot=bones.Select((t,i)=>t.rotation*rest[i]).ToArray();
   float min=1;
   foreach(var v in seam){
    Vector3 Blend(Vector3 u)=>v.weight0*(rot[v.boneIndex0]*u)+v.weight1*(rot[v.boneIndex1]*u)
       +v.weight2*(rot[v.boneIndex2]*u)+v.weight3*(rot[v.boneIndex3]*u);
    min=Mathf.Min(min,Mathf.Sqrt(.5f*(Blend(x).sqrMagnitude+Blend(y).sqrMagnitude)));
   }
   return min;
  }
  var f1=host("LForearm1");var f2=host("LForearm2");var f3=host("LForearm3");var end=host("LPalm");
  var r2=f2.localRotation;var r3=f3.localRotation;
  var chest=host("Spine3");
  setArm(true,chest.position+new Vector3(.09f,.08f,.26f));
  setArm(false,chest.position+new Vector3(-.06f,.03f,.37f));
  var tracked=bones.Where(t=>t==fore||t.parent==fore).ToArray();
  var pose=new Quaternion[tracked.Length];
  var scale=palm.localScale;var span=palm.localPosition;
  var trace=Environment.GetEnvironmentVariable("CB_WRIST_TRACE");
  var points=new[]{fore,palm,display("LDigit11"),display("LDigit21"),display("RPalm")};
  float worstStep=0,minimum=1,drift=0,recovery=0;
  foreach(int hz in new[]{30,60,120})foreach(bool preview in new[]{true,false}){
   rig.SetPreview(preview);
   var mode=preview?HoldMotion.Shared:HoldMotion.Firearm;
   void Step(int angle){
    f2.localRotation=r2;f3.localRotation=r3;
    var turn=Quaternion.AngleAxis(.5f*angle,(end.position-f1.position).normalized);
    f2.rotation=turn*f2.rotation;f3.rotation=turn*f3.rotation;
    rig.UpdateInteraction(item,mode,1,1,settings,1f/hz,0,MotionContacts.Quality.High);
   }
   foreach(int sign in new[]{1,-1}){
    rig.UpdatePose();
    foreach(int a in new[]{0,60,120,150,170,179,181,190}){
     Step(a*sign);
     if(a==150)minimum=Mathf.Min(minimum,Retention());
     if(a==179)for(int k=0;k<tracked.Length;k++)pose[k]=tracked[k].rotation;
     if(a==181)for(int k=0;k<tracked.Length;k++)worstStep=Mathf.Max(worstStep,Quaternion.Angle(pose[k],tracked[k].rotation));
     Check((palm.localPosition-span).sqrMagnitude<1e-10f&&palm.localScale==scale,id+" changed proportions");
     if(!string.IsNullOrEmpty(trace)){
      var line=new List<float>();
      foreach(var t in points){
       var v=t.position;line.AddRange(new[]{v.x,v.y,v.z});
       if(t!=fore)foreach(var u in new[]{t.forward,t.up})line.AddRange(new[]{u.x,u.y,u.z});
      }
      var o=rig.ItemOffset;line.AddRange(new[]{o.x,o.y,o.z});
      File.AppendAllText(trace,$"{id} {hz} {mode} {a*sign} "+string.Join(" ",line.Select(x=>x.ToString("R",System.Globalization.CultureInfo.InvariantCulture)))+"\n");
     }
    }
    for(int k=0;k<hz/2;k++)Step(150*sign);
    var settled=fore.rotation;
    for(int k=0;k<hz;k++)Step(150*sign);
    drift=Mathf.Max(drift,Quaternion.Angle(settled,fore.rotation));
    for(int k=0;k<hz/2;k++)
     rig.UpdateInteraction(item,HoldMotion.Reload,1,1,settings,1f/hz,0,MotionContacts.Quality.High);
    for(int k=0;k<hz;k++)Step(150*sign);
    recovery=Mathf.Max(recovery,Quaternion.Angle(settled,fore.rotation));
    rig.UpdatePose();var released=fore.rotation;
    rig.UpdatePose();Check(Quaternion.Angle(released,fore.rotation)<.1f,id+" release drift");
   }
  }
  Debug.Log($"WRIST {id} seam={seam.Count} min150={minimum:F3} step={worstStep:F2} drift={drift:F3} recovery={recovery:F3}");
  if(!baseline)Check(minimum>.6f&&worstStep<8&&drift<.2f&&recovery<.2f,id+" unstable wrist");
 }
 static void CheckRoster(Profile profile,Matcher matcher,List<SkinnedMeshRenderer> parts){
  var roster=new SkinRoster();
  roster.Register(profile);
  int groups=-1;
  void Reconcile(List<SkinnedMeshRenderer> visible){groups=matcher.Groups(visible).Count();}
  foreach(var part in parts)Check(roster.Observe(part),"missed clothing");
  Check(roster.Refresh(Reconcile)&&groups==1,"initial outfit");
  Check(!roster.Refresh(Reconcile),"redundant refresh");
  var head=parts[0];var bones=head.bones;
  head.bones=Array.Empty<Transform>();roster.Invalidate();
  Check(roster.Refresh(Reconcile)&&groups==0,"empty bone set");
  head.bones=bones;
  Check(roster.Refresh(Reconcile)&&groups==1,"late binding");
  head.bones=Array.Empty<Transform>();
  Check(roster.Observe(head,true)&&roster.Refresh(Reconcile)&&groups==0,"slot rebind");
  Check(!roster.Refresh(Reconcile),"empty slot reconciliation loop");
  head.bones=bones;
  Check(roster.Refresh(Reconcile)&&groups==1&&!roster.Refresh(Reconcile),"slot recovery");
  var copy=new GameObject("temporary slot").AddComponent<SkinnedMeshRenderer>();
  try{
   copy.sharedMesh=head.sharedMesh;copy.bones=bones;copy.rootBone=head.rootBone;
   Check(roster.Observe(copy)&&roster.Refresh(Reconcile)&&groups==0,"ambiguous head");
   copy.gameObject.SetActive(false);
   Check(roster.Refresh(Reconcile)&&groups==1,"inactive pool");
   head.forceRenderingOff=true;
   Check(roster.Refresh(Reconcile)&&groups==0,"foreign visibility");
  }finally{head.forceRenderingOff=false;Object.DestroyImmediate(copy.gameObject);}
  Check(roster.Refresh(Reconcile)&&groups==1&&roster.Count==parts.Count,"pool release");
  roster.Invalidate();
  try{roster.Refresh(_=>throw new InvalidOperationException("retry"));throw new Exception("missing failure");}
  catch(InvalidOperationException error)when(error.Message=="retry"){}
  Check(roster.Refresh(Reconcile)&&groups==1,"failed reconcile retry");
  roster.Clear();
  Check(roster.Count==0&&!roster.Refresh(Reconcile),"roster cleanup");
  Debug.Log("ROSTER PASS "+profile.id);
 }
 sealed class FailingMotion:RoleMotion {
  public override void Restore()=>throw new InvalidOperationException("extension restore");
 }
 static void CheckBindings(Profile p,GameObject prefab,List<SkinnedMeshRenderer> parts){
  var errors=new List<Exception>();
  bool reject=false;
  void Prepare(Rig r){
   r.SetPreview(true);
   if(reject)throw new InvalidOperationException("prepare");
  }
  using var bindings=new BodyBindings(p,prefab,Prepare,errors.Add);
  var head=parts[0];
  var alternate=new GameObject("replacement").AddComponent<SkinnedMeshRenderer>();
  alternate.sharedMesh=head.sharedMesh;alternate.bones=head.bones;alternate.rootBone=head.rootBone;
  var visible=new List<SkinnedMeshRenderer>(parts);
  try{
   head.forceRenderingOff=true;
   bindings.Reconcile(visible);
   Check(bindings.Count==0&&head.forceRenderingOff&&!parts[1].forceRenderingOff,"foreign ownership");
   head.forceRenderingOff=false;
   bindings.Reconcile(visible);
   Check(bindings.Count==1&&parts.All(r=>r.forceRenderingOff),"show complete body");
   var original=bindings[0];
   bindings.Reconcile(visible);
   Check(bindings.Count==1&&bindings[0]==original,"self-hidden drivers caused clone churn");
   Action<Rig> pose=r=>r.UpdatePose();
   for(int i=0;i<16;i++)bindings.Update(pose);
   long before=GC.GetAllocatedBytesForCurrentThread();
   for(int i=0;i<120;i++)bindings.Update(pose);
   long allocated=GC.GetAllocatedBytesForCurrentThread()-before;
   Check(allocated==0,"body update allocated "+allocated);
   // Reuse the same skins, meshes, root and bone names, but swap the
   // right palm object. Reusing the original links would pose a stale hand.
   var slot=parts.First(s=>s.bones.Any(t=>t&&t.name=="Base HumanRPalm"));
   var saved=slot.bones;
   var palm=saved.First(t=>t&&t.name=="Base HumanRPalm");
   var replacement=Object.Instantiate(palm.gameObject,palm.parent);
   replacement.name=palm.name;
   try{
    slot.bones=saved.Select(t=>t==palm?replacement.transform:t).ToArray();
    var root=original.Anchor;
    bindings.Reconcile(visible);
    Check(bindings.Count==1&&bindings[0]!=original&&bindings[0].Anchor==root&&!original.Model,"reused old palm link");
    var rebound=bindings[0];
    pose(rebound);
    var mapped=p.joints.Single(j=>j.driver==palm.name).source;
    var hand=rebound.Skin.bones.Single(b=>b.name==mapped);
    var start=hand.rotation;
    replacement.transform.localRotation*=Quaternion.Euler(0,35,0);
    pose(rebound);
    Check(Quaternion.Angle(start,hand.rotation)>20,"new native wrist did not drive display");
    slot.bones=saved;
    bindings.Reconcile(visible);
    Check(bindings.Count==1&&bindings[0]!=rebound&&!rebound.Model,"original wrist not restored");
    original=bindings[0];
    Debug.Log("PALM REBIND PASS "+p.id);
   }finally{slot.bones=saved;Object.DestroyImmediate(replacement);}
   visible[0]=alternate;
   bindings.Reconcile(visible);
   Check(bindings.Count==1&&!original.Model&&!head.forceRenderingOff&&alternate.forceRenderingOff,"replace one slot");
   visible.Add(head);
   bindings.Reconcile(visible);
   Check(bindings.Count==0&&visible.All(r=>!r.forceRenderingOff),"ambiguous replacement");
   visible.RemoveAt(visible.Count-1);visible[0]=head;
   reject=true;
   bindings.Reconcile(visible);
   Check(bindings.Count==0&&errors.Count==1&&errors[0].Message=="prepare"&&parts.All(r=>!r.forceRenderingOff),"prepare rollback");
   reject=false;
   bindings.Reconcile(visible);
   var failed=bindings[0];
   failed.motion=new FailingMotion();
   bindings.Update(r=>throw new InvalidOperationException("pose"));
   Check(bindings.Count==0&&!failed.Model&&parts.All(r=>!r.forceRenderingOff)&&errors.Count==3&&
         errors[1].Message=="extension restore"&&errors[2].Message=="pose","fault recovery");
   bindings.Reconcile(visible);
   Check(bindings.Count==1,"retry after fault");
   // Same outfit on two independent skeletons, one of which is recycled.
   var second=Object.Instantiate(head.rootBone.root.gameObject);
   try{
    second.transform.position+=Vector3.right*2;
    var map=second.GetComponentsInChildren<Transform>(true).ToDictionary(t=>t.name);
    var other=new List<SkinnedMeshRenderer>();
    foreach(var part in parts){
     var copy=new GameObject("slot").AddComponent<SkinnedMeshRenderer>();
     copy.transform.SetParent(second.transform,false);
     copy.sharedMesh=part.sharedMesh;
     copy.bones=part.bones.Select(t=>map[t.name]).ToArray();
     copy.rootBone=map[part.rootBone.name];
     other.Add(copy);
    }
    visible.AddRange(other);
    var first=bindings[0];
    bindings.Reconcile(visible);
    Check(bindings.Count==2&&bindings[0]==first&&bindings[1].Anchor!=first.Anchor,"two actors");
    var peer=bindings[1];
    bindings.Update(r=>{if(r==first)throw new InvalidOperationException("first actor");pose(r);});
    Check(bindings.Count==1&&bindings[0]==peer&&peer.Showing&&parts.All(r=>!r.forceRenderingOff)&&
          other.All(r=>r.forceRenderingOff)&&errors.Count==4&&errors[3].Message=="first actor","peer isolation");
    visible.RemoveRange(parts.Count,other.Count);
    bindings.Reconcile(visible);
    Check(bindings.Count==1&&!peer.Model&&other.All(r=>!r.forceRenderingOff)&&
          parts.All(r=>r.forceRenderingOff),"peer release");
   }finally{Object.DestroyImmediate(second);}
   bindings.Dispose();bindings.Dispose();
   bindings.Reconcile(visible);
   Check(bindings.Count==0&&parts.All(r=>!r.forceRenderingOff),"terminal dispose");
   Debug.Log("BINDINGS PASS "+p.id+" 120 updates="+allocated);
  }finally{Object.DestroyImmediate(alternate.gameObject);}
 }
 static void CheckOverviewOwnership(Profile p,GameObject prefab,List<SkinnedMeshRenderer> parts){
  var root=new GameObject("Preview owner");
  var errors=new List<Exception>();
  var original=parts.Select(part=>part.transform.parent).ToArray();
  try{
   foreach(var part in parts)part.transform.SetParent(root.transform,true);
   using(var view=new OverviewRig(root.transform,p,prefab,parts,errors.Add)){
    Check(view.Tick()&&view.Current.Preview&&view.Current.Skin.enabled&&!view.Current.Skin.forceRenderingOff,
      "visible overview skin");
    var model=view.Current.Model;
    parts[0].transform.SetParent(original[0],true);
    Check(!view.Tick()&&!model&&parts.All(part=>!part.forceRenderingOff),"pooled slot escaped preview");
   }
   using(var mixed=new OverviewRig(root.transform,p,prefab,parts,errors.Add)){
    Check(!mixed.Tick()&&errors.Count==1&&errors[0].Message=="Foreign overview driver"&&
          parts.All(part=>!part.forceRenderingOff),"foreign driver rollback");
   }
   parts[0].transform.SetParent(root.transform,true);
   using(var next=new OverviewRig(root.transform,p,prefab,parts,errors.Add)){
    Check(next.Tick(),"preview reentry");
    parts[1].enabled=false;
    Check(!next.Tick()&&!parts[1].enabled&&parts.All(part=>!part.forceRenderingOff),"outfit change restore");
    parts[1].enabled=true;
   }
   Check(errors.Count==1,"unexpected preview errors");
   Debug.Log("OVERVIEW OWNERSHIP PASS "+p.id);
  }finally{
   for(int i=0;i<parts.Count;i++)parts[i].transform.SetParent(original[i],true);
   Object.DestroyImmediate(root);
  }
 }
 static void CheckFingerSurface(Profile p,SkinnedMeshRenderer skin,Transform[] bones,Mesh original,ArmSkin fit){
  Check(fit.Driver is FirstPersonHands.Binding,p.id+" missing dual hand pose");
  var pose=(FirstPersonHands.Binding)fit.Driver;
  var mesh=skin.sharedMesh;
  int shape=mesh.GetBlendShapeIndex("PMX_Rest");
  var delta=new Vector3[mesh.vertexCount];
  mesh.GetBlendShapeFrameVertices(shape,0,delta,null,null);
  var rest=original.vertices;
  for(int i=0;i<rest.Length;i++)rest[i]+=delta[i];
  var weights=original.boneWeights;
  var initial=bones.Select(b=>b.localRotation).ToArray();
  var nodes=new FirstPersonHands.Binding.Node[bones.Length];
  foreach(var joint in pose.joints.Values)nodes[joint.index]=joint;
  var baked=new Mesh();
  try{
   float worst=0;
   double before=0,after=0;
   int samples=0;
   var data=p.hands;
   for(int step=0;step<4;step++){
    for(int i=0;i<bones.Length;i++){
     var name=bones[i].name;
     if(name.Contains("Digit"))bones[i].localRotation=initial[i]*Quaternion.Euler(0,step*4,step*21);
     else if(name.EndsWith("Palm"))bones[i].localRotation=initial[i]*Quaternion.Euler(step*11,step*17,step*7);
    }
    fit.Set(1);
    skin.SetBlendShapeWeight(shape,0);
    fit.Set(1);
    Check(pose.RestWeight==100,"same-frame rest weight lost");
    float scale=p.scale*fit.Scale;
    for(int h=0;h<2;h++){
     var side=data.sides[h];
     string suffix=h==0?"_l":"_r";
     var roots=pose.palms[h].fingers;
     void Span(float dist,float expected){worst=Mathf.Max(worst,Mathf.Abs(dist/fit.Scale-expected));}
     Span(Vector3.Distance(roots[0].point,roots[3].point),side.width);
     int index=0;
     foreach(var digit in new[]{"thumb","index","middle","ring","pinky"}){
      var tip=pose.joints[digit+"_03"+suffix];
      Span(Vector3.Distance(tip.parent.point,tip.parent.parent.point),side.lengths[index++]);
      Span(Vector3.Distance(tip.point,tip.parent.point),side.lengths[index++]);
     }
    }
    skin.BakeMesh(baked);
    var drawn=baked.vertices;
    for(int i=0;i<weights.Length;i++){
     var weight=weights[i];
     if(weight.weight1<.01f||weight.weight2>0)continue;
     var a=nodes[weight.boneIndex0];var b=nodes[weight.boneIndex1];
     if(a==null||b==null||a.reverse||b.reverse)continue;
     var joint=a.parent==b?a:b.parent==a?b:null;
     if(joint==null)continue;
     var v=rest[i]-joint.origin;
     if(v.magnitude*p.scale>.025f)continue;
     var raw=(a.rotation*v)*weight.weight0+(b.rotation*v)*weight.weight1;
     float expected=v.magnitude*scale;
     var actual=skin.transform.TransformPoint(drawn[i])-joint.point;
     before+=Math.Abs(expected-raw.magnitude*scale);
     after+=Math.Abs(expected-actual.magnitude);
     samples++;
    }
   }
   int curlIndex=Array.FindIndex(bones,t=>t.name.EndsWith("LDigit21",StringComparison.Ordinal));
   void Curl(int j){
    bones[curlIndex].localRotation=initial[curlIndex]*Quaternion.Euler(0,0,10+j%47);
    fit.Set(1);
   }
   for(int j=0;j<12;j++)Curl(j);
   long prior=GC.GetAllocatedBytesForCurrentThread();
   for(int j=0;j<120;j++)Curl(j);
   long bytes=GC.GetAllocatedBytesForCurrentThread()-prior;
   Check(bytes==0,"Moving finger allocations "+bytes);
   // Both transform paths must capture late edits within one frame.
   bool paired=FirstPersonHands.Binding.pairedRead;
   try{
    FirstPersonHands.Binding.pairedRead=false;
    Curl(2);
    var reference=mesh.bindposes;
    skin.BakeMesh(baked);
    var vertices=baked.vertices;
    var shapes=Enumerable.Range(0,mesh.blendShapeCount).Select(skin.GetBlendShapeWeight).ToArray();
    // Compare the same starting state. A round trip through another pose
    // legitimately retains sub-micron differences below the upload limit.
    FirstPersonHands.Binding.pairedRead=true;
    Curl(2);
    skin.BakeMesh(baked);
    Check(reference.SequenceEqual(mesh.bindposes)&&vertices.SequenceEqual(baked.vertices)&&
          shapes.SequenceEqual(Enumerable.Range(0,mesh.blendShapeCount).Select(skin.GetBlendShapeWeight)),
          "hand sample parity");
    Curl(45);
    Check(!reference.SequenceEqual(mesh.bindposes),"late curl ignored");
    foreach(var joint in pose.joints.Values)
     Check(joint.sourcePosition.Equals(bones[joint.index].position)&&
           joint.sourceRotation.Equals(bones[joint.index].rotation),"paired transform read");
    Debug.Log("HAND SAMPLE PASS "+p.id);
   }finally{FirstPersonHands.Binding.pairedRead=paired;}
   Debug.Log($"HAND VOLUME {p.id} count={samples} bytes={bytes} scale={fit.Scale:F3} boneError={worst*1000:F5}mm raw={1000*before/samples:F4}mm fitted={1000*after/samples:F4}mm");
   Check(worst<.00001f&&samples>100&&after<before*.55,"Finger proportions "+p.id);
  }finally{
   for(int i=0;i<bones.Length;i++)bones[i].localRotation=initial[i];
   fit.Set(1);
   Object.DestroyImmediate(baked);
  }
 }
 static void CheckHandBindings(Profile p,GameObject prefab,string dir,AssetBundle pack,RigAssets assets,Shader shader){
  var file=Path.GetFullPath(Path.Combine(dir,"volcano_"+p.id.ToLowerInvariant(),"hands.bundle"));
  var bundle=AssetBundle.LoadFromFile(file);
  var root=new GameObject("Hand binding fixture");
  try{
   var mesh=bundle.LoadAllAssets<GameObject>().Single().GetComponentInChildren<SkinnedMeshRenderer>(true).sharedMesh;
   var sourceBindposes=mesh.bindposes.ToArray();
   var paths=File.ReadAllLines("../hand.paths");
   var bones=CharacterBridge.Tests.ProbeSkeleton.Create(root,paths,mesh);
   var host=root.AddComponent<SkinnedMeshRenderer>();
   host.sharedMesh=mesh;host.rootBone=bones[0];
   int shape=mesh.GetBlendShapeIndex("PMX_Rest");
   if(shape>=0)host.SetBlendShapeWeight(shape,17);
   var roster=new SkinRoster();roster.Register(p);
   var avatar=prefab.GetComponentInChildren<SkinnedMeshRenderer>(true);
   var errors=new List<Exception>();
   using var hands=new HandBindings(p,avatar,new HandValues(),errors.Add);
   Action<List<SkinnedMeshRenderer>> refresh=hands.Reconcile;
   void Tick(){roster.Refresh(refresh);hands.Update(1,MotionContacts.Quality.High);}
   Check(roster.Observe(host,true),"unseen hand skin");
   Tick();Check(hands.Count==0,"premature hand binding");
   var partial=(Transform[])bones.Clone();partial[10]=null;
   host.bones=partial;Tick();Check(hands.Count==0,"partial finger array");
   host.bones=bones;Tick();
   Check(hands.Count==1&&host.sharedMesh!=mesh,"late hand skeleton");
   var copy=host.sharedMesh;
   if(p.id=="Perlica"&&shape<0){
    var changed=Object.Instantiate(mesh);
    try{
     var uv=changed.uv;
     uv[changed.triangles[0]]=new Vector2(1111,-3333);
     changed.uv=uv;
     Check(!PartRest.RecoverHands(changed,avatar.sharedMesh,bones,Vector3.left,Vector3.right)&&
       changed.blendShapeCount==0&&changed.vertices.SequenceEqual(mesh.vertices),"unmatched hand topology accepted");
    }finally{Object.DestroyImmediate(changed);}
   }
   for(int i=0;i<16;i++)Tick();
   long before=GC.GetAllocatedBytesForCurrentThread();
   for(int i=0;i<120;i++)Tick();
   long bytes=GC.GetAllocatedBytesForCurrentThread()-before;
   Check(bytes==0&&host.sharedMesh==copy,"unstable hand updates "+bytes);
   Check(mesh.bindposes.SequenceEqual(sourceBindposes),"host hand bindposes mutated");
   var alternate=CharacterBridge.Tests.ProbeSkeleton.Create(root,paths,mesh);
   alternate[0]=bones[0];
   host.bones=alternate;roster.Observe(host,true);Tick();
   Check(hands.Count==1&&host.sharedMesh!=mesh&&host.sharedMesh!=copy,"pooled finger hierarchy");
   host.enabled=false;Tick();
   Check(hands.Count==0&&host.sharedMesh==mesh&&(shape<0||host.GetBlendShapeWeight(shape)==17),"disable hand restoration");
   host.enabled=true;Tick();Check(hands.Count==1&&host.sharedMesh!=mesh,"hand reactivation");
   host.bones=partial;roster.Observe(host,true);Tick();
   for(int i=0;i<100;i++)Tick();
   Check(hands.Count==0&&host.sharedMesh==mesh,"incomplete pooled skin");
   host.bones=alternate;
   for(int i=0;i<16;i++)Tick();
   Check(hands.Count==1,"bounded retry did not recover");
   host.bones=partial;roster.Observe(host,true);Tick();
   for(int i=0;i<100;i++)Tick();
   host.bones=alternate;roster.Observe(host,true);Tick();
   Check(hands.Count==1,"rebind must bypass deferred scan");
   var foreign=Object.Instantiate(mesh);
   try{
    foreign.name="unrelated mesh";host.sharedMesh=foreign;Tick();
    Check(hands.Count==0&&host.sharedMesh==foreign,"replaced foreign mesh");
    host.sharedMesh=mesh;Tick();Check(hands.Count==1,"hand reacquisition");
    hands.Dispose();hands.Dispose();roster.Invalidate();Tick();
    Check(hands.Count==0&&host.sharedMesh==mesh&&host.bones.SequenceEqual(alternate)&&errors.Count==0,"terminal hand release");
   }finally{Object.DestroyImmediate(foreign);}
   var equipped=true;
   using var resources=new PortraitResources(part=>AssetBundle.LoadFromFile(
    Path.GetFullPath("../Build/ClientResources/characterbridge-"+part.ToLowerInvariant()+".bundle")));
   resources.Activate();
   var style=new PortraitStyle();
   style.Apply(resources.Contour,1);
   using(var scene=new PreviewStage(p,pack,assets,avatar.sharedMaterials,shader,0,new EyeSettings(),new GazeSettings(),
    s=>equipped,null,Debug.Log,s=>equipped)){
    style.Apply(scene.Effect);
    bool first=true;
    scene.LocalFirstPerson=s=>first;
    scene.BindHands(new HandValues());
    host.sharedMaterials=bundle.LoadAllAssets<GameObject>().Single().GetComponentInChildren<SkinnedMeshRenderer>(true).sharedMaterials;
    host.bones=partial;
    scene.Observe(host);scene.Tick(1f/60);
    Check(scene.Hands==0&&scene.Hosts==1&&scene.Actors==0,"partial FP ownership");
    host.bones=bones;
    for(int i=0;i<12;i++)scene.Tick(1f/60);
    var live=host.sharedMesh;
    Check(scene.Hands==1&&live!=mesh,"FP ownership not recovered");
    var camera=new GameObject("isolated FPS").AddComponent<Camera>();
    var target=RenderTexture.GetTemporary(384,384,24,RenderTextureFormat.ARGB32);
    try{
     camera.enabled=false;
     camera.allowHDR=camera.allowMSAA=false;
     camera.targetTexture=target;
     camera.orthographic=true;
     camera.orthographicSize=1;
     camera.transform.position=host.bounds.center-Vector3.forward*3;
     camera.renderingPath=RenderingPath.DeferredShading;
     host.localBounds=new Bounds(Vector3.zero,Vector3.one*8);
     int submitted=0;
     ArmSkin sceneArm=null;
     scene.HandGear=(cam,fit)=>{sceneArm=fit;Check(cam==camera&&fit.Skin==host,"FP gear ownership");submitted++;};
     Check(scene.Prepare(camera)&&scene.Effect.InstancePaint(host)?.Length==host.sharedMaterials.Length,"FP portrait "+scene.Effect.Status);
     camera.Render();
     scene.After(camera);
     Check(submitted==1&&scene.Effect.LastDraws==1&&scene.Effect.LastHosts==1,"FP draw count");
     Check(scene.Effect.ReadWork(camera,out var bytesUsed,out var pixels)&&bytesUsed>0&&pixels>0,"FP empty commands");
     if(p.id=="Daniya"||p.id=="Perlica")CheckFingerSurface(p,host,bones,mesh,sceneArm);
     scene.ArmStrength=0;scene.Tick(1f/60);
     var baked=new Mesh();
     try{
      host.BakeMesh(baked);
      var neutral=baked.vertices;
      float Drift(){
       host.BakeMesh(baked);
       var current=baked.vertices;
       Check(current.Length==neutral.Length&&current.Length>0,"FP vertex count changed");
       float drift=0;
       for(int i=0;i<current.Length;i++){
        var distance=Vector3.Distance(neutral[i],current[i]);
        Check(distance<1,"FP invalid fitted point");
        drift=Mathf.Max(drift,distance);
       }
       return drift;
      }
      scene.ArmStrength=ArmSize.MaxStrength;scene.Tick(1f/60);
      var movement=Drift();
      Check(host.sharedMesh==live&&movement>.0001f,"FP strength did not move skin "+movement);
      scene.ArmStrength=0;scene.Tick(1f/60);
      var reset=Drift();
      Check(reset<.00001f,"FP reset drift "+reset);
      Debug.Log($"HAND SCALE PASS {p.id} move={movement:F6} reset={reset:F6}");
     }finally{Object.DestroyImmediate(baked);}
     first=false;scene.Tick(1f/60);
     Check(!scene.Prepare(camera)&&scene.Hands==0&&host.sharedMesh==mesh&&camera.commandBufferCount==0,"FP camera ownership leaked into third person");
     first=true;scene.Tick(1f/60);
     Check(scene.Hands==1&&host.sharedMesh!=mesh,"FP did not regain the driver");
     host.enabled=false;scene.Tick(1f/60);
     Check(scene.Hands==0&&host.sharedMesh==mesh,"FP visibility restore");
     host.enabled=true;scene.Tick(1f/60);
     Check(scene.Hands==1&&host.sharedMesh!=mesh,"FP reactivation");
     equipped=false;scene.Tick(1f/60);
     Check(scene.Hands==0&&scene.Hosts==0&&host.sharedMesh==mesh,"FP equipped ownership leak");
    }finally{
     camera.targetTexture=null;Object.DestroyImmediate(camera.gameObject);
     RenderTexture.ReleaseTemporary(target);
    }
   }
   Debug.Log("HAND STAGE PASS "+p.id+" late/paint/strength/hide/release");
   Debug.Log("HAND BINDINGS PASS "+p.id+" updates=120 bytes="+bytes);
  }finally{
   Object.DestroyImmediate(root);
   if(bundle)bundle.Unload(true);
  }
 }
 static void CheckMaterialChannels(Profile profile,GameObject prefab,AssetBundle bundle){
  var settings=profile.art.role;
  var slots=prefab.GetComponentInChildren<SkinnedMeshRenderer>(true).sharedMaterials;
  var portrait=bundle.LoadAsset<Shader>("assets/portrait.shader");
  RoleControl.ValidateShaders(settings,slots,portrait);
  var controls=settings.controls;
  var vector=controls.FirstOrDefault(c=>c.target=="vector");
  var scalar=controls.FirstOrDefault(c=>c.target=="float");
  Vector4 original=vector==null?default:slots[vector.slot].GetVector(vector.property);
  RoleControl.ValidateChannels(settings,slots,portrait);
  if(vector!=null&&scalar!=null){
   Check(slots[vector.slot].GetVector(vector.property).Equals(original),"mutated source material");
   void RejectChannel(RoleControl control,string property){
    var bad=JsonUtility.FromJson<RoleControl>(JsonUtility.ToJson(control));
    bad.property=property;
    var sample=new RoleSettings{controls=new[]{bad}};
    RoleControl.Validate(sample);
    try{RoleControl.ValidateChannels(sample,slots,portrait);}
    catch(InvalidDataException){return;}
    throw new Exception("accepted incompatible material property "+property);
   }
   RejectChannel(vector,scalar.property);
   RejectChannel(scalar,vector.property);
   RejectChannel(vector,"_CBMissingChannel");
  }
  Debug.Log("MATERIAL CHANNELS PASS "+profile.id+" controls="+controls.Length);
 }
 static void Test(string id,bool rifles,bool props,bool wrists,bool baseline){
  string dir=Path.Combine(Environment.GetEnvironmentVariable("CB_GAME"),"SPT_Runtime/user/mods/Volcano-"+id+"/bundles");
  var pack=AssetBundle.LoadFromFile(Path.Combine(dir,"characterbridge",id.ToLowerInvariant()+".bundle"));
  var p=CharacterAsset.Read(pack,CharacterAsset.Key(id));
  var prefab=pack.LoadAllAssets<GameObject>().Single();
  var paths=File.ReadAllLines("../upper.paths");
  var root=new GameObject("test");
  var bones=paths.Select(x=>new GameObject(x.Split('/').Last()).transform).ToArray();
  var parts=new List<SkinnedMeshRenderer>();var sources=new List<AssetBundle>();
  foreach(var part in new[]{"head","top","bottom"}){
   var bundle=AssetBundle.LoadFromFile(Path.GetFullPath(dir+"/volcano_"+id.ToLowerInvariant()+"/"+part+".bundle"));
   sources.Add(bundle);var orig=bundle.LoadAllAssets<GameObject>().Single().GetComponentInChildren<SkinnedMeshRenderer>(true);
   var sm=new GameObject(part).AddComponent<SkinnedMeshRenderer>();sm.sharedMesh=orig.sharedMesh;sm.bones=bones;sm.rootBone=bones[0];sm.sharedMaterials=orig.sharedMaterials;parts.Add(sm);
  }
  var bind=parts[0].sharedMesh.bindposes;
  for(int i=0;i<bones.Length;i++){
   var m=bind[i].inverse;bones[i].SetParent(root.transform,false);bones[i].SetPositionAndRotation(m.GetColumn(3),m.rotation);
  }
  for(int i=0;i<paths.Length;i++){
   var parent=paths.Where(x=>paths[i].StartsWith(x+"/")).OrderByDescending(x=>x.Length).FirstOrDefault();
   if(parent!=null)bones[i].SetParent(bones[Array.IndexOf(paths,parent)],true);
  }
  var matcher=new Matcher(p);
  if(matcher.Groups(parts.Take(2)).Any())throw new Exception("不完整套装被错误识别");
  if(!rifles&&!props&&!wrists){
   var assets=new RigAssets(pack,id);
   bool listed=assets.Addresses.Has(RigAddresses.Performance);
   bool required=p.package.requiredFeatures.Contains("PMX");
   Check(!required||listed,"required PMX missing");
   Check(listed==(p.art.role?.performance!=null),"unexpected PMX load");
   var resolved=CharacterAsset.ResolveDisplay(p,pack,null,assets);
   Check(resolved&&resolved==pack.LoadAsset<Shader>(RigAddresses.Portrait),"wrong embedded shader");
   Debug.Log("DISPLAY PASS "+id+" pmx="+listed+" shader="+resolved.name);
   CheckRoster(p,matcher,parts);CheckBindings(p,prefab,parts);
   CheckOverviewOwnership(p,prefab,parts);
   CheckHandBindings(p,prefab,dir,pack,assets,resolved);
   CheckMaterialChannels(p,prefab,pack);
   LiveOverviewTests.Run(p,prefab,paths,parts.Select(part=>part.sharedMesh).ToArray(),resolved,pack,assets);
   PreviewStageTests.Run(p,pack,assets,resolved,parts);
   OverviewMotionTests.Run(p,pack,assets,parts);
   int frames=CharacterBridge.Tests.BodyExercise.Run(p,prefab,paths,parts.Select(part=>part.sharedMesh).ToArray()).Count();
   Check(frames==31,"incomplete body exercise");
   Debug.Log("BODY PROBE PASS "+id+" frames="+frames);
  }
  if(rifles){
   using var probe=new Rig(p,prefab,matcher.Groups(parts).Single());
   probe.Show();probe.UpdatePose();
   RoleQuality.Verify(p,probe,bones);
  }
  using(var rig=new Rig(p,prefab,matcher.Groups(parts).Single())){

   rig.Show();rig.SetPreview(true);rig.UpdatePose();
   Transform Host(string n)=>bones.Single(b=>b.name=="Base Human"+n);
   Check(rig.SupportsHands,"test requires mapped fingers");
   Transform Display(string n){
    var joint=p.joints.Single(j=>j.driver=="Base Human"+n);
    return rig.Skin.bones.First(b=>b&&b.name==joint.source);
   }
   var dst=Display("RPalm");
   var startScale=dst.localScale;
   var wrist=Host("RPalm");
   var item=new GameObject("test prop").transform;
   item.SetParent(rig.Anchor,false);
   var cam=new GameObject("preview").AddComponent<Camera>();cam.enabled=false;
   var view=new RenderOffset();
   var settings=new HandValues();
   rig.SetPreview(false);
   var q=MotionContacts.Quality.High;
   var head=Host("Head");var face=Display("Head");var chest=Host("Spine3");
   var left=Host("LPalm");var leftDst=Display("LPalm");
   var a0=Host("RUpperarm");var b0=Host("LUpperarm");
   var ar=a0.localRotation;var br=b0.localRotation;
   var foreR=Host("RForearm1");var foreL=Host("LForearm1");
   var er=foreR.localRotation;var el=foreL.localRotation;
   void SetArm(bool right,Vector3 goal){
    var a=right?a0:b0;var b=right?foreR:foreL;var c=right?wrist:left;
    a.localRotation=right?ar:br;b.localRotation=right?er:el;
    var ab=Vector3.Distance(a.position,b.position);var bc=Vector3.Distance(b.position,c.position);
    var dir=goal-a.position;float d=Mathf.Clamp(dir.magnitude,Mathf.Abs(ab-bc)+.001f,ab+bc-.001f);dir.Normalize();
    float x=(ab*ab-bc*bc+d*d)/(2*d);
    var bend=Vector3.ProjectOnPlane(Vector3.down+Vector3.right*(right?.35f:-.35f),dir).normalized;
    var mid=a.position+dir*x+bend*Mathf.Sqrt(Mathf.Max(0,ab*ab-x*x));
    a.rotation=Quaternion.FromToRotation(b.position-a.position,mid-a.position)*a.rotation;
    b.rotation=Quaternion.FromToRotation(c.position-b.position,a.position+dir*d-b.position)*b.rotation;
   }
   if(wrists)CheckWrist(id,rig,Host,Display,item,settings,SetArm,baseline);
   else foreach(int hz in new[]{30,60,120}){
    float dt=1f/hz;
    if(props){
     var supportGoal=chest.position+new Vector3(-.06f,.03f,.37f);
     SetArm(true,chest.position+new Vector3(.09f,.08f,.26f));SetArm(false,supportGoal);
     float worst=0,late=0;
     foreach(var mode in new[]{HoldMotion.Melee,HoldMotion.Throwable,HoldMotion.Consume,HoldMotion.Treat,
            HoldMotion.Reload,HoldMotion.Inspect,HoldMotion.Interact,HoldMotion.Device,HoldMotion.QuickUse}){
      foreach(var part in new[]{TreatmentSite.Common,TreatmentSite.RightArm}){
       if(mode!=HoldMotion.Treat&&part!=TreatmentSite.Common)continue;
       bool other=part==TreatmentSite.RightArm;
       var driver=other?left:wrist;
       var achieved=other?leftDst:dst;
       item.SetPositionAndRotation(driver.position+driver.forward*.07f,driver.rotation);
       for(int f=0;f<hz/2;f++)rig.UpdateInteraction(item,mode,1,1,settings,dt,0,q,part);
       var sample=other?rig.LeftContact:rig.RightContact;
       worst=Mathf.Max(worst,sample.after);
       var factor=Mathf.Lerp(1,rig.ItemScale,p.ik);
       var localPoint=item.InverseTransformPoint(rig.ItemPivot+(sample.target-rig.ItemOffset-rig.ItemPivot)/factor);
       var localPalm=achieved.InverseTransformPoint(sample.actual);
       item.position+=new Vector3(.03f,-.012f,.018f);
       item.rotation=Quaternion.AngleAxis(12,Vector3.up)*item.rotation;
       var original=rig.Model.transform.position;
       rig.Model.transform.position+=Vector3.down*.045f;
       var relative=item.localPosition;
       Check(HeldGrip.Apply(view,cam,rig,item,item.parent,item),"world prop rejected");
       float error=Vector3.Distance(item.TransformPoint(localPoint),achieved.TransformPoint(localPalm));
       late=Mathf.Max(late,error);
       view.After(cam);
       Check(item.localPosition.Equals(relative),"prop restore");
       rig.Model.transform.position=original;
       Check(error<.0001f&&sample.after<.0001f,id+" "+mode+" late "+error);
       if(mode==HoldMotion.Device||mode==HoldMotion.QuickUse)Check(rig.ItemScale==1,"device scaled");
       item.SetParent(root.transform,true);
       Check(!rig.MatchesGrip(item),"released prop");
       item.SetParent(rig.Anchor,true);
      }
     }
     var auxiliary=new GameObject("left prop").transform;
     auxiliary.SetParent(left,false);
     var auxView=new RenderOffset();
     foreach(bool alone in new[]{true,false}){
      if(alone)rig.UpdatePose(1,0);
      else rig.UpdateInteraction(item,HoldMotion.Interact,1,1,settings,dt,2,q);
      Check(rig.CaptureOffhand(auxiliary),"auxiliary channel");
      var basePoint=auxiliary.localPosition;
      var torso=rig.Model.transform.position;
      rig.Model.transform.position+=new Vector3(-.015f,.02f,.03f);
      Check(rig.TryOffhandOffset(auxiliary,out var auxShift),"left prop missing");
      auxView.Apply(cam,auxiliary,auxShift);
      Check(Vector3.Distance(leftDst.position,auxiliary.position)<.0001f,"left-hand follow");
      auxView.After(cam);
      Check(auxiliary.localPosition.Equals(basePoint),"left prop restore");
      rig.Model.transform.position=torso;
      auxiliary.gameObject.SetActive(false);
      Check(!rig.TryOffhandOffset(auxiliary,out _),"inactive left prop");
      auxiliary.gameObject.SetActive(true);
      auxiliary.SetParent(root.transform,true);
      Check(!rig.TryOffhandOffset(auxiliary,out _),"pooled left prop");
      auxiliary.SetParent(left,false);auxiliary.localPosition=basePoint;
     }
     Check(!rig.CaptureOffhand(item),"overlapping weapon");
     rig.UpdateInteraction(item,HoldMotion.Reload,1,1,settings,dt,0,q);
     Check(!rig.CaptureOffhand(auxiliary),"magazine owns support hand");
     rig.UpdateInteraction(item,HoldMotion.Treat,1,1,settings,dt,0,q,TreatmentSite.RightArm);
     Check(!rig.CaptureOffhand(auxiliary),"left treatment owns support hand");
     rig.UpdatePose();
     Check(!rig.TryOffhandOffset(auxiliary,out _),"stale offhand");
     Object.DestroyImmediate(auxiliary.gameObject);
     Debug.Log($"PROPS {id} hz={hz} arm={rig.ArmRatio:F3} pose={worst*1000:F3} late={late*1000:F3} mm");
     rig.UpdatePose();
     continue;
    }
    if(rifles){
     var animatorRoot=new GameObject("Host animator");
     var animator=animatorRoot.AddComponent<Animator>();
     animator.cullingMode=AnimatorCullingMode.CullCompletely;
     using(var a=new PreviewAnimator())using(var b=new PreviewAnimator()){
      a.Bind(animator);a.Bind(animator);b.Bind(animator);a.Dispose();
      Check(animator.cullingMode==AnimatorCullingMode.AlwaysAnimate,"lost shared preview animator");
      b.Dispose();
      Check(animator.cullingMode==AnimatorCullingMode.CullCompletely,"preview culling leak");
      b.Bind(animator);animator.cullingMode=AnimatorCullingMode.CullUpdateTransforms;b.Dispose();
      Check(animator.cullingMode==AnimatorCullingMode.CullUpdateTransforms,"external animator owner");
     }
     Object.DestroyImmediate(animatorRoot);
     // Stress a shared firearm grip, including an unreachable low carry and
     // a post-pose weapon/character adjustment before the camera renders.
     float maxGrip=0,maxLate=0,maxSupport=0;
     for(int frame=0;frame<hz;frame++){
      float t=frame*(2*Mathf.PI/hz);
      var point=chest.position+new Vector3(.12f+.12f*Mathf.Sin(t),.03f+.36f*Mathf.Cos(t),.34f);
      SetArm(true,point);SetArm(false,point+new Vector3(-.16f,.02f,.18f));
      item.SetPositionAndRotation(wrist.position+wrist.forward*.07f,wrist.rotation);
      rig.UpdateInteraction(item,HoldMotion.Firearm,1,1,settings,dt,0,q);
      var grip=rig.RightContact;
      maxGrip=Mathf.Max(maxGrip,grip.after);
      maxSupport=Mathf.Max(maxSupport,rig.LeftContact.after);
      float factor=Mathf.Lerp(1,rig.ItemScale,p.ik);
      var localGrip=item.InverseTransformPoint(rig.ItemPivot+(grip.target-rig.ItemOffset-rig.ItemPivot)/factor);
      var palm=dst.InverseTransformPoint(grip.actual);
      item.position+=new Vector3(.03f,-.012f,.018f);
      item.rotation=Quaternion.AngleAxis(12,Vector3.up)*item.rotation;
      var prior=rig.Model.transform.position;
      rig.Model.transform.position+=Vector3.down*.045f;
      var localPos=item.localPosition;
      var localScale=item.localScale;
      var localRot=item.localRotation;
      Check(HeldGrip.Apply(view,cam,rig,item,item.parent,item),"world firearm rejected");
      Check(Quaternion.Angle(item.rotation,rig.ItemRotation)<.1f,"lost wrist rotation");
      maxLate=Mathf.Max(maxLate,Vector3.Distance(item.TransformPoint(localGrip),dst.TransformPoint(palm)));
      view.After(cam);
      Check(item.localPosition.Equals(localPos)&&item.localScale.Equals(localScale),"camera restore");
      // Unity normalizes on assignment and q and -q represent the same pose.
      Check(item.localRotation==localRot,"camera rotation restore");
      rig.Model.transform.position=prior;
     }
     // Free-camera body rendering uses the same late grip correction, but
     // a camera on the weapon, a released item or a changed owner must not.
     var nativePosition=item.localPosition;
     var nativeScale=item.localScale;
     cam.transform.SetParent(item,false);
     Check(!HeldGrip.Apply(view,cam,rig,item,item.parent,item),"weapon camera moved itself");
     cam.transform.SetParent(null,false);
     item.gameObject.SetActive(false);
     Check(!HeldGrip.Apply(view,cam,rig,item,item.parent,item),"deactivated weapon moved");
     item.gameObject.SetActive(true);
     var holder=item.parent;
     item.SetParent(chest,true);
     Check(!HeldGrip.Apply(view,cam,rig,item,holder,item),"stale weapon owner");
     item.SetParent(holder,true);
     Check((item.localPosition-nativePosition).sqrMagnitude<1e-9f&&(item.localScale-nativeScale).sqrMagnitude<1e-9f,
       "external camera left an offset");
     Debug.Log($"WORLD GRIP PASS {id} hz={hz} late={maxLate*1000:F4}mm");
     Debug.Log($"RIFLE {id} hz={hz} pose={maxGrip*1000:F3} late={maxLate*1000:F3} support={maxSupport*1000:F3} mm");
     Check(maxGrip<.0001f&&maxLate<.0001f&&maxSupport<.001f,"shared grip "+id);
     // Do not derive the expected weapon sockets from the corrected palm.
     // Record the native contact once, then move both weapon targets away
     // from the wrists with a different displacement for the support hand.
     var socketL=new GameObject("Support").transform;
     var socketR=new GameObject("Trigger").transform;
     socketL.SetParent(item,false);socketR.SetParent(item,false);
     var midpoint=chest.position+new Vector3(.1f,.02f,.29f);
     SetArm(true,midpoint);SetArm(false,midpoint+new Vector3(-.17f,.01f,.17f));
     item.SetPositionAndRotation(wrist.position,wrist.rotation);
     rig.UpdateInteraction(item,HoldMotion.Firearm,1,1,settings,dt,0,q);
     float socketScale=Mathf.Lerp(1,rig.ItemScale,p.ik);
     Vector3 NativePoint(Vector3 point)=>rig.ItemPivot+(point-rig.ItemOffset-rig.ItemPivot)/socketScale;
     var fromR=NativePoint(rig.RightContact.target);var fromL=NativePoint(rig.LeftContact.target);
     float socketError=0;
     for(int frame=0;frame<hz;frame++){
      var common=new Vector3(.026f,-.064f,.039f);
      var extra=Vector3.up*(.052f*Mathf.Cos(2*Mathf.PI*frame/hz));
      socketL.position=left.position+common+extra;socketR.position=wrist.position+common;
      var anchorR=item.InverseTransformPoint(fromR+common);
      var anchorL=item.InverseTransformPoint(fromL+common+extra);
      Check(rig.UpdateFirearm(item,socketR,socketL,1,1,settings,dt,0,q),"valid reversed weapon sockets");
      Check(HeldGrip.Apply(view,cam,rig,item,item.parent,item),"weapon render rejected");
      socketError=Mathf.Max(socketError,Vector3.Distance(item.TransformPoint(anchorR),rig.RightContact.actual),
        Vector3.Distance(item.TransformPoint(anchorL),rig.LeftContact.actual));
      view.After(cam);
     }
     Debug.Log($"WORLD SOCKET {id} hz={hz} residual={socketError*1000:F3}mm");
     Check(socketError<.001f,"independent socket alignment "+id);
     socketL.SetParent(root.transform,true);
     Check(!rig.UpdateFirearm(item,socketL,socketR,1,1,settings,dt,0,q)&&!rig.HasWeaponTargets,"pooled grip leaked");
     Object.DestroyImmediate(socketL.gameObject);Object.DestroyImmediate(socketR.gameObject);
     // Simulate MenuPlayerPoser switching from patrol to an inspection,
     // raising the trigger hand, dropping the support and returning to grip.
     rig.SetPreview(true);
     var gunStartScale=item.localScale;
     float inspection=0, swing=0, supportSpan=0;
     var startHand=dst.position;
     for(int frame=0;frame<=hz;frame++){
      float t=(float)frame/hz;
      bool operation=t>=.1f&&t<.9f;
      float amount=Mathf.Sin(Mathf.PI*Mathf.InverseLerp(.1f,.9f,t));
      var mode=PreviewGrip.Motion(7,7,8,9,10,operation);
      var goal=chest.position+new Vector3(.08f,.02f+.24f*amount,.29f);
      SetArm(true,goal);
      SetArm(false,goal+new Vector3(-.16f-.14f*amount,.02f-.55f*amount,.15f));
      item.SetPositionAndRotation(wrist.position+wrist.forward*.07f,wrist.rotation);
      rig.UpdateInteraction(item,mode,1,1.54f,settings,dt,0,q);
      Check(rig.CurrentHold==(operation?HoldMotion.Inspect:HoldMotion.Firearm),"wrong operation");
      var grip=rig.RightContact;
      float factor=Mathf.Lerp(1,rig.ItemScale,p.ik);
      var localGrip=item.InverseTransformPoint(rig.ItemPivot+(grip.target-rig.ItemOffset-rig.ItemPivot)/factor);
      if(frame==0)startHand=dst.position;
      if(operation){
       swing=Mathf.Max(swing,Vector3.Distance(startHand,dst.position));
       supportSpan=Mathf.Max(supportSpan,Vector3.Distance(dst.position,leftDst.position));
      }
      item.position+=new Vector3(.04f,-.01f,.018f);
      item.rotation=Quaternion.AngleAxis(20,Vector3.up)*item.rotation;
      var native=item.localPosition;
      Check(HeldGrip.Apply(view,cam,rig,item,item.parent,item),"inspection rejected");
      inspection=Mathf.Max(inspection,Vector3.Distance(item.TransformPoint(localGrip),grip.actual));
      view.After(cam);
      Check(native.Equals(item.localPosition)&&item.localScale.Equals(gunStartScale),"inspection restore");
     }
     Check(inspection<.0001f&&swing>.08f&&supportSpan>.32f,"preview inspection "+id+" "+inspection+" "+swing+" "+supportSpan);
     Check(PreviewGrip.Motion(9,7,8,9,10,true)==HoldMotion.Melee&&PreviewGrip.Motion(10,7,8,9,10,true)==HoldMotion.Throwable&&
       PreviewGrip.Motion(-1,7,8,9,10,true)==HoldMotion.Shared&&PreviewGrip.Motion(8,7,8,9,10,false)==HoldMotion.Firearm&&
       PreviewGrip.NativeMotion(7,7,8,9,10,true)==HoldMotion.Firearm&&
       PreviewGrip.NativeMotion(8,7,8,9,10,true)==HoldMotion.Inspect,"native inspect route");
     Debug.Log($"PREVIEW INSPECT PASS {id} hz={hz} late={inspection*1000:F4}mm swing={swing:F3} free={supportSpan:F3}");
     rig.SetPreview(false);
     var startPos=item.localPosition;
     foreach(float slider in new[]{0f,1f,2.5f,1f,0f}){
      float strength=PreviewGrip.Strength(7,7,8,rig.ArmRatio,slider);
      rig.UpdateInteraction(item,PreviewGrip.Motion(7,7,8,9,10,false),1,strength,settings,dt,0,q);
      Check(!HeldGrip.Apply(view,cam,rig,item,item.parent,chest),"changed preview target");
      Check(!HeldGrip.Apply(view,cam,rig,item,item,item),"changed preview parent");
      Check(HeldGrip.Apply(view,cam,rig,item,item.parent,item),"preview grip rejected");
      float expected=ArmSize.DisplayFactor(rig.ArmRatio,slider,p.ik);
      Check((item.localScale-gunStartScale*expected).sqrMagnitude<1e-9f,"preview scale "+slider);
      if(slider>0&&rig.ArmRatio<1&&p.ik>0)Check(item.localScale.magnitude<gunStartScale.magnitude,"slider ineffective");
      view.After(cam);
      Check(item.localPosition.Equals(startPos)&&item.localScale.Equals(gunStartScale),"slider drift");
     }
     Check(PreviewGrip.Strength(8,7,8,.8f,1)==1&&PreviewGrip.Strength(9,7,8,.8f,1)==0,"weapon type");
     Debug.Log($"WORKSHOP SCALE PASS {id} hz={hz} arm={rig.ArmRatio:F3}");
     // Restore the anchored firearm state used by the following pooled-item checks.
     rig.UpdateInteraction(item,HoldMotion.Firearm,1,1,settings,dt,0,q);
     using(var fit=new WearableFit(rig,Vector3.one)){
      var driver=fit.AnchorFor(chest);
      var socket=fit.Socket(driver,WearableFit.Region.Torso);
      Check(driver&&socket,"spine socket "+id);
      var stowed=new GameObject("back weapon").transform;
      stowed.SetParent(driver,false);
      stowed.localPosition=new Vector3(.16f,.03f,-.17f);
      var stowPosition=stowed.localPosition;
      using(var carry=new CarriedVisual(stowed,driver,socket)){
       carry.Apply(cam,false,true,.8f,item);
       Check(Vector3.Distance(stowed.position,socket.TransformPoint(stowPosition))<.0001f,"back socket");
       carry.Restore(cam);
       Check(stowed.localPosition.Equals(stowPosition)&&stowed.localScale.Equals(Vector3.one),"back restore");
       carry.Apply(cam,false,true,.8f,stowed);
       Check(stowed.localPosition.Equals(stowPosition)&&stowed.localScale.Equals(Vector3.one),"held exclusion");
      }
      Object.DestroyImmediate(stowed.gameObject);
     }
     var oldParent=item.parent;
     item.SetParent(root.transform,true);
     Check(!rig.MatchesGrip(item),"pooled visual changed parent");
     item.SetParent(oldParent,true);
     foreach(int tier in new[]{1,2}){
      item.SetPositionAndRotation(wrist.position,wrist.rotation);
      rig.UpdateInteraction(item,HoldMotion.Firearm,1,0,settings,dt,tier,q);
      if(tier==2)Check((wrist.position+rig.ItemOffset-dst.position).magnitude<.0001f,"far grip");
      else Check(rig.RightContact.after<.0001f,"medium grip");
     }
     rig.UpdateInteraction(item,HoldMotion.Released,1,1,settings,dt,0,q);
     Check(rig.ItemOffset==Vector3.zero&&rig.ItemScale==1,"stationary weapon");
     rig.UpdatePose();
     continue;
    }
    var support=chest.position+new Vector3(-.06f,.03f,.37f);
    var free=rig.Anchor.position+new Vector3(-.25f,-.1f,.09f);
    SetArm(true,chest.position+new Vector3(.09f,.08f,.26f));SetArm(false,support);
    item.SetPositionAndRotation(wrist.position,wrist.rotation);
    void Shared(float height,float scale){for(int i=0;i<hz/2;i++)rig.UpdateContacts(item,height,scale,settings,dt,0,q);}
    Shared(1,1);var before=rig.ItemOffset;
    SetArm(false,free);Shared(1,1);
    float drag=Vector3.Distance(before,rig.ItemOffset);
    SetArm(true,head.position+new Vector3(.03f,.01f,.14f));
    item.SetPositionAndRotation(wrist.position,wrist.rotation);
    Shared(0,0);
    float mouth=(face.position-head.position-rig.ItemOffset).magnitude;
    float leftGrip=rig.LeftContact.weight;
    SetArm(true,a0.position+new Vector3(.19f,.4f,.52f));
    item.SetPositionAndRotation(wrist.position,wrist.rotation);
    Shared(0,0);
    Debug.Log($"BASE {id} fps={hz} drag={drag*1000:F2}mm face={mouth*1000:F2}mm left={leftGrip:F2} throw={rig.RightContact.after*1000:F2}mm");
    void Step(HoldMotion mode,TreatmentSite site=TreatmentSite.Common,int tier=0){
     item.SetPositionAndRotation(wrist.position,wrist.rotation);
     rig.UpdateInteraction(item,mode,1,1,settings,dt,tier,q,site);
    }
    void Settle(HoldMotion mode,TreatmentSite site=TreatmentSite.Common){
     for(int i=0;i<hz/2;i++)Step(mode,site);
    }
    void VerifyPrimary(bool l=false){
     var sample=l?rig.LeftContact:rig.RightContact;
     Check(sample.after<.00005f&&sample.weight>.9f,id+" "+rig.CurrentHold+" primary "+sample.after+" weight "+sample.weight);
     Check(dst.localScale==startScale,"bone scaling");
    }
    Settle(HoldMotion.Throwable);VerifyPrimary();
    Check(rig.LeftContact.weight==0&&rig.ItemScale==1,"released support");
    Step(HoldMotion.Released);
    Check(rig.ItemOffset==Vector3.zero&&rig.RightContact.weight==0&&rig.ItemScale==1,"throw release");
    SetArm(true,head.position+new Vector3(.03f,.01f,.14f));
    Settle(HoldMotion.Consume);VerifyPrimary();
    float foodError=(face.position-head.position-rig.ItemOffset).magnitude;
    Check(rig.LeftContact.weight==0,"free hand consuming");
    float siteError=0;
    foreach(var site in new[]{TreatmentSite.Chest,TreatmentSite.Stomach,TreatmentSite.LeftArm,TreatmentSite.RightArm,TreatmentSite.LeftLeg,TreatmentSite.RightLeg,TreatmentSite.Head,TreatmentSite.Common}){
     bool l=site==TreatmentSite.RightArm;
     var point=site==TreatmentSite.Head?head:site==TreatmentSite.LeftArm?aPosition(false):l?aPosition(true):
      site==TreatmentSite.LeftLeg?Host("LThigh1"):site==TreatmentSite.RightLeg?Host("RThigh1"):site==TreatmentSite.Chest?chest:rig.Anchor;
     Transform aPosition(bool right)=>right?a0:b0;
     SetArm(!l,point.position+Vector3.forward*.12f);
     Settle(HoldMotion.Treat,site);VerifyPrimary(l);
     if(l)Check(rig.RightContact.weight==0,"treated arm");
     if(site==TreatmentSite.Chest)siteError=(Display("Spine3").position-chest.position-rig.ItemOffset).magnitude;
    }
    SetArm(true,chest.position+new Vector3(.09f,.08f,.26f));
    float drift=0;
    foreach(var mode in new[]{HoldMotion.Reload,HoldMotion.Inspect,HoldMotion.Interact}){
     SetArm(false,support);
     Shared(1,1);
     Settle(mode);VerifyPrimary();var reference=rig.ItemOffset;
     SetArm(false,free);Settle(mode);VerifyPrimary();
     drift=Mathf.Max(drift,Vector3.Distance(reference,rig.ItemOffset));
     Check(drift<.00005f,id+" supporting hand moved firearm "+drift);
     if(mode==HoldMotion.Interact)Check(rig.LeftContact.weight==0,"world action locked");
    }
    // Animate the magazine under a scaled weapon without moving the real prop.
    var slot=new GameObject("mod_magazine").transform;slot.SetParent(item,false);
    var mag=new GameObject("test magazine").transform;mag.SetParent(slot,false);
    var supportView=new MagazineVisual();
    Settle(HoldMotion.Reload);
    mag.position=left.position;
    item.position+=new Vector3(.018f,.01f,-.02f);
    item.rotation=Quaternion.AngleAxis(5,Vector3.up)*item.rotation;
    var local=mag.localPosition;var origin=item.localPosition;
    var delta=rig.MagazineOffset;
    view.Apply(cam,item,rig.ItemOffset,rig.ItemPivot,Mathf.Lerp(1,rig.ItemScale,p.ik));
    var scaled=mag.position;
    supportView.Apply(cam,item,rig);
    Check((mag.position-scaled-delta).magnitude<.00005f,id+" mag attachment");
    supportView.After(cam);view.After(cam);
    Check(local.Equals(mag.localPosition)&&origin.Equals(item.localPosition),"mag restore");
    mag.SetParent(root.transform,true);
    var loose=mag.position;supportView.Apply(cam,item,rig);
    Check(mag.position==loose,"detached mag");supportView.Restore();
    Object.DestroyImmediate(mag.gameObject);Object.DestroyImmediate(slot.gameObject);
    SetArm(false,support);
    Step(HoldMotion.World);
    Check(rig.ItemOffset==Vector3.zero&&rig.ItemScale==1&&rig.LeftContact.weight==0,"empty interaction");
    Vector3 Center(Func<string,Transform> bone,float width){
     var a=bone("LDigit21").position;var d=bone("LDigit51").position;
     var w=bone("LPalm").position;
     var f=(a+bone("LDigit31").position+bone("LDigit41").position+d)*.25f-w;
     return w+f*.78f-Vector3.Cross(f,a-d).normalized*(width*.16f);
    }
    var leftWidth=Vector3.Distance(Host("LDigit21").position,Host("LDigit51").position);
    var target=Center(Host,leftWidth);
    float WorldGap()=>Vector3.Distance(Center(Display,p.hands.sides[0].width),target);
    float worldError=WorldGap();
    var chestDuring=Display("Spine3").rotation;
    var headDuring=face.rotation;
    var collar=p.joints.FirstOrDefault(j=>j.driver=="Base HumanLCollarbone");
    var reachRot=collar==null?Quaternion.identity:Display("LCollarbone").localRotation;
    rig.UpdatePose(0); // Compare to the original host-space wrist.
    float originalGap=WorldGap();
    float lean=Quaternion.Angle(chestDuring,Display("Spine3").rotation);
    Check(lean<=3.1f&&Quaternion.Angle(headDuring,face.rotation)<.1f,"scene reach limit");
    float collarAngle=collar==null?0:Quaternion.Angle(reachRot,Display("LCollarbone").localRotation);
    Check(collarAngle<14.1f,"clavicle limit");
    Check(worldError<originalGap+.0002f,id+" empty reach regressed "+worldError+" vs "+originalGap);
    foreach(var tool in new[]{HoldMotion.Melee,HoldMotion.Throwable}){
     rig.UpdateInteraction(item,tool,1,0,settings,dt,0,q,TreatmentSite.Common,true);
     Check(rig.LeftContact.weight==0&&WorldGap()<originalGap+.0002f,"item + reach");
    }
    Settle(HoldMotion.Interact);
    Check(WorldGap()<originalGap+.0002f,id+" armed reach regressed");
    SetArm(false,b0.position+new Vector3(-.85f,.1f,.91f));
    target=Center(Host,leftWidth);
    Settle(HoldMotion.Interact);
    float beyond=WorldGap();
    var farPoint=leftDst.position;
    Step(HoldMotion.Interact);
    Check(Vector3.Distance(farPoint,leftDst.position)<.0001f,"limited reach drift");
    SetArm(false,support);
    Shared(1,1);
    var originalSupport=leftDst.position;
    Step(HoldMotion.Interact);
    float firstSample=Vector3.Distance(leftDst.position,originalSupport);
    Settle(HoldMotion.Interact);
    var distance=Vector3.Distance(leftDst.position,originalSupport);
    Check(firstSample<=distance*.4f+.008f,id+" abrupt hand transfer "+firstSample+" vs "+distance);
    // Low precision / opt-out and re-entry. Preserve host hierarchy and wrist scale.
    var savedIk=p.ik;p.ik=0;
    Step(HoldMotion.Throwable);
    Check(rig.ItemOffset==Vector3.zero&&rig.ItemScale==1,"zero IK");
    p.ik=savedIk;
    Step(HoldMotion.Consume,TreatmentSite.Common,1);
    Check(rig.CurrentHold==HoldMotion.Consume,"medium");
    rig.UpdateInteraction(item,HoldMotion.Throwable,1,0,settings,dt,0,MotionContacts.Quality.Legacy);
    Check(rig.RightContact.weight==0&&Vector3.Distance(wrist.position+rig.ItemOffset,dst.position)<.00005f,"legacy");
    rig.UpdateInteraction(null,HoldMotion.Consume,1,1,settings,dt,0,q);
    Check(rig.CurrentHold==HoldMotion.Released&&rig.ItemOffset==Vector3.zero,"visual lost");
    Step(HoldMotion.Reload,TreatmentSite.Common,2);
    Check(rig.RightContact.weight==0&&Vector3.Distance(wrist.position+rig.ItemOffset,dst.position)<.00005f,"distant grip");
    rig.UpdatePose();
    Check(rig.CurrentHold==HoldMotion.Shared&&rig.ItemOffset==Vector3.zero,"empty");
    Check(foodError<.0001f&&siteError<.0001f&&worldError<.0001f,"body reference");
    long bytes=0;
    if(hz==60){
     Settle(HoldMotion.Reload);
     long start=GC.GetAllocatedBytesForCurrentThread();
     for(int i=0;i<120;i++){Step(HoldMotion.Reload);var deltaNow=rig.ItemOffset;}
     bytes=GC.GetAllocatedBytesForCurrentThread()-start;
     Debug.Log($"ALLOC {id} 120 updates={bytes}");
    }
    Debug.Log($"CHECK {id} fps={hz} drag={drift*1000:F4}mm face={foodError*1000:F2}mm chest={siteError*1000:F2}mm world={worldError*1000:F2}mm old={originalGap*1000:F2}mm limit={beyond*1000:F2}mm first={firstSample*1000:F2}mm clavicle={collarAngle:F2} lean={lean:F3}");
   }
   Object.DestroyImmediate(cam.gameObject);
  }
  Check(parts.All(part=>!part.forceRenderingOff),id+" driver visibility not restored");
  foreach(var part in parts)Object.DestroyImmediate(part.gameObject);
  Object.DestroyImmediate(root);
  foreach(var source in sources)source.Unload(true);
  pack.Unload(true);
 }
}
