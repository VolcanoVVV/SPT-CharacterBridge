using System;
using System.Linq;
using System.Collections.Generic;
using BepInEx.Configuration;
namespace CharacterBridge {
#if CB_IL2CPP
internal sealed partial class WorkshopRuntime {
#else
public sealed partial class Plugin {
#endif
 internal static int ControlVersion;
 int boundRevision=-1,boundPacks=-1;
 readonly Dictionary<API.Foundation.Control,Action> controlBindings=new Dictionary<API.Foundation.Control,Action>();
 void ReleaseControls(){
  foreach(var retire in controlBindings.Values)retire();
  controlBindings.Clear();
 }
 void SyncControls(){
  if(boundRevision==API.Foundation.Revision&&boundPacks==packs.Count)return;
  boundRevision=API.Foundation.Revision;boundPacks=packs.Count;
  foreach(var old in controlBindings.Keys.Where(x=>x.Changed==null).ToArray()){
   controlBindings[old]();controlBindings.Remove(old);
  }
  foreach(var item in API.Foundation.Controls.Values.ToArray()){
   if(item.Changed==null||controlBindings.ContainsKey(item))continue;
#if CB_IL2CPP
   if(!packs.TryGetValue(item.Role,out var label))continue;
   try{
    var attr=new ConfigurationManagerAttributes{Category=label,DispName=item.Group+"●"+item.Title,Order=-20};
#else
   var pack=packs.FirstOrDefault(x=>string.Equals(item.Role,x.p.id,StringComparison.OrdinalIgnoreCase));
   if(pack==null)continue;
   try{
    var attr=new ConfigurationManagerAttributes{Category=pack.p.art.role?.label??pack.p.id,DispName=item.Group+"●"+item.Title,Order=-20};
#endif
    if(item.Initial is float number)BindControl(item,attr,number,new AcceptableValueRange<float>(item.Min,item.Max));
    else if(item.Initial is string choice)BindControl(item,attr,choice,new AcceptableValueList<string>(item.Choices));
    else BindControl(item,attr,(bool)item.Initial,null);
   }catch(Exception ex){item.Dispose();API.Foundation.Fault("CB803 "+item.Id+" 控件绑定失败 "+ex.GetType().Name);}
  }
 }
 void BindControl<T>(API.Foundation.Control item,ConfigurationManagerAttributes attr,T initial,AcceptableValueBase range){
  var entry=Config.Bind("Extension."+item.Role,item.Key,initial,new ConfigDescription(item.Title,range,attr));
  var meta=entry.Description.Tags.OfType<ConfigurationManagerAttributes>().Single();
  // Persistent keys retain their original type, default and limits until restart.
  var old=entry.Description.AcceptableValues;
  if(!Equals(entry.DefaultValue,initial)||
     (old is AcceptableValueRange<float> f&&(f.MinValue!=item.Min||f.MaxValue!=item.Max))||
     (old is AcceptableValueList<string> s&&!s.AcceptableValues.SequenceEqual(item.Choices)))
   throw new InvalidOperationException("控件定义已改变，请使用新键");
  meta.retired=false;meta.Category=attr.Category;meta.DispName=attr.DispName;
  EventHandler handler=(sender,args)=>item.Apply(entry.Value);
  entry.SettingChanged+=handler;
  controlBindings.Add(item,()=>{entry.SettingChanged-=handler;meta.retired=true;ControlVersion++;});
  ControlVersion++;item.Apply(entry.Value);
 }
}
}
