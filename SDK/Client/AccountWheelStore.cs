using System;
using System.IO;
using UnityEngine;
namespace com.volcano.characterbridge {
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
  var saved=new WheelLayout{page=-1,slots=null};
  JsonUtility.FromJsonOverwrite(File.ReadAllText(file),saved);
  if(!saved.Valid)throw new InvalidDataException("Invalid account wheel, original preserved");
  return saved;
 }
 public static void Write(string file,WheelLayout layout,bool replace=true){
  if(!layout.Valid)throw new InvalidDataException("Invalid wheel layout");
  Directory.CreateDirectory(Path.GetDirectoryName(file));
  string tmp=file+"."+Guid.NewGuid().ToString("N")+".tmp";
  try{
   File.WriteAllText(tmp,JsonUtility.ToJson(layout,true));
   if(replace&&File.Exists(file))File.Replace(tmp,file,file+".bak");
   else File.Move(tmp,file);
  }finally{if(File.Exists(tmp))File.Delete(tmp);}
 }
}
}
