using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
[assembly:InternalsVisibleTo("CharacterBridge")]
[assembly:InternalsVisibleTo("CompatibilityTests")]
[assembly:InternalsVisibleTo("ClientLifecycleTests")]

namespace CharacterBridge.API {
 // V1 is main-thread only. No Unity objects, mutable profiles or renderer internals cross this boundary.
 public sealed class RoleInfo {
  public string Id {get;}
  public string Label {get;}
  public string Version {get;}
  public int PackageFormat {get;}
  public int RenderApi {get;}
  public IReadOnlyList<string> Controls {get;}
  internal RoleInfo(string id,string label,string version,int format,int renderApi,string[] controls){
   Id=id;Label=label;Version=version;PackageFormat=format;RenderApi=renderApi;
   Controls=Array.AsReadOnly((string[])controls.Clone());
  }
 }
 public static class Workshop {
  public const int Contract=1;
  sealed class Binding {
   internal RoleInfo Info;
   internal Func<string,float?> Read;
   internal Func<string,float,bool> Write;
  }
  static readonly Dictionary<string,Binding> roles=new Dictionary<string,Binding>(StringComparer.OrdinalIgnoreCase);
  public static event Action<RoleInfo> Loaded;
  public static event Action<string> Unloaded;
  public static RoleInfo[] ListRoles()=>roles.Values.Select(x=>x.Info).OrderBy(x=>x.Id,StringComparer.Ordinal).ToArray();
  public static bool TryRead(string role,string control,out float value){
   value=0;
   if(role==null||control==null||!roles.TryGetValue(role,out var b))return false;
   float? v=b.Read(control);if(!v.HasValue)return false;
   value=v.Value;return true;
  }
  public static bool TryWrite(string role,string control,float value){
   return role!=null&&control!=null&&!float.IsNaN(value)&&!float.IsInfinity(value)&&
    roles.TryGetValue(role,out var b)&&b.Write(control,value);
  }
  internal static Action<string> Report;
  static void Notify<T>(Action<T> handlers,T value){
   if(handlers==null)return;
   foreach(Action<T> callback in handlers.GetInvocationList()){
    try{callback(value);}catch(Exception ex){Foundation.Fault("CB301 工坊回调失败 "+ex.GetType().Name);}
   }
  }
  internal static void Attach(RoleInfo info,Func<string,float?> read,Func<string,float,bool> write){
   roles.Add(info.Id,new Binding{Info=info,Read=read,Write=write});
   Notify(Loaded,info);
  }
  internal static void Clear(){
   var ids=roles.Keys.ToArray();roles.Clear();
   foreach(var id in ids)Notify(Unloaded,id);
   Report=null;
  }
 }
}
