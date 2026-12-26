using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Object=UnityEngine.Object;

namespace CharacterBridge {
[Serializable] public sealed class ClipRule {
 public string clip;
 public float minDelay=4,maxDelay=10;
}
[Serializable] public sealed class SoftRegion {
 public string bone,shape,weightPrefix;
 public string[] weightBones;
 public float limitMM=4,frequency=4,damping=.72f;
#if !CB_IL2CPP
 [Range(0,2)]
#endif
 public float response=1;
 public float minY,maxY;
}
[Serializable] public sealed class SpringPreset {
 public string group;
 public float frequency,damping,maxDegrees,inertia;
}
[Serializable] public sealed class Outfit {
 public ClipRule blink,ambient;
 public string action;
 public int actionId=1;
 public string[] actionBones,skirtRoots,contactPairs;
 public float damping=.38f,stiffness=.42f,slack=.04f,legRadius=.078f;
 public SoftRegion[] zones;
 public string[] anchors;
 public SpringPreset[] springs;
}
public partial class Profile {
 public bool bakedContour;
 public UpperContactProfile upperContact;
 [NonSerialized] public EquipmentProfile equipment;
 public ArtistStyle art;
 public string eyeParts;
 [NonSerialized] public EyeLayout optics;
 public string[] blinkKeys;
 public MotionNode[] secondary; public Outfit outfit;
}

// World-space bind rotations are evaluated once. Every mutable Transform belongs to the clone.
public sealed partial class Rig : IDisposable {
 internal SkirtSupport hem;
 internal Portrait GearPortrait;
 internal float GearDamping;
 internal Mesh GearSource,GearMesh;
 internal OutfitGeometry.Baker GearJob;
 internal RoleMotion motion;
 internal UpperContactSolver contact;
 internal CharacterDetail.Level Detail;
 internal float contactDance;
 public readonly GameObject Model;
 public readonly SkinnedMeshRenderer Skin;
 public readonly SkinnedMeshRenderer[] Drivers;
 public readonly Transform Anchor;
 public float MaxContactError {get;private set;}
 internal float WalkWeight;
 public float MaxUnreachable {get;private set;}
 public readonly Profile P;
 readonly Vector3 localUp;
 readonly Vector3 bindForward;
 public float? BodyHeading {get;private set;}
 public float Size {get;}
 public float VisualScale=>P.scale*Size;
 public float Stature {get;private set;}
 public float BodyRatio=>Stature*Size;
 public float HostRatio {get;private set;}=1f;
 public void SetHostRatio(float value)=>HostRatio=BodySize.Supported(value)?value:1f;
 float Lift=>BodySize.Lift(root.bind.y,P.rootLift,Size,HostRatio);
 public Vector3 RootTarget=>Anchor.position+Anchor.rotation*localUp*Lift;

