using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Object=UnityEngine.Object;
#if CB_IL2CPP
using Il2CppInterop.Runtime.InteropTypes.Arrays;
#endif

namespace CharacterBridge {
// Targets are animation landmarks, never physics objects. Poses are rebuilt from
// the native sample before this layer, so no rotation is integrated over time.
internal static class PadFit {
 // Bounded one-pass CCD. Weight residuals in the neighbourhood of the palm
 // so an unreachable wrist cannot fold all digits towards a distant point.
 internal static Quaternion Swing(Vector3 lever,Vector3 error,float limit,float gain){
  if(lever.sqrMagnitude<1e-8f||error.sqrMagnitude<1e-10f)return Quaternion.identity;
  var swing=Quaternion.FromToRotation(lever,lever+Vector3.ClampMagnitude(error,.45f*lever.magnitude));
  return Quaternion.SlerpUnclamped(Quaternion.identity,
   Quaternion.RotateTowards(Quaternion.identity,swing,limit),Mathf.Clamp01(gain));
 }
 // Correct lateral error freely inside the cone but do not introduce extra
 // flexion into an already deeply bent joint. Preserve extreme authored motion.
 internal static Quaternion Guard(Quaternion q,Vector3 upper,Vector3 lower,bool thumb){
  float angle=Vector3.Angle(upper,lower);
  float cap=Mathf.Max(angle,thumb?68f:94f);
  var next=q*lower;
  float excess=Vector3.Angle(upper,next)-cap;
  if(excess<=.01f)return q;
  return Quaternion.RotateTowards(Quaternion.identity,Quaternion.FromToRotation(next,upper),excess)*q;
 }
 internal static Vector3 Normal(Vector3 forward,Vector3 across,int side){
  return Vector3.Cross(forward,across).normalized*(side==0?-1:1);
 }
}
public sealed partial class Rig {
 public struct ContactSample {
  public Vector3 target,actual,thumb,thumbTarget;
  public float weight,before,after,padBefore,padAfter;
  public int digits;
 }
}

// Keep native transforms as read-only inputs. Never replace the animated Transform array.
// Use the declared rest surface only when both mapped hands are complete.
public static class FirstPersonHands {
 public static FirstPersonPose TryCreate(SkinnedMeshRenderer sm,SkinnedMeshRenderer avatar,Profile profile,HandValues values){
  if(!sm||!sm.sharedMesh||!avatar||!avatar.sharedMesh||sm.sharedMesh.GetBlendShapeIndex("PMX_Rest")<0)return null;
  try{
   var data=HandProfile.Resolve(profile,avatar);
   if(data!=null)return new Binding(sm,avatar,profile,values,data);
  }catch(Exception error){Debug.LogWarning("Hand rest fallback: "+error);}
  return null;
 }
 // Prefer explicit role drivers to legacy topology recovery.
 public static FirstPersonPose Recover(SkinnedMeshRenderer sm,SkinnedMeshRenderer avatar,Profile profile,HandValues values){
  if(!sm||!sm.sharedMesh||sm.sharedMesh.blendShapeCount!=0||!avatar||!avatar.sharedMesh)return null;
  try{
   var data=HandProfile.Resolve(profile,avatar);
   if(data!=null)return new Binding(sm,avatar,profile,values,data,true);
  }catch(Exception error){Debug.LogWarning("Hand topology fallback: "+error.Message);}
  return null;
 }
 internal sealed class Binding : FirstPersonPose,FirstPersonContacts {
  public MotionContacts.Quality ContactQuality {get;set;}
  readonly List<Cuff> cuffs=new List<Cuff>();
  // The arms-only mesh has no cloth hierarchy. Generate four smooth rim
  // deformations per side on the private copy and evaluate them analytically.
  sealed class Cuff {
   readonly Node wrist,fore;
   readonly Node[] probes;
   readonly Vector3 axis;
   readonly float[,] clearance=new float[4,5];
   readonly Vector3[] basis=new Vector3[4];
   readonly int[] shapes=new int[4];
#if CB_IL2CPP
   public Cuff(Binding driver,string side,Vector3[] rest,int[] fabric,Il2CppStructArray<Vector3> delta){
#else
   public Cuff(Binding driver,string side,Vector3[] rest,int[] fabric,Vector3[] delta){
#endif
    Node Joint(string id)=>driver.joints[id+side];
    wrist=Joint("hand");fore=Joint("lowerarm");
    probes=new[]{Joint("middle_01"),Joint("index_01"),Joint("pinky_01"),Joint("thumb_02"),Joint("middle_02")};
    axis=(wrist.origin-fore.origin).normalized;
    basis[0]=Vector3.Cross(axis,Vector3.up).normalized;basis[1]=Vector3.Cross(axis,basis[0]);
    basis[2]=-basis[0];basis[3]=-basis[1];
    // The thumb is already near the open cuff in the bind pose. Preserve this
    // deliberate overlap and respond only to additional inward hand rotation.
    Vector3 BindPoint(Node n)=>n==wrist?Vector3.zero:
      BindPoint(n.parent)+n.parent.align*(n.origin-n.parent.origin);
    for(int k=0;k<4;k++){
     for(int j=0;j<probes.Length;j++){
      var restOffset=Quaternion.Inverse(fore.align)*BindPoint(probes[j]);
      clearance[k,j]=Mathf.Max(.050f-(j==0?.028f:.015f),Vector3.Dot(restOffset,basis[k])+.001f);
     }
     delta.AsSpan().Clear();
     foreach(int i in fabric){
      var p=rest[i]-wrist.origin;float u=Vector3.Dot(p,axis);
      if(u<-.092f||u>.06f||p.sqrMagnitude>.023f)continue;
      var d=Vector3.ProjectOnPlane(p,axis).normalized;
      float weight=Mathf.SmoothStep(0,1,Mathf.InverseLerp(-.092f,-.006f,u));
      delta[i]=(d*.022f-axis*.011f)*weight*Mathf.Max(0,Vector3.Dot(d,basis[k]));
     }
     shapes[k]=driver.renderMesh.blendShapeCount;
#if CB_IL2CPP
     driver.renderMesh.AddBlendShapeFrame("Cuff"+side+k,100,delta,BlendShapeBuffers.Empty,BlendShapeBuffers.Empty);
#else
     driver.renderMesh.AddBlendShapeFrame("Cuff"+side+k,100,delta,null,null);
#endif
    }
   }
   public void Apply(SkinnedMeshRenderer target,float scale,MotionContacts.Quality quality,float gain){
    Span<float> weights=stackalloc float[4];
    weights.Clear();
    int count=quality==MotionContacts.Quality.Legacy?0:quality==MotionContacts.Quality.Low?1:quality==MotionContacts.Quality.Medium?3:5;
    if(count>0&&gain>0){
     var inv=Quaternion.Inverse(fore.rotation);
     for(int j=0;j<count;j++){
      var q=MotionMath.Probe(inv,probes[j].point,wrist.point,scale,axis,out float contact);
      if(contact==0)continue;
      for(int k=0;k<4;k++)
       weights[k]=Math.Max(weights[k],MotionMath.Pressure(q,basis[k],clearance[k,j],contact));
     }
    }
    for(int k=0;k<4;k++){
     // Compare at the original percentage conversion site. Rounding the
     // percentage into a float first can cross the 0.001 write threshold.
     float weight=Mathf.Clamp01(weights[k]*gain);
     if(Math.Abs(target.GetBlendShapeWeight(shapes[k])-100*weight)>.001f)
      target.SetBlendShapeWeight(shapes[k],100*weight);
    }
   }
  }
  void CreateCuffs(){
   if(!renderMesh.isReadable)return;
   Vector3[] v=renderMesh.vertices;
#if CB_IL2CPP
   // Reuse the native rest output for every cuff frame. AddBlendShapeFrame
   // copies its inputs immediately, so neither cuff needs a second buffer.
   var d=new Il2CppStructArray<Vector3>(v.Length);
   renderMesh.GetBlendShapeFrameVertices(shape,0,d,BlendShapeBuffers.Empty,BlendShapeBuffers.Empty);
#else
   var d=new Vector3[v.Length];
   renderMesh.GetBlendShapeFrameVertices(shape,0,d,null,null);
#endif
   for(int i=0;i<v.Length;i++)v[i]+=d[i];
   var weights=renderMesh.boneWeights;
   if(weights.Length!=v.Length)return;
   PrepareKnuckles(v,weights);
   var fabric=new List<int>();
   for(int h=0;h<2;h++){
    var suffix=h==0?"_l":"_r";
    var wrist=joints["hand"+suffix].origin;
    var axis=(wrist-joints["lowerarm"+suffix].origin).normalized;
    float width=data.sides[h].width/baseScale;
    var prefix=HandProfile.Prefix(h)+"Forearm";
    var fore=Array.ConvertAll(host,t=>t.name.StartsWith(prefix,StringComparison.Ordinal));
    fabric.Clear();
    for(int i=0;i<v.Length;i++){
     var w=weights[i];var p=v[i]-wrist;
     if(!fore[w.boneIndex0]||p.sqrMagnitude>.023f||Vector3.ProjectOnPlane(p,axis).magnitude<width*.61f)continue;
     fabric.Add(i);
    }
    if(fabric.Count>=8)cuffs.Add(new Cuff(this,suffix,v,fabric.ToArray(),d));
   }
  }

