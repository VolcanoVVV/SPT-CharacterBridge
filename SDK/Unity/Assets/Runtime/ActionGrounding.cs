using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using UnityEngine;

namespace CharacterBridge {
// The host has already placed the driver feet. Only move the visual clone.
public sealed partial class ActionGrounding {
 readonly Transform model;
 internal Transform Model=>model;
 readonly string root;
 readonly Limb[] legs;
 readonly Probe[] probes;
 readonly float maxDrop;
 struct Probe {
  public Transform joint;
  public float clearance;
  public int side;
  public Vector3[] sole;
  public float Low(float scale){
   if(sole==null)return joint.position.y-clearance*scale;
   var m=joint.localToWorldMatrix;
   float y=float.PositiveInfinity;
   foreach(var v in sole)y=Mathf.Min(y,m.m10*v.x+m.m11*v.y+m.m12*v.z+m.m13);
   return y;
  }
 }
 // Cache a small set of bottom vertices per bone, including the outer edges
 // used when a shoe rolls. Never bake a live mesh or scan vertices per frame.
 static readonly ConditionalWeakTable<Mesh,Dictionary<int,Vector3[]>> soles=new ConditionalWeakTable<Mesh,Dictionary<int,Vector3[]>>();
 static Dictionary<int,Vector3[]> ShoePoints(Mesh mesh){
  var result=new Dictionary<int,Vector3[]>();
  var vertices=mesh.vertices;var weights=mesh.boneWeights;
  if(weights.Length!=vertices.Length)return result;
  var bind=mesh.bindposes;
  var low=mesh.bounds.min.y+mesh.bounds.size.y*.07f;
  var samples=new Dictionary<int,Vector3[]>();
  for(int i=0;i<vertices.Length;i++){
   var v=vertices[i];var w=weights[i];
   if(v.y>low||w.weight0<.55f)continue;
   int index=w.boneIndex0;
   if(!samples.TryGetValue(index,out var points))
    samples[index]=points=Enumerable.Repeat(v,54).ToArray();
   for(int j=0;j<points.Length;j++){
    var delta=v-points[j];
    float slope=j<9?.08f:j<18?.25f:j<27?.55f:1.25f;
    // Include vertical edges and rolled soles. A tip or heel can be lower
    // than all of the downward-facing samples in a steep dance pose.
    float vertical=j<36?1f:j<45?0f:-1f;
    if(vertical*delta.y+slope*((j%3-1)*delta.x+(j/3%3-1)*delta.z)<0)points[j]=v;
   }
  }
  foreach(var pair in samples){
   var matrix=bind[pair.Key];
   result[pair.Key]=pair.Value.Distinct().Select(matrix.MultiplyPoint3x4).ToArray();
  }
  return result;
 }
 public ActionGrounding(Transform model,SkinnedMeshRenderer skin,Profile profile){
  this.model=model;root=profile.root;
  var mesh=skin.sharedMesh;
  Transform[] bones=skin.bones;var bind=mesh.bindposes;
  if(bind.Length!=bones.Length||profile.chains==null)return;
  var mapped=new HashSet<string>(profile.joints.Select(j=>j.source));
  var height=mesh.bounds.size.y;
  float Clearance(int i)=>bind[i].inverse.GetColumn(3).y-mesh.bounds.min.y;
  int Index(string name)=>Array.FindIndex(bones,b=>b&&b.name==name);
  legs=profile.chains.Where(l=>{
   int i=Index(l.end);
   return i>=0&&Clearance(i)<height*.25f&&bones[i].IsChildOf(model);
  }).OrderBy(l=>Clearance(Index(l.end))).Take(2).ToArray();
  if(legs.Length!=2||legs[0].end==legs[1].end)return;
  var shoes=mesh.isReadable?soles.GetValue(mesh,ShoePoints):null;
  var points=new List<Probe>(4);
  Probe Point(int i,int side){
   var probe=new Probe{joint=bones[i],clearance=Clearance(i),side=side};
   shoes?.TryGetValue(i,out probe.sole);
   return probe;
  }
  for(int side=0;side<legs.Length;side++){
   int foot=Index(legs[side].end);
   points.Add(Point(foot,side));
   // A mapped toe can carry the weight when the heel rises.
   int toe=-1;
   for(int i=0;i<bones.Length;i++)
    if(bones[i]&&bones[i].parent==bones[foot]&&mapped.Contains(bones[i].name)
       &&Clearance(i)<Clearance(foot)&&(toe<0||Clearance(i)<Clearance(toe)))toe=i;
   if(toe>=0)points.Add(Point(toe,side));
  }
  probes=points.ToArray();
  maxDrop=height*.55f;
  InitFeet(bones,bind);
 }
 float Floor(float scale){
  float low=float.PositiveInfinity;
  foreach(var p in probes)low=Mathf.Min(low,p.Low(scale));
  return low;
 }
 public Support Bind(ClipData data){
  if(probes==null||Array.IndexOf(data.bone,root)<0)return null;
  foreach(var l in legs)
   if(Array.IndexOf(data.bone,l.start)<0||Array.IndexOf(data.bone,l.mid)<0||Array.IndexOf(data.bone,l.end)<0)return null;
  return new Support(this,data);
 }

