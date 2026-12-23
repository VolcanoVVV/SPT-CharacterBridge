using System;
using System.IO;
#if CB_IL2CPP
using System.Text.Json;
#else
using UnityEngine;
#endif
namespace CharacterBridge {
// The account comes from the local backend session, never the model in view.
internal static class AccountWheelStore {
 public static string PathFor(string config,string account){
  if(string.IsNullOrEmpty(account)||account=="0"||account.Length>64)return null;
  foreach(char c in account)if(!(c>='0'&&c<='9'||c>='a'&&c<='z'||c>='A'&&c<='Z'||c=='-'||c=='_'))return null;
  return Path.Combine(config,"CharacterBridge","accounts","aid-"+account,"wheel.json");
 }
 public static WheelLayout Open(string file,Emote[] moves){
  if(!File.Exists(file)){
   var first=WheelLayout.Initial(moves);
   Write(file,first,false);
   return first;
  }
  // Missing fields must not inherit a valid, empty wheel from field initializers.
#if CB_IL2CPP
  using var document=JsonDocument.Parse(File.ReadAllText(file));
  var root=document.RootElement;
  if(root.ValueKind!=JsonValueKind.Object||!root.TryGetProperty("page",out _)||!root.TryGetProperty("slots",out _))
   throw new InvalidDataException("Incomplete account wheel, original preserved");
  var saved=root.Deserialize<WheelLayout>(Json);
#else
  var saved=new WheelLayout{page=-1,slots=null};
  JsonUtility.FromJsonOverwrite(File.ReadAllText(file),saved);
#endif
  if(saved==null||!saved.Valid)throw new InvalidDataException("Invalid account wheel, original preserved");
  return saved;
 }
#if CB_IL2CPP
 static readonly JsonSerializerOptions Json=new(){IncludeFields=true,IgnoreReadOnlyProperties=true,WriteIndented=true};
#endif
 public static void Write(string file,WheelLayout layout,bool replace=true){
  if(!layout.Valid)throw new InvalidDataException("Invalid wheel layout");
  Directory.CreateDirectory(Path.GetDirectoryName(file));
  string tmp=file+"."+Guid.NewGuid().ToString("N")+".tmp";
  try{
#if CB_IL2CPP
   File.WriteAllText(tmp,JsonSerializer.Serialize(layout,Json));
#else
   File.WriteAllText(tmp,JsonUtility.ToJson(layout,true));
#endif
   if(replace&&File.Exists(file))File.Replace(tmp,file,file+".bak");
   else File.Move(tmp,file);
  }finally{if(File.Exists(tmp))File.Delete(tmp);}
 }
}
}
