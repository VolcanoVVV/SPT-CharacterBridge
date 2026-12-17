using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using System.Collections.Generic;
using System.IO;


// Write only UV5. Directions are angle-weighted in bind space and stored
// relative to the skinned tangent frame. UV seams are joined within a slot.
public static class CBInkBake {
 sealed class Fan {
  public Vector3 sum;
  public float angle;
  public int faces;
 }
 public struct Brush {public bool hair;public float scale;public Texture2D mask;}
 public static bool Bake(Mesh mesh,string[] names,Brush[] brushes,bool replaceGenerated=false){
  if(!mesh||!mesh.isReadable)throw new InvalidDataException("描线需要可读取的网格，请在模型导入设置中开启读写。");
  if(mesh.HasVertexAttribute(VertexAttribute.TexCoord5)&&!replaceGenerated)return false;
  if(names.Length!=mesh.subMeshCount||brushes.Length!=names.Length)
   throw new InvalidDataException("描线槽位与网格不一致，请重新扫描材质。");
  var v=mesh.vertices;var n=mesh.normals;var t=mesh.tangents;var uv=mesh.uv;
  if(n.Length!=v.Length||t.Length!=v.Length)throw new InvalidDataException("描线缺少法线或切线，请先计算网格切线。");
  var result=new Vector4[v.Length];
  var owners=new bool[v.Length];
  var fans=new Fan[v.Length];
  for(int slot=0;slot<names.Length;slot++){
   var brush=brushes[slot];
   float scale=brush.scale;
   var mask=brush.mask;
   if(mask&&(!mask.isReadable||mask.isDataSRGB||uv.Length!=v.Length))
    throw new InvalidDataException("材质「"+names[slot]+"」的线宽图需要 UV0、开启读写、关闭 sRGB。改完请点击应用。");
   var lookup=new Dictionary<Vector3Int,Fan>();
   var ids=new List<int>();
   var tri=mesh.GetTriangles(slot);
   foreach(int k in tri)if(fans[k]==null){
    var key=Vector3Int.RoundToInt(v[k]*100000f);
    if(!lookup.TryGetValue(key,out var fan))lookup.Add(key,fan=new Fan());
    fans[k]=fan;ids.Add(k);
   }
   for(int i=0;i<tri.Length;i+=3){
    int a=tri[i],b=tri[i+1],c=tri[i+2];
    var normal=Vector3.Cross(v[b]-v[a],v[c]-v[a]);
    float length=normal.magnitude;
    if(length<1e-12f)continue;
    normal/=length;
    for(int j=0;j<3;j++){
     int k=tri[i+j];
     var q=fans[k];
     float radians=Mathf.Atan2(length,Vector3.Dot(v[tri[i+(j+1)%3]]-v[k],v[tri[i+(j+2)%3]]-v[k]));
     q.sum+=normal*radians;q.angle+=radians;q.faces++;
    }
   }
   foreach(int k in ids){
    var q=fans[k];fans[k]=null;
    var normal=n[k].normalized;
    var tangent=((Vector3)t[k]).normalized;
    var smooth=q.sum.sqrMagnitude>1e-9f?q.sum.normalized:normal;
    if(Vector3.Dot(normal,smooth)<.12f||tangent.sqrMagnitude<.5f)smooth=normal;
    var bitangent=Vector3.Cross(normal,tangent)*t[k].w;
    float weight=q.faces==0?0:scale;
    if(brush.hair){
     float tip=Mathf.InverseLerp(.38f,2.9f,q.angle);
     float cone=Mathf.InverseLerp(.12f,.8f,q.sum.magnitude/Mathf.Max(.001f,q.angle));
     weight*=Mathf.Lerp(.09f,1,Mathf.SmoothStep(0,1,tip*cone));
    }
    if(mask)weight*=Mathf.Clamp01(mask.GetPixelBilinear(uv[k].x,uv[k].y).r);
    // A shared vertex has only one width. Respect the more restrictive slot.
    if(owners[k]&&weight>=result[k].w)continue;
    result[k]=new Vector4(Vector3.Dot(tangent,smooth),Vector3.Dot(bitangent,smooth),Vector3.Dot(normal,smooth),Mathf.Min(2,weight));
    owners[k]=true;
   }
  }
  mesh.SetUVs(5,new List<Vector4>(result));
  return true;
 }
}