 public bool Preview {get;private set;}
 public static bool IsPreview(Transform t){
  if(!t)return false;
  string layer=LayerMask.LayerToName(t.gameObject.layer);
  if(!string.IsNullOrEmpty(layer)&&layer.EndsWith("Preview",StringComparison.OrdinalIgnoreCase))return true;
  foreach(var c in t.GetComponentsInParent<MonoBehaviour>(true)){
   if(!c)continue;
#if CB_IL2CPP
   // Enumeration can return a base MonoBehaviour wrapper for an EFT subclass.
   var type=c.GetIl2CppType();
#else
   Type type=c.GetType();
#endif
   if(type.FullName=="EFT.UI.PlayerModelView" || type.Name=="MenuPlayerPoser")return true;
  }
  return false;
 }
 public void SetPreview(bool state)=>Preview=state;
 sealed class Link {
  public string extensionBone;
  public Transform src,dst;
  public Quaternion offset;
  public Vector3 bind,pad,padLocal;
  public void Rotate(){dst.rotation=src.rotation*offset;}
 }
 sealed class Chain {
  public Link a,b,c;
  public bool arm;
  public Grip contact;
  public ForearmRoll roll;
  public Vector3 poleLocal;
  public float upper,lower;public Vector3 tipOffset;
 }
 readonly Link[] links;
 readonly Link root;
 readonly Chain[] chains;
 readonly Chain firstArm,secondArm;
 readonly float shoulderHeight;
 readonly float armRatio=1;
 public float ArmRatio=>armRatio*Size/HostRatio;
 public float ItemScale {get;private set;}=1;
 public Vector3 ItemPivot {get;private set;}
 readonly Transform dominantWrist;
 #if CB_IL2CPP
 // Benchmark only. Remove root motion without assuming a unit anchor scale.
 internal bool TryWristSample(out Vector3 local){
  local=default;
  if(!dominantWrist||!Anchor)return false;
  local=Quaternion.Inverse(Anchor.rotation)*(dominantWrist.position-Anchor.position);
  return true;
 }
 #endif
 readonly float shoulderSpan;
 public float HandHeightRatio {
  get{
   if(shoulderHeight<=.1f)return 1;
   float h=shoulderSpan+Lift;
   return h>.05f&&h<shoulderHeight*HostRatio-.005f?h/(shoulderHeight*HostRatio):1;
  }
 }
 public Vector3 HandOffset {get;private set;}
 // Calibrate once from scaled bind positions, never from the animated head or hair bounds.
 Vector3 MatchHandHeight(float strength){
  if(!(strength>0 && HandHeightRatio<1 && P.ik>0))return Vector3.zero;
  var torso=(firstArm.a.src.position+secondArm.a.src.position)*.5f-Anchor.position;
  if(torso.sqrMagnitude<.0001f)return Vector3.zero;
  var up=torso.normalized;
  var wrists=(firstArm.c.src.position+secondArm.c.src.position)*.5f;
  // A common translation keeps two-handed holds rigid. Fade at hip height.
  float height=Mathf.Clamp(Vector3.Dot(wrists-Anchor.position,up),0,shoulderHeight*HostRatio*1.15f);
  float drop=height*(1-HandHeightRatio)*Mathf.Clamp(strength,0,1.5f);
  return -up*Mathf.Min(.22f,drop);
 }
 // Use one rigid translation for both contacts. ItemScale changes their spacing
 // about ItemPivot, so include that shift when matching the midpoint.
 readonly float reachInBind=1;
 float reachRatio=>reachInBind/HostRatio;
 float poleBlend;
 Vector3 FitHeldPose(float strength){
  poleBlend=0;
  if(firstArm==null||secondArm==null||P.ik<=0||strength<=0)return Vector3.zero;
  Vector3 left=firstArm.c.src.position,right=secondArm.c.src.position;
  Vector3 center=(left+right)*.5f;
  Vector3 from=(firstArm.a.src.position+secondArm.a.src.position)*.5f;
  Vector3 to=(firstArm.a.dst.position+secondArm.a.dst.position)*.5f;
  Vector3 axis=from-Anchor.position;
  if(axis.sqrMagnitude<.0001f||shoulderHeight<=.1f)return Vector3.zero;
  // Fade out near the pelvis, including transitions to a relaxed stance.
  float raised=Vector3.Dot(center-Anchor.position,axis)/axis.sqrMagnitude;
  float blend=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.025f,.45f,raised));
  if(blend<=0)return Vector3.zero;
  Vector3 midpoint=center+(center-ItemPivot)*(ItemScale-1);
  bool reduced=reachRatio<.995f||HandHeightRatio<1;
  Vector3 desired=reduced?(center-from)*Mathf.Min(1,reachRatio):midpoint-to;
  Vector3 halfSpan=(left-right)*(.5f*ItemScale);
  // Intersect the ray to the desired midpoint with both reach spheres.
  // If the contacts cannot fit, leave the residual to the bounded IK solver.
  float fraction=1;
  if(desired.sqrMagnitude>1e-8f){
   fraction=Mathf.Min(ReachLimit(firstArm,to+halfSpan,desired),
                      ReachLimit(secondArm,to-halfSpan,desired));
  }
  if(!reduced&&fraction==1)return Vector3.zero;
  Vector3 delta=to+desired*fraction-midpoint;
  float weight=blend*Mathf.Clamp(strength,0,1.5f);
  poleBlend=Mathf.Clamp01(weight);
  return delta*weight;
 }
 static float ReachLimit(Chain arm,Vector3 origin,Vector3 ray){
  Vector3 error=origin-arm.a.dst.position+arm.c.src.rotation*arm.tipOffset+(arm.contact?.shift??Vector3.zero);
  float radius=arm.upper+arm.lower-.0001f;
  if((error+ray).sqrMagnitude<=radius*radius)return 1;
  float a=ray.sqrMagnitude,b=Vector3.Dot(error,ray);
  float disc=b*b-a*(error.sqrMagnitude-radius*radius);
  return Mathf.Clamp01((Mathf.Sqrt(Mathf.Max(0,disc))-b)/a);
 }
 readonly Mesh[] inputs;
 readonly bool[] previous;

 readonly Transform[][] boundBones;
 bool active,disposed;
 float inactiveAt=-1;
 public bool Showing=>active;
#if CB_CLIENT
 internal API.Actor ExtensionActor=>new API.Actor(P.id,Skin?Skin.GetInstanceID():0,Preview);
