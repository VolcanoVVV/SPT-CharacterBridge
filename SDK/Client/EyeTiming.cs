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
 sealed partial class RoleBindings {
#endif
  ConfigEntry<float> gazeMin,gazeMax;
  RoleSettings.Gaze gaze;

  void BindEyeTiming(ConfigFile config,string id,RoleSettings role){
   if(role?.gaze?.continuous!=true||!inputs.Any(c=>c.target=="eyeMotion"))return;
   gaze=role.gaze;
   ConfigEntry<float> Seconds(string key,string name,float initial,int order){
    var attr=new ConfigurationManagerAttributes{
     Category=role.label,DispName="视线●"+name+"（秒）",Order=order,ShowRangeAsPercent=false
    };
    var range=new AcceptableValueRange<float>(EyeMicromotion.MinSeconds,EyeMicromotion.MaxSeconds);
    var entry=config.Bind("Gaze."+id,key,initial,new ConfigDescription(
     "两次眼球微动之间的秒数。默认随机 4–5 秒。两项相同可固定间隔，填反时按大小排序。眨眼时顺延。",range,attr));
#if !CB_IL2CPP
    entry.SettingChanged+=(_,__)=>changed=true;
#endif
    return entry;
   }
   gazeMin=Seconds("intervalMin","最短间隔",EyeMicromotion.DefaultMin,2);
   gazeMax=Seconds("intervalMax","最长间隔",EyeMicromotion.DefaultMax,1);
  }

  void SyncEyeTiming(){
   if(gaze!=null)gaze.intervalSeconds=new Vector2(gazeMin.Value,gazeMax.Value);
  }
 }
}
}
