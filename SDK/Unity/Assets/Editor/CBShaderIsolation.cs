using System;
using System.IO;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;

// Freeze the host ABI once. Resolve just one game's dependencies before Unity
// scans #includes (even inactive #if branches are tracked by the importer).
internal sealed class CBShaderIsolation {
 const string Host="ShaderSources/Host1/";
 const string Gen="CBStyles/Gen2/";
 static readonly Regex Include=new Regex(@"(?m)^([ \t]*#[ \t]*include[ \t]+)""([^""]+)""");
 readonly SortedDictionary<string,string> graph=new SortedDictionary<string,string>(StringComparer.Ordinal);
 readonly string key;
 readonly bool ef50,zen30,zen40,light3,restV2;
 readonly bool face2,nte3;
 readonly Dictionary<string,string> hashes;
 readonly Func<string,string,string> testEdit;
 static string Digest(string s){
  using var sha=SHA256.Create();
  return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(s))).Replace("-","").ToLowerInvariant();
 }
 internal CBShaderIsolation(string game,Func<string,string,string> edit=null,bool ef50=false,bool zen30=false,bool zen40=false,bool light3=false,bool restV2=false,bool face2=false,bool nte3=false){
  this.face2=face2||nte3;this.nte3=nte3;
  if(nte3&&game!="Neverness"||this.face2&&(game=="Endfield"||zen30))
   throw new InvalidDataException("不兼容的通用脸影或异环模块 "+game);
  this.restV2=restV2;
  this.light3=light3;
  if(zen40&&!zen30)throw new InvalidDataException("Face 4 requires PMX base");
  this.zen40=zen40;
  this.zen30=zen30;
  if(zen30&&game!="Zenless")throw new InvalidDataException(game);
  key=game;testEdit=edit;this.ef50=ef50;
  if(ef50&&game!="Endfield")throw new InvalidDataException(game);
  if(!CBGameShader.Supports(key))throw new InvalidDataException("Invalid shader key");
  hashes=File.ReadAllLines(Host+"lock.txt").ToDictionary(s=>s.Substring(66),s=>s.Substring(0,64),StringComparer.Ordinal);
 }
 static string Read(string path)=>File.ReadAllText(path).Replace("\r\n","\n");
 internal static string SceneSource(bool light3){
   string response=Read("Assets/CBStyles/SceneLightV2.cginc");
   if(Digest(response)!="691ee51f4004fd5b7bf332f90da038fa448df4c435adc692096771c877519ce2")throw new InvalidDataException("Shared visibility module mismatch");
   if(light3){
    const string hook="night*=lerp(1.,1.18-.24*saturate(_CBSceneState.x),1-sensor);";
    if(!response.Contains(hook))throw new InvalidDataException("Lighting 3.0 ABI");
    response=response.Replace("float4 _CBReceiver,_CBSceneLeft,_CBSceneRight;",
     "float4 _CBReceiver,_CBSceneLeft,_CBSceneRight;\n#include \"Assets/Shared/SceneLightV3.cginc\"")
     .Replace("UNITY_BRANCH if(dim<=0)return bright;",
      "if(_CBLight3.w>.5 && sensor<.5)dim=max(dim,_CBLight3.z*_CBLight3.y*(1-smoothstep(.06,.36,_CBSceneSun.w)));\n UNITY_BRANCH if(dim<=0)return bright;")
     .Replace(hook,hook+"\n  if(_CBLight3.w>.5 && sensor<.5)night=CBAdaptiveLight(night,local,incident,ground,n,direct,face,part);");
   }
   return response;
  }
 internal static string AdaptiveSource(){
   var body=Read("ShaderSources/Shared/SceneLightV3.cginc");
   if(Digest(body)!="af838c55fd0444f3cea6de25bf5e5b780490baa4c695e3a66ff6706e0c598af4")throw new InvalidDataException("SceneLightV3 lock mismatch");
   return body;
  }
 string Locked(string path){
  string src=Read(Host+path);
  if(!hashes.TryGetValue(path,out var expected)||!Digest(src).Equals(expected,StringComparison.OrdinalIgnoreCase))
   throw new InvalidDataException("Host1 校验失败。请在游戏目录中覆盖 "+path);
  // Versioned shared adapter. Check both the immutable host and the opt-in
  // implementation. Its content participates in the generated module ID.
  if(face2&&light3&&path=="PortraitSurface.cginc")return CBFaceScene.Adapt(src,CBFacePriority.Owner(key));
  if(path=="CBStyles/SceneLightV2.cginc"){
   return SceneSource(light3);
  }
  // Host1 is immutable. Emit only the chosen game from its verified dispatch table.
  if(path==Gen+"Dispatch.cginc"){
   if(face2)src=CBFacePriority.Dispatch(src,key,light3);
   int start=src.IndexOf("#if defined(CB_GAME_",StringComparison.Ordinal);
   int end=src.IndexOf("#else",start,StringComparison.Ordinal);
   string include="#include \""+key+".cginc\"";
   if(!src.Substring(start,end-start).Contains(include))throw new InvalidDataException("Missing game "+key);
   return src.Substring(0,start)+"#if defined(CB_GAME_"+key+")\n "+include+"\n"+src.Substring(end);
  }
  return src;
 }
 internal string Template(string file)=>Source(file+".shader.txt");
 string Source(string path){
  if(face2&&light3&&path=="Shared/FaceLightV1.cginc")return Read("ShaderSources/"+path);
  if(face2&&light3&&path=="Shared/FaceScene.cginc"){
   var scene=Read("ShaderSources/"+path);
   if(CBFacePriority.Owner(key)==CBFacePriority.Game)
    return "#define CB_NATIVE_FACE 1\n"+scene;
   if(CBFacePriority.Owner(key)==CBFacePriority.Wave)
    return "#define CB_WAVE_FACE_PRIORITY 1\n"+scene;
   return scene;
  }
  if(face2&&path=="Shared/FaceShadowV2.cginc"){
   var face=Read("ShaderSources/"+path);
   return light3?"#include \"Assets/Shared/FaceLightV1.cginc\"\n"+face:face;
  }
  if(nte3&&path==Gen+"Neverness.cginc")return Read("ShaderSources/Games/Neverness/3.0/"+path);
  if(light3&&path=="Shared/SceneLightV3.cginc"){
   return AdaptiveSource();
  }
  if(zen40){
   var overridePath="ShaderSources/Games/Zenless/4.0/"+path;
   if(File.Exists(overridePath))return Read(overridePath);
   if(path=="Shared/FaceLightV1.cginc")return Read("ShaderSources/"+path);
  }
  var local="ShaderSources/Games/"+key+"/"+(ef50?"5.0/":zen30?"3.0/":"")+path;
  if(File.Exists(local))return Read(local);
  if(hashes.ContainsKey(path))return Locked(path);
  if(!path.StartsWith(Gen,StringComparison.Ordinal)&&path!="CBStyles/Endfield.cginc")
   throw new InvalidDataException("Unpinned host dependency "+path);
  return Read("Assets/"+path);
 }
 string Rewrite(string file,string source){
  if(Regex.IsMatch(source,@"(?m)^[ \t]*#[ \t]*include(?:_with_pragmas)?\b(?![ \t]+""[^""]+"")|^[ \t]*#[ \t]*include_with_pragmas\b"))
   throw new InvalidDataException("Use literal, quoted shader includes in "+file);
  return Include.Replace(source,m=>{
   var name=m.Groups[2].Value;
   if(name=="UnityCG.cginc"||name=="Lighting.cginc"&&!file.Contains("/"))return m.Value;
   if(!Regex.IsMatch(name,@"^[\w/]+\.(cginc|hlsl)$")||name.StartsWith("/"))throw new InvalidDataException("Unsafe shader include "+name);
   string path=name.StartsWith("Assets/")?name.Substring(7):file.Substring(0,file.LastIndexOf('/')+1)+name;
   if(path=="CBStyles/Endfield.cginc"||path.StartsWith(Gen+"EF",StringComparison.Ordinal)){
    if(key!="Endfield")return "";
   }else if(path==Gen+"Wave25.cginc"){
    if(key!="WutheringWaves")return "";
   }else if(path.StartsWith(Gen,StringComparison.Ordinal)&&!hashes.ContainsKey(path)&&path!=Gen+key+".cginc"){
    if(file==Gen+"Dispatch.cginc")return "";
    throw new InvalidDataException("Cross-game include: "+key+" -> "+path);
   }
   if(!graph.ContainsKey(path)){
    graph.Add(path,null);
    var body=Source(path);
    if(restV2)body=CBRestStream.Adapt(path,body);
    graph[path]=Rewrite(path,testEdit==null?body:testEdit(path,body));
   }else if(graph[path]==null)throw new InvalidDataException("Cyclic shader dependency "+path);
   return m.Groups[1].Value+"\"@CB_ROOT@"+path+"\"";
  });
 }
 internal string Bind(string source,bool write=true){
  var shader=Rewrite("",source);
  if(face2){
   string owner=CBFacePriority.Owner(key);
   bool fallback=owner!=CBFacePriority.Game;
   if(graph.ContainsKey("Shared/FaceShadowV2.cginc")!=fallback)throw new InvalidDataException("Unexpected face provider");
   const string gen="\"CBShaderGeneration\"=\"2\"";
   shader=shader.Replace(gen,gen+" \"CBFaceProvider\"=\""+owner+"\""+(fallback?" \"CBFaceShadow\"=\"2\"":"")+(nte3?" \"CBNeverness\"=\"3\"":""));
  }
  if(restV2){
   if(!graph.TryGetValue("Palette.cginc",out var palette)||!palette.Contains("fixedRest:COLOR"))
    throw new InvalidDataException("Missing RestV2 palette");
   shader=shader.Replace("\"RenderType\"=","\"CBRest\"=\"Color32F\" \"RenderType\"=");
   if(!shader.Contains("\"CBRest\""))throw new InvalidDataException("Missing RestV2 tag");
  }
  if(graph.TryGetValue("CBStyles/SceneLightV2.cginc",out var response)&&response.Contains("_CBSceneVisibility"))
   shader=shader.Replace("\"CBSceneResponse\"=\"2\"","\"CBSceneResponse\"=\"2\" \"CBVisibility\"=\"1\"");
  if(!graph.ContainsKey(zen30?"Zenless30.cginc":Gen+key+".cginc"))throw new InvalidDataException("Missing shader module "+key);
  if(zen40&&(!graph.ContainsKey("Zenless40.cginc")||!graph.ContainsKey("Shared/FaceLightV1.cginc")))
    throw new InvalidDataException("Missing face lighting contract");
  if(light3){
   if(face2){
    if(!graph.TryGetValue("Shared/FaceScene.cginc",out var receiver)||!receiver.Contains("CBFaceExposure(")||
       !graph.ContainsKey("Shared/FaceLightV1.cginc")||!(graph.TryGetValue("Shared/FaceShadowV2.cginc",out var faceBody)?faceBody:graph[Gen+"Dispatch.cginc"]).Contains("CBFaceDirection(")||
       !graph.TryGetValue("PortraitSurface.cginc",out var pass)||!pass.Contains("return CBFaceScenePixel(")||
       !pass.Contains("CBPrepareFaceContact(i);")||!pass.Contains("#define CB_FACE_SCENE 1"))
      throw new InvalidDataException("Missing FaceLighting V1 receiver");
    shader=shader.Replace("\"CBFaceProvider\"=","\"CBFaceLighting\"=\"1\" \"CBFaceProvider\"=");
   }
   if(!graph.ContainsKey("Shared/SceneLightV3.cginc")||!shader.Contains("\"CBVisibility\"=\"1\""))
    throw new InvalidDataException("Expected Lighting 3.0 inline receiver");
   shader=shader.Replace("\"CBVisibility\"=\"1\"","\"CBVisibility\"=\"1\" \"CBLighting\"=\"3\"");
  }
  string id=Digest(string.Join("\n",graph.Select(p=>p.Key+" "+Digest(p.Value)))).Substring(0,20);
  string root="Assets/CBGenerated/Modules/"+key+"/"+id+"/";
  if(write){
   bool dirty=false;
   foreach(var pair in graph){
    string path=root+pair.Key;
    string code=pair.Value.Replace("@CB_ROOT@",root);
    if(File.Exists(path)){
     if(Read(path)!=code)throw new InvalidDataException("生成的着色文件已被修改 "+path);
     continue;
    }
    Directory.CreateDirectory(Path.GetDirectoryName(path));
    File.WriteAllText(path,code);
    dirty=true;
   }
   if(dirty)AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
  }
  return shader.Replace("@CB_ROOT@",root);
 }
}