 // Classify flight from the moving sole, not just the height of a toe pivot.
 // Require a time-bounded rise AND fall and a matching pelvis excursion.
 // A constant offset or a long high step does not constitute a jump.
 float[] Lift(ClipData d){
  if(d.travel==null||!Array.Exists(d.travel,v=>Mathf.Abs(v.y-d.travel[0].y)>.001f))return null;
  int n=d.frames;
  var levels=Enumerable.Repeat(float.PositiveInfinity,n).ToArray();
  var fk=new Matrix4x4[n];
  foreach(var p in probes){
   for(int i=0;i<n;i++)fk[i]=Matrix4x4.identity;
   for(var joint=p.joint;joint!=model;joint=joint.parent){
    int k=Array.IndexOf(d.bone,joint.name);
    var pos=joint.localPosition;var rot=joint.localRotation;var scale=joint.localScale;
    for(int i=0;i<n;i++)fk[i]=Matrix4x4.TRS(pos,k<0?rot:d.rotations[k][i],scale)*fk[i];
   }
   for(int i=0;i<n;i++){
    var m=fk[i];float y=m.m13-p.clearance;
    if(p.sole!=null){
     y=float.PositiveInfinity;
     foreach(var v in p.sole)y=Mathf.Min(y,m.m10*v.x+m.m11*v.y+m.m12*v.z+m.m13);
    }
    levels[i]=Mathf.Min(levels[i],y+d.travel[i].y);
   }
  }
  var lift=new float[n];
  int radius=Mathf.Clamp(Mathf.RoundToInt(.48f*(n-1)/d.duration),1,Math.Min(n-1,72));
  for(int i=0;i<n;i++){
   float l=levels[i],r=l,hipL=d.travel[i].y,hipR=hipL;
   for(int s=1;s<=radius;s++){
    int a=(i-s+n)%n,b=(i+s)%n;
    l=Mathf.Min(l,levels[a]);r=Mathf.Min(r,levels[b]);
    hipL=Mathf.Min(hipL,d.travel[a].y);hipR=Mathf.Min(hipR,d.travel[b].y);
   }
   float arc=levels[i]-Mathf.Max(l,r);
   float rise=d.travel[i].y-Mathf.Max(hipL,hipR);
   // Reject small foot-roll/stride residuals. Keep the peak height of a real jump.
   float weight=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.05f,.115f,arc))*
                Mathf.SmoothStep(0,1,Mathf.InverseLerp(.03f,.09f,rise));
   lift[i]=Mathf.Min(arc,rise+.07f)*weight;
  }
  return lift;
 }
 public sealed class Support {
  readonly ActionGrounding rig;
  ClipData pending;
  float[] lift;
  internal Support(ActionGrounding rig,ClipData data){this.rig=rig;pending=data;}
  internal float Before(){
   if(pending!=null){lift=rig.Lift(pending);pending=null;}
   return rig.Floor(rig.model.lossyScale.y);
  }
  internal void After(float floor,int frame,float t,float mix){
   float scale=rig.model.lossyScale.y;
   float air=lift==null?0:Mathf.Lerp(lift[frame],lift[frame+1],t)*mix*scale;
   // FK is already blended. Scaling this correction by mix again leaves a pop.
   rig.authoredAir=air;rig.fullBody=true;
   float dy=floor+air-rig.Floor(scale);
   float limit=rig.maxDrop*scale;
   rig.model.position+=Vector3.up*Mathf.Clamp(dy,-limit,limit);
  }
 }
}
}
