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
  for(int i=0;i<count;i++)
   if(first[i]!=last[i]||(i>0&&first[i]<=first[i-1]))return false;
  return Apply(target,hand,first,vtx,normals);
 }

 // Older exporters split seams and reorder the arm partition. Both hands
 // may share every UV. Require the same winding and a unique rest point
 // for every incident triangle on the anatomical side of each vertex.
 internal static bool RecoverHands(Mesh target,Mesh source,Transform[] bones,Vector3 left,Vector3 right){
  if(Recover(target,source,true))return true;
  if(!source||!source.isReadable||!target.isReadable||target.blendShapeCount!=0)return false;
  Vector2[] small=target.uv,all=source.uv;
  Vector3[] vtx=source.vertices,normals=source.normals;
  BoneWeight[] weights=target.boneWeights;
  if(small.Length==0||small.Length!=target.vertexCount||all.Length!=vtx.Length||
     normals.Length!=vtx.Length||weights.Length!=small.Length||(left-right).sqrMagnitude<.01f)return false;
  var sides=new int[bones.Length];
  for(int i=0;i<bones.Length;i++){
   var name=bones[i].name;
   sides[i]=name.StartsWith(HandProfile.Prefix(0),StringComparison.Ordinal)?1:
    name.StartsWith(HandProfile.Prefix(1),StringComparison.Ordinal)?-1:0;
  }
  var used=new HashSet<Vector2>(small);
  int[] triangles=source.triangles,tris=target.triangles;
  var heads=new Dictionary<Vector2,int>();
  var next=new int[triangles.Length];
  for(int k=0;k<triangles.Length;k++){
   var uv=all[triangles[k]];
   if(!used.Contains(uv))continue;
   heads.TryGetValue(uv,out next[k]);heads[uv]=k+1;
  }
  var axis=(left-right).normalized;
  var center=(left+right)*.5f;
  var match=new int[small.Length];
  bool Same(int a,int b)=>vtx[a].Equals(vtx[b])&&(normals[a]-normals[b]).sqrMagnitude<1e-6f;
  bool Side(int x,int p)=>Vector3.Dot(vtx[p]-center,axis)*sides[weights[x].boneIndex0]>.001f;
  bool Map(int x,int p){
   if(match[x]!=0)return Same(match[x]-1,p);
   match[x]=p+1;
   return true;
  }
  for(int i=0;i<tris.Length;i+=3){
   int a=tris[i],b=tris[i+1],c=tris[i+2],steps=0;
   if(!heads.TryGetValue(small[a],out int j))return false;
   bool found=false;
   while(j!=0){
    if(++steps>512)return false;
    int k=j-1,offset=k%3,start=k-offset;
    j=next[k];
    int x=triangles[k],y=triangles[start+(offset+1)%3],z=triangles[start+(offset+2)%3];
    if(!all[y].Equals(small[b])||!all[z].Equals(small[c])||!Side(a,x)||!Side(b,y)||!Side(c,z))continue;
    if(!Map(a,x)||!Map(b,y)||!Map(c,z))return false;
    found=true;
   }
   if(!found)return false;
  }
  for(int i=0;i<match.Length;i++)if(--match[i]<0)return false;
  return Apply(target,true,match,vtx,normals);
 }

 static bool Apply(Mesh target,bool hand,int[] first,Vector3[] vtx,Vector3[] normals){
  int count=first.Length;
  var pos=new Vector3[count];var nor=new Vector3[count];var uv=new Vector4[count];
  for(int i=0;i<count;i++){
   pos[i]=vtx[first[i]];nor[i]=normals[first[i]];
   uv[i]=new Vector4(pos[i].x,pos[i].y,pos[i].z,1);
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