  // A linear blend of two rotations about a shared joint shortens every
  // radius perpendicular to the relative rotation axis by
  // sqrt(1 - 4*w*(1-w)*sin²(angle/2)). Undo that loss in the private rest
  // stream. Do not change the animation, digit lengths or contact targets.
  struct KnuckleVertex {
   internal int index;
   internal Node digit;
   internal Vector3 original,offset;
   internal float blend;
  }
  KnuckleVertex[] knuckles;
  internal int CorrectedVertices=>knuckles?.Length??0;
  internal float RestWeight=>skin.GetBlendShapeWeight(shape);
#if CB_IL2CPP
  Il2CppStructArray<Vector3> corrected;
#else
  Vector3[] corrected;
#endif
  void PrepareKnuckles(Vector3[] rest,BoneWeight[] weights){
   var byIndex=new Node[host.Length];
   foreach(var joint in order)byIndex[joint.index]=joint;
   var points=new List<KnuckleVertex>();
   Vector3[] original=mesh.vertices;
   for(int i=0;i<weights.Length;i++){
    var w=weights[i];
    if(w.weight1<.01f||w.weight2>0)continue;
    var a=byIndex[w.boneIndex0];var b=byIndex[w.boneIndex1];
    if(a==null||b==null||a.reverse||b.reverse)continue;
    var digit=a.parent==b?a:b.parent==a?b:null;
    if(digit==null)continue;
    var offset=rest[i]-digit.origin;
    // Exclude jewellery and fabric on finger bones.
    if(offset.sqrMagnitude*baseScale*baseScale>.025f*.025f)continue;
    points.Add(new KnuckleVertex{index=i,digit=digit,original=original[i],offset=offset,blend=4*w.weight0*w.weight1});
   }
   if(points.Count==0)return;
   knuckles=points.ToArray();
   corrected=original;
  }
  void PreserveKnuckles(){
   if(knuckles==null)return;
   foreach(var joint in order){
    if(joint.reverse||joint.parent==null)continue;
     var q=MotionMath.Compose(Quaternion.Inverse(joint.parent.rotation),joint.rotation);
     MotionMath.Bend(q,out joint.axis,out joint.sin2);
   }
   var buffer=corrected.AsSpan();
   float limit=.006f/baseScale;
   bool dirty=false;
   foreach(ref readonly var v in knuckles.AsSpan()){
    dirty|=MotionMath.Knuckle(ref buffer[v.index],v.original,v.offset,v.digit.axis,v.digit.sin2,v.blend,limit);
   }
   if(dirty)renderMesh.vertices=corrected;
  }

