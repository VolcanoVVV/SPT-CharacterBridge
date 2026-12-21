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
 readonly bool ef50,zen30;
 readonly Dictionary<string,string> hashes;
 readonly Func<string,string,string> testEdit;
 static string Digest(string s){
  using var sha=SHA256.Create();
  return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(s))).Replace("-","").ToLowerInvariant();
 }
 internal CBShaderIsolation(string game,Func<string,string,string> edit=null,bool ef50=false,bool zen30=false){
  this.zen30=zen30;
  if(zen30&&game!="Zenless")throw new InvalidDataException(game);
  key=game;testEdit=edit;this.ef50=ef50;
  if(ef50&&game!="Endfield")throw new InvalidDataException(game);
  if(!CBGameShader.Supports(key))throw new InvalidDataException("Invalid shader key");
  hashes=File.ReadAllLines(Host+"lock.txt").ToDictionary(s=>s.Substring(66),s=>s.Substring(0,64),StringComparer.Ordinal);
 }
 static string Read(string path)=>File.ReadAllText(path).Replace("\r\n","\n");
 string Locked(string path){
  string src=Read(Host+path);
  if(!hashes.TryGetValue(path,out var expected)||!Digest(src).Equals(expected,StringComparison.OrdinalIgnoreCase))
   throw new InvalidDataException("Host1 校验失败。请在游戏目录中覆盖 "+path);
  // Versioned shared adapter. Check both the immutable host and the opt-in
  // implementation. Its content participates in the generated module ID.
  if(path=="CBStyles/SceneLightV2.cginc"){
   string response=Read("Assets/"+path);
   if(Digest(response)!="691ee51f4004fd5b7bf332f90da038fa448df4c435adc692096771c877519ce2")throw new InvalidDataException("Shared visibility module mismatch");
   return response;
  }
  // Host1 is immutable. Emit only the chosen game from its verified dispatch table.
  if(path==Gen+"Dispatch.cginc"){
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
    graph[path]=Rewrite(path,testEdit==null?body:testEdit(path,body));
   }else if(graph[path]==null)throw new InvalidDataException("Cyclic shader dependency "+path);
   return m.Groups[1].Value+"\"@CB_ROOT@"+path+"\"";
  });
 }
 internal string Bind(string source,bool write=true){
  var shader=Rewrite("",source);
  if(graph.TryGetValue("CBStyles/SceneLightV2.cginc",out var response)&&response.Contains("_CBSceneVisibility"))
   shader=shader.Replace("\"CBSceneResponse\"=\"2\"","\"CBSceneResponse\"=\"2\" \"CBVisibility\"=\"1\"");
  if(!graph.ContainsKey(zen30?"Zenless30.cginc":Gen+key+".cginc"))throw new InvalidDataException("Missing shader module "+key);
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
