using System;
using System.IO;
using UnityEngine;
using CharacterBridge;

// Only for the opt-in, directional Gen2 Portrait. The skinned Toon, the
// unlit preset and other games' private receivers keep their previous ABI.
internal static class CBFaceScene {
 internal static bool Enabled(CBStyleProfile.Look look)=>look!=null&&(look.nte3||look.faceShadow2)&&look.sceneLight;
 static string Once(string body,string src,string dst){
  int i=body.IndexOf(src,StringComparison.Ordinal);
  if(i<0||i!=body.LastIndexOf(src,StringComparison.Ordinal))throw new InvalidDataException("FaceLighting V1 ABI: "+src);
  return body.Replace(src,dst);
 }
 internal static string Adapt(string body,string owner){
  const string signature="half4 preview(VOut i):SV_Target{";
  const string paint="half3 palette=surfaceLook(i,n,tone);";
  body=Once(body,"#define CB_PAINT_CAPTURE 1","#define CB_PAINT_CAPTURE 1\n   #define CB_FACE_SCENE 1");
  body=Once(body,signature,"#include \"Assets/Shared/FaceScene.cginc\"\n   "+signature);
  body=Once(body,paint,"CBPrepareFaceContact(i);\n    "+paint);
  body=Once(body,"occlusion=CB2Contact(occlusion,i);",
   "occlusion=CBSharedContact()?0:CB2Contact(occlusion,i);");
  if(owner==CBFacePriority.Wave)
   body=Once(body,"CBWaveFace(i,palette,_CBSelfLight,occlusion)",
    "CBWaveFace(i,palette,CBWaveOwnsFace()?CBFaceDirection(_CBSelfLight):_CBSelfLight,occlusion)");
  const string call="return CBScenePixel(CBOutput(";
  if(body.Split(new[]{call},StringSplitOptions.None).Length!=3)throw new InvalidDataException("FaceLighting V1 output ABI");
  return body.Replace(call,"return CBFaceScenePixel(CBOutput(");
 }
 internal static void Validate(bool enabled,Material portrait,PackageContract contract=null){
  string Tag(string key)=>portrait.GetTag(key,false,"");
  string provider=Tag("CBFaceProvider");
  if(provider!=CBFacePriority.Owner(Tag("CBGameShader"))||
     Tag("CBFaceShadow")!=(provider==CBFacePriority.Game?"":"2"))
   throw new InvalidDataException("脸影来源标签不匹配");
  if(!enabled){
   if((Tag("CBFaceLighting")!=""||Tag("CBLighting")!=""))
    throw new InvalidDataException("关闭场景联动后仍声明了光照接口");
   return;
  }
  if(Tag("CBLighting")!="3"||Tag("CBFaceLighting")!="1"||
     Tag("CBVisibility")!="1"||Tag("CBSceneResponse")!="2"||
     (contract!=null&&(Tag("CBLightRig")!="1"||Tag("CBEnvironment")!="1"||
       Array.IndexOf(contract.requiredFeatures??Array.Empty<string>(),"Lighting3")<0)))
   throw new InvalidDataException("方向脸影缺少 Lighting 3.0 或 FaceLighting V1，请重新生成 Portrait 和角色包");
 }
}
