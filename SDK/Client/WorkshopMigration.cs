using System;
using System.Globalization;
using System.Collections.Generic;
using System.IO;
namespace CharacterBridge {
 // One binding pass, one parse per config file. Do not retain player settings
 // in the live role or cache stale values across config reloads.
 internal sealed class PreviousSettings {
  readonly Dictionary<string,Dictionary<(string section,string key),string>> files=
   new Dictionary<string,Dictionary<(string,string),string>>(StringComparer.OrdinalIgnoreCase);
  internal int Reads {get;private set;}
  internal string Read(string path,string section,string key){
   if(!files.TryGetValue(path,out var values)){
    values=new Dictionary<(string,string),string>();
    files.Add(path,values);
    if(!File.Exists(path))return null;
    Reads++;
    try{
     string area=null;
     foreach(string line in File.ReadLines(path)){
      var text=line.Trim();
      if(text.Length==0||text[0]=='#')continue;
      if(text[0]=='['){
       area=text.Length>2&&text[text.Length-1]==']'?text.Substring(1,text.Length-2):null;
       continue;
      }
      if(area==null)continue;
      int cut=text.IndexOf('=');
      if(cut<=0)continue;
      var id=(area,text.Substring(0,cut).Trim());
      if(!values.ContainsKey(id))values.Add(id,text.Substring(cut+1).Trim());
     }
    }catch(IOException){values.Clear();}
     catch(UnauthorizedAccessException){values.Clear();}
   }
   return values.TryGetValue((section,key),out var value)?value:null;
  }
 }
 internal static class WorkshopMigration {
  // Bind will load the existing new key. Never change its default to an old value.
  internal static float Value(string current,string previous,float fallback,float min,float max){
   if(current!=null||!float.TryParse(previous,NumberStyles.Float,CultureInfo.InvariantCulture,out float v)||
      float.IsInfinity(v)||float.IsNaN(v))return fallback;
   return Math.Max(min,Math.Min(max,v));
  }
 }
}
