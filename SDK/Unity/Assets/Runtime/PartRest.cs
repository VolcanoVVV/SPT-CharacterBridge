using System;
using System.Collections.Generic;
using UnityEngine;

namespace CharacterBridge {
// Legacy SDK partitions are ordered subsets of the same PMX vertex stream.
// UV alone is not an ID. Bound the ordered correspondence from both ends,
// then require a unique oriented triangle for every ambiguous corner.
internal static class PartRest {
 internal static bool Recover(Mesh target,Mesh source,bool hand){
  if(!source||!source.isReadable||!target.isReadable||target.blendShapeCount!=0)return false;
  var small=target.uv;var all=source.uv;int count=target.vertexCount;
  if(count==0||small.Length!=count||all.Length!=source.vertexCount||count>all.Length)return false;
  var first=new int[count];var last=new int[count];
  int j=0;
  for(int i=0;i<count;i++){
   while(j<all.Length&&!all[j].Equals(small[i]))j++;
   if(j==all.Length)return false;
   first[i]=j++;
  }
  j=all.Length-1;
  for(int i=count-1;i>=0;i--){
   while(j>=0&&!all[j].Equals(small[i]))j--;
   if(j<first[i])return false;
   last[i]=j--;
  }
  var triangles=source.triangles;var tris=target.triangles;
  var next=new int[triangles.Length/3];var starts=new int[all.Length];
  for(int i=0;i<next.Length;i++){
   int a=triangles[3*i];next[i]=starts[a];starts[a]=i+1;
  }
  bool Match(int i,int v)=>v>=first[i]&&v<=last[i]&&all[v].Equals(small[i]);
  void Fix(int i,int v){first[i]=last[i]=v;}
  for(int pass=0;pass<3;pass++){
   bool uncertain=false;
   for(int i=0;i<tris.Length;i+=3){
    int a=tris[i],b=tris[i+1],c=tris[i+2],found=-1;
    if(last[a]-first[a]>512)return false;
    for(int k=first[a];k<=last[a]&&found!=-2;k++){
     if(!Match(a,k))continue;
     for(int n=starts[k];n!=0;n=next[n-1]){
      int t=3*(n-1);
      if(!Match(b,triangles[t+1])||!Match(c,triangles[t+2]))continue;
      if(found>=0){
       if(triangles[found]==k&&triangles[found+1]==triangles[t+1]&&triangles[found+2]==triangles[t+2])continue;
       found=-2;uncertain=true;break;
      }
      found=t;
     }
    }
    if(found==-1)return false;
    if(found>=0){Fix(a,triangles[found]);Fix(b,triangles[found+1]);Fix(c,triangles[found+2]);}
   }
   if(!uncertain)break;
  }
  var vtx=source.vertices;var normals=source.normals;
  if(normals.Length!=vtx.Length)return false;
  var pos=new Vector3[count];var nor=new Vector3[count];var uv=new List<Vector4>(count);
  for(int i=0;i<count;i++){
   if(first[i]!=last[i]||(i>0&&first[i]<=first[i-1]))return false;
   pos[i]=vtx[first[i]];nor[i]=normals[first[i]];
   uv.Add(new Vector4(pos[i].x,pos[i].y,pos[i].z,1));
  }
  var original=target.vertices;var oldNormals=target.normals;var oldTan=target.tangents;
  if(oldNormals.Length!=count)return false;
  target.vertices=pos;target.normals=nor;target.RecalculateTangents();target.SetUVs(4,uv);
  if(hand){
   var tangent=target.tangents;var dt=new Vector3[count];
   for(int i=0;i<count;i++){
    pos[i]-=original[i];nor[i]-=oldNormals[i];
    if(oldTan.Length==count)dt[i]=(Vector3)(tangent[i]-oldTan[i]);
   }
   target.vertices=original;target.normals=oldNormals;
   if(oldTan.Length==count)target.tangents=oldTan;
   target.AddBlendShapeFrame("PMX_Rest",100,pos,nor,dt);
  }
  target.RecalculateBounds();
  return true;
 }
}
}
