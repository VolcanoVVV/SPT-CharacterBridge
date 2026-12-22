using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
namespace CharacterBridge {
 internal static class PackageReader {
  // A missing manifest is the released pre-1.0 envelope. Invalid manifests
  // must never fall through to the legacy reader.
  internal static PackageContract Read(Profile p,string json){
   if(p==null||p.art==null||p.outfit==null)throw new InvalidDataException("CB110 incomplete CharacterProfile");
   var m=json==null?Legacy(p):PackageContract.Parse(json,p.id);
   if(p.renderApi!=m.renderApi)throw new InvalidDataException("CB111 renderer manifest mismatch");
   switch(m.renderApi){
    case 2:
     p.secondary=p.secondary??Array.Empty<MotionNode>();
     p.blinkKeys=p.blinkKeys??Array.Empty<string>();
     break;
    default:throw new InvalidDataException("CB112 unsupported render API "+m.renderApi);
   }
   p.Validate();
   return m;
  }
  static PackageContract Legacy(Profile p){
   return new PackageContract{id=p.id,packageFormat=0,renderApi=p.renderApi,rigApi=1,workshopApi=1,
    version="legacy",requiredFeatures=new[]{"Portrait"},optionalFeatures=Array.Empty<string>()};
  }
  internal static void Verify(Profile p,bool local,Material portrait,SkinnedMeshRenderer skin){
   var m=p.package;
   if(m==null||m.packageFormat==0)return;
   var mesh=skin.sharedMesh;
   if(!mesh||mesh.subMeshCount!=skin.sharedMaterials.Length||
      !mesh.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.TexCoord4)||
      mesh.GetVertexAttributeDimension(UnityEngine.Rendering.VertexAttribute.TexCoord4)!=4||
      mesh.GetVertexAttributeFormat(UnityEngine.Rendering.VertexAttribute.TexCoord4)!=UnityEngine.Rendering.VertexAttributeFormat.Float32)
    throw new InvalidDataException("CB201 expected float4 UV4 and matching material slots");
   var bones=skin.bones;
   if(bones.Length==0||bones.Any(b=>!b)||bones.Length!=mesh.bindposeCount)
    throw new InvalidDataException("CB202 invalid bone/bind pose map");
   if(p.chains==null||p.joints==null||p.joints.Length==0||p.joints.Any(j=>string.IsNullOrEmpty(j.source)))
    throw new InvalidDataException("CB203 invalid rig contract");
   var features=new List<string>{"Portrait"};
   if(local)features.Add("EmbeddedRenderer");
   if(p.art.role!=null)features.Add("RoleSettings");
   if(p.art.role?.performance!=null)features.Add("PMX");
   if(portrait.GetTag("CBRest",false,"")=="Color32F")features.Add("RestV2");
   if(portrait.GetTag("CBLighting",false,"")=="3")features.Add("Lighting3");
   m.VerifyFeatures(features);
  }
 }
}