#endif
 static int Depth(Transform t){int i=0;while(t.parent){i++;t=t.parent;}return i;}
 public Rig(Profile p,GameObject prefab,SkinnedMeshRenderer[] parts):this(p,prefab,parts,1f){}
 public Rig(Profile p,GameObject prefab,SkinnedMeshRenderer[] parts,float size){
  Size=BodySize.Normalize(size);
  P=p;Drivers=parts;
  if(parts.Length!=p.selectors.Length)throw new Exception("Incomplete set");
  inputs=parts.Select(x=>x.sharedMesh).ToArray();
  previous=parts.Select(x=>x.forceRenderingOff).ToArray();
  if(previous.Any(x=>x))throw new Exception("Renderer is hidden");
  // First person often loads with only legs visible. Build the clone offscreen.
  var rootName=p.joints.Single(j=>j.source==p.root).driver;
  // Each bones getter crosses into Unity and creates a snapshot. Reuse the
  // same snapshot for root matching, ownership checks and bind-space mapping.
  boundBones=new Transform[parts.Length][];
  var refs=new Dictionary<string,(Transform,Matrix4x4)>(StringComparer.Ordinal);
  for(int k=0;k<parts.Length;k++){
   var bb=parts[k].bones;var binds=inputs[k].bindposes;
   if(bb.Length!=binds.Length)throw new Exception("Missing bind poses");
   int pivot=-1;
   var snapshot=boundBones[k]=new Transform[bb.Length];
   for(int j=0;j<bb.Length;j++){
    var bone=snapshot[j]=bb[j];if(!bone)continue;
    string name=bone.name;
    if(name==rootName&&pivot<0)pivot=j;
    if(!refs.ContainsKey(name))refs.Add(name,(bone,binds[j].inverse));
   }
   if(pivot<0)throw new Exception("No rig root");
   if(k==0)Anchor=bb[pivot];
   if(bb[pivot]!=Anchor||inputs[k].name!=p.selectors[k])throw new Exception("Mismatched actor or mesh");
  }
  Model=Object.Instantiate(prefab);
  try{
   Model.SetActive(false);Model.name="CharacterBridge."+p.id;
   Model.transform.SetPositionAndRotation(Vector3.zero,Quaternion.identity);
   Model.transform.localScale=Vector3.one*VisualScale;
   Skin=Model.GetComponentInChildren<SkinnedMeshRenderer>(true);
   if(!Skin || !Skin.sharedMesh || Skin.sharedMaterials.Any(x=>!x||!x.shader||!x.shader.isSupported))throw new Exception("Missing rig or shader");
   var bones=Skin.bones;
   var map=bones.ToDictionary(x=>x.name);
   var byName=new Dictionary<string,Link>();
   foreach(var j in p.joints){
    if(!refs.TryGetValue(j.driver,out var d)||!map.TryGetValue(j.source,out var target))throw new Exception("Unmapped joint "+j.source+" / "+j.driver);
    var link=new Link{extensionBone=j.source,src=d.Item1,dst=target,offset=Quaternion.Inverse(d.Item2.rotation)*target.rotation,bind=d.Item2.GetColumn(3)};
    byName.Add(j.source,link);
   }
   links=byName.Values.OrderBy(x=>Depth(x.dst)).ToArray();
   root=byName[p.root];
   bindForward=Quaternion.Inverse(root.dst.rotation)*Vector3.forward;
   localUp=Quaternion.Inverse(refs[root.src.name].Item2.rotation)*Vector3.up;
   chains=p.chains.Select(l=>{
    var a=byName[l.start];var b=byName[l.mid];var c=byName[l.end];
    if(!b.dst.IsChildOf(a.dst)||!c.dst.IsChildOf(b.dst))throw new Exception("Invalid limb hierarchy");
    var pole=Vector3.ProjectOnPlane(b.bind-a.bind,c.bind-a.bind);
    if(pole.sqrMagnitude<1e-7f)pole=Vector3.ProjectOnPlane(Vector3.forward,c.bind-a.bind);
    var chain=new Chain{tipOffset=Quaternion.Inverse(refs[c.src.name].Item2.rotation)*Vector3.up*(l.tipLift*Size),a=a,b=b,c=c,upper=(a.dst.position-b.dst.position).magnitude,lower=(b.dst.position-c.dst.position).magnitude,poleLocal=Quaternion.Inverse(refs[a.src.name].Item2.rotation)*pole.normalized};
    if(Mathf.Min(chain.upper,chain.lower)<.0001f)throw new Exception("Zero length limb");
    return chain;
   }).ToArray();
   foreach(var chain in chains){
    chain.arm=(p.palms!=null&&Array.Exists(p.palms,palm=>byName[palm.wrist]==chain.c))
     ||chain.c.src.name=="Base HumanLPalm"||chain.c.src.name=="Base HumanRPalm";
   }
   var arms=chains.Where(c=>c.arm).ToArray();
   if(arms.Length==2){
    foreach(var arm in arms)arm.roll=ForearmRoll.Bind(arm,bones,p,refs);
    firstArm=arms[0].c.src.name=="Base HumanRPalm"?arms[1]:arms[0];secondArm=firstArm==arms[0]?arms[1]:arms[0];
    dominantWrist=firstArm.c.src.name=="Base HumanRPalm"?firstArm.c.src:secondArm.c.src;
    float BindLength(Chain arm)=>Vector3.Distance(arm.a.bind,arm.b.bind)+Vector3.Distance(arm.b.bind,arm.c.bind);
    float lengths=BindLength(firstArm)+BindLength(secondArm);
    if(lengths>.1f)reachInBind=(firstArm.upper+firstArm.lower+secondArm.upper+secondArm.lower)/lengths;
    armRatio=ArmSize.Measure(p,Skin,parts[0]);
    shoulderHeight=(firstArm.a.bind.y+secondArm.a.bind.y)*.5f-root.bind.y;
    shoulderSpan=(firstArm.a.dst.position.y+secondArm.a.dst.position.y)*.5f-root.dst.position.y;
   }
   // Calibrate longitudinal axes without stretching the source mesh.
   foreach(var chain in chains){
    Calibrate(chain.a,chain.b);Calibrate(chain.b,chain.c);
   }
   foreach(var palm in p.palms??Array.Empty<Palm>()){
    var h=byName[palm.wrist];var f=byName[palm.forward];var l=byName[palm.left];var r=byName[palm.right];
    var initial=Quaternion.LookRotation(f.dst.position-h.dst.position,l.dst.position-r.dst.position);
    var desired=Quaternion.LookRotation(f.bind-h.bind,l.bind-r.bind);
    Quaternion align=desired*Quaternion.Inverse(initial);
    SetAlignment(h,align);
    foreach(var name in palm.fingers){
     var digit=byName[name];
     var next=links.FirstOrDefault(x=>x.dst.parent==digit.dst);
     var before=links.FirstOrDefault(x=>x.dst==digit.dst.parent);
     if(next!=null)SetAlignment(digit,Quaternion.FromToRotation(align*(next.dst.position-digit.dst.position),next.bind-digit.bind)*align);
     else if(before!=null)SetAlignment(digit,Quaternion.FromToRotation(align*(digit.dst.position-before.dst.position),digit.bind-before.bind)*align);
     else SetAlignment(digit,align);
    }
    var arm=chains.First(x=>x.c==h);
    var fore=arm.b;
    var twist=Quaternion.FromToRotation(align*(h.dst.position-fore.dst.position),h.bind-fore.bind)*align;
    fore.offset=Quaternion.Inverse(refs[fore.src.name].Item2.rotation)*twist*fore.dst.rotation;
   }
   if(firstArm!=null)reachShoulder=links.FirstOrDefault(x=>x.src.name=="Base HumanLCollarbone"&&firstArm.a.dst.IsChildOf(x.dst));
   useHead=links.FirstOrDefault(x=>x.src.name=="Base HumanHead");
   if(useHead!=null)Stature=BodySize.Stature(useHead.bind.y,root.bind.y,(useHead.dst.position.y-root.dst.position.y)/Size,p.rootLift);
   useChest=links.FirstOrDefault(x=>x.src.name=="Base HumanSpine3");
   leftLeg=chains.FirstOrDefault(x=>!x.arm&&x.c.src.name=="Base HumanLFoot");
   rightLeg=chains.FirstOrDefault(x=>!x.arm&&x.c.src.name=="Base HumanRFoot");
   SetupContacts(byName,refs);
   Skin.shadowCastingMode=parts[0].shadowCastingMode;Skin.receiveShadows=parts[0].receiveShadows;
   foreach(var t in Model.GetComponentsInChildren<Transform>(true))t.gameObject.layer=parts[0].gameObject.layer;
   UpdatePose();
  }catch{DestroyClone();throw;}
 }
 static void Calibrate(Link a,Link b){
  Quaternion align=Quaternion.FromToRotation(b.dst.position-a.dst.position,b.bind-a.bind);
  SetAlignment(a,align);
 }
 static void SetAlignment(Link a,Quaternion align){
  a.offset=a.offset*Quaternion.Inverse(a.dst.rotation)*align*a.dst.rotation;
 }
 #if UNITY_EDITOR
 public bool ReportChains;
 public float MaxHandError {get;private set;}
 public float HostWristGap {get;private set;}
 #endif
 // Retarget lowered wrists relative to their own shoulder. Preserve vertical reach,
 // asymmetric arm swing and the native pose whenever the hand is raised.
 float relaxed,clearance;
 public void UpdateRelaxedPose(float height,float strength,float extra){
  relaxed=Mathf.Clamp01(strength);clearance=Mathf.Clamp(extra,-.035f,.11f);
  try{Pose(height,0,false,freeArms:Mathf.Clamp01(height));}finally{relaxed=0;clearance=0;}
 }
 // A lowered knife has no fixed world target. The calibrated upper arm
 // and forearm rotations already describe the host gesture at this rig's
 // own segment lengths. Retain them instead of pulling the wrists back
 // up to a taller actor's hip. The visual follows the solved palm below.
 float MeleeFollow(Chain arm){
  if(hold!=HoldMotion.Melee||!arm.arm||heightWeight<=0||
     (arm==firstArm&&WorldReach))return 0;
  var up=(firstArm.a.src.position+secondArm.a.src.position)*.5f-Anchor.position;
  var shoulder=arm.a.src.position;
  var elbow=arm.b.src.position;
  var wrist=arm.c.src.position;
  float span=(elbow-shoulder).magnitude+(wrist-elbow).magnitude;
  if(span<.01f||up.sqrMagnitude<.0001f)return 0;
  // Independent, dimensionless weights. Reach forward and overhead with
  // the original IK, including the left hand during scene interactions.
  float drop=Vector3.Dot(shoulder-wrist,up.normalized)/span;
  return heightWeight*EquipmentProfile.Ramp(.20f,.72f,drop);
 }
 void Solve(Chain t,float freeArms=0){
  float ik=P.ik*(1-MeleeFollow(t));
  if(ik<=0)return;
  var a=t.a.dst;var b=t.b.dst;var c=t.c.dst;
  var offset=t.arm?ArmTranslation(t):Vector3.zero;
  Vector3 start=a.position,goal=t.c.src.position+t.c.src.rotation*t.tipOffset+offset;
  if(t==firstArm&&WorldReach&&usePalm)goal+=t.contact.WorldShift(contactDepth)*tuning["palm"];
  else if(t.arm&&prop&&t.contact!=null)goal+=t.contact.shift;
  // With no object or scene constraint the driver describes a gesture.
  // Transfer both segment directions into the avatar's own shoulder frame.
  // This preserves elbow flexion even when both wrists fit the host targets.
  Vector3 pole=t.b.src.position+offset*.5f-start;
  // Map the driver's stride by bone directions. A host ankle in world
  // space can be beyond a shorter leg's reach even with a bent host knee.
  // Apply extension edits below, after retargeting and before the IK solve.
  if(!t.arm&&WalkWeight>0&&(t==leftLeg||t==rightLeg)){
   var thigh=t.b.src.position-t.a.src.position;
   var shin=t.c.src.position-t.b.src.position;
   if(thigh.sqrMagnitude>1e-8f&&shin.sqrMagnitude>1e-8f){
    var mid=thigh.normalized*t.upper;
    goal=Vector3.Lerp(goal,start+mid+shin.normalized*t.lower,WalkWeight);
    pole=Vector3.Lerp(pole,mid,WalkWeight);
   }
  }
  if(t.arm&&freeArms>0){
   var upper=t.b.src.position-t.a.src.position;
   var lower=t.c.src.position-t.b.src.position;
   if(upper.sqrMagnitude>1e-8f&&lower.sqrMagnitude>1e-8f){
    var elbowRay=upper.normalized*t.upper;
    var tip=elbowRay+lower.normalized*t.lower;
    goal=Vector3.Lerp(goal,start+tip+t.c.src.rotation*t.tipOffset,freeArms);
    pole=Vector3.Lerp(pole,elbowRay,freeArms);
   }
  }
  float follow=0;
  if(t.arm&&relaxed>0&&firstArm!=null&&secondArm!=null){
   Vector3 up=((firstArm.a.src.position+secondArm.a.src.position)*.5f-Anchor.position).normalized;
   var delta=t.c.src.position-t.a.src.position;
   var across=Vector3.ProjectOnPlane(t.a.src.position-(t==firstArm?secondArm:firstArm).a.src.position,up).normalized;
   float down=-Vector3.Dot(delta.normalized,up);
   float lateral=Vector3.Dot(delta,across);
   follow=relaxed*EquipmentProfile.Ramp(.60f,.91f,down)*EquipmentProfile.Ramp(-.04f,.04f,lateral);
   if(follow>0){
    float lengthArm=t.upper+t.lower;
    float side=Mathf.Clamp(lateral*reachRatio*.50f+clearance,.065f*lengthArm,.47f*lengthArm);
    var local=(delta-across*lateral)*reachRatio+across*side;
    goal=Vector3.Lerp(goal,start+Vector3.ClampMagnitude(local,lengthArm*.987f),follow);
   }
  }
#if CB_CLIENT
  if(API.Foundation.HasIK(P.id)){
   var edit=new API.LimbGoal(t.c.extensionBone,t.arm,ik);
   if(API.Foundation.IK(ExtensionActor,ref edit)){
    goal+=Anchor.rotation*new Vector3(edit.X,edit.Y,edit.Z);
    ik=edit.Weight;if(ik<=0)return;
   }
  }
#endif
  if(t==firstArm&&WorldReach&&(goal-start).sqrMagnitude>(t.upper+t.lower)*(t.upper+t.lower)){
   ReachShoulder(a,goal,t.upper+t.lower-1e-5f);
   start=a.position;
  }
  var axis=goal-start;float length=axis.magnitude;
  if(length<1e-6f)return;
  axis/=length;
  float low=Mathf.Abs(t.upper-t.lower)+1e-5f,high=t.upper+t.lower-1e-5f;
  float d=Mathf.Clamp(length,low,high);
  MaxUnreachable=Mathf.Max(MaxUnreachable,Mathf.Abs(length-d));
  if(follow>0)pole=Vector3.Lerp(pole,(t.b.src.position-t.a.src.position)*reachRatio,follow);
  if(t.arm&&poleBlend>0)
   pole=Vector3.Lerp(pole,(t.b.src.position-t.a.src.position)*reachRatio,poleBlend);
  var bend=Vector3.ProjectOnPlane(pole,axis);
  if(bend.sqrMagnitude<1e-6f)bend=Vector3.ProjectOnPlane(t.a.src.rotation*t.poleLocal,axis);
  if(bend.sqrMagnitude<1e-7f)bend=Vector3.Cross(axis,Mathf.Abs(axis.y)<.9f?Vector3.up:Vector3.right);
  float x=(d*d+t.upper*t.upper-t.lower*t.lower)/(2*d);
  Vector3 elbow=start+axis*x+bend.normalized*Mathf.Sqrt(Mathf.Max(0,t.upper*t.upper-x*x));
  var oldA=a.rotation;var oldB=b.rotation;var oldC=c.rotation;
  a.rotation=Quaternion.FromToRotation(b.position-start,elbow-start)*oldA;
  var hinge=b.position;
  b.rotation=Quaternion.FromToRotation(c.position-hinge,start+axis*d-hinge)*b.rotation;
  var goalB=b.rotation;
  a.rotation=Quaternion.Slerp(oldA,a.rotation,ik);
  b.rotation=Quaternion.Slerp(oldB,goalB,ik);
  c.rotation=oldC;
  #if UNITY_EDITOR
  if(ReportChains) Debug.Log($"KIT chain={c.name} unreachable={Mathf.Abs(length-d):F6} error={(goal-c.position).magnitude:F6}");
  #endif
  float error=(goal-c.position).magnitude;
  MaxContactError=Mathf.Max(MaxContactError,error);
  #if UNITY_EDITOR
  if(t.arm){
   MaxHandError=Mathf.Max(MaxHandError,error);
   HostWristGap=Mathf.Max(HostWristGap,Vector3.Distance(t.c.src.position,c.position));
  }
  #endif
 }
 // The unqualified reference pose has no prop. Explicit height/size
 // overloads retain their original host-space contract (including zero).
 public void UpdatePose()=>Pose(0,0,false,freeArms:1);
 public void UpdatePose(float handHeight)=>UpdatePose(handHeight,0);
 public void UpdatePose(float handHeight,float itemStrength)=>Pose(handHeight,itemStrength,false);
 public void UpdateHeldPose(float handHeight,float itemStrength)=>Pose(handHeight,itemStrength,true);
 void Pose(float handHeight,float itemStrength,bool held,HoldMotion mode=HoldMotion.Shared,
           Transform visual=null,TreatmentSite treatment=TreatmentSite.Common,bool reaching=false,float freeArms=0){
  bool resetRoll=BeginHold(mode,visual,treatment,reaching);
  contact?.Clear();hem?.Restore();motion?.BeforePose();
  foreach(var t in links)t.Rotate();
#if CB_CLIENT
  if(API.Foundation.HasBones(P.id)){
   var actor=ExtensionActor;
   foreach(var t in links){
    var edit=new API.BonePose(t.extensionBone);
    if(API.Foundation.Pose(actor,ref edit))t.dst.localRotation*=Quaternion.Euler(edit.X,edit.Y,edit.Z);
   }
  }
#endif
  // Snapshot the host-aligned pelvis before any emote can turn the clone.
  var facing=root.dst.rotation*bindForward;
  if(facing.x*facing.x+facing.z*facing.z>.05f)
   BodyHeading=Mathf.Repeat(Mathf.Atan2(facing.x,facing.z)*Mathf.Rad2Deg,360);
  Model.transform.position+=RootTarget-root.dst.position;
  poleBlend=0;
  ItemScale=dominantWrist&&P.ik>0?ArmSize.ItemFactor(ArmRatio,itemStrength):1;
  ItemPivot=ItemScale==1?Vector3.zero:dominantWrist.position;
  if(prop){
   PrepareHand(firstArm);
   PrepareHand(secondArm);
  }else ClearContacts();
  MaxContactError=0;MaxUnreachable=0;
  #if UNITY_EDITOR
  MaxHandError=0;HostWristGap=0;
  #endif
  // A hand treating another limb needs its final position in this frame.
  bool patient=hold==HoldMotion.Treat;
  bool TreatFirst(Chain t)=>!t.arm||t==firstArm&&site==TreatmentSite.LeftArm||t==secondArm&&site==TreatmentSite.RightArm;
  HandOffset=Vector3.zero;
  if(patient)foreach(var t in chains)if(TreatFirst(t))Solve(t);
  HandOffset=held?HoldOffset(handHeight):MatchHandHeight(handHeight);
  ResolveSupport();
  if(Rifle){
   // The trigger hand owns the rigid weapon. Transfer its reach residual
   // to the support goal before solving the other arm, without stretching.
   // The item follows the dominant palm. Only the difference between
   // the two authored socket displacements changes the arm span.
   supportDelta+=(supportShift-triggerShift)*ItemScale;
   FitFirearmReach();
   Solve(secondArm);
   CaptureGrip();
   supportDelta+=HeldOffset()-HandOffset*P.ik+triggerShift*Mathf.Lerp(1,ItemScale,P.ik);
  }
  // A scene reach can rotate the chest. Solve it before the other arm.
  bool world=hold==HoldMotion.World;
  if(world)Solve(firstArm);
  if(P.ik>0)foreach(var t in chains)
   if((!world||t!=firstArm)&&(!Rifle||t!=secondArm)&&(!patient||!TreatFirst(t)))Solve(t,freeArms);
  if(Single)CaptureGrip();
  if(prop){
   var offset=ItemOffset;
   FinishHand(firstArm,offset);
   FinishHand(secondArm,offset);
   Sleeves(precision==2?tuning["cuff"]:0);
  }
  firstArm?.roll?.Support(visual&&P.ik>0&&(Rifle||Preview&&SharedHold),resetRoll,step);
  UpdateForearms();
 }
 void PrepareHand(Chain arm){
  float gain=Participation(arm);
  if(gain<=0)arm.contact.Clear();
  else arm.contact.Prepare(prop,step,tuning,ItemScale,precision,P.ik,gain,Rifle);
 }
 void FinishHand(Chain arm,Vector3 offset){
  if(Participation(arm)<=0)return;
  if(Rifle)offset+=(arm==Primary?triggerShift:supportShift)*Mathf.Lerp(1,ItemScale,P.ik);
  if(Single&&arm!=Primary)offset=ArmTranslation(arm)*P.ik-(arm.c.src.position-ItemPivot)*((ItemScale-1)*P.ik);
  arm.contact.Finish(ItemPivot,offset,ItemScale,P.ik,tuning,precision);
 }
 internal Func<SkinnedMeshRenderer,bool> RetainHidden;
 public bool Valid(bool checkRoot=false){
  if(disposed||!Anchor||!Model||!Skin)return false;
  bool inactive=false;
  for(int i=0;i<Drivers.Length;i++){
   var d=Drivers[i];
   if(!d||d.sharedMesh!=inputs[i])return false;
   if(!d.gameObject.activeInHierarchy||!d.enabled)inactive|=RetainHidden==null||!RetainHidden(d);
   if(checkRoot){
    // Pooled skins can replace wrists/fingers without changing the pelvis
    // or mesh. Only cross into Unity for this check on roster reconciliation.
    var actual=d.bones;var bound=boundBones[i];
    if(actual.Length!=bound.Length)return false;
    for(int j=0;j<bound.Length;j++)if(actual[j]!=bound[j])return false;
   }
  }
  if(!inactive)inactiveAt=-1;
  else if(inactiveAt<0)inactiveAt=Time.unscaledTime;
  else if(Time.unscaledTime-inactiveAt>1)return false; // pooled or replaced
  return true;
 }
 // Camera visibility changes do not invalidate the mesh, bone links or animation.
 // In first person return the host renderers without changing their own POV flags.
 public void SyncVisibility(){
  if(disposed||!Skin)return;
  bool show=Anchor&&Drivers[0]&&Model&&Model.activeInHierarchy;
  for(int i=0;show&&i<Drivers.Length;i++){
   var d=Drivers[i];
   show=d&&d.enabled&&d.gameObject.activeInHierarchy&&d.sharedMesh==inputs[i]&&
    d.shadowCastingMode==Drivers[0].shadowCastingMode&&d.gameObject.layer==Drivers[0].gameObject.layer&&
    (active||!d.forceRenderingOff);
  }
  if(show){
   var host=Drivers[0];
   if(Skin.gameObject.layer!=host.gameObject.layer)
    foreach(var t in Model.GetComponentsInChildren<Transform>(true))t.gameObject.layer=host.gameObject.layer;
   if(Skin.shadowCastingMode!=host.shadowCastingMode)Skin.shadowCastingMode=host.shadowCastingMode;
   if(!active)UpdatePose();
   // Own the override before the first write so a failed Show can roll it back.
   active=true;
   foreach(var d in Drivers)if(!d.forceRenderingOff)d.forceRenderingOff=true;
  }else if(active)ReleaseDrivers();
  if(Skin.enabled!=show)Skin.enabled=show;
  active=show;
 }
 void ReleaseDrivers(){
  for(int i=0;i<Drivers.Length;i++)if(Drivers[i])Drivers[i].forceRenderingOff=previous[i];
 }
 public void Show(){
  if(!Valid(true))throw new Exception("Inactive clothing");
  Skin.enabled=false;Model.SetActive(true);SyncVisibility();
 }
 void DestroyClone(){
  if(!Model)return;
  Model.SetActive(false);
  if(Application.isPlaying)Object.Destroy(Model);else Object.DestroyImmediate(Model);
 }
 public void Dispose(){
  if(disposed)return;
  disposed=true;
  // A failing role extension must not strand a hidden actor or a borrowed mesh.
  // Keep cleanup allocation-free unless there is a failure to report.
  List<Exception> errors=null;
  void Record(Exception e)=>(errors??=new List<Exception>()).Add(e);
  try{if(active)ReleaseDrivers();}catch(Exception e){Record(e);}
  active=false;
  try{contact?.Reset();}catch(Exception e){Record(e);}
  contact=null;
  try{motion?.Restore();}catch(Exception e){Record(e);}
  motion=null;
  try{WearShape.Release(this);}catch(Exception e){Record(e);}
  try{lowerPose?.Dispose();}catch(Exception e){Record(e);}
  try{DestroyClone();}catch(Exception e){Record(e);}
  if(errors==null)return;
  if(errors.Count==1)System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(errors[0]).Throw();
  throw new AggregateException(errors);
 }
}

