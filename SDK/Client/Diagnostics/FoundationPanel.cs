using System.Text;
using BepInEx.Configuration;
using UnityEngine;
namespace CharacterBridge {
public sealed partial class Plugin {
 ConfigEntry<KeyboardShortcut> foundationKey;
 bool showFoundation;
 float foundationNext;
 string foundationText;
 GUIStyle foundationStyle;
 void SetupFoundation(){
  foundationKey=General("诊断","骨骼与物理调试",new KeyboardShortcut(KeyCode.F10,KeyCode.LeftControl),"查看展示实例、末端误差、物理状态与扩展故障。");
 }
 void FoundationTick(){
  if(!Application.isFocused||PanelBlocks)return;
  if(Input.GetKeyDown(foundationKey.Value.MainKey)&&foundationKey.Value.IsDown()&&!TextEntry()){
   showFoundation=!showFoundation;foundationNext=0;
  }
  if(!showFoundation||Time.unscaledTime<foundationNext)return;
  foundationNext=Time.unscaledTime+.2f;
  var s=new StringBuilder();
  s.AppendLine($"基础诊断   {foundationKey.Value}   角色 {packs.Count}   动作库 {books.Count}   实例 {rigs.Count}   扩展故障 {API.Foundation.Failures}");
  s.AppendLine($"等待文件 {retryFiles.Count}   上次加载 {lastLoadMs:F1} 毫秒   扩展控件 {controlBindings.Count}");
  var w=Portrait.WeatherSample;
  s.AppendLine(w.Weather?$"雾密度 {w.Fog:F4}   雨 {w.Rain:F2}   雪 {w.Snow:F2}   地面积雪 {(w.Season?w.Terrain.ToString("F2"):"未知")}   温度 {w.Temperature:F1} ℃":"当前无场景天气数据");
  int n=0;
  foreach(var r in rigs){
   if(!r.Showing)continue;
   if(++n>9){s.AppendLine("仅显示前九个可见实例");break;}
   s.AppendLine($"{r.P.id} #{r.ExtensionActor.Instance}   {(r.Preview?"预览":"场景")}   末端误差 {1000*r.MaxContactError:F1} 毫米   超出可达距离 {1000*r.MaxUnreachable:F1} 毫米");
   if(motion.TryGetValue(r,out var m))
    s.AppendLine($"   关节 {m.Count}   步长 {m.LastSeconds*1000:F2} 毫秒   频率 ×{m.LastFrequencyScale:F2}   阻尼 ×{m.LastDampingScale:F2}   {(m.LastReset?"重置":"")}");
  }
  if(n==0)s.AppendLine("当前没有可见的展示实例");
  foundationText=s.ToString();
 }
 void FoundationGUI(){
  if(!showFoundation||foundationText==null||Event.current.type!=EventType.Repaint)return;
  if(foundationStyle==null)foundationStyle=new GUIStyle(GUI.skin.box){fontSize=15,alignment=TextAnchor.UpperLeft,richText=false,wordWrap=true,padding=new RectOffset(14,14,12,12)};
  float width=Mathf.Min(720,Screen.width-32);
  GUI.Box(new Rect(16,62,width,Mathf.Min(Screen.height-80,foundationStyle.CalcHeight(new GUIContent(foundationText),width)+14)),foundationText,foundationStyle);
 }
}
}
