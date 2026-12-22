using System;
using System.Collections.Generic;
using CharacterBridge;
using UnityEngine;

namespace LocalRoles {
// Appraiser 2. The hood has two independent drawstrings with different lengths.
// Resolve in the bind-space axes of spine_05, after PMX springs and before rendering.
internal sealed class HoodCords {
 static readonly Dictionary<string,float> Flex=MakeFlex();
 static Dictionary<string,float> MakeFlex(){
  var result=new Dictionary<string,float>();
  foreach(int start in new[]{551,563}){
   int count=start==551?11:14;
   for(int i=0;i<count;i++)result.Add("pmx_b"+(start+i),Mathf.SmoothStep(0,1,i/(count-1f)));
  }
  return result;
 }
 internal static bool Tune(string name,JointSettings joint){
  if(!Flex.TryGetValue(name,out var t))return false;
  joint.Tune(6f-2.3f*t,.86f-.13f*t,3f+6f*t,.12f+.22f*t);
  joint.limitChain=true;joint.cone=5f+17f*t;
  return true;
 }
 struct Anchor {
  public Transform bone;
  public Matrix4x4 bind;
  public Matrix4x4 Pose=>bone.localToWorldMatrix*bind;
 }
 sealed class Strand {
  public Transform[] bones;
  public Quaternion[] saved,world;
  public Vector3[] input,previous;
  public Anchor panel;
 }
 struct Arm {
  public Transform forearm,wrist,palm;
  public Vector3 a,b,c;
  public void Read(Matrix4x4 frame){
   a=frame.MultiplyPoint3x4(forearm.position);b=frame.MultiplyPoint3x4(wrist.position);
   c=frame.MultiplyPoint3x4(palm.position);
  }
  static void Outside(ref Vector3 p,Vector3 a,Vector3 b,float radius){
   var axis=b-a;
   var delta=p-a-axis*Mathf.Clamp01(Vector3.Dot(p-a,axis)/Mathf.Max(1e-8f,axis.sqrMagnitude));
   float d=delta.sqrMagnitude;
   if(d>1e-10f&&d<radius*radius)p+=delta*(radius/Mathf.Sqrt(d)-1);
  }
  public void Project(ref Vector3 p){
   Outside(ref p,a,b,.039f);Outside(ref p,b,c,.033f);
  }
 }
 readonly Anchor torso,waist;
 readonly Strand[] strands=new Strand[2];
 readonly Arm[] arms=new Arm[2];
 bool applied,history;
 public static HoodCords Create(Rig rig,Dictionary<string,Transform> map){
  if(!map.TryGetValue("spine_05",out var spine)||!map.ContainsKey("spine_03"))return null;
  for(int s=0;s<2;s++){
   string side=s==0?"l":"r";
   if(!map.ContainsKey("pmx_b"+(578+s))||!map.ContainsKey("lowerarm_"+side)||
      !map.ContainsKey("hand_"+side)||!map.ContainsKey("middle_01_"+side))return null;
   Transform parent=spine;
   for(int i=s==0?551:563;i<=(s==0?562:577);i++){
    if(!map.TryGetValue("pmx_b"+i,out var b)||b.parent!=parent)return null;
    parent=b;
   }
  }
  return new HoodCords(rig,map);
 }
 HoodCords(Rig rig,Dictionary<string,Transform> map){
  var bones=rig.Skin.bones;var bind=rig.Skin.sharedMesh.bindposes;
  Anchor Attach(string key)=>new Anchor{bone=map[key],bind=bind[Array.IndexOf(bones,map[key])]};
  torso=Attach("spine_05");waist=Attach("spine_03");
  for(int s=0;s<2;s++){
   int n=s==0?12:15;
   var row=strands[s]=new Strand{bones=new Transform[n],saved=new Quaternion[n-1],world=new Quaternion[n-1],
    input=new Vector3[n],previous=new Vector3[n],panel=Attach("pmx_b"+(578+s))};
   for(int i=0;i<n;i++)row.bones[i]=map["pmx_b"+((s==0?551:563)+i)];
   string side=s==0?"l":"r";
   arms[s]=new Arm{forearm=map["lowerarm_"+side],wrist=map["hand_"+side],palm=map["middle_01_"+side]};
  }
 }
 internal void Undo(){
  if(!applied)return;
  foreach(var row in strands)for(int i=0;i<row.saved.Length;i++)
   if(row.bones[i])row.bones[i].localRotation=row.saved[i];
  applied=false;
 }
 internal void Reset(){history=false;}

