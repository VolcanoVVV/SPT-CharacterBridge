using System;
using System.Collections.Generic;
using UnityEngine;
using Object=UnityEngine.Object;

namespace CharacterBridge {
// Both EFT skins use the same reference arm lengths. Measure in bind space,
// where bending elbows or moving the camera cannot change the ratio.
public static partial class ArmSize {
 public const float MaxStrength=2.5f;
 // Implemented alongside the optional local role registry.
 static partial void AdjustFit(Profile p,Dictionary<string,Vector3> model,Dictionary<string,Vector3> host,
   Dictionary<string,string> names,ref float ratio);
 // Strength scales the adjustment, not the asset. Preserve the previous 0..1
 // behaviour and bound the final dimensions for unusually small avatars.
 static float Adjust(float automatic,float strength)=>
  Mathf.LerpUnclamped(1,automatic,Mathf.Clamp(strength,0,MaxStrength));
 public static float ItemFactor(float ratio,float strength)=>
  Mathf.Clamp(Adjust(ratio,strength),.5f,1);
 public static float DisplayFactor(float ratio,float strength,float ik)=>
  Mathf.Lerp(1,ItemFactor(ratio,strength),ik);
 public static float ArmFactor(float ratio,float strength)=>
  Mathf.Clamp(Adjust(Mathf.Min(1.32f,1/ratio),strength),1,1.6f);
 static Dictionary<string,Vector3> Positions(SkinnedMeshRenderer skin){
  var bones=skin.bones;var binds=skin.sharedMesh.bindposes;
  var result=new Dictionary<string,Vector3>();
  if(bones.Length==binds.Length)for(int i=0;i<bones.Length;i++)
   if(bones[i])result[bones[i].name]=binds[i].inverse.GetColumn(3);
  return result;
 }
 public static float Measure(Profile p,SkinnedMeshRenderer avatar,SkinnedMeshRenderer reference){
  var model=Positions(avatar);var host=Positions(reference);
  var names=new Dictionary<string,string>();
  foreach(var j in p.joints)names[j.source]=j.driver;
  int count=0;float body=0,normal=0;Vector3 a0=default,h0=default;
  foreach(var c in p.chains){
   if(!names.TryGetValue(c.end,out var wrist))continue;
   if(wrist!="Base HumanLPalm"&&wrist!="Base HumanRPalm"&&
      (p.palms==null||!Array.Exists(p.palms,h=>h.wrist==c.end)))continue;
   if(!model.TryGetValue(c.start,out var a)||!model.TryGetValue(c.mid,out var b)||!model.TryGetValue(c.end,out var d)||
      !host.TryGetValue(names[c.start],out var u)||!host.TryGetValue(names[c.mid],out var v)||!host.TryGetValue(wrist,out var w))return 1;
   if(count++==0){a0=a;h0=u;}
   else{body+=Vector3.Distance(a0,a);normal+=Vector3.Distance(h0,u);}
   body+=Vector3.Distance(a,b)+Vector3.Distance(b,d);
   normal+=Vector3.Distance(u,v)+Vector3.Distance(v,w);
  }
  if(count!=2||normal<.1f)return 1;
  float ratio=body*p.scale/normal;
  AdjustFit(p,model,host,names,ref ratio);
  return ratio>.1f&&ratio<.98f?Mathf.Max(.72f,ratio):1;
 }
}

// The first-person skin already spans the unmodified EFT joints. Expand the
// surface around the weighted bone axes and keep longitudinal alignment.
public sealed class ArmSkin : IDisposable {
 // Keep authored rest, role-specific fitting, exact reconstruction and host fitting in that order.
 public static ArmSkin Bind(Profile profile,SkinnedMeshRenderer avatar,SkinnedMeshRenderer skin,HandValues controls,
   Func<Profile,SkinnedMeshRenderer,SkinnedMeshRenderer,FirstPersonPose> extension,out string route){
  var pose=FirstPersonHands.TryCreate(skin,avatar,profile,controls);
  route="rest";
  if(pose==null&&extension!=null){pose=extension(profile,avatar,skin);route="module";}
  if(pose==null){pose=FirstPersonHands.Recover(skin,avatar,profile,controls);route="recovered";}
  if(pose!=null)return new ArmSkin(skin,pose);
  route="host";
  return new ArmSkin(skin,ArmSize.Measure(profile,avatar,skin),controls);
 }
 public readonly SkinnedMeshRenderer Skin;
 public readonly Mesh Original;
 public readonly float Ratio;
 readonly Mesh copy;
 readonly Vector3[] rest,radial;
#if CB_IL2CPP
 readonly Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<Vector3> points;
#else
 readonly Vector3[] points;
#endif
 bool disposed;
 public float Scale {get;private set;}=1;
 readonly FirstPersonPose pose;
 internal FirstPersonPose Driver=>pose;
 readonly HandValues settings;
 readonly Vector3[] palmRadius,cuff,correction;
 int revision=-1;
 bool hasCuff,hasCorrection;
 public ArmSkin(SkinnedMeshRenderer skin,FirstPersonPose custom){
  Skin=skin;Original=skin.sharedMesh;pose=custom;Ratio=1;
 }
 public bool Custom=>pose!=null;
 MotionContacts.Quality quality=MotionContacts.Quality.High;
 public MotionContacts.Quality ContactQuality {set{
  if(quality!=value){revision=-1;quality=value;}
  if(pose is FirstPersonContacts p)p.ContactQuality=value;
 }}
 public bool Valid{
  get{
   if(disposed)return false;
   if(pose!=null)return pose.Valid;
   if(!Skin||!Original)return false;
   var current=Skin.sharedMesh;
   return current&&(current==Original||current==copy);
  }
 }
 public ArmSkin(SkinnedMeshRenderer skin,float ratio):this(skin,ratio,null){}
 public ArmSkin(SkinnedMeshRenderer skin,float ratio,HandValues controls){
  settings=controls;
  Skin=skin;Original=skin.sharedMesh;Ratio=ratio;
  if((ratio>=1&&controls==null)||!Original.isReadable)return;
  var bones=skin.bones;var binds=Original.bindposes;var weights=Original.boneWeights;
  if(bones.Length!=binds.Length||weights.Length!=Original.vertexCount)return;
  var index=new Dictionary<string,int>();var a=new Vector3[bones.Length];var b=new Vector3[bones.Length];
  for(int i=0;i<bones.Length;i++){
   if(!bones[i])return;
   index[bones[i].name]=i;a[i]=b[i]=binds[i].inverse.GetColumn(3);
  }
  foreach(string side in new[]{"L","R"}){
   string prefix="Base Human"+side;
   if(!index.TryGetValue(prefix+"Upperarm",out int upper)||!index.TryGetValue(prefix+"Forearm1",out int elbow)||
      !index.TryGetValue(prefix+"Palm",out int palm)||!index.TryGetValue(prefix+"Digit31",out int knuckle))return;
   b[upper]=a[elbow];b[palm]=a[knuckle];
   for(int k=1;k<=3;k++)if(index.TryGetValue(prefix+"Forearm"+k,out int fore)){a[fore]=a[elbow];b[fore]=a[palm];}
   for(int f=1;f<=5;f++){
    string finger=prefix+"Digit"+f;
    if(index.TryGetValue(finger+"1",out int first)&&index.TryGetValue(finger+"2",out int mid)&&index.TryGetValue(finger+"3",out int tip)){
     b[first]=a[mid];b[mid]=a[tip];b[tip]=a[tip]+(a[tip]-a[mid])*.75f;
    }
   }
  }
  rest=Original.vertices;radial=new Vector3[rest.Length];
#if CB_IL2CPP
  points=new Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<Vector3>(rest.Length);
#else
  points=new Vector3[rest.Length];
#endif
  Vector3 Radius(Vector3 x,int j,float weight){
   if(weight<=0)return Vector3.zero;
   var v=x-a[j];var axis=b[j]-a[j];
   return (v-axis*Mathf.Clamp01(Vector3.Dot(v,axis)/Mathf.Max(1e-10f,axis.sqrMagnitude)))*weight;
  }
  // Native-space hands already carry full longitudinal animation. Retain the
  // existing sleeve volume but avoid thickening the palm around each knuckle.
  var small=new bool[bones.Length];var forearm=new bool[bones.Length];var digit=new bool[bones.Length];
  for(int j=0;j<bones.Length;j++){
   string name=bones[j].name;
   digit[j]=name.Contains("Digit");
   small[j]=name.EndsWith("Palm",StringComparison.Ordinal)||digit[j];
   forearm[j]=name.Contains("Forearm");
  }
  palmRadius=new Vector3[rest.Length];cuff=new Vector3[rest.Length];
  // Estimate radial centre bias from strongly associated skin samples, never
  // along a phalanx. Exclude jewellery, large offsets and undersampled joints.
  var bias=new Vector3[bones.Length];var count=new int[bones.Length];
  correction=new Vector3[rest.Length];
  if(controls!=null){
   for(int i=0;i<rest.Length;i++){
    var w=weights[i];int j=w.boneIndex0;
    if(!digit[j]||w.weight0<.62f)continue;
    var off=Radius(rest[i],j,1);
    if(off.sqrMagnitude>.0004f)continue;
    bias[j]+=off;count[j]++;
   }
   for(int j=0;j<bias.Length;j++){
    var axis=b[j]-a[j];
    var drift=count[j]<14?Vector3.zero:Vector3.ProjectOnPlane(bias[j]/count[j],axis);
    bias[j]=Vector3.ClampMagnitude(drift,.003f);
    if(bias[j].sqrMagnitude>1e-8f)hasCorrection=true;
   }
  }
  Vector3 Hand(Vector3 x,int j,float w)=>small[j]?Radius(x,j,w):Vector3.zero;
  for(int i=0;i<rest.Length;i++){
   var w=weights[i];var x=rest[i];
   radial[i]=Radius(x,w.boneIndex0,w.weight0)+Radius(x,w.boneIndex1,w.weight1)+
             Radius(x,w.boneIndex2,w.weight2)+Radius(x,w.boneIndex3,w.weight3);
   correction[i]=bias[w.boneIndex0]*w.weight0+bias[w.boneIndex1]*w.weight1+
                 bias[w.boneIndex2]*w.weight2+bias[w.boneIndex3]*w.weight3;
   palmRadius[i]=Hand(x,w.boneIndex0,w.weight0)+Hand(x,w.boneIndex1,w.weight1)+
                 Hand(x,w.boneIndex2,w.weight2)+Hand(x,w.boneIndex3,w.weight3);
   int j=w.boneIndex0;
   if(controls==null||!forearm[j])continue;
   var axis=(b[j]-a[j]).normalized;
   var delta=x-b[j];
   float u=Vector3.Dot(delta,axis);
   var side=delta-axis*u;
   float weight=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.043f,.07f,side.magnitude))*
    Mathf.SmoothStep(0,1,Mathf.InverseLerp(-.092f,.005f,u))*(1-Mathf.InverseLerp(.04f,.09f,u));
   if(weight<=0)continue;
   hasCuff=true;cuff[i]=(side.normalized*.004f-axis*.013f)*(weight*w.weight0);
  }
  if(!hasCuff&&!hasCorrection&&ratio>=1)return;
  copy=Object.Instantiate(Original);copy.name=Original.name;copy.hideFlags=HideFlags.HideAndDontSave;
 }
 public bool Set(float strength){
  if(disposed)return false;
  if(pose!=null){
   if(pose.Valid){pose.Sample(strength);Scale=pose.Scale;}
   return false;
  }
  if(!copy||!Valid)return false;
  float factor=ArmSize.ArmFactor(Ratio,strength);
  float clearance=quality==MotionContacts.Quality.Legacy?0:settings?["cuff"]??0;
  float align=quality==MotionContacts.Quality.Legacy?0:settings?["fp"]??0;
  Mesh wanted=factor==1&&(!hasCuff||clearance==0)&&(!hasCorrection||align==0)?Original:copy;
  int next=settings?.Revision??0;
  if((factor!=Scale||revision!=next)&&wanted==copy){
   revision=next;
   float protect=align*.88f;
   for(int i=0;i<rest.Length;i++)points[i]=rest[i]+(radial[i]-palmRadius[i]*protect)*(factor-1)+cuff[i]*clearance-correction[i]*align;
   copy.vertices=points;copy.RecalculateBounds();
  }
  if(wanted==Original)revision=-1;
  Scale=factor;
  if(Skin.sharedMesh==wanted)return false;
  Skin.sharedMesh=wanted;return true;
 }
 public void Dispose(){
  if(disposed)return;
  disposed=true;
  if(pose!=null){pose.Dispose();return;}
  if(!copy)return;
  if(Skin&&Skin.sharedMesh==copy)Skin.sharedMesh=Original;
  if(Application.isPlaying)Object.Destroy(copy);else Object.DestroyImmediate(copy);
 }
}
}