  public float Scale {get;private set;}=1;
  readonly float automatic;
  readonly float baseScale;
  float nextCheck;
  bool detached,disposed;
  internal sealed class Palm {
   internal Node wrist;
   internal Node[] fingers;
   internal Vector3 localCenter;
   internal Vector3 Target(){
    var p=Vector3.zero;
    foreach(var finger in fingers)p+=finger.sourcePosition;
    return Vector3.Lerp(wrist.sourcePosition,p/fingers.Length,.84f);
   }
  }
  internal readonly List<Palm> palms=new List<Palm>();
  public void Sample(float strength){
   if(detached||disposed||!skin||skin.sharedMesh!=renderMesh)return;
   if(Time.unscaledTime>=nextCheck){
    nextCheck=Time.unscaledTime+.35f;
    if(!Owns()){detached=true;return;}
   }
   // Keep the entire workshop range responsive even for large automatic corrections.
   Scale=strength<=1?Mathf.Lerp(1,automatic,strength):
    Mathf.Lerp(automatic,Mathf.Min(1.6f,1+(automatic-1)*ArmSize.MaxStrength),
     Mathf.InverseLerp(1,ArmSize.MaxStrength,strength));
   // Exact recovered rest meshes use the same palm-centred uniform fit as
   // authored PMX_Rest. Never stack ArmSkin's radial correction on this pose.
   if(Changed())Pose();
   else if(skin.GetBlendShapeWeight(shape)!=100)skin.SetBlendShapeWeight(shape,100);
  }
  internal readonly SkinnedMeshRenderer skin;
  readonly Mesh mesh;
  readonly Transform[] host;
  readonly Mesh renderMesh;
#if CB_IL2CPP
  // Keep the wrapper alive so the bindposes setter never marshals a new array per pose.
  readonly Il2CppStructArray<Matrix4x4> matrices;
#else
  readonly Matrix4x4[] matrices;
#endif
  readonly int shape;
  readonly float oldWeight;
  readonly List<Node> order=new List<Node>();
  readonly HandValues values;
  int sampledFrame=-1,revision=-1;
  float sampledScale;
  MotionContacts.Quality sampledQuality;
#if CB_IL2CPP
  // The wrapper alone does not guarantee the player kept the native call.
  static readonly bool pairedRead=Il2CppInterop.Runtime.IL2CPP.il2cpp_resolve_icall(
   "UnityEngine.Transform::GetPositionAndRotation_Injected")!=IntPtr.Zero;
#elif UNITY_EDITOR
  internal static bool pairedRead=true;
#else
  static readonly bool pairedRead=true;
#endif
  // Check and capture the same sample. A late finger edit in this frame
  // must trigger a new pose without rereading the whole skeleton.
  bool Changed(){
   bool changed=sampledFrame!=Time.frameCount||sampledScale!=Scale||revision!=values.Revision||sampledQuality!=ContactQuality;
   foreach(var joint in order){
    var t=host[joint.index];
    Vector3 p;Quaternion q;
    if(pairedRead)t.GetPositionAndRotation(out p,out q);
    else{p=t.position;q=t.rotation;}
    if(!changed){
     var a=joint.sourcePosition;var b=joint.sourceRotation;
     changed=p.x!=a.x||p.y!=a.y||p.z!=a.z||q.x!=b.x||q.y!=b.y||q.z!=b.z||q.w!=b.w;
    }
    joint.sourcePosition=p;joint.sourceRotation=q;
   }
   return changed;
  }
  readonly HandProfile data;
  readonly Rig.ContactSample[] samples=new Rig.ContactSample[2];
  public Rig.ContactSample Markers(int side)=>samples[side];
  readonly Node[] fingerRoots=new Node[10];
  readonly Node[] distal=new Node[10];
  readonly Vector3[] bindP;
  readonly Quaternion[] inverseBind;
  internal readonly Dictionary<string,Node> joints=new Dictionary<string,Node>();
  internal sealed class Node {
   public int index;
   public Node parent;
   public bool reverse;
   public Vector3 origin,offset,point,sourcePosition,axis;
   public float sin2;
   public Quaternion sourceRotation;
   public Quaternion align,rotation;
  }
  public bool Valid{
   get{
    if(detached||!skin||!renderMesh||skin.sharedMesh!=renderMesh)return false;
    foreach(var b in host)if(!b)return false;
    return true;
   }
  }
  public bool Owns(){
   if(!Valid)return false;
   var current=skin.bones;
   if(current.Length!=host.Length)return false;
   for(int k=0;k<host.Length;k++)if(current[k]!=host[k])return false;
   return true;
  }
  public Binding(SkinnedMeshRenderer sm,SkinnedMeshRenderer avatar,Profile profile,HandValues controls,HandProfile profileData,bool recover=false){
   values=controls;data=profileData;
   baseScale=profile.scale;
   var rest=new Dictionary<string,Vector3>();
   var transforms=avatar.bones;var source=avatar.sharedMesh.bindposes;
   for(int k=0;k<source.Length;k++)rest[transforms[k].name]=source[k].inverse.GetColumn(3);
   var sourceNames=profile.joints.ToDictionary(j=>j.driver,j=>j.source);
   var names=new Dictionary<string,string>();
   for(int h=0;h<2;h++){
    string side=h==0?"_l":"_r";
    void Map(string key,string driver)=>names.Add(key+side,HandProfile.Prefix(h)+driver);
    Map("hand","Palm");Map("lowerarm","Forearm1");Map("upperarm","Upperarm");
    int d=1;
    foreach(var digit in new[]{"thumb","index","middle","ring","pinky"}){
     for(int i=1;i<=3;i++)Map(digit+"_0"+i,"Digit"+d+i);
     d++;
    }
   }
   float sum=0;int count=0;
   skin=sm;mesh=skin.sharedMesh;host=sm.bones;shape=mesh.GetBlendShapeIndex("PMX_Rest");
  var sourceMatrices=mesh.bindposes;
  if((shape<0&&!recover)||host.Length!=sourceMatrices.Length)throw new Exception("Missing rest surface");
   oldWeight=recover?0:sm.GetBlendShapeWeight(shape);
  var bind=sourceMatrices.Select(m=>m.inverse).ToArray();
   bindP=bind.Select(m=>(Vector3)m.GetColumn(3)).ToArray();
   inverseBind=bind.Select(m=>Quaternion.Inverse(m.rotation)).ToArray();
   var index=host.Select((t,i)=>(t.name,i)).ToDictionary(t=>t.name,t=>t.i);
   foreach(var side in new[]{"_l","_r"}){
    int I(string key)=>index[names[key+side]];
    Vector3 H(string k)=>bindP[I(k)];
    Vector3 M(string k)=>rest[sourceNames[names[k+side]]];
    Quaternion Frame(Func<string,Vector3> p)=>Quaternion.LookRotation(
      p("middle_01")-p("hand"),p("index_01")-p("pinky_01"));
    var palm=Frame(H)*Quaternion.Inverse(Frame(M));
    Quaternion Along(string a,string b)=>Quaternion.FromToRotation(palm*(M(b)-M(a)),H(b)-H(a))*palm;
    Node Add(string k,Node parent,Quaternion q,bool reverse=false){
     var node=new Node{index=I(k),parent=parent,origin=M(k),align=q,reverse=reverse};
     order.Add(node);joints.Add(k+side,node);return node;
    }
    var wrist=Add("hand",null,palm);
    var fore=Add("lowerarm",wrist,Along("lowerarm","hand"),true);
    Add("upperarm",fore,Along("upperarm","lowerarm"),true);
    // Legacy sleeves can distribute wrist vertices across all three twist
    // joints. A host-space bindpose here would tear the recovered PMX cuff.
    for(int t=2;t<=3;t++){
     var key=HandProfile.Prefix(side=="_l"?0:1)+"Forearm"+t;
     if(!index.TryGetValue(key,out int slot))continue;
     order.Add(new Node{index=slot,parent=wrist,origin=fore.origin,align=fore.align,reverse=true});
    }
    foreach(var digit in new[]{"thumb","index","middle","ring","pinky"}){
     string a=digit+"_01",b=digit+"_02",c=digit+"_03";
     var p=Add(a,wrist,Along(a,b));var q=Along(b,c);
     var tip=Add(c,Add(b,p,q),q);
     int key=Array.IndexOf(new[]{"thumb","index","middle","ring","pinky"},digit)+(side=="_l"?0:5);
     fingerRoots[key]=p;distal[key]=tip;
    }
    var roots=new[]{"index_01","middle_01","ring_01","pinky_01"};
    var center=Vector3.zero;
    foreach(var key in roots){
     center+=M(key);
     var reach=Vector3.Distance(M("hand"),M(key))*baseScale;
     if(reach>.001f){sum+=Vector3.Distance(H("hand"),H(key))/reach;count++;}
    }
    var width=Vector3.Distance(M("index_01"),M("pinky_01"))*baseScale;
    if(width>.001f){sum+=2*Vector3.Distance(H("index_01"),H("pinky_01"))/width;count+=2;}
    palms.Add(new Palm{wrist=wrist,fingers=roots.Select(k=>joints[k+side]).ToArray(),
     localCenter=(center/roots.Length-M("hand"))*.84f});
   }
   if(count!=12)throw new Exception("Missing palm landmarks");
   foreach(var joint in order)if(joint.parent!=null)joint.offset=joint.origin-joint.parent.origin;
   // The sleeve follows the same scale. Blend palm and forearm fits so the
   // automatic point leaves travel for the strength slider, even on tiny rigs.
   float sleeve=0;
   foreach(var side in new[]{"_l","_r"}){
    var a=joints["lowerarm"+side];var w=joints["hand"+side];
    sleeve+=.5f*Vector3.Distance(bindP[a.index],bindP[w.index])/
      Mathf.Max(.001f,baseScale*Vector3.Distance(a.origin,w.origin));
   }
   automatic=Mathf.Clamp(Mathf.Lerp(sleeve,sum/count,.54f),1f,1.48f);
   // A restored glove may already fill the palm while the model has shorter
   // arms. Keep the old reach adjustment, now as a uniform rest-space fit.
   if(recover&&automatic==1)automatic=ArmSize.ArmFactor(ArmSize.Measure(profile,avatar,sm),1);
   renderMesh=Object.Instantiate(mesh);
   try{
    renderMesh.name=mesh.name;
    renderMesh.hideFlags=HideFlags.HideAndDontSave;
    renderMesh.MarkDynamic();
   // Never write animated bind poses into the host asset. The source mesh is
   // shared by the native first-person renderer and can be reused by a pooled
   // player. Keep the mutable matrix buffer private to this recovered copy.
   matrices=renderMesh.bindposes;
    if(recover){
     if(!PartRest.RecoverHands(renderMesh,avatar.sharedMesh,host,palms[0].wrist.origin,palms[1].wrist.origin))throw new InvalidOperationException("No exact rest correspondence");
     shape=renderMesh.GetBlendShapeIndex("PMX_Rest");
    }
    CreateCuffs();
    skin.sharedMesh=renderMesh;
    Sample(0);
    skin.SetBlendShapeWeight(shape,100);
   }catch{Dispose();throw;}
  }
  // Optimize the hand as a rigid unit about its animated contact point.
  // The sleeve is translated by the resulting wrist delta without inheriting twist.
  void Aim(int h,Vector3 center,float gain,int count){
   Vector3 torque=default;float moment=0;
   for(int f=0;f<count;f++){
    var tip=distal[5*h+f];
    var from=tip.point-center;
    var to=tip.sourcePosition-center;
    torque+=Vector3.Cross(from,to)*(f==0?2*values["thumb"]:values["fingers"]);
    moment+=from.sqrMagnitude*(f==0?2:1);
   }
   if(torque.sqrMagnitude<1e-12f||moment<1e-6f)return;
   var turn=Quaternion.AngleAxis(Mathf.Min(10,Mathf.Rad2Deg*torque.magnitude/moment)*gain,torque.normalized);
   var wrist=palms[h].wrist;
   Vector3 offset=turn*(wrist.point-center)-(wrist.point-center);
   wrist.point+=offset;wrist.rotation=turn*wrist.rotation;
   for(int f=0;f<5;f++){
    for(var node=distal[5*h+f];node!=wrist;node=node.parent){
     node.point=center+turn*(node.point-center);
     node.rotation=turn*node.rotation;
    }
   }
   foreach(var j in order)if(j.reverse&&(j.parent==wrist||j.parent.parent==wrist))j.point+=offset;
  }
  void Pose(){
   float size=baseScale*Scale;
   sampledFrame=Time.frameCount;sampledScale=Scale;revision=values.Revision;sampledQuality=ContactQuality;
   foreach(var j in order){
    j.rotation=MotionMath.Compose(MotionMath.Compose(j.sourceRotation,inverseBind[j.index]),j.align);
    if(j.parent==null){
     var palm=palms[j==palms[0].wrist?0:1];
     j.point=MotionMath.Origin(palm.Target(),j.rotation,palm.localCenter,size);
    }else j.point=MotionMath.Place(j.parent.point,j.reverse?j.rotation:j.parent.rotation,j.offset,size);
   }
   float gain=ContactQuality==MotionContacts.Quality.Legacy?0:values["fp"];
   int count=ContactQuality<=MotionContacts.Quality.Low?0:ContactQuality==MotionContacts.Quality.Medium?2:5;
   for(int h=0;h<2;h++){
    var hand=palms[h];var w=hand.wrist;
    var sample=new Rig.ContactSample{weight=gain,target=hand.Target(),actual=w.point+w.rotation*(hand.localCenter*size)};
    if(gain>0&&count>0){
     for(int f=0;f<count;f++){
      var tip=distal[5*h+f];sample.padBefore+=(tip.sourcePosition-tip.point).magnitude;
     }
     Aim(h,sample.target,gain,count);
     sample.actual=w.point+w.rotation*(hand.localCenter*size);
    }
    for(int f=0;f<count&&gain>0;f++){
     int k=5*h+f;
     var a=fingerRoots[k];var c=distal[k];var b=c.parent;
     var goal=c.sourcePosition;
     var u=b.sourcePosition-a.sourcePosition;var v=goal-b.sourcePosition;
     float g=gain*(f==0?values["thumb"]:values["fingers"]*Mathf.Lerp(.22f,1,Mathf.InverseLerp(4,35,Vector3.Angle(u,v))));
     var q=PadFit.Swing(c.point-a.point,goal-c.point,f==0?18:9,g);
     a.rotation=q*a.rotation;b.rotation=q*b.rotation;
     b.point=a.point+q*(b.point-a.point);c.point=a.point+q*(c.point-a.point);
     var r=PadFit.Swing(c.point-b.point,goal-c.point,f==0?9:6,g);
     r=PadFit.Guard(r,b.point-a.point,c.point-b.point,f==0);
     if((b.point+r*(c.point-b.point)-goal).sqrMagnitude>(c.point-goal).sqrMagnitude)r=Quaternion.identity;
     b.rotation=r*b.rotation;c.rotation=r*q*c.rotation;
     c.point=b.point+r*(c.point-b.point);
     sample.padAfter+=(goal-c.point).magnitude;sample.digits++;
     if(f==0){sample.thumb=c.point;sample.thumbTarget=goal;}
    }
    samples[h]=sample;
   }
   var poses=matrices.AsSpan();
   var uniform=Vector3.one*size;
   foreach(var j in order){
    int i=j.index;
    var pivot=Matrix4x4.TRS(MotionMath.Origin(j.point,j.rotation,j.origin,size),j.rotation,uniform);
    poses[i]=host[i].worldToLocalMatrix*pivot;
   }
   PreserveKnuckles();
   renderMesh.bindposes=matrices;
   foreach(var c in cuffs)c.Apply(skin,size,ContactQuality,values["cuff"]);
   if(skin.GetBlendShapeWeight(shape)!=100)skin.SetBlendShapeWeight(shape,100);
  }
  public void Dispose(){
   if(disposed)return;
   disposed=detached=true;
   if(skin&&skin.sharedMesh==renderMesh){
    skin.sharedMesh=mesh;
    if(mesh&&shape>=0&&shape<mesh.blendShapeCount)skin.SetBlendShapeWeight(shape,oldWeight);
   }
   if(renderMesh){if(Application.isPlaying)Object.Destroy(renderMesh);else Object.DestroyImmediate(renderMesh);}
  }
 }
}
}

