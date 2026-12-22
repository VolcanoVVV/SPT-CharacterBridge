using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Configuration;
using UnityEngine;

namespace CharacterBridge {
public sealed partial class Plugin {
 readonly SortedDictionary<string,string> compatibilityRows=new SortedDictionary<string,string>(StringComparer.OrdinalIgnoreCase);
 ConfigEntry<KeyboardShortcut> compatibilityShortcut;
 GUIStyle compatibilityStyle;
 bool compatibilityOpen;
 string compatibilityText;
 int compatibilityPage,compatibilityPageSize;
 void SetupCompatibility(){
  compatibilityShortcut=General("诊断","角色包兼容报告",new KeyboardShortcut(KeyCode.F9,KeyCode.LeftControl),
   "切换角色包兼容报告，Page Up 和 Page Down 翻页。详细记录见 BepInEx/CharacterBridge-Portrait.log。");
 }
 void CompatibilityRecord(string key,PackageContract manifest,string error){
  string id=manifest?.id??System.IO.Path.GetFileNameWithoutExtension(key);
  string status;
  if(error!=null){
   string code=error.StartsWith("CB",StringComparison.Ordinal)&&error.Length>=5?error.Substring(0,5):"CB199";
   string reason=error.Replace('\n',' ').Replace('\r',' ');
   if(reason.Length>92)reason=reason.Substring(0,92);
   status="跳过  "+code+"  "+reason;
  }else{
   string format=manifest.packageFormat==0?"旧包 · 兼容模式":"格式 "+manifest.packageFormat+" · "+manifest.version;
   status=format+"    Render "+manifest.renderApi;
   if(manifest.unavailable.Length>0)status+="    可选功能缺失 "+string.Join(",",manifest.unavailable);
  }
  compatibilityRows[key]=id+"     "+status;
  compatibilityText=null;
  PortraitLog("Compatibility "+key+" "+status);
 }
 void CompatibilityTick(){
  if(!Application.isFocused||PanelBlocks)return;
  if(Input.GetKeyDown(compatibilityShortcut.Value.MainKey)&&compatibilityShortcut.Value.IsDown()&&!TextEntry()){
   compatibilityOpen=!compatibilityOpen;
   compatibilityText=null;
  }
  if(!compatibilityOpen)return;
  int size=Math.Max(2,Math.Min(18,(Screen.height-190)/24));
  int inc=Input.GetKeyDown(KeyCode.PageDown)?1:Input.GetKeyDown(KeyCode.PageUp)?-1:0;
  if(inc!=0&&TextEntry())inc=0;
  if(compatibilityText!=null&&size==compatibilityPageSize&&inc==0)return;
  compatibilityPageSize=size;
  int pages=Math.Max(1,(compatibilityRows.Count+size-1)/size);
  compatibilityPage=Mathf.Clamp(compatibilityPage+inc,0,pages-1);
  compatibilityText="CharacterBridge   "+BridgeRelease.Version+"     角色包兼容报告   "+(compatibilityPage+1)+"/"+pages+
   "\n已加载 "+packs.Count+"   跳过 "+Math.Max(0,compatibilityRows.Count-packs.Count)+"   ·   Page Up / Page Down 翻页   ·   "+compatibilityShortcut.Value+" 关闭\n\n"+
   string.Join("\n",compatibilityRows.Values.OrderByDescending(x=>x.Contains("跳过  ")).Skip(compatibilityPage*size).Take(size));
 }
 void CompatibilityGUI(){
  if(!compatibilityOpen||string.IsNullOrEmpty(compatibilityText)||Event.current.type!=EventType.Repaint)return;
  if(compatibilityStyle==null)compatibilityStyle=new GUIStyle(GUI.skin.label){
   fontSize=15,richText=false,wordWrap=false,padding=new RectOffset(15,15,12,12),clipping=TextClipping.Clip};
  var rect=new Rect(16,62,Mathf.Min(750,Screen.width-32),Mathf.Min(Screen.height-70,compatibilityStyle.CalcHeight(new GUIContent(compatibilityText),720)+6));
  var prev=GUI.color;
  GUI.color=new Color(.025f,.035f,.05f,.94f);GUI.DrawTexture(rect,Texture2D.whiteTexture);
  GUI.color=Color.white;GUI.Label(rect,compatibilityText,compatibilityStyle);GUI.color=prev;
 }
}
}
