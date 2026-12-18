using System;
using BepInEx.Configuration;
using UnityEngine;

namespace com.volcano.characterbridge {
public sealed partial class Plugin {
 AssetBundle contourBundle;
 Shader contourShader;
 Action refreshStyle;
 void SetupColorAndLighting(){
  SetupSceneReceiver();
  var mode=General("外轮廓","颜色模式","自动正片叠底",new ConfigDescription(
   "自动模式用前景材质和画面边缘本色调制线色。固定模式统一使用选色。关闭恢复原角色描边。",
   new AcceptableValueList<string>("自动正片叠底","固定颜色","关闭")));
  var dye=General("外轮廓","颜色",new Color(.57f,.425f,.53f,1),"自动模式推荐灰紫或暖褐色。浅色减淡染色，深色加重染色。透明度会乘入强度。");
  ConfigEntry<float> Knob(string group,string name,float value,float max,string desc)=>
   General(group,name,value,new ConfigDescription(desc,new AcceptableValueRange<float>(0,max)));
  var mix=Knob("外轮廓","混合强度",.9f,1,"控制通用描线的总强度。0 恢复角色原有材质。");
  var folds=Knob("外轮廓","发束与折线",.69f,1,"使用网格法线描出刘海、发束和衣领等遮挡边。近景生效，0 关闭这层绘制。");
  var thickness=Knob("外轮廓","折线宽度",1.45f,4,"以 1080p 像素为基准，过宽可能使细发粘连。");
  var detail=Knob("外轮廓","色块分界",0f,1,"可选的色差描线。默认关闭，避免高光、眼周和纹理重复变黑。");
  var inkLight=Knob("外轮廓","受光淡化",.82f,1,"根据角色主光方向淡化朝向光源的几何线条，0 保持均匀。");
  var inkAA=Knob("外轮廓","线条抗锯齿",.68f,1,"顺着不透明区域的边缘平滑细碎锯齿。0 关闭，过高会影响细节。");
  var size=Knob("外轮廓","宽度",1.15f,3,"按 1080p 缩放，超过 1 后逐渐减缓加粗，保留细发间的空隙。");
  var scene=Knob("环境光照","场景融合",.72f,1,"控制日夜、环境色与局部光源对战局角色的影响。0 关闭场景融合。");
  var bulbs=Knob("环境光照","局部灯光",.76f,1,"同时响应最多四盏点光与聚光灯，包括彩色信号光和手电光束。");
  var feet=Knob("环境光照","脚底接触",.65f,1,"根据脚底与地面的距离收暗鞋底附近，仅作用于角色。");
  try{
   contourBundle=Portrait.LoadContourBundle();
   contourShader=contourBundle.LoadAsset<Shader>("assets/edgeresolve.shader");
   if(!contourShader||!contourShader.isSupported)throw new InvalidOperationException("Unsupported EdgeResolve");
   Logger.LogInfo("Contour resolve ready");
  }catch(Exception ex){contourShader=null;Logger.LogWarning("Using original portrait composite. "+ex.Message);}
  var applyLighting=RoleBindings.BindLighting(Config);
  refreshStyle=()=>{
   applyLighting();
   Portrait.SetInkResponse(inkLight.Value,inkAA.Value);
   Portrait.SetFoldStyle(folds.Value,thickness.Value,detail.Value);
   Portrait.SetContour(contourShader,dye.Value,mode.Value=="关闭"?0:mix.Value,size.Value,mode.Value=="固定颜色");
   Portrait.SetEnvironment(scene.Value,bulbs.Value,feet.Value,terrainMask);
  };
  foreach(var entry in new[]{mix,size,folds,thickness,detail,inkLight,inkAA,scene,bulbs,feet})entry.SettingChanged+=(_,__)=>refreshStyle();
  mode.SettingChanged+=(_,__)=>refreshStyle();
  dye.SettingChanged+=(_,__)=>refreshStyle();
  refreshStyle();
 }
 void ReleaseColorAndLighting(){
  ReleaseSceneReceiver();
  Portrait.SetContour(null,Color.white,0,0,false);
  Portrait.SetEnvironment(0,0,0,0);
  Portrait.SetLighting(null);
  if(contourBundle)contourBundle.Unload(true);
  contourBundle=null;contourShader=null;
 }
}
}
