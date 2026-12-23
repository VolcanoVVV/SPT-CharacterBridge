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
  public readonly FitValues equipment=new FitValues();
  string fitPath,fitId;
  long saveAt;
  bool pendingFit;
  void BindEquipment(ConfigFile cfg,string id,string label){
   if(string.IsNullOrEmpty(id)||!Array.TrueForAll(id.ToCharArray(),char.IsLetterOrDigit))return;
   fitId=id;
   var root=Path.GetDirectoryName(cfg.ConfigFilePath);
   if(!string.IsNullOrEmpty(root))fitPath=Path.Combine(root,"CharacterBridge",id,"EquipmentOverrides.json");
   bool imported=false;
   if(fitPath!=null&&File.Exists(fitPath)){
    try{
     if(new FileInfo(fitPath).Length>32768)throw new InvalidDataException("EquipmentOverrides length");
     equipment.Decode(File.ReadAllText(fitPath),id);imported=true;
    }catch(Exception ex){
     Debug.LogWarning("CharacterBridge 装备配置无效，保留原文件并使用工坊配置 "+id+" "+ex.Message);
     fitPath=null;
    }
   }
   int order=-450;
   foreach(var f in FitValues.Schema){
    var attr=new ConfigurationManagerAttributes{Category=label,DispName=f.group+"●"+f.label,Order=order--,ShowRangeAsPercent=false};
    var help=f.key=="mask"?"高级选项。0.5 及以上启用连续覆盖区域的遮罩。镂空、透明或活动装备出现空洞时请关闭。":
     f.key=="damping"?"减弱穿戴区域内的软组织和衣带运动。只对存在相应物理区域的角色生效。":
     f.key=="arms"?"调整空手且自然下垂时的双臂开合。0 恢复宿主手腕目标，1 使用角色臂长。":
     f.key=="stack"?"需要同时穿戴两层并开启通用页的胸挂叠穿留量。":
     "仅调整本角色的展示外观。复位恢复自动值。";
    var entry=cfg.Bind("Equipment."+id,f.key,f.initial,new ConfigDescription(help,new AcceptableValueRange<float>(f.lo,f.hi),attr));
    if(imported)entry.Value=equipment[f.key];else equipment.Set(f,entry.Value);
    EventHandler changed=(_,__)=>{
     equipment.Set(f,entry.Value);
     if(fitPath==null)return;
     pendingFit=true;saveAt=Environment.TickCount64+400;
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
  public void SaveFit(bool force=false){
   if(!pendingFit||fitPath==null||!force&&Environment.TickCount64<saveAt)return;
   pendingFit=false;
   try{
    Directory.CreateDirectory(Path.GetDirectoryName(fitPath));
    string temp=fitPath+"."+Guid.NewGuid().ToString("N")+".tmp";
    File.WriteAllText(temp,equipment.Encode(fitId));
    if(File.Exists(fitPath))File.Replace(temp,fitPath,null);else File.Move(temp,fitPath);
   }catch(Exception ex){Debug.LogWarning("CharacterBridge 装备设置保存失败 "+fitId+" "+ex.Message);}
  }
 }
}
}
