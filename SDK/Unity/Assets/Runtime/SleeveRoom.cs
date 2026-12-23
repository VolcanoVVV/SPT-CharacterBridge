using System;
using System.Collections.Generic;
using UnityEngine;
namespace CharacterBridge {
// One shape per detected sleeve. Exclude the hand, wrist skin and unrelated
// overlapping garments by dominant bone ancestry and rest-space radius.
public static class SleeveRoom {
 internal static string Name(int side)=>side==0?"CB_Cuff_L":"CB_Cuff_R";
 public static Mesh Prepare(Profile p,SkinnedMeshRenderer skin,Mesh input){
  if(!input||input.GetBlendShapeIndex(Name(0))>=0||input.GetBlendShapeIndex(Name(1))>=0)return null;
  return Build(p,skin,input,false);
 }
 public static bool Bake(Profile p,SkinnedMeshRenderer skin,Mesh input)=>Build(p,skin,input,true)!=null;
 static Mesh Build(Profile p,SkinnedMeshRenderer skin,Mesh input,bool direct){
  if(!input||!input.isReadable||!OutfitGeometry.CanRead(input))return null;
  var hands=HandProfile.Resolve(p,skin);if(hands==null)return null;
  var bones=skin.bones;var bind=input.bindposes;
  if(bones.Length!=bind.Length)return null;
  var map=new Dictionary<string,int>();
  for(int i=0;i<bones.Length;i++)if(bones[i])map[bones[i].name]=i;
  var indices=new Dictionary<string,int>();
  foreach(var j in p.joints)if(map.TryGetValue(j.source,out int i))indices[j.driver]=i;
  Mesh result=null;
  Vector3[] rest=null,delta=null;
  BoneWeight[] weights=null;
  try{
   for(int h=0;h<2;h++){
    var key=HandProfile.Prefix(h);
    if(input.GetBlendShapeIndex(Name(h))>=0||!indices.TryGetValue(key+"Palm",out int w)||
      !indices.TryGetValue(key+"Forearm1",out int e))continue;
    var keep=new bool[bones.Length];
    for(int i=0;i<bones.Length;i++)keep[i]=bones[i]&&bones[i].IsChildOf(bones[e])&&!bones[i].IsChildOf(bones[w]);
    Vector3 end=bind[w].inverse.GetColumn(3),axis=(end-(Vector3)bind[e].inverse.GetColumn(3)).normalized;
    float unit=hands.sides[h].reach/p.scale;
    float radius=Mathf.Max(.037f/p.scale,hands.sides[h].width*.75f/p.scale);
    if(rest==null){rest=input.vertices;weights=input.boneWeights;if(weights.Length!=rest.Length)return null;}
    if(delta==null)delta=new Vector3[rest.Length];else Array.Clear(delta,0,delta.Length);
    int count=0;
    for(int i=0;i<rest.Length;i++){
     var b=weights[i];
     if(!keep[b.boneIndex0])continue;
     var v=rest[i]-end;
     float along=Vector3.Dot(v,axis);
     if(along< -unit*1.3f||along>unit)continue;
     var normal=v-axis*along;float r=normal.magnitude;
     if(r<radius||r>unit*2.5f)continue;
     float mix=Mathf.SmoothStep(0,1,Mathf.InverseLerp(radius,radius*1.5f,r))*
      Mathf.SmoothStep(0,1,Mathf.InverseLerp(-1.3f*unit,0,along))*(1-Mathf.InverseLerp(.6f*unit,unit,along));
     if(mix<=.001f)continue;
     delta[i]=(normal.normalized*.13f-axis*.20f)*(unit*mix);
     count++;
    }
    if(count<16)continue;
    if(!result){result=direct?input:UnityEngine.Object.Instantiate(input);result.name=input.name;}
#if CB_IL2CPP
    result.AddBlendShapeFrame(Name(h),100,delta,BlendShapeBuffers.Empty,BlendShapeBuffers.Empty);
#else
    result.AddBlendShapeFrame(Name(h),100,delta,null,null);
#endif
   }
   return result;
  }catch{if(!direct&&result)OutfitGeometry.Free(result);throw;}
 }
}
}
