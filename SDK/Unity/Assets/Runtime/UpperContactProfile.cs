using System;
using System.Collections.Generic;
using UnityEngine;

namespace CharacterBridge {
// Serialized with CharacterProfile. All distances are mesh bind-space units,
// before profile scale. User controls never overwrite the authored geometry.
[Serializable] public sealed class UpperContactProfile {
 public int version,vertices;
 public string frame,left,right;
 public int[] slots;
 // Optional outer garment radius along elbow to wrist, uniformly spaced.
 public float[] sleeve;
 // Extra coverage for outerwear, in bind-space units.
 public float sideExtension,lowerExtension;
 public float Forearm(float t){
  if(sleeve==null||sleeve.Length<2)return armRadius*Mathf.Lerp(1,.68f,t);
  float f=Mathf.Clamp01(t)*(sleeve.Length-1);
  int i=Math.Min(sleeve.Length-2,(int)f);
  return Mathf.Lerp(sleeve[i],sleeve[i+1],f-i);
 }
 public float halfWidth,height,front,radius,depth,armRadius,follow;
 [NonSerialized] public bool disabled;
 [NonSerialized] public float pressure=1,correction=1,recovery=1,response=1;
 public bool Valid(Mesh m){
  if(disabled||version!=1||!m||m.vertexCount!=vertices||vertices<1||vertices>350000||
   slots==null||slots.Length<1||slots.Length>128||string.IsNullOrWhiteSpace(frame)||frame.Length>100||
   !(halfWidth>=.015f&&halfWidth<=.22f&&height>.25f&&height<4&&Mathf.Abs(front)<.7f&&
   radius>.018f&&radius<.2f&&depth>0&&depth<=radius*.65f&&armRadius>=.012f&&armRadius<=.11f&&
   sideExtension>=0&&sideExtension<=radius&&lowerExtension>=0&&lowerExtension<=radius&&follow>=0&&follow<=1))return false;
  if(sleeve!=null&&sleeve.Length>0&&(sleeve.Length<2||sleeve.Length>16||!Array.TrueForAll(sleeve,x=>x>=.008f&&x<=.15f)))return false;
  var used=new HashSet<int>();
  foreach(int i in slots)if(i<0||i>=m.subMeshCount||!used.Add(i))return false;
  return true;
 }
 public Vector3 Center(int side)=>new Vector3(side==0?-halfWidth:halfWidth,height,front);
 public static string Shape(int i)=>"CB_UpperContact_v1_"+i;
 public static bool Ready(Mesh m){
  if(!m)return false;
  for(int i=0;i<8;i++)if(m.GetBlendShapeIndex(Shape(i))<0)return false;
  return true;
 }
 // Work on a private clone once for data-only upgrades. New SDK packs can
 // ship the eight frames already baked; the original blend indices stay put.
 public static Mesh Prepare(Profile p,SkinnedMeshRenderer skin,Mesh source){
  var cfg=p.upperContact;
  if(cfg==null||!cfg.Valid(source)||Ready(source)||!OutfitGeometry.CanRead(source))return null;
  var copy=UnityEngine.Object.Instantiate(source);
  try{
   copy.name=source.name;
   if(cfg.Bake(p,skin,copy))return copy;
   OutfitGeometry.Free(copy);return null;
  }catch{OutfitGeometry.Free(copy);throw;}
 }
 public bool Bake(Profile p,SkinnedMeshRenderer skin,Mesh mesh){
  if(!Valid(mesh)||!OutfitGeometry.CanRead(mesh))return false;
  for(int k=0;k<8;k++)if(mesh.GetBlendShapeIndex(Shape(k))>=0)return false;
  var points=mesh.vertices;var weights=mesh.boneWeights;
  if(weights.Length!=vertices)return false;
  bool[] torso=EquipmentProfile.TorsoBones(p,skin.bones);
  var seen=new bool[vertices];var indices=new List<int>();
  int l=0,r=0;
  foreach(int slot in slots)foreach(int i in mesh.GetTriangles(slot)){
   if(seen[i])continue;
   seen[i]=true;
   var x=points[i];int bone=weights[i].boneIndex0;
   if(bone<0||bone>=torso.Length||!torso[bone])continue;
   float h=(x.y-height)/radius,z=(x.z-front)/radius;
   if(h<=-1.36f||h>=1.52f||z<=-.57f||z>=1.52f||Mathf.Abs(x.x)>halfWidth+radius*1.42f)continue;
   indices.Add(i);
   if(z>.15f&&Mathf.Abs(h)<1){if(x.x<0)l++;else r++;}
  }
  if(l<8||r<8)return false;
  var delta=new Vector3[points.Length];
  for(int k=0;k<8;k++){
   float side=k<4?-1:1;
   foreach(int i in indices){
    Vector3 pt=points[i];float x=side*pt.x;
    float h=(pt.y-height)/radius,z=(pt.z-front)/radius;
    float width=(x-halfWidth)/radius;
    // Seams on separate garment layers share the same continuous field.
    float edge=Ramp(-.21f,.21f,x/radius)*(1-Ramp(.67f,1.42f,width));
    float shell=Ramp(-.57f,.25f,z)*Ramp(-1.36f,-.7f,h)*(1-Ramp(.6f,1.52f,h))*(1-Ramp(1.24f,1.52f,z));
    float lateral=Ramp(-.46f,.59f,width),upper=Ramp(-.57f,.54f,h);
    float basis=((k&1)==1?lateral:1-lateral)*((k&2)==2?upper:1-upper);
    var dir=new Vector3(-side*.52f*Ramp(.08f,1.05f,width),Mathf.Clamp(.012f-h*.25f,-.23f,.23f),-1);
    delta[i]=dir*(depth*edge*shell*basis);
   }
#if CB_IL2CPP
   mesh.AddBlendShapeFrame(Shape(k),100,delta,BlendShapeBuffers.Empty,BlendShapeBuffers.Empty);
#else
   mesh.AddBlendShapeFrame(Shape(k),100,delta,null,null);
#endif
  }
  return true;
 }
 static float Ramp(float a,float b,float x)=>EquipmentProfile.Ramp(a,b,x);
}
public interface IArmClearance {
 float Clearance {get;}
 void Frame(Matrix4x4 to);
 void Guard(Vector3 point,float radius,ref Vector3 correction);
}
}
