using System;
using System.IO;
using BepInEx.Configuration;
using UnityEngine;
namespace CharacterBridge {
#if CB_IL2CPP
internal sealed partial class WorkshopRuntime {
 sealed partial class Tuning {
#else
public sealed partial class Plugin {
 sealed partial class RoleBindings {
#endif
  public readonly HandValues hands=new HandValues();
  string handsPath,handsId;
  long saveHandsAt;
  bool pendingHands;
  void BindHands(ConfigFile cfg,string id,string label){
   if(string.IsNullOrEmpty(id)||!Array.TrueForAll(id.ToCharArray(),char.IsLetterOrDigit))return;
   handsId=id;
   var root=Path.GetDirectoryName(cfg.ConfigFilePath);
   if(!string.IsNullOrEmpty(root))handsPath=Path.Combine(root,"CharacterBridge",id,"HandOverrides.json");
   bool imported=false;
   if(handsPath!=null&&File.Exists(handsPath)){
    try{
     if(new FileInfo(handsPath).Length>32768)throw new InvalidDataException("HandOverrides length");
     hands.Decode(File.ReadAllText(handsPath),id);imported=true;
    }catch(Exception ex){
     Debug.LogWarning("CharacterBridge 手部配置无效，保留原文件并使用工坊配置 "+id+" "+ex.Message);
     handsPath=null;
    }
   }
   int order=-490;
   foreach(var f in HandValues.Schema){
    var attr=new ConfigurationManagerAttributes{Category=label,DispName=f.group+"●"+f.label,Order=order--,ShowRangeAsPercent=false};
    var help=f.key switch{
     "debug"=>"仅在调试时开启。绿为动画目标，橙为显示掌心，紫为拇指。0.5 以上开启。",
     "blend"=>"保持相对静止后渐入。单手移开时独立释放。",
     "depth"=>"沿掌面法线微调第三人称与预览接触位置。",
     "palm"=>"0 回到原有手腕目标。远景、动作和缺失映射时自动回退。",
     "fp"=>"调节第一人称掌指对齐。标准蒙皮校正手指轴心并减弱径向增粗，独立静止网格启用指节修正。",
     "cuff"=>"仅影响检测到的袖口。降低可减少手腕露出。",
     _=>"跟随原动画角度，限制每节的修正量。复位恢复自动值。"
    };
    var entry=cfg.Bind("Hands."+id,f.key,f.initial,new ConfigDescription(help,new AcceptableValueRange<float>(f.lo,f.hi),attr));
    if(imported)entry.Value=hands[f.key];else hands.Set(f,entry.Value);
    EventHandler changed=(_,__)=>{
     hands.Set(f,entry.Value);
     if(handsPath==null)return;
     pendingHands=true;saveHandsAt=Environment.TickCount64+400;
#if CB_IL2CPP
     schedule(this);
#endif
    };
    entry.SettingChanged+=changed;
#if CB_IL2CPP
    release.Add(()=>entry.SettingChanged-=changed);
#endif
   }
  }
  public void SaveHands(bool force=false){
   if(!pendingHands||handsPath==null||!force&&Environment.TickCount64<saveHandsAt)return;
   pendingHands=false;
   try{
    Directory.CreateDirectory(Path.GetDirectoryName(handsPath));
    string temp=handsPath+"."+Guid.NewGuid().ToString("N")+".tmp";
    File.WriteAllText(temp,hands.Encode(handsId));
    if(File.Exists(handsPath))File.Replace(temp,handsPath,null);else File.Move(temp,handsPath);
   }catch(Exception ex){Debug.LogWarning("CharacterBridge 手部设置保存失败 "+handsId+" "+ex.Message);}
  }
 }
}
}
