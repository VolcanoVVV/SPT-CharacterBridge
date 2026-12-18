using System;
using UnityEngine;
using System.Collections.Generic;

// Generate a smooth, pose-stable estimate of articulated skin from adjacent
// influences. Works across mirrored UV islands, split seams and rig scales.
internal static class EF28Bake {
 internal static void Apply(Mesh mesh,CBStyleProfile profile,Transform[] bones,List<Vector4> data){
  int n=mesh.vertexCount;
  if(bones==null||bones.Length==0||data.Count!=n)return;
  var weights=mesh.boneWeights;var bind=mesh.bindposes;
  if(weights.Length!=n||bind.Length!=bones.Length)return;
  var points=mesh.vertices;var skin=new bool[n];var shared=new bool[n];
  for(int s=0;s<mesh.subMeshCount;s++){
   var slot=profile.slots[s];
   bool use=!slot.efSkip&&CBEndfield.Classify(slot)==CBEndfield.Region.Skin&&EF25Studio.Suggest(slot)!=EF25Studio.Finish.Transparent;
   foreach(int i in mesh.GetTriangles(s))if(use)skin[i]=true;else shared[i]=true;
  }
  var pivots=new Vector3[bind.Length];
  var indices=new Dictionary<Transform,int>();
  for(int i=0;i<bind.Length;i++){pivots[i]=bind[i].inverse.MultiplyPoint3x4(Vector3.zero);indices[bones[i]]=i;}
  var centres=new List<Vector3>();var widths=new List<float>();
  var used=new bool[bind.Length];
  int Index(BoneWeight w,int j)=>j==0?w.boneIndex0:j==1?w.boneIndex1:j==2?w.boneIndex2:w.boneIndex3;
  float Weight(BoneWeight w,int j)=>j==0?w.weight0:j==1?w.weight1:j==2?w.weight2:w.weight3;
  float height=Mathf.Max(mesh.bounds.size.y,.01f);
  for(int i=0;i<n;i++)if(skin[i]&&!shared[i]){
   var w=weights[i];
   for(int a=0;a<4&&Weight(w,a)>.04f;a++){
    int j=Index(w,a);
    if(used[j]||!bones[j].parent||!indices.TryGetValue(bones[j].parent,out int k))continue;
    for(int b=0;b<4&&Weight(w,b)>.04f;b++)if(Index(w,b)==k){
     float length=Vector3.Distance(pivots[j],pivots[k]);
     if(length>height*.044f){
      centres.Add(pivots[j]);
      widths.Add(Mathf.Min(length*.24f,height*.061f));
     }
     used[j]=true;break;
    }
   }
  }
  int samples=0,hot=0;
  for(int i=0;i<n;i++)if(skin[i]&&!shared[i]){
   float heat=0;
   for(int j=0;j<centres.Count;j++){
    float d2=(points[i]-centres[j]).sqrMagnitude;
    float span=widths[j]*widths[j];
    heat=Mathf.Max(heat,1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.09f*span,1.85f*span,d2)));
   }
   var v=data[i];v.w=-1-heat;data[i]=v;
   samples++;if(heat>.1f)hot++;
  }
  Debug.Log($"EF28 skin samples={samples} joints={centres.Count} warm={hot}");
 }
}
