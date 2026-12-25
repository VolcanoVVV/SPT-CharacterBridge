using System;
using System.Collections.Generic;
using UnityEngine;

namespace CharacterBridge {
// Extra contacts for Perlica's layered dress. Work only on the display skeleton.
// All distances below are in bind metres, before the character scale is applied.
internal sealed class PerlicaCloth : RoleMotion {

 readonly PerlicaCoat jacket;
 readonly Transform hip;
 readonly Quaternion basis;
 readonly float scale;
 readonly Panel front,back;
 readonly Side left,right;
 readonly Panel[] panels;

 sealed class Panel {
  public readonly Transform mid,end;
  readonly Matrix4x4 bind;
  Quaternion before;Vector3 position;
  public Panel(Transform t,Matrix4x4 inverse){
   mid=t;end=t.GetChild(0);bind=inverse;
  }
  public void Save(){before=mid.localRotation;position=mid.localPosition;}
  public void Restore(){if(mid){mid.localRotation=before;mid.localPosition=position;}}
  public Vector3 Surface(Vector3 v)=>mid.TransformPoint(bind.MultiplyPoint3x4(v));
  // Keep the upper seam on the outside of the moving thigh, including
  // the few millimetres recessed from the control chain by skin weights.
  public void ClearLeg(Side side,Vector3 outside,float minimum,float scale){
   var axis=side.knee.position-side.leg.position;
   var n=Vector3.ProjectOnPlane(outside,axis).normalized;
   float distance=Vector3.Dot(mid.position-side.leg.position,n);
   mid.position+=n*Mathf.Clamp(minimum*scale-distance,0,.015f*scale);
  }
  public void Limit(Vector3 down,Vector3 outwards,float minimum){
   Vector3 d=end.position-mid.position;
   float angle=Mathf.Atan2(Vector3.Dot(d,outwards),Vector3.Dot(d,down))*Mathf.Rad2Deg;
   if(angle<minimum)mid.rotation=Quaternion.AngleAxis(Mathf.Min(72,minimum-angle),Vector3.Cross(down,outwards))*mid.rotation;
  }
 }
 sealed class Side {
  public Transform leg,knee,twist;
  public Quaternion before;
  public Panel a,b,c;
  public Transform[] strap;
  public Transform coat,corner,zip,flap,outer,sideBelt;
  public Vector3 flapTip;
  public Vector3 coatTip;
  public float pitch,spread;
  public void Read(Vector3 down,Vector3 forward,Vector3 outside){
   var axis=knee.position-leg.position;
   pitch=Mathf.Clamp(Mathf.Atan2(Vector3.Dot(axis,forward),Vector3.Dot(axis,down))*Mathf.Rad2Deg,-40,65);
   spread=Mathf.Clamp(Mathf.Atan2(Vector3.Dot(axis,outside),Vector3.Dot(axis,down))*Mathf.Rad2Deg,0,45);
  }
 }
 public static PerlicaCloth Create(Rig r,Dictionary<string,Transform> bones){
  if(r.P.id!="Perlica"||r.P.outfit?.skirtRoots?.Length!=8)return null;
  string[] names={"dyn_Cloth_volume_fn","dyn_Cloth_volume_bk","dyn_Cloth_volume_l_A","dyn_Cloth_volume_l_B","dyn_Cloth_volume_l_C",
   "dyn_Cloth_volume_r_A","dyn_Cloth_volume_r_B","dyn_Cloth_volume_r_C"};
  foreach(var name in names)
   if(!bones.TryGetValue(name,out var t)||t.childCount!=1||t.GetChild(0).childCount!=1)return null;
  foreach(string s in new[]{"l","r"}){
   foreach(string n in new[]{"thigh_","calf_","cb_ring_","thigh_twist_01_"})if(!bones.ContainsKey(n+s))return null;
   if(bones["thigh_twist_01_"+s].childCount!=0)return null;
   var suffix=s.ToUpperInvariant();
   if(!bones.ContainsKey("dyn_coat_03_f"+suffix)||!bones.ContainsKey("dyn_coat_03_"+suffix)||
      !bones.ContainsKey("dyn_coat_03_belt01_"+suffix))return null;
   var child=bones["cb_ring_"+s];
   for(int i=4;i>=2;i--){
    if(!bones.TryGetValue("dyn_spine_03_belt_"+s+"_0"+i,out var parent)||child.parent!=parent)return null;
    child=parent;
   }
  }
  foreach(var name in new[]{"dyn_coat_fr_03_L","dyn_coat_fr_03_R","dyn_coat_fr_03_zipper01_L"})
   if(!bones.TryGetValue(name,out var t)||!t.parent)return null;
  return new PerlicaCloth(r,bones);
 }
 PerlicaCloth(Rig r,Dictionary<string,Transform> bones){
  jacket=PerlicaCoat.Create(r,bones);
  hip=bones[r.P.root];scale=r.P.scale;
  var all=r.Skin.bones;var bind=r.Skin.sharedMesh.bindposes;
  basis=bind[Array.IndexOf(all,hip)].rotation;
  Panel Get(string key){
   var t=bones["dyn_Cloth_volume_"+key].GetChild(0);
   return new Panel(t,bind[Array.IndexOf(all,t)]);
  }
  Side Make(string s){
   var prefix="dyn_spine_03_belt_"+s+"_0";
   var coat=bones["dyn_coat_fr_03_"+s.ToUpperInvariant()];
   var zip=s=="l"?bones["dyn_coat_fr_03_zipper01_L"]:null;
   var suffix=s.ToUpperInvariant();
   var flap=bones["dyn_coat_03_f"+suffix];
   var flapTip=bind[Array.IndexOf(all,flap)].MultiplyPoint3x4(new Vector3(s=="l"?-.17f:.17f,.936f,.071f));
   var end=zip?zip:coat;
   var probe=zip ? new Vector3(-.132f,.83f,.127f) : new Vector3(.13f,.918f,.111f);
   var tip=bind[Array.IndexOf(all,end)].MultiplyPoint3x4(probe);
   return new Side{twist=bones["thigh_twist_01_"+s],leg=bones["thigh_"+s],knee=bones["calf_"+s],
    flap=flap,flapTip=flapTip,outer=bones["dyn_coat_03_"+suffix],sideBelt=bones["dyn_coat_03_belt01_"+suffix],
    corner=coat,coat=coat.parent,zip=zip,coatTip=tip,a=Get(s+"_A"),b=Get(s+"_B"),c=Get(s+"_C"),
    strap=new[]{bones[prefix+"2"],bones[prefix+"3"],bones[prefix+"4"],bones["cb_ring_"+s]}};
  }
  front=Get("fn");back=Get("bk");left=Make("l");right=Make("r");
  panels=new[]{front,back,left.a,left.b,left.c,right.a,right.b,right.c};
 }
 bool applied;
 // Undo post-solve offsets before the next animation and cloth substep.
 // This matters on high-refresh frames when EZSoftBone skips a 60 Hz tick.
 public override void BeforePose()=>Restore();
 public override void Restore(){
  if(!applied)return;
  jacket?.Restore();
  foreach(var panel in panels)panel.Restore();
  if(left.twist)left.twist.localRotation=left.before;
  if(right.twist)right.twist.localRotation=right.before;
  applied=false;
 }
 public override void AfterSprings(bool accessories){
  foreach(var panel in panels)panel.Save();
  left.before=left.twist.localRotation;right.before=right.twist.localRotation;
  applied=true;
  Quaternion axes=hip.rotation*basis;
  var down=axes*Vector3.down;var forward=axes*Vector3.forward;var lateral=axes*Vector3.right;
  left.Read(down,forward,-lateral);right.Read(down,forward,lateral);
  float lift=Mathf.Max(0,Mathf.Max(left.pitch,right.pitch));
  float both=Mathf.Min(left.pitch,right.pitch);
  front.mid.position-=down*(.020f*scale*Mathf.SmoothStep(0,1,Mathf.InverseLerp(20,58,both)));
  front.Limit(down,forward,8+lift*.91f+Mathf.Max(0,lift-36)*.22f);
  back.Limit(down,-forward,8+Mathf.Max(0,-Mathf.Min(left.pitch,right.pitch))*.8f);
  FitSide(left,-1,down,forward,lateral,accessories);
  FitSide(right,1,down,forward,lateral,accessories);
  jacket?.Fit(axes,DanceWeight);
 }
 void FitSide(Side s,int sign,Vector3 down,Vector3 forward,Vector3 lateral,bool accessories){
  float pitch=Mathf.Max(0,s.pitch);
  // Follow abduction as well as hip flexion. The side pleat must travel
  // forward with a raised leg or the diagonal panel cuts across the thigh.
  var outside=lateral*sign;
  float split=Mathf.Max(0,s.spread-4.5f);
  float flex=Mathf.SmoothStep(0,1,Mathf.InverseLerp(15,49,pitch));
  s.a.ClearLeg(s,forward,.095f,scale);
  // The top row is pelvis-weighted. A small pose corrective on the
  // non-driving twist leaf keeps its lining from crossing the fixed seam.
  s.twist.rotation=Quaternion.AngleAxis(-7.5f*flex,lateral)*s.twist.rotation;
  s.a.mid.position-=down*(.012f*flex*scale);
  s.b.ClearLeg(s,outside,.084f,scale);
  s.c.ClearLeg(s,-forward,.114f,scale);
  // Keep the rear corner clear while the front of the side panel lifts.
  var crouch=Mathf.SmoothStep(0,1,Mathf.InverseLerp(28,52,pitch));
  s.b.mid.position+=(outside*.009f-forward*.007f)*(crouch*scale);
  s.c.mid.position+=outside*(.007f*crouch*scale);
  s.a.Limit(down,outside,3+split*1.4f);
  s.a.Limit(down,forward,Mathf.Min(79,16+pitch*.95f));
  s.b.Limit(down,outside,16+s.spread);
  s.b.Limit(down,forward,pitch*.95f-6);
  s.c.Limit(down,-forward,10+Mathf.Max(0,-s.pitch));
  if(!accessories)return;
  // Build an oblique support plane from two points on the posed front pleat.
  Vector3 at=Fold(s,sign,.979f,.116f);
  Vector3 bottom=Fold(s,sign,.800f,.151f);
  var normal=Vector3.Cross(bottom-at,lateral).normalized;
  if(Vector3.Dot(normal,forward)<0)normal=-normal;
  normal=Vector3.RotateTowards(forward,normal,1.44f,0);
  var belt=s.strap;
  Vector3 end=belt[3].position,mid=belt[2].position;
  Protect(belt[0],belt[1].position,belt[1].position,at,normal,.017f);
  Protect(belt[1],belt[2].position,mid,at,normal,.018f);
  Protect(belt[2],belt[3].position,end,at,normal,.009f);
  var tipBone=s.zip?s.zip:s.corner;
  var tip=tipBone.TransformPoint(s.coatTip);
  var cuff=s.zip?s.zip.position:tip;
  Protect(s.coat,s.corner.position,s.corner.position,at,normal,.013f);
  Protect(s.corner,s.zip?s.zip.position:s.corner.TransformPoint(s.coatTip),cuff,at,normal,.016f);
  if(s.zip)Protect(s.zip,s.zip.TransformPoint(s.coatTip),tip,at,normal,.010f);

  // Carry the jacket edge and the side buckle over the outermost pleat.
  var diagonal=(outside+forward*.65f).normalized;
  var fold=new Vector3(.166f*sign,.935f,.075f);
  var edge=Vector3.Lerp(s.b.Surface(fold),s.a.Surface(fold),.48f);
  var flap=s.flap.TransformPoint(s.flapTip);
  Protect(s.flap,flap,flap,edge,diagonal,.019f);
  var seam=s.b.Surface(new Vector3(.201f*sign,.949f,-.049f));
  var hanging=s.sideBelt.rotation;
  Protect(s.outer,s.sideBelt.position,s.sideBelt.position,seam,outside,.010f);
  // Let the buckle hang from the corrected seam, without magnifying its tilt.
  s.sideBelt.rotation=hanging;
  if(s.sideBelt.childCount>0){
   var tipPoint=s.sideBelt.GetChild(0).position;
   Protect(s.sideBelt,tipPoint,tipPoint,seam,outside,.014f);
  }
 }
 Vector3 Fold(Side s,int sign,float y,float z){
  var point=new Vector3(.096f*sign,y,z);
  return Vector3.Lerp(s.a.Surface(point),front.Surface(point),.38f);
 }
 void Protect(Transform root,Vector3 current,Vector3 goal,Vector3 plane,Vector3 n,float gap){
  var a=root.position;var d=current-a;
  float length=d.magnitude;
  if(length<.0001f)return;
  var desired=(goal-a).normalized;
  float projection=Vector3.Dot(desired,n);
  float floor=Mathf.Min(.94f,(Vector3.Dot(plane-a,n)+gap*scale)/length);
  if(projection<floor){
   var down=hip.rotation*basis*Vector3.down;
   var tangent=Vector3.ProjectOnPlane(down,n).normalized;
   var sideways=Vector3.ProjectOnPlane(Vector3.ProjectOnPlane(desired,n),tangent);
   // Limit lateral folding when the skirt plane approaches horizontal.
   var along=(tangent+Vector3.ClampMagnitude(sideways,.10f)).normalized;
   desired=n*floor+along*Mathf.Sqrt(1-floor*floor);
  }
  var turn=Quaternion.FromToRotation(d,desired);
  root.rotation=Quaternion.RotateTowards(Quaternion.identity,turn,65)*root.rotation;
 }
}
}
