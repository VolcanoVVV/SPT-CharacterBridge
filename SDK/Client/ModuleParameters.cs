using System;
using System.Globalization;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Configuration;
#if CB_IL2CPP
using System.Text.Json;
#else
using Newtonsoft.Json;
#endif

namespace CharacterBridge {
#if CB_IL2CPP
internal sealed partial class WorkshopRuntime {
 internal sealed partial class RoleBindings {
#else
public sealed partial class Plugin {
 sealed partial class RoleBindings {
#endif
#pragma warning disable 0649
  sealed class Spec {
   public string id,name,group,description,legacyFile,legacySection,legacyKey;
   public float min,max,value;
   public bool percent;
  }
  sealed class LocalSpec { public int version; public Spec[] controls; }
#pragma warning restore 0649
  readonly List<(string id,ConfigEntry<float> entry)> moduleSlots=new List<(string,ConfigEntry<float>)>();
  RoleModule module;

  static string Previous(string path,string section,string key){
   if(!File.Exists(path))return null;
   bool active=false;
   foreach(string line in File.ReadLines(path)){
    var x=line.Trim();
    if(x.Length==0||x[0]=='#')continue;
    if(x[0]=='['){active=x=="["+section+"]";continue;}
    int cut=x.IndexOf('=');
    if(active&&cut>0&&x.Substring(0,cut).Trim()==key)return x.Substring(cut+1).Trim();
   }
   return null;
  }
  void BindModule(ConfigFile cfg,string id,string title){
   module=RoleModule.Find(id);
   if(module==null)return;
   try{
    var json=module.LocalParameters;
    if(string.IsNullOrEmpty(json))return;
    if(json.Length>16384)throw new InvalidDataException("module parameter size");
#if CB_IL2CPP
    var doc=JsonSerializer.Deserialize<LocalSpec>(json,new JsonSerializerOptions{IncludeFields=true,MaxDepth=6});
#else
    using var reader=new StringReader(json);
    var doc=JsonSerializer.Create(new JsonSerializerSettings{
     TypeNameHandling=TypeNameHandling.None,MetadataPropertyHandling=MetadataPropertyHandling.Ignore,
     MaxDepth=6,CheckAdditionalContent=true
    }).Deserialize(reader,typeof(LocalSpec)) as LocalSpec;
#endif
    if(doc?.version!=1||doc.controls==null||doc.controls.Length>32)throw new InvalidDataException("module control schema");
    var ids=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    foreach(var s in doc.controls){
     if(s==null||string.IsNullOrEmpty(s.id)||s.id.Length>48||!s.id.All(x=>char.IsLetterOrDigit(x)||x=='_')||!ids.Add(s.id)
       ||string.IsNullOrWhiteSpace(s.name)||string.IsNullOrWhiteSpace(s.group)||!(s.min>=-10000&&s.min<s.max&&s.max<=10000&&s.value>=s.min&&s.value<=s.max))
      throw new InvalidDataException("invalid module control");
     if(s.legacyFile!=null&&(s.legacyFile!=Path.GetFileName(s.legacyFile)||!s.legacyFile.EndsWith(".cfg",StringComparison.OrdinalIgnoreCase)))
      throw new InvalidDataException("invalid old config name");
    }
    string section="Physics."+id;
    int order=-70;
    foreach(var s in doc.controls){
     string old=null;
     if(s.legacyFile!=null&&Previous(cfg.ConfigFilePath,section,s.id)==null)
      old=Previous(Path.Combine(Path.GetDirectoryName(cfg.ConfigFilePath),s.legacyFile),s.legacySection,s.legacyKey);
     var attr=new ConfigurationManagerAttributes{Category=title,DispName=s.group+"●"+s.name,Order=order--,ShowRangeAsPercent=s.percent};
     var e=cfg.Bind(section,s.id,s.value,new ConfigDescription(s.description??s.name,new AcceptableValueRange<float>(s.min,s.max),attr));
     if(float.TryParse(old,NumberStyles.Float,CultureInfo.InvariantCulture,out float v)&&v>=s.min&&v<=s.max)e.Value=v;
#if !CB_IL2CPP
     e.SettingChanged+=(_,__)=>changed=true;
#endif
     moduleSlots.Add((s.id,e));
    }
   }catch(Exception error){
    UnityEngine.Debug.LogWarning("CharacterBridge local controls "+id+": "+error.Message);
   }
  }
  void SyncModule(){
   foreach(var slot in moduleSlots){
    float value=slot.entry.Value;
    module.SetParameter(slot.id,float.IsNaN(value)||float.IsInfinity(value)?(float)slot.entry.DefaultValue:value);
   }
  }
 }
}
}
