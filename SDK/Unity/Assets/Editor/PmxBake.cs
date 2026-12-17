using System;
using System.IO;
using System.Collections.Generic;
using UnityEngine;
using CBEnvironment;
using UnityEngine.Rendering;

internal static class PmxBake {
 public static void Apply(Mesh mesh,string input){
  if(mesh.HasVertexAttribute(VertexAttribute.TexCoord7))throw new InvalidDataException("UV8 already in use");
  var d=SurfaceBake.Compute(mesh);
  var map=Path.Combine(input,"FaceSDF.png");
  var uv=mesh.uv;var normals=mesh.normals;
  Texture2D t=null;
  try{
   if(File.Exists(map)){
    t=new Texture2D(2,2,TextureFormat.RGBA32,false,true);
    if(!t.LoadImage(File.ReadAllBytes(map)))throw new InvalidDataException("FaceSDF.png");
   }
   var data=new List<Vector4>(mesh.vertexCount);
   for(int i=0;i<mesh.vertexCount;i++){
    var a=d.bent[i];var b=d.normal[i];
    float threshold=t?t.GetPixelBilinear(uv[i].x,uv[i].y).r:Mathf.Clamp01(.53f-.33f*b.x+.1f*normals[i].z);
    data.Add(new Vector4(a.w,d.thickness[i],b.w,threshold));
   }
   mesh.SetUVs(7,data);
   Debug.Log("KIT PMX surface vertices="+data.Count+" face="+(t?"SDF":"normal approximation"));
  }finally{if(t)UnityEngine.Object.DestroyImmediate(t);}
 }
}
