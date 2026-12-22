using System;
using System.IO;
using System.Linq;
using System.IO.Compression;
using UnityEditor;
using UnityEngine;
using CharacterBridge;
// Shared by the standalone SDK and the main editor. Do not package transient folders.
internal static class CbReleaseNotices {
 const string Prefix="CharacterBridge-Licenses/";
 const string Pin="112ED77109B856C71471A966F7EFE46FC4F0396D83E7FFA59AE46EC34EEC1155";
 static string Hash(byte[] bytes){
  using(var hash=System.Security.Cryptography.SHA256.Create())
   return BitConverter.ToString(hash.ComputeHash(bytes)).Replace("-","");
 }
 internal static System.Collections.Generic.Dictionary<string,byte[]> Read(){
  string root=Directory.Exists("../AuthorKit/Source")?"../AuthorKit/Source/":"../";
  string dir=root+Prefix;
  var index=File.ReadAllBytes(dir+"SHA256SUMS.txt");
  if(Hash(index)!=Pin)throw new InvalidDataException("License manifest mismatch");
  var files=new System.Collections.Generic.Dictionary<string,byte[]>();
  files.Add(Prefix+"SHA256SUMS.txt",index);
  foreach(var line in System.Text.Encoding.ASCII.GetString(index).Split(new[]{'\n'},StringSplitOptions.RemoveEmptyEntries)){
   var name=line.Substring(66);
   var data=File.ReadAllBytes(dir+name);
   if(!Hash(data).Equals(line.Substring(0,64),StringComparison.OrdinalIgnoreCase))
    throw new InvalidDataException("License mismatch "+name);
   files.Add(Prefix+name,data);
  }
  return files;
 }
 internal static void Verify(string path,System.Collections.Generic.Dictionary<string,byte[]> files){
  using(var zip=ZipFile.OpenRead(path)){
   var entries=zip.Entries.Where(e=>e.FullName.StartsWith(Prefix,StringComparison.OrdinalIgnoreCase)).ToArray();
   if(entries.Length!=files.Count)throw new InvalidDataException("Notice count");
   foreach(var pair in files){
    using(var stream=entries.Single(e=>e.FullName==pair.Key).Open())
    using(var memory=new MemoryStream()){
     stream.CopyTo(memory);
     if(!pair.Value.SequenceEqual(memory.ToArray()))throw new InvalidDataException(pair.Key);
    }
   }
  }
 }
}
public static class PackExporter {
 [Serializable] public class Index {public Record[] manifest;}
 [Serializable] public class Record {public string key;public string[] dependencyKeys;}
 [Serializable] sealed class VoiceManifest {public int version;public VoiceSpec[] voices;}
 [Serializable] sealed class VoiceSpec {public string id,key,label;public bool separateAudio;}
 static void IncludeVoices(string src,string id,Index index){
  if(!File.Exists(src+"Voices.json"))return;
  var spec=JsonUtility.FromJson<VoiceManifest>(File.ReadAllText(src+"Voices.json"));
  if(spec.version!=1||spec.voices==null||spec.voices.Length<1||spec.voices.Length>16)throw new InvalidDataException("Invalid Voices.json");
  var rows=index.manifest.ToList();
  var ids=new System.Collections.Generic.HashSet<string>();
  foreach(var voice in spec.voices){
   if(!System.Text.RegularExpressions.Regex.IsMatch(voice.id??"",@"\A[0-9a-f]{24}\z")||!ids.Add(voice.id)||voice.id==new string('0',24)||
    !System.Text.RegularExpressions.Regex.IsMatch(voice.key??"",@"\A[a-z][a-z0-9]{0,19}\z")||string.IsNullOrWhiteSpace(voice.label)||
    voice.label.Length>48||voice.label.Any(c=>char.IsControl(c)||c=='<'||c=='>'))throw new InvalidDataException("Invalid voice variant");
   string path="voices/cbv_"+id.ToLowerInvariant()+"_"+voice.key;
   string audio=path+"_audio.bundle";
   string key=path+"_voice.bundle";
   if(rows.Any(r=>r.key==key||r.key==audio))throw new InvalidDataException("Duplicate voice key");
   if(voice.separateAudio)rows.Add(new Record{key=audio,dependencyKeys=new string[0]});
   rows.Add(new Record{key=key,dependencyKeys=voice.separateAudio?new[]{audio}:new string[0]});
  }
  index.manifest=rows.ToArray();
 }
 [Serializable] sealed class Registration {public int version=1;public string id;}
 const string Root="../ServerStage/SPT_Runtime/user/mods/";
 static string Mod(string id){
  var folder="../ServerTemplates/"+id;
  if(!Directory.Exists(folder))throw new Exception("Add a role template under "+folder);
  return Path.GetFileName(Directory.GetDirectories(folder).Single());
 }
 public static string AssetPath(string id)=>Root+Mod(id)+"/bundles/"+CharacterAsset.Key(id);
 public static string ActionsPath(string id)=>Root+Mod(id)+"/bundles/"+Library.Key(id);
 public static void StageRole(string id,string source,string moves){
  string mod=Mod(id),src="../ServerTemplates/"+id+"/"+mod+"/",dst=Root+mod+"/";
  var text=File.ReadAllText(src+"bundles.json");
  var index=JsonUtility.FromJson<Index>(text);
  var key=CharacterAsset.Key(id);
  if(index.manifest==null||index.manifest.Any(x=>x.key.StartsWith("characterbridge/")))throw new Exception("Expected clean role template "+id);
  IncludeVoices(src,id,index);
  foreach(var row in index.manifest)
   if(row.key.Contains("..")||Path.IsPathRooted(row.key)||!File.Exists(src+"bundles/"+row.key))throw new Exception("Missing host asset "+row.key);
  foreach(var file in Directory.GetFiles(src,"*",SearchOption.AllDirectories)){
   var rel=file.Substring(src.Length).Replace('\\','/');
   if(rel=="bundles.json"||!Include(id,rel))continue;
   Directory.CreateDirectory(Path.GetDirectoryName(dst+rel));File.Copy(file,dst+rel,true);
  }
  index.manifest=index.manifest.Concat(new[]{new Record{key=key,dependencyKeys=new string[0]},new Record{key=Library.Key(id),dependencyKeys=new string[0]}}).Where(x=>moves!=null||x.key!=Library.Key(id)).ToArray();
  Directory.CreateDirectory(Path.GetDirectoryName(AssetPath(id)));
  File.Copy(source,AssetPath(id),true);
  if(moves!=null){Directory.CreateDirectory(Path.GetDirectoryName(ActionsPath(id)));File.Copy(moves,ActionsPath(id),true);}
  File.WriteAllText(dst+"bundles.json",JsonUtility.ToJson(index,true));
  Debug.Log("PF SERVER "+mod+" key="+key+" entries="+index.manifest.Length);
 }
 public static void Export(CharacterRecipe r,bool modelOnly=false){
  if(!r||EditorApplication.isPlayingOrWillChangePlaymode||EditorApplication.isCompiling)return;
  var name=r.rig.id;
  string target=EditorUtility.SaveFilePanel("导出角色安装包","",name+(modelOnly?"-ModelOnly":"-Server"),"zip");
  if(string.IsNullOrEmpty(target))return;
  if(modelOnly)BuildBridge.ModelOnly();else BuildBridge.Run();WriteZip(name,target,modelOnly);Debug.Log("角色包已生成 "+target);
 }
 static bool Include(string id,string rel){
  if(rel.Contains("..")||rel.Contains(":")||Path.IsPathRooted(rel))throw new InvalidDataException("Bad template path");
  if(rel.EndsWith(".dll",StringComparison.OrdinalIgnoreCase))return false;
  return rel=="Voices.json"||rel=="bundles.json"||rel.StartsWith("db/")&&rel.EndsWith(".json")||
   rel.StartsWith("bundles/")&&rel.EndsWith(".bundle")||rel.EndsWith(".txt")||rel.EndsWith(".md");
 }
 // Never accept executable input from templates, role data, or the game installation.
 static System.Collections.Generic.Dictionary<string,byte[]> ExtensionFiles(string id){
  var result=new System.Collections.Generic.Dictionary<string,byte[]>();
  var registered=File.ReadAllLines("../Tools/RoleExtensions.txt");
  if(!registered.Contains(id,StringComparer.OrdinalIgnoreCase))return result;
  if(!registered.Contains(id))throw new InvalidDataException("Wrong extension ID case: "+id);
  string name="LocalRole."+id;
  string dll="../../RolePacks/"+id+"/bin/Release/netstandard2.1/"+name+".dll";
  if(!File.Exists(dll)||System.Reflection.AssemblyName.GetAssemblyName(Path.GetFullPath(dll)).Name!=name)
   throw new InvalidDataException("Build the matching extension first: ./Build.ps1 -WithRoles ("+id+")");
  string folder="BepInEx/plugins/CharacterBridgeRoles/"+id+"/";
  result.Add(folder+name+".dll",File.ReadAllBytes(dll));
  result.Add(folder+"LICENSE.md",File.ReadAllBytes("../../RolePacks/LICENSE.md"));
  return result;
 }
 static void CheckId(string id){
  if(!System.Text.RegularExpressions.Regex.IsMatch(id,@"\A[A-Za-z][A-Za-z0-9]{1,29}\z"))throw new ArgumentException("ID");
 }
 public static void WriteZip(string id,string target,bool modelOnly=false){
  CheckId(id);
  string mod=Mod(id),src="../ServerTemplates/"+id+"/"+mod+"/",dst=Root+mod+"/";
  var files=Directory.GetFiles(src,"*",SearchOption.AllDirectories).Select(x=>x.Substring(src.Length).Replace('\\','/'))
   .Concat(new[]{"bundles/"+CharacterAsset.Key(id),"bundles/"+Library.Key(id)});
  WriteArchive(id,target,modelOnly,dst,files);
 }
 // Batch export from an existing shared-server Roles directory without rebuilding model assets.
 public static void PackageRoles(){
  var args=Environment.GetCommandLineArgs();
  string Arg(string key){
   int i=Array.IndexOf(args,key);
   if(i<0||i+1>=args.Length)throw new ArgumentException(key);
   return args[i+1];
  }
  string source=Arg("-cbRoles"),output=Arg("-cbOutput");
  foreach(var id in Arg("-cbIds").Split(',')){
   CheckId(id);
   string dst=Path.Combine(source,id)+Path.DirectorySeparatorChar;
   var registration=JsonUtility.FromJson<Registration>(File.ReadAllText(dst+"CharacterBridge.Server.json"));
   if(registration.version!=1||registration.id!=id)throw new InvalidDataException("Wrong registration: "+id);
   var files=Directory.GetFiles(dst,"*",SearchOption.AllDirectories).Select(x=>x.Substring(dst.Length).Replace('\\','/'));
   WriteArchive(id,Path.Combine(output,id+".zip"),false,dst,files);
   Debug.Log("ROLE PACKAGE PASS "+id);
  }
 }
 static void WriteArchive(string id,string target,bool modelOnly,string dst,System.Collections.Generic.IEnumerable<string> files){
  string tmp=target+"."+Guid.NewGuid().ToString("N")+".tmp";
  var notices=CbReleaseNotices.Read();
  var extension=ExtensionFiles(id);
  try{
   using(var archive=ZipFile.Open(tmp,ZipArchiveMode.Create)){
    foreach(var file in notices)
     using(var stream=archive.CreateEntry(file.Key).Open())stream.Write(file.Value,0,file.Value.Length);
    foreach(var file in extension)
     using(var stream=archive.CreateEntry(file.Key).Open())stream.Write(file.Value,0,file.Value.Length);
    string root="SPT_Runtime/user/mods/"+"CharacterBridge.Server/Roles/"+id+"/";
    {
     using(var writer=new StreamWriter(archive.CreateEntry(root+"CharacterBridge.Server.json").Open()))
      writer.Write(JsonUtility.ToJson(new Registration{id=id},true));
    }
    foreach(var rel in files){
     if(!Include(id,rel))continue;
     string entry=root+rel;
     if(modelOnly&&rel=="bundles/"+Library.Key(id))continue;
     if(modelOnly&&rel=="bundles.json"){
      var manifest=JsonUtility.FromJson<Index>(File.ReadAllText(dst+rel));
      manifest.manifest=manifest.manifest.Where(row=>row.key!=Library.Key(id)).ToArray();
      using(var writer=new StreamWriter(archive.CreateEntry(entry).Open()))writer.Write(JsonUtility.ToJson(manifest,true));
     }else archive.CreateEntryFromFile(dst+rel,entry,System.IO.Compression.CompressionLevel.Optimal);
    }
   }
   CbReleaseNotices.Verify(tmp,notices);
   using(var zip=ZipFile.OpenRead(tmp)){
    foreach(var pair in extension){
     using(var stream=zip.Entries.Single(e=>e.FullName==pair.Key).Open())
     using(var memory=new MemoryStream()){
      stream.CopyTo(memory);
      if(!pair.Value.SequenceEqual(memory.ToArray()))throw new InvalidDataException(pair.Key);
     }
    }
   }
   try{if(File.Exists(target))File.Replace(tmp,target,null);else File.Move(tmp,target);}
   catch(IOException) when(File.Exists(target)&&File.Exists(tmp)){
    string alternate=Path.ChangeExtension(target,"."+Guid.NewGuid().ToString("N")+".zip");
    File.Move(tmp,alternate);
    throw new IOException("Target busy. New output preserved at "+alternate);
   }
  }finally{if(File.Exists(tmp))File.Delete(tmp);}
 }
 public static void Test(){
  Directory.CreateDirectory("../Research060");
  var id=Path.GetFileNameWithoutExtension(Directory.GetFiles("../Profiles","*.json").Single());
  WriteZip(id,"../Research060/"+id+"-Server.zip");ToonPreview.Check();
 }
}
