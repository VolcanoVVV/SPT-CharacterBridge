#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;

namespace CharacterBridge {
// Only call on an isolated SDK readback rig. Nothing here runs in a raid.
public static class RoleQuality {
 [Serializable] sealed class Report {
  public string role,error;
  public bool passed;
  public List<MotionLink> motion=new List<MotionLink>();
  public List<Arm> arms=new List<Arm>();
  public List<Expression> expressions=new List<Expression>();
  public List<string> unavailable=new List<string>();
  public float primaryMm,supportMm,unreachableMm,restoreMm;
 }
 [Serializable] sealed class MotionLink {
  public string bone,group;
  public int index,parentIndex,depth;
  public float lengthMm;
  public Vector3 bindOffset;
  public Quaternion bindRotation;
 }
 // Derived only from the packaged bind matrices. A report from a different
 // mesh must not be used to address the live skeleton by index.
 static void Topology(Report report,Profile p,Transform[] bones,Matrix4x4[] bind){
  if(p.secondary==null||p.secondary.Length==0)return;
  var indices=new Dictionary<string,int>(StringComparer.Ordinal);
  var ids=new Dictionary<Transform,int>();
  for(int i=0;i<bones.Length;i++){
   var t=bones[i];if(!t)continue;
   indices[t.name]=indices.ContainsKey(t.name)?-1:i;
   ids[t]=i;
  }
  var seen=new HashSet<string>(StringComparer.Ordinal);
  foreach(var n in p.secondary){
   Require(seen.Add(n.bone)&&n.tip!=null&&n.tip.Length==3,"invalid motion node "+n.bone);
   Require(indices.TryGetValue(n.bone,out int i)&&i>=0,"missing or ambiguous motion bone "+n.bone);
   var parent=bones[i].parent;
   int depth=0;
   for(var t=parent;t;t=t.parent)depth++;
   int pi=parent&&ids.TryGetValue(parent,out int ix)?ix:-1;
   var relative=pi<0?bind[i].inverse:bind[pi]*bind[i].inverse;
   float mm=new Vector3(n.tip[0],n.tip[1],n.tip[2]).magnitude*p.scale*1000;
   Require(mm>0 && mm<float.PositiveInfinity&&Mathf.Abs(relative.determinant)>1e-10f,"invalid motion bind "+n.bone);
   report.motion.Add(new MotionLink{bone=n.bone,group=n.group,index=i,parentIndex=pi,depth=depth,
    lengthMm=mm,bindOffset=relative.GetColumn(3),bindRotation=relative.rotation});
  }
  report.motion.Sort((a,b)=>a.depth!=b.depth?a.depth.CompareTo(b.depth):a.index.CompareTo(b.index));
  Debug.Log($"KIT MOTION PLAN {p.id} nodes={report.motion.Count}");
 }
 [Serializable] sealed class Arm {
  public string side;
  public float width,minReach,maxReach,upper,forearm;
  // Wrist-local rest data in metres. Axes express the authored palm plane.
  public float forearmRatio,spanToWidth;
  public Vector3 fingerCenter,palmNormal;
  public Vector3[] contacts=new Vector3[15];
  public Vector3 palm;
  public Vector3[] pads=new Vector3[5];
 }
 [Serializable] sealed class Expression {
  public string key,shape;
  public float peakMm;
 }
 static void Require(bool ok,string what){
  if(!ok)throw new InvalidDataException("KIT QUALITY "+what);
 }
 static void Measure(Report report,Profile p,SkinnedMeshRenderer skin,Transform[] host){
  p.Validate();
  var bones=skin.bones;
  var bind=skin.sharedMesh.bindposes;
  Require(bind.Length==bones.Length,"bindposes");
  Topology(report,p,bones,bind);
  var joints=new Dictionary<string,Matrix4x4>();
  foreach(var j in p.joints){
   int index=Array.FindIndex(bones,b=>b&&b.name==j.source);
   Require(index>=0&&bones.Count(b=>b&&b.name==j.source)==1,"missing or ambiguous "+j.source);
   Require(host.Count(b=>b&&b.name==j.driver)==1,"host "+j.driver);
   var frame=bind[index].inverse;
   Require(Mathf.Abs(bind[index].determinant)>1e-10f&&frame.MultiplyPoint3x4(Vector3.zero).sqrMagnitude<1e6f,"bind "+j.source);
   joints.Add(j.driver,frame);
  }
  Require(joints.Count>=52,"incomplete body "+joints.Count);
  var hands=HandProfile.Measure(p,skin);
  Require(hands!=null,"finger dimensions");
  for(int h=0;h<2;h++){
   var prefix=HandProfile.Prefix(h);
   var wrist=joints[prefix+"Palm"];
   var rotate=Quaternion.Inverse(wrist.rotation);
   Vector3 Point(string key)=>rotate*((Vector3)joints[prefix+key].GetColumn(3)-(Vector3)wrist.GetColumn(3))*p.scale;
   var arm=new Arm{side=h==0?"left":"right",width=hands.sides[h].width};
   arm.upper=(Point("Upperarm")-Point("Forearm1")).magnitude;
   arm.forearm=Point("Forearm1").magnitude;
   arm.minReach=Mathf.Abs(arm.upper-arm.forearm);
   arm.maxReach=arm.upper+arm.forearm;
   Require(arm.upper>.001f&&arm.forearm>.001f,"arm "+prefix);
   var forward=Vector3.zero;
   for(int i=0;i<5;i++){
    string key="Digit"+(i+1);
    var b=Point(key+"2");var c=Point(key+"3");
    for(int joint=1;joint<=3;joint++){
     var contact=Point(key+joint);
     arm.contacts[i*3+joint-1]=contact;
     arm.fingerCenter+=contact;
    }
    arm.pads[i]=c+(c-b)*HandProfile.PadExtension;
    if(i>0)forward+=Point(key+"1")*.25f;
   }
   var across=Point("Digit21")-Point("Digit51");
   Require(Vector3.Cross(forward,across).sqrMagnitude>1e-12f,"palm plane "+prefix);
   arm.palm=HandProfile.ContactCenter(forward,across,h,arm.width*.16f);
   arm.fingerCenter/=arm.contacts.Length;
   arm.palmNormal=Vector3.Cross(forward,across).normalized;
   arm.forearmRatio=arm.forearm/arm.maxReach;
   arm.spanToWidth=Vector3.Distance(arm.pads[0],arm.pads[4])/arm.width;
   Require(arm.width>0&&arm.spanToWidth<float.PositiveInfinity&&arm.fingerCenter.sqrMagnitude<1f,"contact frame "+prefix);
   report.arms.Add(arm);
  }
 }
 static void Expressions(Report report,Profile p,SkinnedMeshRenderer skin){
  var controls=new FacePose(skin.sharedMesh,p.art.role?.performance).channels;
  foreach(var key in new[]{"open","i","u","e","o","closeL","closeR","lift","lower","browUp","browDown"})
   if(!controls.Any(c=>c.key==key))report.unavailable.Add(key);
  var temp=new Mesh();
  var neutral=new List<Vector3>();var posed=new List<Vector3>();
  var saved=controls.Select(c=>skin.GetBlendShapeWeight(c.shape)).ToArray();
  try{
   foreach(var c in controls)skin.SetBlendShapeWeight(c.shape,0);
   skin.BakeMesh(temp);temp.GetVertices(neutral);
   Require(neutral.Count==skin.sharedMesh.vertexCount&&neutral.Count>0,"empty bake");
   foreach(var c in controls){
    skin.SetBlendShapeWeight(c.shape,100);
    skin.BakeMesh(temp);temp.GetVertices(posed);
    skin.SetBlendShapeWeight(c.shape,0);
    Require(posed.Count==neutral.Count,c.key+" vertex count");
    float peak=0;
    for(int i=0;i<posed.Count;i++){
     float d=skin.transform.TransformVector(posed[i]-neutral[i]).sqrMagnitude;
     if(!(d<float.PositiveInfinity))throw new InvalidDataException("Nonfinite shape "+c.key);
     peak=Mathf.Max(peak,d);
    }
    report.expressions.Add(new Expression{key=c.key,shape=skin.sharedMesh.GetBlendShapeName(c.shape),peakMm=Mathf.Sqrt(peak)*1000});
   }
   var dead=report.expressions.Where(x=>x.peakMm<.001f).Select(x=>x.key).ToArray();
   Require(dead.Length==0,"no deformation "+string.Join(",",dead));
  }finally{
   for(int i=0;i<saved.Length;i++)skin.SetBlendShapeWeight(controls[i].shape,saved[i]);
   UnityEngine.Object.DestroyImmediate(temp);
  }
 }
 static void Grip(Report report,Rig rig,Transform[] host){
  Require(rig.SupportsHands,"hand solver");
  var wrist=host.Single(t=>t.name=="Base HumanRPalm");
  var item=new GameObject("SDK grip probe").transform;
  var settings=new HandValues();
  var bones=rig.Skin.bones.Where(b=>b).ToArray();
  var before=bones.Select(b=>b.position).ToArray();
  var scales=bones.Select(b=>b.localScale).ToArray();
  try{
   item.SetPositionAndRotation(wrist.position+wrist.forward*.07f,wrist.rotation);
   for(int f=0;f<30;f++)rig.UpdateInteraction(item,HoldMotion.Firearm,1,1,settings,1f/60,0,MotionContacts.Quality.High);
   report.primaryMm=rig.RightContact.after*1000;
   report.supportMm=rig.LeftContact.after*1000;
   report.unreachableMm=rig.MaxUnreachable*1000;
  }finally{
   UnityEngine.Object.DestroyImmediate(item.gameObject);
   rig.UpdatePose();
  }
  for(int i=0;i<bones.Length;i++){
   Require(scales[i]==bones[i].localScale,"scale "+bones[i].name);
   report.restoreMm=Mathf.Max(report.restoreMm,Vector3.Distance(before[i],bones[i].position)*1000);
  }
  Require(report.primaryMm<.1f&&report.supportMm<1f&&report.unreachableMm<float.PositiveInfinity,"grip error");
  Require(report.restoreMm<.1f&&rig.ItemOffset==Vector3.zero&&rig.ItemScale==1,"release");
 }
 public static void Verify(Profile p,Rig rig,Transform[] host){
  var report=new Report{role=p.id};
  string dir=Path.GetFullPath("../Build/Validation");
  Directory.CreateDirectory(dir);
  try{
   Measure(report,p,rig.Skin,host);
   Expressions(report,p,rig.Skin);
   Grip(report,rig,host);
   report.passed=true;
  }catch(Exception e){report.error=e.Message;throw;}
  finally{File.WriteAllText(Path.Combine(dir,p.id+".json"),JsonUtility.ToJson(report,true));}
  Debug.Log($"KIT QUALITY PASS {p.id} channels={report.expressions.Count} missing={string.Join(",",report.unavailable)}");
 }
}
}
#endif
