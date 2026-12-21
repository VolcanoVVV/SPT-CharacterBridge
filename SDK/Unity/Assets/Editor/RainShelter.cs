using UnityEngine;
using UnityEngine.Rendering;

// Bake a small cone of sky visibility in the bind pose. No raycasts, hidden
// colliders or texture readbacks in play mode. Zero means legacy/unoccluded.
internal static class RainShelter {
 // UV1.xy is authored. Store the unskinned normal in the unused zw pair.
 // The offset distinguishes octahedral data from a missing/two-channel UV.
 internal static void BindNormals(Mesh mesh,Vector3[] normals){
  var data=new System.Collections.Generic.List<Vector4>(mesh.vertexCount);
  mesh.GetUVs(1,data);
  if(data.Count!=normals.Length||mesh.GetVertexAttributeDimension(VertexAttribute.TexCoord1)>2)return;
  for(int i=0;i<data.Count;i++){
   var n=normals[i];float scale=Mathf.Abs(n.x)+Mathf.Abs(n.y)+Mathf.Abs(n.z);
   if(scale<1e-7f)continue;
   n/=scale;
   var xy=n.z>=0?new Vector2(n.x,n.y):
     new Vector2((1-Mathf.Abs(n.y))*Mathf.Sign(n.x),(1-Mathf.Abs(n.x))*Mathf.Sign(n.y));
   var v=data[i];v.z=3+xy.x;v.w=xy.y;data[i]=v;
  }
  mesh.SetUVs(1,data);
 }
 const int Size=512;
 static readonly Vector2[] Slopes={
  Vector2.zero,new Vector2(.52f,0),new Vector2(-.52f,0),
  new Vector2(0,.52f),new Vector2(0,-.52f)
 };
 public static void Bake(Mesh mesh){
  if(mesh.HasVertexAttribute(VertexAttribute.TexCoord6))return;
  var v=mesh.vertices;
  var triangles=mesh.triangles;
  var normals=mesh.normals;
  var data=new Vector2[v.Length];
  var points=new Vector2[v.Length];
  var top=new float[Size*Size];
  Vector3 center=mesh.bounds.center,extent=mesh.bounds.size;
  float scale=(Size-4)/Mathf.Max(.01f,Mathf.Max(extent.x,extent.z)+extent.y*.52f);
  foreach(Vector2 slope in Slopes){
   System.Array.Fill(top,float.NegativeInfinity);
   for(int i=0;i<v.Length;i++){
    var p=v[i]-center;
    points[i]=(new Vector2(p.x,p.z)-p.y*slope)*scale+Vector2.one*(Size*.5f);
   }
   for(int t=0;t<triangles.Length;t+=3){
    int a=triangles[t],b=triangles[t+1],c=triangles[t+2];
    Vector2 o=points[a],u=points[b]-o,w=points[c]-o;
    float det=u.x*w.y-u.y*w.x;
    if(Mathf.Abs(det)<1e-6f)continue;
    Vector2 lo=Vector2.Max(Vector2.zero,o+Vector2.Min(Vector2.zero,Vector2.Min(u,w)));
    Vector2 hi=Vector2.Min(Vector2.one*(Size-1),o+Vector2.Max(Vector2.zero,Vector2.Max(u,w)));
    for(int y=Mathf.CeilToInt(lo.y);y<=hi.y;y++)for(int x=Mathf.CeilToInt(lo.x);x<=hi.x;x++){
     var d=new Vector2(x,y)-o;
     float s=(d.x*w.y-d.y*w.x)/det,r=(u.x*d.y-u.y*d.x)/det;
     if(s<0||r<0||s+r>1)continue;
     int pixel=y*Size+x;
     top[pixel]=Mathf.Max(top[pixel],v[a].y*(1-s-r)+v[b].y*s+v[c].y*r);
    }
   }
   for(int i=0;i<v.Length;i++){
    Vector2 point=points[i]+new Vector2(normals[i].x,normals[i].z)*1.35f;
    int x=Mathf.Clamp(Mathf.RoundToInt(point.x),0,Size-1);
    int y=Mathf.Clamp(Mathf.RoundToInt(point.y),0,Size-1);
    float gap=top[y*Size+x]-v[i].y;
    float hit=Mathf.InverseLerp(.012f,.06f,gap);
    data[i].x+=hit/Slopes.Length;
    data[i].y+=hit*(1-Mathf.InverseLerp(.06f,.18f,gap))/Slopes.Length;
   }
  }
  mesh.SetUVs(6,data);
 }
}
