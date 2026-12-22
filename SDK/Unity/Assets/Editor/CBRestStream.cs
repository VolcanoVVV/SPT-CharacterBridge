using System;
using System.IO;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEditor;

// TEXCOORD4 may contain the previous skinned pose in a motion-vector camera.
// Legacy UV4 remains an interchange channel for CPU tooling and old hosts.
internal static class CBRestStream {
 internal static bool Enabled(string id)=>File.Exists("Assets/Recipes/"+id+"/RestV2.enabled");
 // Only convert a render copy of a Bridge-generated mesh after normal baking.
 internal static Mesh RenderCopy(string folder,Mesh current){
  string original=folder+"/Mesh.asset",output=folder+"/RestV2.asset";
  var source=AssetDatabase.LoadAssetAtPath<Mesh>(original);
  var prior=AssetDatabase.LoadAssetAtPath<Mesh>(output);
  if(!source||!current||(current!=source&&current!=prior)||!source.isReadable||
     !source.HasVertexAttribute(VertexAttribute.TexCoord2))
   throw new InvalidDataException("RestV2 requires a generated Mesh.asset with baked normals");
  if(AssetDatabase.LoadMainAssetAtPath(output)&&(!prior||prior.name!="RestV2"))
   throw new InvalidDataException("Reserved render copy path in use "+output);
  var copy=UnityEngine.Object.Instantiate(source);
  try{
   copy.name="RestV2";
   copy.colors=null;
   Bake(copy);
   if(!prior){AssetDatabase.CreateAsset(copy,output);return copy;}
   EditorUtility.CopySerialized(copy,prior);EditorUtility.SetDirty(prior);
   Verify(prior);return prior;
  }finally{if(copy&&!AssetDatabase.Contains(copy))UnityEngine.Object.DestroyImmediate(copy);}
 }
 internal static void Bake(Mesh mesh){
  if(!mesh||!mesh.isReadable)throw new InvalidDataException("RestV2 requires readable mesh");
  if(mesh.HasVertexAttribute(VertexAttribute.Color)){
   Verify(mesh);return; // never replace authored colours
  }
  var coords=Read(mesh);
  var data=new Color[coords.Count];
  for(int i=0;i<data.Length;i++)data[i]=coords[i];
  mesh.colors=data;
  Verify(mesh);
  EditorUtility.SetDirty(mesh);
 }
 static List<Vector4> Read(Mesh mesh){
  var uv=new List<Vector4>();mesh.GetUVs(4,uv);
  if(uv.Count==0||uv.Count!=mesh.vertexCount||mesh.GetVertexAttributeDimension(VertexAttribute.TexCoord4)!=4)
   throw new InvalidDataException("RestV2 requires complete float4 bind data");
  foreach(var v in uv)if(float.IsInfinity(v.sqrMagnitude)||float.IsNaN(v.sqrMagnitude))
   throw new InvalidDataException("RestV2 invalid bind data");
  return uv;
 }
 internal static void CheckPair(SkinnedMeshRenderer skin,Shader shader){
  Verify(skin.sharedMesh);
  var mat=new Material(shader);
  try{
   if(mat.GetTag("CBRest",false)!="Color32F")throw new InvalidDataException("RestV2 missing Portrait reader");
   foreach(var paint in skin.sharedMaterials)
    if(!paint||paint.GetTag("CBRest",false)!="Color32F")throw new InvalidDataException("RestV2 missing Toon reader");
  }finally{UnityEngine.Object.DestroyImmediate(mat);}
 }
 internal static void Verify(Mesh mesh){
  var uv=Read(mesh);var data=mesh.colors;
  if(data.Length!=uv.Count||mesh.GetVertexAttributeFormat(VertexAttribute.Color)!=VertexAttributeFormat.Float32||
     mesh.GetVertexAttributeDimension(VertexAttribute.Color)!=4)
   throw new InvalidDataException("RestV2 requires uncompressed float4 COLOR");
  for(int i=0;i<uv.Count;i++)if(!uv[i].Equals((Vector4)data[i]))
   throw new InvalidDataException("RestV2 conflicting vertex colours or modified stream at "+i);
 }
 internal static string Adapt(string file,string body){
  const string field="float4 rest:TEXCOORD4";
  if(!body.Contains(field))return body;
  const string select="(_CBRestMode==1?v.rest:v.fixedRest)";
  if(file=="ActorShadows.cginc"){
   body=body.Replace(field,field+",float4 fixedRest:COLOR")
    .Replace("if(rest.w>1.5","if((_CBRestMode==1?rest.w:fixedRest.w)>1.5");
  }else{
   body=body.Replace(field,field+";float4 fixedRest:COLOR");
   if(file=="Palette.cginc"||file.EndsWith("CBContour.cginc")||file=="ArtInk.cginc")
    body=body.Replace("v.rest",select);
   else throw new InvalidDataException("Unreviewed bind reader "+file);
  }
  if(!body.Contains("_CBRestMode==1"))throw new InvalidDataException("Missing bind selection "+file);
  // Unity may treat a leading #ifndef as a guard for the entire include.
  return "#define CB_READER_"+Path.GetFileNameWithoutExtension(file)+" 1\n#ifndef CB_REST_MODE\n#define CB_REST_MODE\nfloat _CBRestMode;\n#endif\n"+body;
 }
}
