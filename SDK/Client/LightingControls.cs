using System;
using BepInEx.Configuration;

namespace CharacterBridge {
public sealed partial class Plugin {
 sealed partial class RoleBindings {
 public static Action BindLighting(ConfigFile file){
  var rig=new LightingRig();
  const string mode="场景切换",studio="预览摄影棚",day="日间室外",shade="室内与夜间";
  ConfigEntry<T> Bind<T>(string section,string key,T initial,string help,AcceptableValueBase range=null)=>
   file.Bind(section,key,initial,RoleBindings.GeneralDescription(section,key,new ConfigDescription(help,range)));
  var enabled=Bind(mode,"三场景光照",true,"只影响角色。关闭可对照原光照。仓库和菜单独立布光，战局自动感知天光与屋顶。");
  var response=Bind(mode,"多光源响应",true,"战局中使用环境色、日夜明暗和多盏局部光。关闭后回到原有场景光照路径。");
  rig.sceneResponse=response.Value;
  response.SettingChanged+=(_,__)=>rig.sceneResponse=response.Value;
  var legacy=Bind(mode,"兼容旧角色",true,"为旧版角色提供战局光照兼容层，保留原来的菜单曝光。");
  void Apply()=>Portrait.SetLighting(enabled.Value?rig:null);
  enabled.SettingChanged+=(_,__)=>Apply();
  legacy.SettingChanged+=(_,__)=>rig.legacy=legacy.Value;
  rig.legacy=legacy.Value;
  void Knob(string section,string name,float initial,float lo,float hi,string help,Action<float> update){
   var entry=Bind(section,name,initial,help,new AcceptableValueRange<float>(lo,hi));
   update(entry.Value);
   entry.SettingChanged+=(_,__)=>update(entry.Value);
  }
  const string weather="环境响应";
  Knob(weather,"角色雾化",1,0,2,"仅影响已接入环境接口的合成材质。地图已有全屏雾时可降低或归零。",v=>Portrait.FogGain=v);
  Knob(weather,"积雪强度",1,0,2,"按降雪、屋顶与温度计算角色表面积雪。",v=>Portrait.SnowGain=v);
  Knob(weather,"远景响应",1,0,1,"控制远处角色的色彩收敛，保持原始可见距离。",v=>Portrait.FarGain=v);
  Knob(weather,"远景起点",15,0,35,"开始减少远景细节的距离，单位米。",v=>Portrait.FarStart=v);
  Knob(weather,"远景终点",65,36,100,"远景混合达到最大值的距离，单位米。",v=>Portrait.FarEnd=v);
  Knob(mode,"过渡时间",rig.transition,0,2,"室内外切换的平滑时间常数，单位秒。0 即时响应。",v=>rig.transition=v);
  Knob(mode,"屋顶遮光",rig.roof,0,1,"遮挡对天光和室内外判定的影响。林荫下太暗可适当降低。",v=>rig.roof=v);
  Knob(studio,"预览曝光",rig.studioGain,.6f,1.6f,"独立调整仓库、菜单和装备预览。1 保持基础曝光。",v=>rig.studioGain=v);
  Knob(studio,"柔光补偿",rig.fill,0,.5f,"提亮暗部和中间调，保留发丝高光。",v=>rig.fill=v);
  Knob(studio,"主光塑形",rig.key,0,.4f,"控制朝光面与背光面之间的明暗差。",v=>rig.key=v);
  Knob(studio,"边缘光",rig.rim,0,.4f,"轻微提亮轮廓内侧。",v=>rig.rim=v);
  Knob(studio,"主光水平角",rig.azimuth,-85,85,"相对镜头的水平角度，负值从画面左侧照入。",v=>rig.azimuth=v);
  Knob(studio,"主光仰角",rig.elevation,-20,85,"相对镜头的高度角。",v=>rig.elevation=v);
  Knob(studio,"自阴影倍率",rig.shadow,0,1.4f,"只调整预览中角色自身的投影。",v=>rig.shadow=v);
  Knob(day,"室外曝光",rig.dayGain,.6f,1.6f,"晴天和阴天的曝光倍率，受场景融合控制。",v=>rig.dayGain=v);
  Knob(day,"天光倍率",rig.sky,0,2,"控制天空和地面反射光，进入室内随遮挡减弱。",v=>rig.sky=v);
  Knob(day,"日照倍率",rig.sun,0,2,"控制日间直射光，保留场景中的太阳颜色与朝向。",v=>rig.sun=v);
  Knob(day,"日间轮廓光",rig.dayEdge,0,.3f,"根据日照和朝向提亮受光边缘。",v=>rig.dayEdge=v);
  Knob(shade,"暗处最低可见度",rig.minimumVisibility,0,.2f,"只补足极暗处的角色漫反射，保留明暗层次。0 恢复旧版。预览、夜视与热成像不参与。",v=>rig.minimumVisibility=v);
  Knob(shade,"暗处曝光",rig.shadeGain,.5f,1.5f,"室内与夜间的曝光倍率，1 保留原曝光。",v=>rig.shadeGain=v);
  Knob(shade,"暗部反射",rig.bounce,0,.35f,"给暗处保留少量细节，0 关闭补偿。",v=>rig.bounce=v);
  Knob(shade,"灯光倍率",rig.lights,0,2,"作用于原有局部灯光强度。保留点光源和聚光灯的颜色。",v=>rig.lights=v);
  const string section="Lighting 3.0";
  var adaptive=Bind(section,"自适应光照",true,"仅对声明 CBLighting 3 的角色启用，关闭可使用原场景响应。");
  var meter=Bind(section,"画面测光",true,"近距离室内使用异步低分辨率测光，仅保留亮度统计。关闭时继续使用探针、日照和局部灯。");
  rig.adaptive=adaptive.Value;rig.screenMeter=meter.Value;
  adaptive.SettingChanged+=(_,__)=>rig.adaptive=adaptive.Value;
  meter.SettingChanged+=(_,__)=>rig.screenMeter=meter.Value;
  Knob(section,"自适应强度",rig.adaptation,0,1,"调整暗场响应，0 完全恢复原路径。",v=>rig.adaptation=v);
  Knob(section,"间接光权重",rig.indirect,0,1,"控制漫反射探针与室内画面采样。",v=>rig.indirect=v);
  return Apply;
 }
}
}
}
