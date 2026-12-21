using System;
using System.IO;
using System.Linq;
using System.IO.Compression;
using UnityEditor;
using UnityEngine;
using com.volcano.characterbridge;
// Shared by the standalone SDK and the main editor. Do not package transient folders.
internal static class CbReleaseNotices {
 const string Prefix="CharacterBridge-Licenses/";
 const string Pin="F4AD07CFD7C1758D0651653D65C930F90D86C89F7D3B4E2686DD76F933DAE9CB";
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
 const string Root="../ServerStage/SPT_Runtime/user/mods/";
 static string Mod(string id){
  var folder="../ServerTemplates/"+id;
  if(!Directory.Exists(folder))throw new Exception("Add a WTT template under "+folder);
  return Path.GetFileName(Directory.GetDirectories(folder).Single());
 }
 public static string AssetPath(string id)=>Root+Mod(id)+"/bundles/"+CharacterAsset.Key(id);
 public static string ActionsPath(string id)=>Root+Mod(id)+"/bundles/"+Library.Key(id);
 public static void StageRole(string id,string source,string moves){
  string mod=Mod(id),src="../ServerTemplates/"+id+"/"+mod+"/",dst=Root+mod+"/";
  var text=File.ReadAllText(src+"bundles.json");
  var index=JsonUtility.FromJson<Index>(text);
  var key=CharacterAsset.Key(id);
  if(index.manifest==null||index.manifest.Any(x=>x.key.StartsWith("characterbridge/"))||!Directory.GetFiles(src,"*.dll").Any())throw new Exception("Expected clean WTT template "+id);
  foreach(var row in index.manifest)
   if(row.key.Contains("..")||Path.IsPathRooted(row.key)||!File.Exists(src+"bundles/"+row.key))throw new Exception("Missing host asset "+row.key);
  foreach(var file in Directory.GetFiles(src,"*",SearchOption.AllDirectories)){
   var rel=file.Substring(src.Length).Replace('\\','/');
   if(rel=="bundles.json")continue;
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
  string target=EditorUtility.SaveFilePanel("导出 WTT 服务端角色包","",name+(modelOnly?"-ModelOnly":"-WTT"),"zip");
  if(string.IsNullOrEmpty(target))return;
  if(modelOnly)BuildBridge.ModelOnly();else BuildBridge.Run();WriteZip(name,target,modelOnly);Debug.Log("角色包已生成 "+target);
 }
 public static void WriteZip(string id,string target,bool modelOnly=false){
  if(!System.Text.RegularExpressions.Regex.IsMatch(id,"^[a-zA-Z0-9]+$"))throw new ArgumentException("ID");
  string tmp=target+"."+Guid.NewGuid().ToString("N")+".tmp";
  string mod=Mod(id),src="../ServerTemplates/"+id+"/"+mod+"/",dst=Root+mod+"/";
  var notices=CbReleaseNotices.Read();
  try{
   using(var archive=ZipFile.Open(tmp,ZipArchiveMode.Create)){
    foreach(var file in notices)
     using(var stream=archive.CreateEntry(file.Key).Open())stream.Write(file.Value,0,file.Value.Length);
    foreach(var rel in Directory.GetFiles(src,"*",SearchOption.AllDirectories).Select(x=>x.Substring(src.Length).Replace('\\','/')).Concat(new[]{"bundles/"+CharacterAsset.Key(id),"bundles/"+Library.Key(id)})){
     string entry="SPT_Runtime/user/mods/"+mod+"/"+rel;
     if(modelOnly&&rel=="bundles/"+Library.Key(id))continue;
     if(modelOnly&&rel=="bundles.json"){
      var manifest=JsonUtility.FromJson<Index>(File.ReadAllText(dst+rel));
      manifest.manifest=manifest.manifest.Where(row=>row.key!=Library.Key(id)).ToArray();
      using(var writer=new StreamWriter(archive.CreateEntry(entry).Open()))writer.Write(JsonUtility.ToJson(manifest,true));
     }else archive.CreateEntryFromFile(dst+rel,entry,System.IO.Compression.CompressionLevel.Optimal);
    }
   }
   CbReleaseNotices.Verify(tmp,notices);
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
  WriteZip(id,"../Research060/"+id+"-WTT.zip");ToonPreview.Check();
 }
}