public sealed class Matcher {
 readonly Profile p;
 readonly string root;
 public Matcher(Profile config){p=config;p.Validate();root=p.joints.Single(x=>x.source==p.root).driver;}
 public IEnumerable<SkinnedMeshRenderer[]> Groups(IEnumerable<SkinnedMeshRenderer> pool)=>Groups(pool,null);
 internal IEnumerable<SkinnedMeshRenderer[]> Groups(IEnumerable<SkinnedMeshRenderer> pool,Func<SkinnedMeshRenderer,bool> assigned,
    HashSet<SkinnedMeshRenderer> owned=null){
  var groups=new Dictionary<Transform,SkinnedMeshRenderer[]>();
  var invalid=new HashSet<Transform>();
  foreach(var r in pool){
   if(!r||(r.forceRenderingOff&&(owned==null||!owned.Contains(r))))continue;
   if((!r.enabled||!r.gameObject.activeInHierarchy)&&(assigned==null||!assigned(r)))continue;
   var mesh=r.sharedMesh;
   if(!mesh)continue;
   int n=Array.IndexOf(p.selectors,mesh.name);if(n<0)continue;
   Transform pivot=null;
   var bones=r.bones;
   for(int i=0;i<bones.Length;i++){
    var bone=bones[i];
    if(bone&&bone.name==root){pivot=bone;break;}
   }
   if(!pivot)continue;
   if(!groups.TryGetValue(pivot,out var list))groups.Add(pivot,list=new SkinnedMeshRenderer[p.selectors.Length]);
   if(list[n])invalid.Add(pivot);
   list[n]=r;
  }
  foreach(var kv in groups)if(!invalid.Contains(kv.Key)&&kv.Value.All(x=>x))yield return kv.Value;
 }
}
}
