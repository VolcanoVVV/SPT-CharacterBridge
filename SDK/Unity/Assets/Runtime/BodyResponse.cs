using System;
using System.Collections.Generic;
using UnityEngine;

namespace CharacterBridge {
// Construct only once per role, on a private prepared mesh. Use the anatomical
// frame in the bind pose so neither a turn nor a change of camera moves the mask.
internal static class ResponseMesh {
 internal const string Left="CB_Inertia_L",Right="CB_Inertia_R",Upper="CB_Inertia_Upper";
 internal static string Leg(Profile p,int side,string suffix){
  string key=HandProfile.Prefix(side)+suffix;
  foreach(var j in p.joints)if(j.driver==key)return j.source;
  return null;
 }
 static float Ramp(float a,float b,float x)=>Mathf.SmoothStep(0,1,Mathf.InverseLerp(a,b,x));
 static bool Authored(Profile p,Transform[] bones,Transform hip){
  var zones=p.outfit?.zones;
  if(zones!=null)foreach(var z in zones)foreach(var bone in bones)
   if(bone&&bone.name==z.bone&&bone.IsChildOf(hip))return true;
  return false;
 }
 public static Mesh Prepare(Profile p,SkinnedMeshRenderer skin,Mesh input,bool privateCopy=false){
  if(!OutfitGeometry.CanRead(input)||p.scale<=0||input.GetBlendShapeIndex(Left+"+")>=0||
     input.GetBlendShapeIndex(Right+"+")>=0||input.GetBlendShapeIndex(Upper+"+")>=0)return null;
  Transform[] bones=skin.bones;var bp=input.bindposes;
  if(bones.Length!=bp.Length)return null;
  var v=input.vertices;var weights=input.boneWeights;
  if(weights.Length!=v.Length)return null;
  var delta=new Vector3[v.Length];
  Mesh copy=null;
  void Pair(string name){
   if(!copy){
    copy=privateCopy?input:UnityEngine.Object.Instantiate(input);
    copy.name=input.name;
   }
#if CB_IL2CPP
   copy.AddBlendShapeFrame(name+"+",100,delta,BlendShapeBuffers.Empty,BlendShapeBuffers.Empty);
#else
   copy.AddBlendShapeFrame(name+"+",100,delta,null,null);
#endif
   for(int i=0;i<delta.Length;i++)delta[i]=-delta[i];
#if CB_IL2CPP
   copy.AddBlendShapeFrame(name+"-",100,delta,BlendShapeBuffers.Empty,BlendShapeBuffers.Empty);
#else
   copy.AddBlendShapeFrame(name+"-",100,delta,null,null);
#endif
   Array.Clear(delta,0,delta.Length);
  }
  int Find(string name)=>Array.FindIndex(bones,t=>t&&t.name==name);
  try{
   for(int side=0;side<2;side++){
    int h=Find(Leg(p,side,"Thigh1")),k=Find(Leg(p,side,"Calf"));
    if(h<0||k<0||!bones[k].IsChildOf(bones[h])||Authored(p,bones,bones[h]))continue;
    Vector3 origin=bp[h].inverse.GetColumn(3),axis=(Vector3)bp[k].inverse.GetColumn(3)-origin;
    float length=axis.magnitude;
    if(length*p.scale<.14f||length*p.scale>.85f)continue;
    axis/=length;
    Vector3 rear=Vector3.ProjectOnPlane(Vector3.back,axis).normalized;
    if(rear.sqrMagnitude<.99f)continue;
    var onLeg=Array.ConvertAll(bones,b=>b&&b.IsChildOf(bones[h])&&!b.IsChildOf(bones[k]));
    int count=0;
    for(int i=0;i<v.Length;i++){
     var w=weights[i];
     if(!onLeg[w.boneIndex0])continue;
     Vector3 d=(v[i]-origin)/length;
     float u=Vector3.Dot(d,axis);
     if(u<=.11f||u>=.9f)continue;
     Vector3 radial=d-u*axis;
     float r=radial.magnitude;
     // Exclude loose skirts, the anterior leg, hip and knee. Distribute a
     // longitudinal shear with a smaller opposing bulge across the belly.
     float mask=Ramp(.11f,.39f,u)*(1-Ramp(.53f,.9f,u))*Ramp(.01f,.15f,Vector3.Dot(radial,rear))
          *(1-Ramp(.245f,.36f,r))*Ramp(.28f,.68f,w.weight0);
     if(mask<=.002f)continue;
     delta[i]=(axis+radial.normalized*((u-.45f)*1.65f))*mask*Mathf.Min(.016f*length,.0065f/p.scale);
     count++;
    }
    if(count>=16)Pair(side==0?Left:Right);else Array.Clear(delta,0,delta.Length);
   }
   var top=p.upperContact;
   // Require the author's clothing slots and profile. Never guess a region
   // on unsupported rigs or layer over existing torso translation controls.
   if(top!=null&&top.Valid(input)&&Find(top.frame)>=0){
    var torso=EquipmentProfile.TorsoBones(p,bones);
    var zones=p.outfit?.zones;
    if(zones!=null)foreach(var z in zones){
     int j=Find(z.bone);
     if(j>=0&&((Vector3)bp[j].inverse.GetColumn(3)).y>top.height-1.5f*top.radius)return copy;
    }
    var used=new bool[v.Length];int count=0;
    foreach(int slot in top.slots)foreach(int i in input.GetTriangles(slot)){
     if(used[i]||!torso[weights[i].boneIndex0])continue;
     used[i]=true;
     Vector3 d=(v[i]-top.Center(v[i].x<0?0:1))/top.radius;
     float mask=(1-Ramp(.35f,1.37f,d.x*d.x+d.y*d.y))*Ramp(-.27f,.54f,d.z)*(1-Ramp(1.06f,1.48f,d.z));
     if(mask<.002f)continue;
     delta[i]=(Vector3.down-Vector3.forward*(.26f*d.y))*mask*Mathf.Min(.06f*top.radius,.005f/p.scale);
     count++;
    }
    if(count>=20)Pair(Upper);
   }
   return copy;
  }catch{if(copy&&copy!=input)OutfitGeometry.Free(copy);throw;}
 }
}

// Exact response of a damped spring under constant acceleration over a sample.
// State belongs to a renderer, never to the shared role or mesh.
internal sealed class BodyResponse {
 sealed class Zone {
  public Transform a,b;
  public Vector3 axis;
  public int plus,minus;
  public float omega,damping,travel;
  Vector3 last,velocity;
  float x,v,weight;
  int samples;
  void Write(SkinnedMeshRenderer skin,float value){
   if(Mathf.Abs(value)<.02f)value=0;
   if(value==weight)return;
   if(weight>0&&value<=0)skin.SetBlendShapeWeight(plus,0);
   if(weight<0&&value>=0)skin.SetBlendShapeWeight(minus,0);
   if(value!=0)skin.SetBlendShapeWeight(value>0?plus:minus,Mathf.Abs(value));
   weight=value;
  }
  public void Clear(SkinnedMeshRenderer skin){
   samples=0;x=v=0;velocity=Vector3.zero;
   if(skin)Write(skin,0);
  }
  public void Tick(SkinnedMeshRenderer skin,float dt,float gain){
   if(!a||gain<=0||dt<=.00001f||dt>.12f){Clear(skin);return;}
   var start=a.position;
   var segment=b?b.position-start:Vector3.zero;
   var pos=start+.46f*segment;
   Vector3 diff=pos-last;
   if(diff.sqrMagnitude>.36f||diff.sqrMagnitude>dt*dt*625)Clear(skin);
   last=pos;
   if(samples==0){samples=1;return;}
   var speed=diff/dt;
   Vector3 dv=speed-velocity;velocity=speed;
   if(samples==1){samples=2;return;}
   var direction=a.rotation*axis;
   if(b)direction=(segment.normalized+.38f*direction).normalized;
   // Bound the impulse, not the acceleration, to keep abrupt landings
   // consistent across different sample rates.
   float impulse=Mathf.Clamp(-Vector3.Dot(dv,direction),-4,4);
   float forcing=impulse*.19f/(dt*omega*omega);
   float d=omega*damping,w=omega*Mathf.Sqrt(1-damping*damping);
   float decay=Mathf.Exp(-d*dt),co=Mathf.Cos(w*dt),si=Mathf.Sin(w*dt)/w;
   float err=x-forcing;
   x=forcing+decay*((co+d*si)*err+si*v);
   v=decay*((co-d*si)*v-omega*omega*si*err);
   float t=x*gain/travel;
   Write(skin,100*t/Mathf.Sqrt(1+t*t));
  }
 }
 readonly SkinnedMeshRenderer skin;
 readonly Zone left,right,upper;
 public BodyResponse(Profile p,SkinnedMeshRenderer renderer,Dictionary<string,Transform> map){
  skin=renderer;var m=skin.sharedMesh;
  var bind=m.bindposes;var bones=skin.bones;
  Zone Bind(string key,string start,string end){
   int plus=m.GetBlendShapeIndex(key+"+"),minus=m.GetBlendShapeIndex(key+"-");
   if(plus<0||minus<0||start==null||!map.TryGetValue(start,out var a))return null;
   Transform b=null;
   if(end!=null&&!map.TryGetValue(end,out b))return null;
   var z=new Zone{a=a,b=b,plus=plus,minus=minus,travel=b ? .0065f : .005f,
     omega=2*Mathf.PI*(b?5.25f:4.4f),damping=b ? .48f : .54f};
   z.axis=bind[Array.IndexOf(bones,a)].MultiplyVector(b?Vector3.back:Vector3.down).normalized;
   return z;
  }
  left=Bind(ResponseMesh.Left,ResponseMesh.Leg(p,0,"Thigh1"),ResponseMesh.Leg(p,0,"Calf"));
  right=Bind(ResponseMesh.Right,ResponseMesh.Leg(p,1,"Thigh1"),ResponseMesh.Leg(p,1,"Calf"));
  upper=Bind(ResponseMesh.Upper,p.upperContact?.frame,null);
 }
 public void Clear(){left?.Clear(skin);right?.Clear(skin);upper?.Clear(skin);}
 public void Tick(float dt,float tissue,float gear,float pressure=0){
  left?.Tick(skin,dt,tissue);right?.Tick(skin,dt,tissue);
  upper?.Tick(skin,dt,tissue*(1-Mathf.Clamp01(gear))*(1-Mathf.Clamp01(pressure)));
 }
}
}

