using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Configuration;
using UnityEngine;

namespace CharacterBridge {
#if CB_IL2CPP
internal sealed partial class WorkshopRuntime {
 internal sealed partial class RoleBindings {
#else
public sealed partial class Plugin {
 sealed partial class RoleBindings {
#endif
  FacePose face;
  ConfigEntry<bool> keepFace;
  ConfigEntry<string> faceMode;
  ConfigEntry<float> faceMix,microPower,microShort,microLong;
  readonly List<ConfigEntry<float>> parts=new List<ConfigEntry<float>>();
  const string Blend="融合",OnlyPose="纯默认表情",OnlyClip="纯动画表情";
  void BindFace(ConfigFile cfg,string id,RoleSettings role,Mesh mesh){
   if(ReferenceEquals(mesh,null)||!mesh)return;
   face=new FacePose(mesh,performance);
   ConfigurationManagerAttributes Meta(string group,string label,int order,bool percent=false)=>
    new ConfigurationManagerAttributes{Category=role.label,DispName=group+"●"+label,Order=order,ShowRangeAsPercent=percent};
   string area="Face."+id;
   ConfigEntry<float> Number(string key,string group,string name,float value,float lo,float hi,int order,string help,bool percent=false){
    var entry=cfg.Bind(area,key,value,new ConfigDescription(help,new AcceptableValueRange<float>(lo,hi),Meta(group,name,order,percent)));
#if !CB_IL2CPP
    entry.SettingChanged+=(_,__)=>changed=true;
#endif
    return entry;
   }
   if(role.gaze==null&&performance?.eyes.Length>0){
    microPower=Number("eyeMotion","视线","眼球微动幅度",1,0,5,90,"双眼同步随机微动。0 关闭微动，不影响镜头注视。");
    microShort=Number("intervalMin","视线","微动最短间隔（秒）",3,.3f,15,89,"眨眼期间顺延，两个间隔写反会自动排序。");
    microLong=Number("intervalMax","视线","微动最长间隔（秒）",5,.3f,15,88,"相同数值可固定间隔。");
   }
   if(face.channels.Count==0&&(performance==null||performance.emotions.Length==0))return;
   var attr=Meta("默认表情","作为默认表情",108);
   keepFace=cfg.Bind(area,"enabled",true,new ConfigDescription("开启后，当前组合和局部滑块会作为该角色的默认表情保存。关闭后只在工坊当前角色页试调，离开时恢复动画。",null,attr));
#if CB_IL2CPP
   if(HasDanceControls){
#else
   if(owner?.stage!=null){
#endif
    faceMode=cfg.Bind(area,"mode",Blend,new ConfigDescription("融合时按比例混合默认与动作表情。纯默认保留自然眨眼。纯动画在没有表情轨道时回到自然脸。",new AcceptableValueList<string>(Blend,OnlyPose,OnlyClip),Meta("默认表情","舞蹈表情模式",107)));
    faceMix=Number("animation","默认表情","融合时动画占比",.5f,0,1,106,"0% 只用默认，100% 只用动画。动作没有表情时，融合模式保留默认表情。",true);
   }
   int order=86;
   foreach(var c in face.channels){
    parts.Add(Number(c.key,c.group,c.title,0,0,1,order--,"仅调整该局部。可与组合表情叠加，0 恢复该项。",true));
   }
   var clear=new List<ConfigEntry<float>>(parts);
   if(performance!=null)for(int i=0;i<stage.Length;i++)
    if(performance.sliders[i].id=="weight"||performance.emotions.Any(e=>e.id==performance.sliders[i].id))clear.Add(stage[i]);
   attr.ClearFace=()=>{
    foreach(var p in clear)p.Value=0;
   };
  }
  public void PrepareFace(Presentation view,bool preview){
   if(face==null)return;
   if(keepFace!=null){
    face.enabled=keepFace.Value;
    face.mode=faceMode?.Value==OnlyPose?FacePose.Policy.DefaultOnly:faceMode?.Value==OnlyClip?FacePose.Policy.AnimationOnly:FacePose.Policy.Blend;
    face.animation=faceMix?.Value??.5f;
   }
   if(microPower!=null){
    face.micro=microPower.Value;
    face.shortest=Mathf.Min(microShort.Value,microLong.Value);
    face.longest=Mathf.Max(microShort.Value,microLong.Value);
   }
   view.Face=face;view.PreviewFace=preview;
  }
  void SyncFace(){
   if(face==null)return;
   bool any=false;
   for(int i=0;i<parts.Count;i++){
    var c=face.channels[i];float v=parts[i].Value;
    c.value=float.IsNaN(v)||float.IsInfinity(v)?0:Mathf.Clamp01(v);
    any|=c.value>.0001f;
   }
   if(performance!=null){
    any|=performance.Get("weight")>.0001f;
    foreach(var e in performance.emotions)any|=performance.Get(e.id)>.0001f;
   }
   face.selected=any;
  }
 }
}
}
