using BepInEx.Configuration;
using UnityEngine;

using KeyboardShortcut=BepInEx.Unity.IL2CPP.Configuration.KeyboardShortcut;
namespace CharacterBridge {
internal sealed partial class WorkshopRuntime {
 ConfigEntry<KeyboardShortcut> lightPanelKey,lightCompareKey;
 ConfigEntry<bool> showLighting;
 Portrait.LightReport lightSample;
 int lightFrame=-1;
 float nextLightText;
 GUIStyle lightStyle;
 string lightText;
 void SetupLightPanel(){
  lightPanelKey=General("诊断","光照面板按键",new KeyboardShortcut(KeyCode.F6,KeyCode.LeftControl),"切换 Lighting 3.0 只读监测面板。");
  lightCompareKey=General("诊断","光照对比按键",new KeyboardShortcut(KeyCode.F7,KeyCode.LeftControl),"面板开启时临时对比旧版光照。关闭面板后恢复配置。");
  showLighting=General("诊断","显示光照面板",false,"显示实际渲染相机、场景采样和漫反射曝光。默认隐藏。");
 }
 void ResetLightPanel(){
  lastLighting=showLighting.Value;
  Portrait.CompareV2=false;
  Portrait.ObserveLight=showLighting.Value?CaptureLight:null;
  lightSample=default;lightFrame=-1;lightText=null;nextLightText=0;
 }
 void CaptureLight(Portrait.LightReport sample){
  if(lightFrame==Time.frameCount){
   // Prefer the world actor when a preview camera also draws this frame.
   if(lightSample.preview!=sample.preview){if(sample.preview)return;}
   else if(lightSample.distance<=sample.distance)return;
  }
  lightFrame=Time.frameCount;lightSample=sample;
 }
 bool lastLighting;
 void LightPanelTick(){
  if(Application.isFocused&&!Blocks&&(Input.GetKeyDown(lightPanelKey.Value.MainKey)||Input.GetKeyDown(lightCompareKey.Value.MainKey))&&!TypingInGame()){
   if(lightPanelKey.Value.IsDown())showLighting.Value=!showLighting.Value;
   else if(showLighting.Value&&lightCompareKey.Value.IsDown()){
    Portrait.CompareV2=!Portrait.CompareV2;
    lightFrame=-1;nextLightText=0;
    log("Lighting A/B: "+(Portrait.CompareV2?"force V2":"configured"));
   }
  }
  if(lastLighting!=showLighting.Value){lastLighting=showLighting.Value;ResetLightPanel();}
  if(!showLighting.Value||Time.unscaledTime<nextLightText)return;
  nextLightText=Time.unscaledTime+.18f;
  var s=lightSample;
  var title="CharacterBridge   /   Lighting 3.0     "+(Portrait.CompareV2?"[V2 对照]":"[当前配置]");
  var hint=lightCompareKey.Value+"  对照     "+lightPanelKey.Value+"  关闭并恢复";
  if(lightFrame<0||Time.frameCount-lightFrame>4||!s.camera){
   lightSample=default;
   lightText=title+"\n等待可见的 Portrait 角色，热成像走原生路径\n"+hint;
   return;
  }
  string meter=s.meter<0?"--":s.meter.ToString("F3");
  string mode=s.path=="3.0"?$"探针 {s.probe:F3}   画面 {meter}   灯光散射 {s.local:F3}\n有效光 {s.energy:F3}   漫反射目标 {s.target:F2}   平滑后 {s.level:F2}":"自适应曝光未参与";
  lightText=title+"\n"+s.id+"   /   "+s.path+"   /   "+s.camera.name+(s.hdr?"  HDR":"  LDR")+
   $"\n天光 {s.sky:F3}   日照 {s.sun:F3}   局部灯 {s.count}   材质增益 {s.gain:F2}"+
   $"\n屋顶 {s.cover:P0}   封闭 {s.enclosure:P0}   遮阳 {s.blocked:P0}   融合 {s.mix:F2}\n"+mode+"\n"+hint;
 }
 void LightPanelGUI(){
  if(showLighting?.Value!=true||string.IsNullOrEmpty(lightText)||Event.current.type!=EventType.Repaint)return;
  lightStyle??=new GUIStyle(GUI.skin.label){fontSize=15,alignment=TextAnchor.MiddleLeft,wordWrap=true,padding=new RectOffset(14,12,10,10)};
  float w=Mathf.Min(474,Screen.width-32);
  if(w<120)return;
  var bounds=new Rect(Screen.width-w-16,84,w,lightStyle.CalcHeight(new GUIContent(lightText),w));
  var color=GUI.color;
  GUI.color=new Color(.025f,.035f,.05f,.91f);GUI.DrawTexture(bounds,Texture2D.whiteTexture);
  GUI.color=Color.white;GUI.Label(bounds,lightText,lightStyle);GUI.color=color;
 }
}
}
