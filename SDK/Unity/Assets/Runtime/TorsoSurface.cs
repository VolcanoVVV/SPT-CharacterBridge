using System;
using System.Runtime.CompilerServices;
using UnityEngine;

namespace com.volcano.characterbridge {
// One neutral silhouette per shared avatar mesh. No live-pose baking,
// equipment vertex reads, GPU readback, or per-frame geometry queries.
internal sealed class TorsoSurface {
 const int Rows=5, Rays=24;
 static readonly ConditionalWeakTable<Mesh,TorsoSurface> cache=new ConditionalWeakTable<Mesh,TorsoSurface>();
 public readonly float width,front,back;
 public static TorsoSurface Get(SkinnedMeshRenderer skin,Transform pelvis,Transform head,Vector3 low,Vector3 high){
  var mesh=skin.sharedMesh;
  if(!mesh||!mesh.isReadable||mesh.vertexCount>350000)return null;
  if(cache.TryGetValue(mesh,out var cached))return cached;
  if(!head.IsChildOf(pelvis))return null;
  long count=0;
  for(int i=0;i<mesh.subMeshCount;i++){
   count+=mesh.GetIndexCount(i);
   if(count>2100000||mesh.GetTopology(i)!=MeshTopology.Triangles)return null;
  }
  var profile=new TorsoSurface(mesh,skin.bones,pelvis,head,low,high);
  cache.Add(mesh,profile);
  return profile;
 }
 TorsoSurface(Mesh mesh,Transform[] bones,Transform pelvis,Transform head,Vector3 low,Vector3 high){
  // Take only the attachment chain itself: sleeves, skirt helpers, long hair
  // and head accessories otherwise bias the estimated trunk radius.
  var trunk=new bool[bones.Length];
  for(var t=head.parent;t;t=t.parent){
   int index=Array.IndexOf(bones,t);if(index>=0)trunk[index]=true;
   if(t==pelvis)break;
  }
  var weights=mesh.boneWeights;
  if(weights.Length!=mesh.vertexCount)return;
  var points=mesh.vertices;var indices=mesh.triangles;
  var body=new bool[weights.Length];
  for(int i=0;i<body.Length;i++){
   int b=weights[i].boneIndex0;
   body[i]=b>=0&&b<trunk.Length&&trunk[b];
  }
  var dirs=new Vector2[Rays];
  for(int j=0;j<Rays;j++){
   float a=2*Mathf.PI*j/Rays;
   dirs[j]=new Vector2(Mathf.Sin(a),Mathf.Cos(a));
  }
  var samples=new float[Rows*Rays];
  for(int row=0;row<Rows;row++){
   var center=Vector3.Lerp(low,high,.26f+.15f*row);
   for(int k=0;k+2<indices.Length;k+=3){
    int i=indices[k],j=indices[k+1],l=indices[k+2];
    if(!body[i]&&!body[j]&&!body[l])continue;
    var a=points[i];var b=points[j];var c=points[l];
    bool above=a.y>center.y;
    if(above==(b.y>center.y)){
     if(above==(c.y>center.y))continue;
     var swap=c;c=a;a=swap;
    }else if(above==(c.y>center.y)){var swap=b;b=a;a=swap;}
    // Intersect the horizontal section with this triangle, then keep
    // the outermost valid crossing in each viewing direction.
    var p=a+(b-a)*((center.y-a.y)/(b.y-a.y))-center;
    var q=a+(c-a)*((center.y-a.y)/(c.y-a.y))-center;
    for(int r=0;r<Rays;r++){
     var d=dirs[r];
     float u=p.x*d.y-p.z*d.x,v=q.x*d.y-q.z*d.x;
     if(u*v>0||Mathf.Abs(u-v)<1e-7f)continue;
     float radius=(p.z*q.x-p.x*q.z)/(v-u);
     int bucket=row*Rays+r;
     if(radius>.04f&&radius<.30f&&radius>samples[bucket])samples[bucket]=radius;
    }
   }
  }
  // A robust percentile prevents one buckle from inflating the whole vest.
  float Quantile(int direction){
   var data=new float[Rows*7];int count=0;
   for(int row=0;row<Rows;row++)for(int j=-3;j<=3;j++){
    float r=samples[row*Rays+(direction*6+j+Rays)%Rays];
    if(r>0)data[count++]=r;
   }
   if(count<Rows*3)return 0;
   Array.Sort(data,0,count);return data[(count-1)*3/5];
  }
  front=Quantile(0);back=Quantile(2);
  float left=Quantile(1),right=Quantile(3);
  if(left>0&&right>0)width=(left+right)*.5f;
 }
}
}
