using System;
using System.Collections.Generic;
using System.IO;
using SPTushonka.Custom.Models;
using SPTushonka.Custom.Utils;

namespace CharacterBridge {
 // Do not resolve unrelated SPT bundles. Materialize paths only for accepted keys.
 internal sealed class SptContent {
  public static readonly SptContent Index=new SptContent();
  public bool IsEmpty=>BundleManager.Bundles.IsEmpty;
  public int Count=>BundleManager.Bundles.Count;
  public IEnumerable<string> Keys=>BundleManager.Bundles.Keys;
  public IEnumerable<Entry> Rows(){
   foreach(var kv in BundleManager.Bundles)yield return new Entry(kv.Key,kv.Value);
  }
  public bool TryGet(string key,out Entry row){
   bool ok=BundleManager.Bundles.TryGetValue(key,out var value);
   row=new Entry(key,value);
   return ok;
  }
  public readonly struct Entry{
   readonly BundleItem item;
   public readonly string Key;
   public uint Crc=>unchecked((uint)item.Crc);
   public Entry(string key,BundleItem value){Key=key;item=value;}
   public string Path(){
    if(item.FileName!=Key)throw new InvalidDataException("Mismatched bundle key");
    return Resolve(BepInEx.Paths.GameRootPath,BundleManager.GetBundleFilePath(item));
   }
  }
  internal static string Resolve(string game,string relative){
   var root=Path.GetFullPath(Path.Combine(game,"SPT_Runtime","user"))+Path.DirectorySeparatorChar;
   var path=Path.GetFullPath(Path.Combine(game,relative));
   if(!path.StartsWith(root+"mods"+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase)&&
      !path.StartsWith(root+"cache"+Path.DirectorySeparatorChar+"bundles"+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))
    throw new InvalidDataException("Outside SPT mods or bundle cache");
   for(string cursor=path;cursor!=null&&cursor.Length>=root.Length-1;cursor=Path.GetDirectoryName(cursor)){
    if((File.Exists(cursor)||Directory.Exists(cursor))&&(File.GetAttributes(cursor)&FileAttributes.ReparsePoint)!=0)
     throw new InvalidDataException("Linked bundle path");
   }
   return path;
  }
 }
}