 // Front depth in mm at 10 mm intervals, starting at the eyelets (y=1410).
 // Fitted to the outer surface of slots 1, 4, 5, 6 and 21, excluding string vertices.
 // Keep the outer curve conservative up to the shoulder side of either string.
 static readonly float[] Front={72,78,82,83,90,103,117,135,147,155,159,161,160,158,153,145,134,132,134,134,128,123,120,119,117,115,114,113,113,112,112};
 static readonly float[] Follow={0,0,0,0,.06f,.19f,.38f,.55f,.65f,.69f,.72f,.73f,.72f,.70f,.66f,.58f,.36f,.08f,0};
 static float Sample(float[] values,float r){
  r=Mathf.Clamp(r,0,values.Length-1);
  int k=Math.Min((int)r,values.Length-2);
  return Mathf.LerpUnclamped(values[k],values[k+1],r-k);
 }
 // Inverse skinning approximation. Relative rotation/translation includes
 // independent garment movement and bending between upper and lower spine.
 static float Gap(Vector3 p,Matrix4x4 panel,Matrix4x4 belt){
  float r=(1.41f-p.y)*100;
  var local=p+(panel.MultiplyPoint3x4(p)-p)*Sample(Follow,r)
             +(belt.MultiplyPoint3x4(p)-p)*Mathf.SmoothStep(0,.85f,Mathf.InverseLerp(15,24,r));
  float h=(1.41f-local.y)*100;
  float edge=Mathf.Max(0,Mathf.Abs(local.x)-.069f);
  float slope=Mathf.SmoothStep(0,1,Mathf.InverseLerp(14,18,h));
  float surface=Sample(Front,h)*.001f-Mathf.Min(.025f,edge*(.22f+.48f*slope));
  float allowance=Mathf.Lerp(.0034f,.0056f,Mathf.InverseLerp(2,6,h));
  return local.z-surface-allowance;
 }
 internal void Solve(float dt){
  var frame=torso.Pose;
  var inverse=frame.inverse;var rotation=frame.rotation;
  var belt=waist.Pose.inverse*frame;
  for(int i=0;i<arms.Length;i++)arms[i].Read(inverse);
  float retain=history&&dt>0?Mathf.Exp(-dt*30f):0;
  for(int s=0;s<2;s++){
   var row=strands[s];var chain=row.bones;
   var panel=row.panel.Pose.inverse*frame;
   for(int i=0;i<chain.Length;i++){
    row.input[i]=inverse.MultiplyPoint3x4(chain[i].position);
    if(i==chain.Length-1)break;
    row.saved[i]=chain[i].localRotation;row.world[i]=chain[i].rotation;
   }
   var root=row.input[0];
   for(int i=1;i<chain.Length;i++){
    Vector3 raw=row.input[i]-row.input[i-1];
    float length=raw.magnitude;
    var p=row.input[i];
    if(i>2)foreach(var arm in arms)arm.Project(ref p);
    // Filter the contact target too, so a passing wrist cannot flip the tip
    // between opposite sides of its capsule on consecutive frames.
    if(retain>0)p=row.previous[i]+Vector3.ClampMagnitude((p-row.previous[i])*(1-retain),dt*.83f);
    // Keep the two sides of the opening separate, including on sudden turns.
    float side=s==0?-1:1;
    p.x=side*Mathf.Max(.006f,side*p.x);
    var step=Vector3.RotateTowards(raw,p-root,.52f,0);
    // Closest feasible forward bend. Recheck halfway along long segments
    // so a chord cannot cut through the curved front between clear endpoints.
    bool Clear(Vector3 d)=>Gap(root+d,panel,belt)>=0 &&
      (i==1||Gap(root+.5f*d,panel,belt)>=-.0004f);
    if(!Clear(step)){
     var outDir=Vector3.forward*length;
     float lo=0,hi=1;
     for(int k=0;k<8;k++){
      float mid=(lo+hi)*.5f;
      if(Clear(Vector3.LerpUnclamped(step,outDir,mid).normalized*length))hi=mid;else lo=mid;
     }
     step=Vector3.LerpUnclamped(step,outDir,hi).normalized*length;
    }
    chain[i-1].rotation=Quaternion.FromToRotation(rotation*raw,rotation*step)*row.world[i-1];
    root+=step;row.previous[i]=root;
   }
  }
  applied=history=true;
 }
}
}
