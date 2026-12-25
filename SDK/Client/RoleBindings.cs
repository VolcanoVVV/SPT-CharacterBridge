using System;
using System.Linq;
using BepInEx.Configuration;
using UnityEngine;

namespace CharacterBridge {
#if CB_IL2CPP
internal sealed partial class WorkshopRuntime {
 internal sealed partial class RoleBindings {
#else
public sealed partial class Plugin {
 // Display metadata is separate from persistent BepInEx keys.
 internal sealed class ConfigurationManagerAttributes {
  public bool? Browsable=false;
  public bool HideDefaultButton,retired;
  public Action ClearFace;
  public Action<ConfigEntryBase> CustomDrawer;
  public string Category,DispName;
  public int Order;
  public bool? ShowRangeAsPercent,IsAdvanced;
 }
 internal ConfigEntry<T> General<T>(string section,string key,T initial,string help)
  =>General(section,key,initial,new ConfigDescription(help));
 internal ConfigEntry<T> General<T>(string section,string key,T initial,ConfigDescription desc){
  return Config.Bind(section,key,initial,RoleBindings.GeneralDescription(section,key,desc));
 }
 sealed partial class RoleBindings {
#endif
  public static ConfigDescription GeneralDescription(string section,string key,ConfigDescription desc){
   var attr=new ConfigurationManagerAttributes{
    Category="通用设置",
    DispName=section=="General"?"基础●启用角色替换":section+"●"+key,
    IsAdvanced=desc.Tags.OfType<ConfigurationManagerAttributes>().FirstOrDefault()?.IsAdvanced
   };
   return new ConfigDescription(desc.Description,desc.AcceptableValues,attr);
  }
  readonly ConfigEntry<float> outline,ears,tail,blink;
  public void ApplyIdle(Presentation view){
   view.AmbientRotation=AmbientRotation;
   if(ears==null)return;
   view.EarGain=ears.Value;view.TailGain=tail.Value;view.BlinkGain=blink.Value;
  }
  readonly RoleSettings.SoftSlider[] soft;
  readonly ConfigEntry<float>[] softEntries;
  readonly ConfigEntry<float> response,frequency,damping,threshold,acceleration,travel;
  readonly RoleControl[] inputs;
  readonly ConfigEntry<float>[] entries;
  readonly PmxPerformance performance;
  readonly ConfigEntry<float>[] stage;
#if !CB_IL2CPP
  volatile bool changed=true;
#endif
  public float AmbientRotation {get;private set;}=1f;
  public float EyeMotion {get;private set;}=1f;
  public RoleBindings(ConfigFile cfg,string id,RoleSettings role):this(cfg,id,role,null){}
  public RoleBindings(ConfigFile cfg,string id,RoleSettings role,Mesh mesh){
   inputs=role?.controls??Array.Empty<RoleControl>();
   entries=new ConfigEntry<float>[inputs.Length];
   soft=role?.soft??Array.Empty<RoleSettings.SoftSlider>();
   softEntries=new ConfigEntry<float>[soft.Length];
   BindSize(cfg,id,role?.label??id);
#if !CB_IL2CPP
   BindEquipment(cfg,id,role?.label??id);
   BindHands(cfg,id,role?.label??id);
#endif
   if(role==null)return;
   BindEyeTiming(cfg,id,role);
   string title=role.label;
   ConfigEntry<float> Slider(string section,string key,string name,string group,string description,float value,float min,float max,bool percent,int order){
    var attr=new ConfigurationManagerAttributes{Category=title,DispName=group+"●"+name,Order=order,ShowRangeAsPercent=percent};
    var entry=cfg.Bind(section,key,value,new ConfigDescription(description,new AcceptableValueRange<float>(min,max),attr));
#if !CB_IL2CPP
    entry.SettingChanged+=(_,__)=>changed=true;
#endif
    return entry;
   }
   var previous=new PreviousSettings();
   BindModule(cfg,id,title,previous);
   performance=role.performance;
   if(performance!=null){
    stage=new ConfigEntry<float>[performance.sliders.Length];
    for(int i=0;i<stage.Length;i++){
     var s=performance.sliders[i];
     stage[i]=Slider("Performance."+id,s.id,s.name,s.group,s.name,s.value,s.min,s.max,false,-110-i);
    }
   }
   BindFace(cfg,id,role,mesh);
   for(int i=0;i<soft.Length;i++){
    var s=soft[i];
    var tuning=s.spring;
    float max=tuning!=null?RoleSettings.SpringControls.MaxGain:s.max;
    softEntries[i]=Slider("Role."+id,s.id,s.name,"物理",$"0 关闭，1 为基础倍率，最大 {max} 倍。高倍率供调试，可能造成衣物穿插。",s.value,0,max,false,-10-i);
    if(tuning==null)continue;
    ConfigEntry<float> Tune(string key,string name,string help,float initial,float min,float limit,int order)
     =>Slider(tuning.section+"."+id,key,name,tuning.label,help,initial,min,limit,false,order);
    response=Tune("response","惯性响应","身体加速度传到弹簧的倍率。1 为原始响应，0 关闭。轻微动作不明显时可提高。",tuning.response,0,12,-30);
    frequency=Tune("frequency","回弹频率","单位 Hz。越低越柔软，越高回弹越快。",tuning.frequency,.5f,12,-31);
    damping=Tune("damping","阻尼比","越低余震越长，1 为临界阻尼。",tuning.damping,.03f,1.6f,-32);
    threshold=Tune("threshold","触发阈值","忽略低于该值的垂直加速度，单位 m/s²。0 最灵敏，静止抖动时可提高。",tuning.threshold,0,10,-33);
    acceleration=Tune("acceleration","加速度上限","单位 m/s²。限制急停和落地的冲击。0 关闭，过高会放大瞬移和帧抖动。",tuning.acceleration,0,200,-34);
    travel=Tune("travelMM","最大单向位移","按模型形变标称值计算，单位毫米。正反方向分别限幅，0 关闭。",tuning.travelMM,0,192,-35);
   }
   if(role.idle!=null){
    string key="Idle."+id;
    ears=Slider(key,"ears","耳朵抖动幅度","待机","0 关闭，1 默认，最大 3 倍。",1,0,3,false,3);
    tail=Slider(key,"tail","尾巴摆动幅度","待机","控制主动摆尾。0 关闭，1 默认，最大 4 倍。移动惯性单独保留。",1,0,4,false,2);
    blink=Slider(key,"blink","眨眼闭合度","待机","0 关闭，1 完全闭合。只影响自动眨眼。",1,0,1,false,1);
   }
   float Migrate(string section,string key,string oldSection,string oldKey,float initial,float min,float max){
    if(string.IsNullOrEmpty(oldSection))return initial;
    var current=previous.Read(cfg.ConfigFilePath,section,key);
    return current==null?WorkshopMigration.Value(null,previous.Read(cfg.ConfigFilePath,oldSection,oldKey),initial,min,max):initial;
   }
   var line=role.outline;
   if(line!=null){
    var saved=Migrate("Outline."+id,"width","渲染",role.label+"描边宽度",line.width,0,line.maximum);
    outline=Slider("Outline."+id,"width","描边宽度","轮廓","完整角色的外轮廓宽度，0 关闭。",line.width,0,line.maximum,false,0);
    if(saved!=line.width)outline.Value=saved;
   }
   for(int i=0;i<inputs.Length;i++){
    var c=inputs[i];
    float initial=Migrate("Role."+id,c.id,c.legacySection,role.label+c.name,c.value,c.min,c.max);
    entries[i]=Slider("Role."+id,c.id,c.name,c.group,c.description??c.name,c.value,c.min,c.max,c.percent,i);
    if(initial!=c.value)entries[i].Value=initial;
   }
  }
  public void Expose(Profile p){
   // The workshop survives a view. Never retain its face, mesh or materials.
   var names=Array.ConvertAll(inputs,x=>x.id);
   var controls=entries;
   int Find(string key)=>Array.IndexOf(names,key);
   float? Read(string key){int i=Find(key);return i<0?(float?)null:controls[i].Value;}
   bool Write(string key,float value){
    int i=Find(key);
    if(i<0||!controls[i].Description.AcceptableValues.IsValid(value))return false;
    controls[i].Value=value;return true;
   }
   API.Workshop.Attach(new API.RoleInfo(p.id,p.art.role?.label??p.id,p.package.version,p.package.packageFormat,
    p.renderApi,names),Read,Write);
  }
  public void Sync(Material[] materials,Portrait fx,bool force=false){
#if CB_IL2CPP
   // BepInEx Configuration callbacks are not wired into the IL2CPP build.
   // Keep reading the live entries so Workshop sliders reach FacePose and
   // Performance without requiring a role rebuild or scene reload.
#else
   if(!changed&&!force)return;
#endif
#if !CB_IL2CPP
   changed=false;
#endif
   SyncModule();
   if(stage!=null)for(int i=0;i<stage.Length;i++)performance.Set(performance.sliders[i].id,stage[i].Value);
   SyncEyeTiming();SyncFace();
   for(int i=0;i<soft.Length;i++){
    float Read(ConfigEntry<float> entry){
     float v=entry.Value;
     return float.IsNaN(v)||float.IsInfinity(v)?(float)entry.DefaultValue:v;
    }
    soft[i].gain=Read(softEntries[i]);
    var spring=soft[i].spring;
    if(spring==null)continue;
    spring.response=Read(response);
    spring.frequency=Read(frequency);
    spring.damping=Read(damping);
    spring.threshold=Read(threshold);
    spring.acceleration=Read(acceleration);
    spring.travelMM=Read(travel);
   }
   if(outline!=null&&fx!=null)fx.InkPixels=outline.Value;
   for(int i=0;i<inputs.Length;i++){
    var c=inputs[i];float v=c.Clamp(entries[i].Value);
    if(c.target=="eyeMotion"){EyeMotion=v;continue;}
    if(c.target=="ambientRotation"){AmbientRotation=v;continue;}
    c.Apply(materials[c.slot],v);
    if(c.also!=null)foreach(int index in c.also)c.Apply(materials[index],v);
    fx?.SetControl(c,v);
   }
  }
 }
}
}
