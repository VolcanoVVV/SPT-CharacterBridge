using UnityEngine;

namespace com.volcano.characterbridge {
// Collider-less static water. Cache world triangles in short blocks with XZ bounds.
// Testing against the actual triangles keeps holes and irregular shorelines dry.
public sealed class WaterMesh {
 const int Block=96;
 readonly Vector3[] v;
 readonly int[] indices;
 readonly Bounds[] bounds;
 readonly Matrix4x4 transform;
 readonly Mesh source;
 public WaterMesh(Mesh mesh,Matrix4x4 matrix){
  source=mesh;transform=matrix;
  v=mesh.vertices;indices=mesh.triangles;
  for(int i=0;i<v.Length;i++)v[i]=matrix.MultiplyPoint3x4(v[i]);
  bounds=new Bounds[(indices.Length+Block-1)/Block];
  for(int i=0;i<indices.Length;i++){
   var p=v[indices[i]];
   if(i%Block==0)bounds[i/Block]=new Bounds(p,Vector3.zero);
   else bounds[i/Block].Encapsulate(p);
  }
 }
 public bool Matches(Mesh mesh,Matrix4x4 matrix)=>mesh==source&&matrix==transform;
 public static bool Near(Bounds b,Vector3 p){
  var l=b.min;var h=b.max;
  return p.x>=l.x&&p.x<=h.x&&p.z>=l.z&&p.z<=h.z&&p.y<=h.y+.015f&&p.y+2.15f>=l.y;
 }
 public float Level(Vector3 p){
  float level=WetFoot.Dry;
  for(int block=0;block<bounds.Length;block++){
   if(!Near(bounds[block],p))continue;
   int end=Mathf.Min(indices.Length,(block+1)*Block);
   for(int i=block*Block;i<end;i+=3){
    var a=v[indices[i]];var u=v[indices[i+1]]-a;var w=v[indices[i+2]]-a;
    float det=u.x*w.z-u.z*w.x;
    if(Mathf.Abs(det)<1e-8f)continue;
    var d=p-a;
    float s=(d.x*w.z-d.z*w.x)/det,t=(u.x*d.z-u.z*d.x)/det;
    if(s<0||t<0||s+t>1)continue;
    float y=a.y+s*u.y+t*w.y;
    if(y>=p.y-.015f&&y<=p.y+2.15f)level=Mathf.Max(level,y);
   }
  }
  return level;
 }
}
}
