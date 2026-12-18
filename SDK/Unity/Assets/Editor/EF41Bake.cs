using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;
using R=CBEndfield.Region;

// Local head-space top depth. Use only fixed, non-skin layers.
// UV7.xy stay owned by rain. z stores accessory proximity, w the scalp estimate.
internal static class EF41Bake {
 const int N=256;
 internal static void Apply(Mesh mesh,CBStyleProfile profile,HashSet<int> excluded,bool[] fibre){
  var anchor=profile.style.efAnchor;
  if(anchor.w<.001f||!mesh.HasVertexAttribute(VertexAttribute.TexCoord6)||
     mesh.GetVertexAttributeDimension(VertexAttribute.TexCoord6)!=2)return;
  var stream=new List<Vector4>();mesh.GetUVs(6,stream);
  var rest=new List<Vector4>();mesh.GetUVs(4,rest);
  if(rest.Count!=mesh.vertexCount||stream.Count!=mesh.vertexCount)return;
  var q=rest.Select(p=>((Vector3)p-(Vector3)anchor)/anchor.w).ToArray();
  var hair=new HashSet<int>();
  var trim=new List<int>();
  for(int j=0;j<profile.slots.Length;j++){
   var s=profile.slots[j];var r=CBEndfield.Classify(s);
   if(s.efSkip||excluded.Contains(j)||EF25Studio.Suggest(s)==EF25Studio.Finish.Transparent)continue;
   if(r==R.Hair&&s.efFinish!=EF25Studio.Finish.Fur){
    foreach(int i in mesh.GetTriangles(j))if(fibre[i]&&q[i].y> -2.7f&&q[i].y<5.5f)hair.Add(i);
   }else if(r==R.Cloth||r==R.Metal||r==R.Fur||s.efFinish==EF25Studio.Finish.Fur){
    var ids=mesh.GetTriangles(j);
    for(int k=0;k<ids.Length;k+=3){
     int a=ids[k],b=ids[k+1],c=ids[k+2];
     if(Mathf.Max(q[a].y,Mathf.Max(q[b].y,q[c].y))<-.65f)continue;
     trim.Add(a);trim.Add(b);trim.Add(c);
    }
   }
  }
  if(hair.Count==0)return;
  int covered=0;
  int[] tri=trim.ToArray();
  var xy=new Vector2[q.Length];
  var low=new float[N*N];var high=new float[N*N];
  foreach(float slope in new[]{0f,.42f,-.42f}){
   for(int i=0;i<q.Length;i++)xy[i]=new Vector2(.5f+q[i].x/9,.5f+(q[i].z+1-slope*q[i].y)/10);
   for(int i=0;i<low.Length;i++){low[i]=100;high[i]=-100;}
   CBWave25Bake.Raster(xy,tri,N,(k,a,b,c,u,v,w)=>{
    float y=q[a].y*u+q[b].y*v+q[c].y*w;
    low[k]=Mathf.Min(low[k],y);high[k]=Mathf.Max(high[k],y);
   });
   foreach(int i in hair){
    Vector3 p=q[i];
    int x=Mathf.FloorToInt(xy[i].x*N),y=Mathf.FloorToInt(xy[i].y*N);
    if(x<1||x>=N-1||y<1||y>=N-1)continue;
    float total=0;
    for(int a=-1;a<=1;a++)for(int b=-1;b<=1;b++){
     int k=(y+a)*N+x+b;
     float gap=low[k]-p.y;
     if(gap<-.08f)gap=high[k]-p.y;
     if(gap>=-.08f)total+=1-Mathf.SmoothStep(0,1,Mathf.Abs(gap)/1.14f);
    }
    Vector4 v=stream[i];v.z+=total/27f;
    float r=(p-new Vector3(0,1.05f,-1.48f)).magnitude;
    v.w=Mathf.SmoothStep(0,1,(p.y+.3f)/2.3f)*(1-Mathf.SmoothStep(0,1,(r-1.9f)/1.35f));
    stream[i]=v;
   }
  }
  foreach(int i in hair)if(stream[i].z>.04f)covered++;
  mesh.SetUVs(6,stream);
  Debug.Log($"EF41 CONTACT hair={hair.Count} fixedTriangles={tri.Length/3} underAccessory={covered} roots={hair.Count(i=>stream[i].w>.1f)}");
 }
}
