using UnityEngine;
using System;
using System.Collections.Generic;

namespace com.volcano.characterbridge {
// Optional angular limits for a spring-driven hem. Panel directions are
// supplied by the asset in hip bind space. Only the visual clone is moved.
internal sealed class SkirtSupport {
 readonly Transform hip;
 readonly Quaternion basis;
 readonly float scale;
 readonly RoleSettings.Hem style;
 readonly Panel[] panels;
 readonly Leg left,right;
 bool applied;

 sealed class Leg {
  readonly Transform thigh,knee;
  readonly Vector3 rest;
  public Vector3 Pivot=>thigh.position;
  public Quaternion rotation;

  public float pitch,outward;
  public Leg(Transform a,Transform b,Vector3 d){thigh=a;knee=b;rest=d;}
  public void Read(Quaternion inverse,float sign){
   var d=inverse*(knee.position-thigh.position).normalized;
   rotation=Quaternion.FromToRotation(rest,d);
   pitch=Mathf.Clamp(Mathf.Atan2(d.z,-d.y)*Mathf.Rad2Deg-Mathf.Atan2(rest.z,-rest.y)*Mathf.Rad2Deg,-55,95);
   outward=Mathf.Clamp((Mathf.Asin(Mathf.Clamp(d.x,-1,1))-Mathf.Asin(Mathf.Clamp(rest.x,-1,1)))*Mathf.Rad2Deg*sign,0,55);
  }
 }
 sealed class Panel {
  public Transform root,mid;
  public Vector3 rootP,midP,restP;
  public Quaternion rootQ,midQ,restQ;
  public float x,z;
  public Transform[] chain;
  public Vector3[] restPositions,currentPositions;
  public Quaternion[] restRotations,currentRotations;
  public void BindSplit(){
   chain=root.GetComponentsInChildren<Transform>(true);
   restPositions=Array.ConvertAll(chain,b=>b.localPosition);
   restRotations=Array.ConvertAll(chain,b=>b.localRotation);
   currentPositions=new Vector3[chain.Length];
   currentRotations=new Quaternion[chain.Length];
  }
  public void Drape(float blend){
   for(int i=0;i<chain.Length;i++){
    var t=chain[i];
    t.SetLocalPositionAndRotation(Vector3.Lerp(currentPositions[i],restPositions[i],blend),
     Quaternion.Slerp(currentRotations[i],restRotations[i],blend));
   }
  }
  public void Save(){
   if(chain!=null)for(int i=0;i<chain.Length;i++){
    currentPositions[i]=chain[i].localPosition;currentRotations[i]=chain[i].localRotation;
   }
   rootP=root.localPosition;rootQ=root.localRotation;
   midP=mid.localPosition;midQ=mid.localRotation;
  }
  public void Restore(){
   if(chain!=null&&root){Drape(0);return;}
   if(root)root.SetLocalPositionAndRotation(rootP,rootQ);
   if(mid)mid.SetLocalPositionAndRotation(midP,midQ);
  }
 }
 public static SkirtSupport Create(Rig rig,Dictionary<string,Transform> map){
  var h=rig.P.art?.role?.hem;
  if(h==null)return null;
  var d=rig.P.outfit;
  if(d?.contactPairs?.Length!=4||d.skirtRoots?.Length!=h.sectors.Length)throw new ArgumentException("Hem bindings");
  return new SkirtSupport(rig,map,h);
 }
 SkirtSupport(Rig rig,Dictionary<string,Transform> map,RoleSettings.Hem h){
  hip=map[rig.P.root];scale=rig.VisualScale;style=h;
  var bones=rig.Skin.bones;var bind=rig.Skin.sharedMesh.bindposes;
  basis=bind[Array.IndexOf(bones,hip)].rotation;
  var d=rig.P.outfit;
  Vector3 Bind(Transform t)=>bind[Array.IndexOf(bones,t)].inverse.GetColumn(3);
  Leg Make(int i){
   var a=map[d.contactPairs[i]];var b=map[d.contactPairs[i+1]];
   return new Leg(a,b,(Bind(b)-Bind(a)).normalized);
  }
  left=Make(0);right=Make(2);
  panels=new Panel[h.sectors.Length];
  for(int i=0;i<panels.Length;i++){
   var t=map[d.skirtRoots[i]];
   if(t.childCount!=1||t.GetChild(0).childCount!=1||!t.IsChildOf(hip))throw new ArgumentException("Invalid hem chain");
   var m=t.GetChild(0);
   float angle=h.sectors[i]*Mathf.Deg2Rad;
   panels[i]=new Panel{root=t,mid=m,restP=m.localPosition,restQ=m.localRotation,x=Mathf.Sin(angle),z=Mathf.Cos(angle)};
   if(h.panelSize>0)panels[i].BindSplit();
  }
 }
 public void Restore(){
  if(!applied)return;
  foreach(var p in panels)p.Restore();
  applied=false;
 }
 public void Fit(){
  if(applied)return;
  Quaternion axes=hip.rotation*basis,inv=Quaternion.Inverse(axes);
  left.Read(inv,-1);right.Read(inv,1);
  applied=true;
  foreach(var p in panels){
   p.Save();
   var near=p.x<0?left:right;var far=p.x<0?right:left;
   float x=Mathf.Abs(p.x),z=Mathf.Abs(p.z),side=Mathf.Sign(p.x);
   float forward=Mathf.Max(0,Mathf.Max(near.pitch,far.pitch*(1-x)));
   float rear=Mathf.Max(0,Mathf.Max(-near.pitch,-far.pitch*(1-x)));
   float splay=near.outward;
   float swing=z<.1f?style.sideFollow*near.pitch:(p.z>0?forward:-rear)*style.follow;
   // Retain the free drape before a moving thigh reaches the cloth.
   swing*=Mathf.Lerp(.66f,1,Mathf.SmoothStep(0,1,Mathf.InverseLerp(9,54,Mathf.Abs(swing))));
   if(x<.1f)swing*=Mathf.Lerp(1,.91f,Mathf.Clamp01(Mathf.Abs(near.pitch-far.pitch)/60));
   float open=splay*x*style.spread;
   float load=Mathf.Clamp01((Mathf.Abs(swing)+open)/38);
   // The capsule point can flip sides during a fast kick. Blend its residual
   // out while the upper pleat carries the load, leaving the spring state intact.
   float influence=1-.95f*load;
   p.mid.localPosition=Vector3.Lerp(p.restP,p.midP,influence);
   p.mid.localRotation=Quaternion.Slerp(p.restQ,p.midQ,influence);
   Quaternion turn=Quaternion.AngleAxis(side*open,Vector3.forward)*Quaternion.AngleAxis(-swing,Vector3.right);
   Vector3 radial=new Vector3(p.x,0,p.z);
   var pivot=new Vector3(side*x*.093f,-.011f,p.z*.036f);
   if(style.panelSize>0){
    // Fade projected spring offsets across the entire chain before crossing
    // the leg capsule. Transport each half in the near thigh's bind frame.
    load=Mathf.SmoothStep(0,1,Mathf.Clamp01((Mathf.Abs(near.pitch)+splay)/24));
    p.Drape(load);
    pivot=inv*(near.Pivot-hip.position)/scale;
    turn=near.rotation;
    radial=turn*new Vector3(side*.60f,0,p.z*1.35f);
   }
   var offset=inv*(p.root.position-hip.position)/scale-pivot;
   Vector3 pad=radial*(style.clearance+style.margin*load);
   p.root.position+=axes*(turn*offset-offset+pad+Vector3.up*(z*load*style.lift))*scale;
   p.root.rotation=axes*turn*inv*p.root.rotation;
  }
 }
}
}
