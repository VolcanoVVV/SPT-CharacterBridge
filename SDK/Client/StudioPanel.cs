using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using BepInEx.Configuration;
using UnityEngine;
using Object=UnityEngine.Object;
#if CB_IL2CPP
using KeyboardShortcut=BepInEx.Unity.IL2CPP.Configuration.KeyboardShortcut;
using Plugin=CharacterBridge.WorkshopRuntime;
#endif

namespace CharacterBridge {
// One live view of the original config entries. JSON and local modules can
// register after startup. Neither the UI nor the input layer owns their values.
internal sealed class StudioPanel:IDisposable {
 const float MinScale=.5f,DefaultScale=.8f;
 internal static void BindStudio(ConfigFile file,Action show,out ConfigEntry<float> opacity,out ConfigEntry<float> scale,out ConfigEntry<KeyboardShortcut> shortcut){
  var button=new Plugin.ConfigurationManagerAttributes{Browsable=true,Category="角色工坊",DispName="分组设置",Order=101,
   HideDefaultButton=true,CustomDrawer=entry=>{
    if(GUILayout.Button("打开角色工坊",GUILayout.ExpandWidth(true)))show();
   }};
  opacity=file.Bind("界面","面板不透明度",.94f,new ConfigDescription(
   "打开工坊，在左下角调节面板背景。文字保持清晰。",new AcceptableValueRange<float>(.28f,1),button));
  scale=file.Bind("界面","面板缩放",DefaultScale,new ConfigDescription(
   "调整角色工坊的整体大小。100% 为原始自适应大小。",new AcceptableValueRange<float>(MinScale,1),
   new Plugin.ConfigurationManagerAttributes{ShowRangeAsPercent=true}));
  shortcut=file.Bind("界面","工坊快捷键",new KeyboardShortcut(KeyCode.F11,KeyCode.LeftControl),
   new ConfigDescription("切换角色工坊。可在 F12 重新绑定。",null,
    new Plugin.ConfigurationManagerAttributes{Browsable=true,Category="角色工坊",DispName="工坊快捷键",Order=100}));
 }
 const string Common="通用设置", All="全部";
 readonly List<Row> scoped=new List<Row>();
 readonly List<string> topics=new List<string>();
 string topic=All,tip="";
 bool advanced,returnAdvanced;
 string returnGroup,returnTopic;
 int advancedCount,advancedChanged;
 sealed class Row {
  public Action clearFace;
  public ConfigEntryBase entry;
  public string scope,original,title,help,haystack,path;
  public StudioSection place;
  public int order;
  public bool percent;
  public string[] choices;
  public bool Changed=>!Equals(entry.BoxedValue,entry.DefaultValue);
 }
 readonly ConfigFile cfg;
 readonly ConfigEntry<float> alpha,zoom,anchorX,anchorY;
 readonly ConfigEntry<bool> background,keepSearch;
 internal bool AllowBackground=>background.Value;
 internal bool Typing=>Editing||searchFocused;
 bool searchFocused;
 internal bool Capturing=>dragWindow||resize||dragSide||dragBar||alphaDrag||zoomDrag||sliding!=null;
 internal bool Contains(Vector2 point)=>Layout(Screen.width,Screen.height).rect.Contains(point);
 bool resize,find,mini;
 Vector2 miniAnchor;
 float startZoom;
 Vector2 resizeStart,resizeOrigin;
 readonly ConfigEntry<KeyboardShortcut> shortcut;
 readonly List<Row> rows=new List<Row>(),shown=new List<Row>();
 readonly List<string> pages=new List<string>(),groups=new List<string>();
 readonly Dictionary<string,int> counts=new Dictionary<string,int>();
 readonly Dictionary<Row,float> switches=new Dictionary<Row,float>();
 string page=Common,group=All,search="",active,help,number="";
 int knownControls=-1,known=-1,dragChannel=-1;
 Rect numberArea;
 Row editing,binding,sliding;
 bool closing,dirty,onlyChanged,dragWindow,dragBar,dragSide,focusNumber,clearFocus,alphaDrag;
 float phase,slide,scroll,goal,navScroll,navGoal,barOffset,saveIn;
 Vector2 anchor=new Vector2(.5f,.5f),grab;
 Matrix4x4 zoomMatrix;
 bool zoomDrag;
 Font font;
 GUIStyle label,field;
 public bool EditingRole(string label)=>!closing&&!choosing&&page==label;
 public bool Editing=>binding!=null||editing!=null;
 public bool Visible=>!closing||phase>0;
 static readonly CultureInfo Invariant=CultureInfo.InvariantCulture;
 static Color Hex(uint h)=>new Color(((h>>16)&255)/255f,((h>>8)&255)/255f,(h&255)/255f);
 static readonly Color
  Background=Hex(0x101925),Rail=Hex(0x152230),Card=Hex(0x1B2A3A),Hover=Hex(0x23384A),
  Track=Hex(0x374B5E),Mint=Hex(0x71E4CE),Active=Hex(0x204443),Ink=Hex(0x0F2729),
  White=Hex(0xF0F5FA),Soft=Hex(0xA9BCCD),Amber=Hex(0xFFC381);
 public StudioPanel(ConfigFile config,ConfigEntry<float> opacity,ConfigEntry<float> scale,ConfigEntry<KeyboardShortcut> key){
  cfg=config;alpha=opacity;zoom=scale;shortcut=key;
  ConfigEntry<float> Position(string name)=>cfg.Bind("界面",name,.5f,new ConfigDescription(
   "按屏幕可用空间记住工坊位置，双击标题栏居中。",new AcceptableValueRange<float>(0,1),
   new Plugin.ConfigurationManagerAttributes()));
  anchorX=Position("工坊横向位置");anchorY=Position("工坊纵向位置");
  keepSearch=cfg.Bind("界面","切换板块保留搜索",false,new ConfigDescription(
   "保留工坊当前搜索词，切换角色、通用设置和分组时沿用。只保存开关，搜索词不写入配置。",null,
   new Plugin.ConfigurationManagerAttributes()));
  background=cfg.Bind("界面","工坊外操作",true,new ConfigDescription(
   "允许在菜单和库存中拖动模型、操作面板外的界面。战局操作仍会被拦截。",null,
   new Plugin.ConfigurationManagerAttributes()));
 }
 public void Open(string current){
  mini=false;anchor=new Vector2(ValidAnchor(anchorX.Value),ValidAnchor(anchorY.Value));
  choosing=false;active=current;closing=false;phase=0;navGoal=navScroll=0;known=-1;
  Refresh();
  SelectPage(pages.Contains(current)?current:Common);
 }
 void Refresh(){
  if(known==cfg.Count&&knownControls==Plugin.ControlVersion)return;
  knownControls=Plugin.ControlVersion;
  CommitNumber();CancelInput();
  known=cfg.Count;rows.Clear();pages.Clear();counts.Clear();switches.Clear();pages.Add(Common);
  foreach(var pair in (IEnumerable<KeyValuePair<ConfigDefinition,ConfigEntryBase>>)cfg){
   var e=pair.Value;
   if(e==alpha||e==zoom||e==anchorX||e==anchorY||e==background)continue;
   var attr=e.Description.Tags.OfType<Plugin.ConfigurationManagerAttributes>().FirstOrDefault();
   if(attr?.retired==true)continue;
   string scope=e==shortcut?Common:attr?.Category??Common;
   string name=attr?.DispName??e.Definition.Key;
   var split=name.IndexOf('●');
   var item=new Row{entry=e,clearFace=attr?.ClearFace,scope=scope,original=split<0?e.Definition.Section:name.Substring(0,split),
     title=split<0?name:name.Substring(split+1),help=e.Description.Description??"",
     order=attr?.Order??0,percent=attr?.ShowRangeAsPercent==true,
     choices=(e.Description.AcceptableValues as AcceptableValueList<string>)?.AcceptableValues};
   var place=StudioSection.Map(scope==Common,e.Definition.Section,e.Definition.Key,item.original,item.title,attr?.IsAdvanced==true);
   item.place=place;
   item.path=place.tab+"  /  "+place.topic;
   if((place.tab=="专属"||place.topic=="其他"||e.Definition.Section.StartsWith("Role.",StringComparison.Ordinal))&&
      item.original!=place.topic&&item.original!=place.tab)item.path+="  /  "+item.original;
   item.haystack=item.path+" "+place.aliases+" "+item.original+" "+item.title+" "+e.Definition.Key+" "+item.help+(place.advanced?" 进阶 高级":"");
   if(!counts.ContainsKey(scope)){counts[scope]=0;if(scope!=Common)pages.Add(scope);}
   counts[scope]++;rows.Add(item);
  }
  pages.Sort((a,b)=>a==b?0:a==Common?-1:b==Common?1:a==active?-1:b==active?1:string.CompareOrdinal(a,b));
  if(!pages.Contains(page))page=Common;
  Rebuild();
 }
 void SelectPage(string name){
  CommitNumber();
  if(page!=name){CanSwitch=false;SwitchText=SwitchHelp=null;}
  returnGroup=null;page=name;group=StudioSection.Quick;topic=All;advanced=false;
  if(!keepSearch.Value)search="";
  if(search.Trim().Length!=0)group=All;
  onlyChanged=false;CancelInput();Rebuild();
 }
 static int Compare(Row a,Row b){
  int n=a.place.order.CompareTo(b.place.order);
  if(n==0)n=string.CompareOrdinal(a.path,b.path);
  if(n==0)n=a.place.advanced.CompareTo(b.place.advanced);
  if(n==0)n=string.CompareOrdinal(a.original,b.original);
  if(n==0)n=b.order.CompareTo(a.order);
  if(n==0)n=string.CompareOrdinal(a.title,b.title);
  if(n==0)n=string.CompareOrdinal(a.entry.Definition.Key,b.entry.Definition.Key);
  return n;
 }
 void Rebuild(){
  scoped.Clear();groups.Clear();
  foreach(var r in rows)if(r.scope==page)scoped.Add(r);
  scoped.Sort(Compare);
  if(scoped.Any(r=>r.place.quick>0))groups.Add(StudioSection.Quick);
  foreach(var r in scoped)if(!groups.Contains(r.place.tab))groups.Add(r.place.tab);
  groups.Add(All);
  if(!groups.Contains(group))group=groups[0];
  Sections();
 }
 void Sections(){
  topics.Clear();topics.Add(All);
  foreach(var r in scoped)if(r.place.tab==group&&!topics.Contains(r.place.topic))topics.Add(r.place.topic);
  if(!topics.Contains(topic))topic=All;
  Filter();
 }
 void ChooseTab(string tab){
  CommitNumber();CancelInput();group=tab;topic=All;advanced=false;Sections();
 }
 void Results(){
  if(onlyChanged||search.Trim().Length>0){
   if(returnGroup==null){returnGroup=group;returnTopic=topic;returnAdvanced=advanced;}
   group=All;topic=All;advanced=false;
  }else if(returnGroup!=null){
   group=groups.Contains(returnGroup)?returnGroup:groups[0];topic=returnTopic;
   advanced=returnAdvanced;returnGroup=null;
  }
  Sections();
 }
 void Filter(){
  string[] terms=search.Split(new[]{' ','　','\t'},StringSplitOptions.RemoveEmptyEntries);
  bool full=group==All||onlyChanged||terms.Length>0;
  bool quick=group==StudioSection.Quick;
  shown.Clear();advancedCount=advancedChanged=0;
  foreach(var row in scoped){
   var place=row.place;
   if(quick?place.quick==0:group!=All&&place.tab!=group)continue;
   if(topic!=All&&place.topic!=topic||onlyChanged&&!row.Changed)continue;
   bool hit=true;
   foreach(string word in terms)if(row.haystack.IndexOf(word,StringComparison.OrdinalIgnoreCase)<0){hit=false;break;}
   if(!hit)continue;
   if(!quick&&!full&&place.advanced){
    advancedCount++;
    if(row.Changed)advancedChanged++;
    if(!advanced)continue;
   }
   shown.Add(row);
  }
  // A specialised subpage with only advanced controls must still be usable.
  if(shown.Count==0&&advancedCount>0&&!advanced){advanced=true;Filter();return;}
  if(advanced&&shown.Count==advancedCount)advancedCount=0;
  if(quick)shown.Sort((a,b)=>a.place.quick.CompareTo(b.place.quick));
  int visible=shown.Count;
  tip=quick?"常用设置是其他分组的快捷入口，调整后同步生效。":
      onlyChanged?"显示已更改的设置，包含进阶项。点击重置可恢复单项默认值。":
      terms.Length>0?"搜索包含进阶项，可用空格组合关键词。按 Esc 清空。":
      group==All?"已列出当前页面的所有设置，包含进阶项。":
      advancedCount>0&&!advanced?"另有 "+advancedCount+" 项进阶设置"+(advancedChanged>0?"，其中 "+advancedChanged+" 项已更改":"")+"。":
      "点击数值可直接输入，橙线表示已更改。";
  tip="显示 "+visible+" / "+scoped.Count+" 项     ·     "+tip;
  goal=scroll=0;slide=1;
 }
 public void Step(float dt){
  Refresh();
  dt=Mathf.Clamp(dt,0,.1f);
  phase=Mathf.MoveTowards(phase,closing?0:1,dt*(closing?9:6));
  slide=Mathf.MoveTowards(slide,0,dt*6);
  float t=1-Mathf.Exp(-22*dt);
  scroll=Mathf.Lerp(scroll,goal,t);navScroll=Mathf.Lerp(navScroll,navGoal,t);
  foreach(var row in shown)if(row.entry is ConfigEntry<bool> flag){
   float end=flag.Value?1:0;
   switches[row]=switches.TryGetValue(row,out var old)?Mathf.Lerp(old,end,t):end;
  }
  if(onlyChanged&&sliding==null&&editing==null&&shown.Any(item=>!item.Changed))Filter();
  if(dirty&&(saveIn-=dt)<=0&&!Capturing)Flush();
 }
 void Set(ConfigEntryBase e,object value){
  if(Equals(e.BoxedValue,value))return;
  bool auto=cfg.SaveOnConfigSet;
  try{
   // Slider changes notify the live renderer immediately. Coalesce disk writes.
   cfg.SaveOnConfigSet=false;
   e.BoxedValue=value;
   dirty=true;saveIn=.32f;
  }finally{cfg.SaveOnConfigSet=auto;}
 }
 void Flush(){
  if(!dirty)return;
  try{cfg.Save();dirty=false;}
  catch(Exception ex){
   saveIn=5;
   Debug.LogWarning("CharacterBridge 保存设置失败，稍后重试。"+ex.Message);
  }
 }
 internal void EndPointerDrag(){
  dragWindow=dragBar=dragSide=alphaDrag=zoomDrag=resize=false;sliding=null;dragChannel=-1;
 }
 public void CancelInput(){
  EndPointerDrag();find=searchFocused=focusNumber=false;editing=binding=null;
  clearFocus=true;
 }
 public void Close(){CommitNumber();CancelInput();closing=true;}
 public void Hide(){CancelInput();closing=true;phase=0;Flush();}
 public void Dispose(){
  Hide();if(font)Object.Destroy(font);font=null;label=field=null;
 }
 void Init(){
  if(label!=null&&font)return;
  font=Font.CreateDynamicFontFromOSFont(new[]{"Microsoft YaHei UI","Microsoft YaHei","SimHei","Arial"},32);
  label=new GUIStyle(GUIStyle.none){font=font,richText=false,wordWrap=false,clipping=TextClipping.Clip,padding=new RectOffset()};
  field=new GUIStyle(GUIStyle.none){font=font,fontSize=14,clipping=TextClipping.Clip,alignment=TextAnchor.MiddleLeft,padding=new RectOffset(6,4,0,0)};
  foreach(var state in new[]{field.normal,field.hover,field.active,field.focused}){
   state.background=null;state.textColor=White;
  }
 }
 float opacity;
 Event ev;
 bool MouseDown=>ev.type==EventType.MouseDown&&ev.button==0;
 bool Moving=>ev.type==EventType.MouseDrag&&ev.button==0;
 static Rect R(float x,float y,float w,float h)=>new Rect(x,y,w,h);
 bool Over(Rect r)=>r.Contains(ev.mousePosition);
 bool Hit(Rect r){
  if(closing||!MouseDown||!Over(r))return false;
  ev.Use();return true;
 }
 void Box(Rect r,Color color,float radius=5,bool solid=false){
  if(ev.type!=EventType.Repaint||r.width<=0||r.height<=0)return;
  if(!solid)color.a*=opacity;
  GUI.DrawTexture(r,Texture2D.whiteTexture,ScaleMode.StretchToFill,true,0,color,0,radius);
 }
 void Text(Rect r,string text,Color color,int size=14,TextAnchor align=TextAnchor.MiddleLeft,bool bold=false){
  if(ev.type!=EventType.Repaint)return;
  label.fontSize=size;label.alignment=align;label.fontStyle=bold?FontStyle.Bold:FontStyle.Normal;
  label.normal.textColor=color;
  GUI.Label(r,text,label);
 }
 float Measure(string s,int size=14){
  label.fontSize=size;label.fontStyle=FontStyle.Normal;return label.CalcSize(new GUIContent(s)).x;
 }
 bool Button(Rect r,string text,bool on=false){
  Box(r,on?Active:Over(r)?Hover:Card,6);
  Text(r,text,on?Mint:Over(r)?White:Soft,14,TextAnchor.MiddleCenter);
  return Hit(r);
 }
 void Bar(Rect r,float n){
  n=Mathf.Clamp01(n);float edge=r.x+r.width*n;
  Box(R(r.x,r.center.y-2,r.width,4),Track,2,true);
  Box(R(r.x,r.center.y-2,r.width*n,4),Mint,2,true);
  Box(R(edge-6,r.center.y-6,12,12),White,6,true);
 }
 static string Format(float v,bool percent)=>(percent?v*100:v).ToString("0.###",Invariant)+(percent?"%":"");
 static bool Limits(Row row,out float lo,out float hi){
  if(row.entry.Description.AcceptableValues is AcceptableValueRange<float> f){lo=f.MinValue;hi=f.MaxValue;return true;}
  if(row.entry.Description.AcceptableValues is AcceptableValueRange<int> i){lo=i.MinValue;hi=i.MaxValue;return true;}
  lo=hi=0;return false;
 }
 void Change(Row row,float v){
  if(!Limits(row,out float lo,out float hi)||float.IsNaN(v)||float.IsInfinity(v))return;
  v=Mathf.Clamp(v,lo,hi);
  if(row.entry is ConfigEntry<int>)Set(row.entry,Mathf.RoundToInt(v));else Set(row.entry,v);
 }
 void CommitNumber(){
  var row=editing;if(row==null)return;
  if(float.TryParse(number.Trim().TrimEnd('%'),NumberStyles.Float,Invariant,out float value))
   Change(row,row.percent?value*.01f:value);
  editing=null;clearFocus=true;
 }
 void Number(Row row,Rect area,float lo,float hi){
  float v=Convert.ToSingle(row.entry.BoxedValue,Invariant);
  var bar=R(area.x,area.y,area.width-94,area.height);
  var value=R(area.xMax-80,area.y,80,area.height);
  if(editing==row||MouseDown&&Over(value)){
   var origin=GUIUtility.GUIToScreenPoint(value.position);
   numberArea=new Rect(origin,GUIUtility.GUIToScreenPoint(value.max)-origin);
  }
  if(Hit(bar)||sliding==row&&Moving){
   sliding=row;Change(row,Mathf.Lerp(lo,hi,Mathf.InverseLerp(bar.x,bar.xMax,ev.mousePosition.x)));
  }
  Bar(bar,Mathf.InverseLerp(lo,hi,v));
  Box(value,editing==row?Active:Background,5);
  if(editing!=row){
   Text(value,Format(v,row.percent),White,13,TextAnchor.MiddleCenter);
   if(Hit(value)){
    editing=row;number=Format(v,row.percent).TrimEnd('%');focusNumber=true;
   }
  }else{
   GUI.SetNextControlName("CB.Studio.Value");
   number=GUI.TextField(value,number,18,field);
   if(focusNumber){GUI.FocusControl("CB.Studio.Value");focusNumber=false;}
  }
 }
 static readonly KeyCode[] Mods={KeyCode.LeftControl,KeyCode.RightControl,KeyCode.LeftAlt,KeyCode.RightAlt,
  KeyCode.LeftShift,KeyCode.RightShift,KeyCode.LeftWindows,KeyCode.RightWindows};
 static string KeyName(KeyCode key){
  switch(key){
   case KeyCode.LeftControl:return "左 Ctrl";
   case KeyCode.RightControl:return "右 Ctrl";
   case KeyCode.LeftAlt:return "左 Alt";
   case KeyCode.RightAlt:return "右 Alt";
   case KeyCode.LeftShift:return "左 Shift";
   case KeyCode.RightShift:return "右 Shift";
   case KeyCode.LeftWindows:return "左 Win";
   case KeyCode.RightWindows:return "右 Win";
   case KeyCode.None:return "未绑定";
   default:return key.ToString();
  }
 }
 static string KeyLabel(KeyboardShortcut key){
  string label="";
  foreach(var mod in key.Modifiers)label+=KeyName(mod)+" + ";
  return label+KeyName(key.MainKey);
 }
 void CaptureKey(){
  if(binding==null||ev.type!=EventType.KeyDown)return;
  var key=ev.keyCode;
  if(key==KeyCode.Escape){binding=null;ev.Use();return;}
  if(key==KeyCode.None||Array.IndexOf(Mods,key)>=0||key==KeyCode.F12){ev.Use();return;}
  var keys=Mods.Where(k=>Input.GetKey(k)).ToArray();
  Set(binding.entry,new KeyboardShortcut(key,keys));binding=null;ev.Use();
 }
 static bool IsTint(ConfigEntryBase e)=>e is ConfigEntry<Color> ||
  e is ConfigEntry<string> && (e.Definition.Section=="外轮廓"&&e.Definition.Key=="颜色" ||
  e.Definition.Section.StartsWith("Optics.",StringComparison.Ordinal)&&e.Definition.Key=="shadowColor");
 static Color Tint(ConfigEntryBase e){
  if(e is ConfigEntry<Color> color)return color.Value;
  string hex=((ConfigEntry<string>)e).Value?.Trim().TrimStart('#');
  if(hex==null||hex.Length!=6&&hex.Length!=8||!uint.TryParse(hex,NumberStyles.HexNumber,Invariant,out uint value))
   return new Color(.32f,.23f,.36f);
  if(hex.Length==6)value=(value<<8)|255;
  Color result=Hex(value>>8);result.a=(value&255)/255f;return result;
 }
 static string RGBA(Color c){
  int Byte(float channel)=>Mathf.RoundToInt(Mathf.Clamp01(channel)*255);
  return $"{Byte(c.r):X2}{Byte(c.g):X2}{Byte(c.b):X2}{Byte(c.a):X2}";
 }
 void PaintRow(Row row,float y,float w){
  var e=row.entry;
  bool tint=IsTint(e);
  float height=tint?132:50;
  var rect=R(2,y,w-9,height);
  var over=Over(rect);
  if(over)help=row.path+"   ·   "+row.help;
  Box(rect,over?Hover:Card,7);
  if(row.Changed)Box(R(3,y+12,3,height-24),Amber,2,true);
  float start=Mathf.Min(252,w*.4f);
  var control=R(start,y+11,w-start-82,28);
  bool quick=group==StudioSection.Quick;
  float width=start-24-(row.place.advanced&&!quick?41:0);
  Text(R(17,y+(quick?2:0),width,quick?27:50),row.title,White,Measure(row.title)>width?12:14);
  if(quick)Text(R(17,y+26,width,19),row.path,Soft,11);
  else if(row.place.advanced){
   Box(R(start-47,y+15,37,20),Track,4);
   Text(R(start-47,y+15,37,20),"进阶",Soft,11,TextAnchor.MiddleCenter);
  }
  var reset=R(w-61,y+11,44,28);
  if(Button(reset,"重置")){
   Set(e,e.DefaultValue);CancelInput();
  }
  if(Limits(row,out float lo,out float hi))Number(row,control,lo,hi);
  else if(e is ConfigEntry<bool> flag){
   if(row.clearFace!=null&&Button(R(control.x,control.y,Mathf.Min(106,control.width-52),28),"表情归零")){
    row.clearFace();CancelInput();
   }
   var sw=R(control.xMax-44,y+13,44,24);
   bool on=flag.Value;float u=switches.TryGetValue(row,out var n)?n:on?1:0;
   Box(sw,Color.Lerp(Track,Mint,u),12,true);
   Box(R(sw.x+4+20*u,sw.y+4,16,16),Color.Lerp(White,Ink,u),8,true);
   if(Hit(sw))Set(e,!on);
  }else if(e is ConfigEntry<string> option&&row.choices!=null&&row.choices.Length!=0){
   int i=Array.IndexOf(row.choices,option.Value),n=row.choices.Length;
   if(Button(R(control.x,control.y,30,28),"‹"))Set(e,row.choices[(i+n-1)%n]);
   Text(R(control.x+31,control.y,control.width-62,28),option.Value,Mint,13,TextAnchor.MiddleCenter);
   if(Button(R(control.xMax-30,control.y,30,28),"›"))Set(e,row.choices[(i+1)%n]);
  }else if(e is ConfigEntry<KeyboardShortcut> key){
   if(Button(control,binding==row?"按组合键 · Esc 取消":KeyLabel(key.Value),binding==row))binding=binding==row?null:row;
  }else if(tint){
   Color c=Tint(e);
   Box(R(17,y+52,52,52),c,8,true);
   Text(R(79,y+54,start-86,40),"#"+RGBA(c),Soft,13);
   bool rgb=e.Definition.Key=="shadowColor";
   for(int j=0;j<(rgb?3:4);j++){
    var line=R(control.x+25,y+6+j*30,control.width-80,28);
    if(Hit(line)||sliding==row&&dragChannel==j&&Moving){
     sliding=row;dragChannel=j;c[j]=Mathf.InverseLerp(line.x,line.xMax,ev.mousePosition.x);
     if(e is ConfigEntry<Color>)Set(e,c);else Set(e,rgb?RGBA(c).Substring(0,6):RGBA(c));
    }
    Text(R(line.x-24,line.y,20,28),"RGBA"[j].ToString(),Soft,13);
    Bar(line,c[j]);Text(R(line.xMax+12,line.y,43,28),Mathf.RoundToInt(c[j]*255).ToString(),White,13,TextAnchor.MiddleRight);
   }
  }else Text(control,e.GetSerializedValue(),White,13);
 }

 void ScrollBar(Rect viewport,float content,bool nav){
  float limit=Mathf.Max(0,content-viewport.height);
  float target=Mathf.Clamp(nav?navGoal:goal,0,limit);
  if(ev.type==EventType.ScrollWheel&&Over(viewport)){
   target=Mathf.Clamp(target+ev.delta.y*27,0,limit);ev.Use();
  }
  if(limit>0){
   float thumb=Mathf.Max(28,viewport.height*viewport.height/content);
   var track=R(viewport.xMax-6,viewport.y,6,viewport.height);
   float top=viewport.y+(viewport.height-thumb)*Mathf.Clamp01((nav?navScroll:scroll)/limit);
   if(Hit(track)){
    dragSide=nav;dragBar=!nav;
    barOffset=ev.mousePosition.y>=top&&ev.mousePosition.y<=top+thumb?ev.mousePosition.y-top:thumb*.5f;
   }
   if(nav?dragSide:dragBar){
    target=limit*Mathf.Clamp01((ev.mousePosition.y-track.y-barOffset)/(track.height-thumb));
    if(nav)navScroll=target;else scroll=target;
   }
   Box(track,Background,3);Box(R(track.x,top,6,thumb),Over(track)?Mint:Track,3,true);
  }
  if(nav){navGoal=target;navScroll=Mathf.Clamp(navScroll,0,limit);}
  else{goal=target;scroll=Mathf.Clamp(scroll,0,limit);}
 }
 // The wardrobe belongs to the menu, not the settings index. A role
 // settings tab can be inspected without applying its outfit.
 internal sealed class Closet {
  public sealed class Entry {
   public string id,label,reason;
   public bool current;
  }
  public readonly List<Entry> rows=new List<Entry>();
  public Action refresh;
  public Action<string> apply;
  public ConfigEntry<bool> all,worn;
  public readonly List<Entry> sounds=new List<Entry>();
  public Action<string> voices;
  public string voiceMessage;
  public ConfigEntry<bool>[] slots;
  public string[] names;
  public string message;
  public bool busy;
 }
 internal string SelectedRole=>choosing||page==Common?null:page;
 internal string SwitchText,SwitchHelp;
 internal bool CanSwitch;
 internal Action<string> SwitchRole;
 internal void MarkActive(string name)=>active=name;
 internal Closet closet;
 internal bool choosing;
 int outfitPage;
 internal void Chosen(string label){
  active=label;
  if(choosing&&pages.Contains(label))SelectPage(label);
 }
 bool voiceTab;
 void ShowCloset(float x,float width){
  const int perPage=6;
  help="只影响本机外观。装备仍在原槽位，手持武器、第一人称和其他玩家不受影响。";
  Text(R(x,15,width-275,36),voiceTab?"切换语音":"切换角色 / 显示装备",White,22,TextAnchor.MiddleLeft,true);
  if(Button(R(x+width-246,16,95,33),voiceTab?"切换角色":"切换语音")&&!closet.busy){
   voiceTab=!voiceTab;outfitPage=0;
   if(voiceTab)closet.voices?.Invoke(null);else closet.refresh?.Invoke();
  }
  var rows=voiceTab?closet.sounds:closet.rows;
  if(Button(R(x+width-142,16,94,33),"返回设置")){choosing=false;CancelInput();}
  if(Button(R(x+width-38,16,38,33),"×"))Close();
  Text(R(x,54,width-114,28),(voiceTab?closet.voiceMessage:closet.message)??"",Mint,14);
  if(Button(R(x+width-103,54,103,28),"刷新列表")&&!closet.busy){if(voiceTab)closet.voices?.Invoke(null);else closet.refresh?.Invoke();}
  Text(R(x,88,width,23),voiceTab?"只修改当前 PMC 的声音，切换角色时会保留。":"整套替换头部、上衣、手套和下装，保留语音与装备。",Soft,13);
  int count=rows.Count,last=Math.Max(0,(count-1)/perPage);
  outfitPage=Mathf.Clamp(outfitPage,0,last);
  if(ev.type==EventType.ScrollWheel&&Over(R(x,112,width,296))){
   outfitPage=Mathf.Clamp(outfitPage+Math.Sign(ev.delta.y),0,last);ev.Use();
  }
  for(int j=0;j<perPage&&outfitPage*perPage+j<count;j++){
   var item=rows[outfitPage*perPage+j];float y=119+j*47;
   bool ok=!closet.busy&&string.IsNullOrEmpty(item.reason);
   var row=R(x,y,width,41);
   Box(row,item.current?Active:Over(row)&&ok?Hover:Card,7);
   bool showId=item.id!=item.label;
   Text(R(x+15,y,width-231,showId?23:41),item.label,item.current?Mint:White,15,TextAnchor.MiddleLeft,true);
   if(showId)Text(R(x+15,y+21,width-231,17),item.id,Soft,12);
   if(item.current&&!closet.busy)Text(R(x+width-213,y,88,41),voiceTab?"当前语音":"当前角色",Mint,13,TextAnchor.MiddleRight);
   if(!ok)Text(R(x+width-196,y,181,41),closet.busy?"请稍候":item.reason,Soft,13,TextAnchor.MiddleRight);
   else if(voiceTab){
    if(!item.current&&Button(R(x+width-106,y+5,98,31),"使用语音",true))closet.voices?.Invoke(item.id);
   }else if(Button(R(x+width-106,y+5,98,31),item.current?"刷新预览":"整套换上",!item.current))closet.apply?.Invoke(item.id);
  }
  if(count==0)Text(R(x,159,width,42),voiceTab?"暂无可用语音":"尚未载入角色包",Soft,15,TextAnchor.MiddleCenter);
  Text(R(x,404,260,31),"共 "+count+(voiceTab?" 种":" 套")+"     ·     第 "+(outfitPage+1)+" / "+(last+1)+" 页",Soft,13);
  if(last>0){
   if(Button(R(x+width-174,403,82,31),"上一页")&&outfitPage>0)outfitPage--;
   if(Button(R(x+width-82,403,82,31),"下一页")&&outfitPage<last)outfitPage++;
  }
  Box(R(x,447,width,1),Track,0);
  bool hide=closet.all.Value,worn=closet.worn.Value&&!hide;
  if(Button(R(x+width-414,461,131,35),worn?"恢复分项设置":"装备幻化",worn)){
   Set(closet.all,false);Set(closet.worn,!worn);
  }
  Text(R(x,461,290,36),"装备显示",White,18,TextAnchor.MiddleLeft,true);
  if(Button(R(x+width-274,461,122,35),"全部显示")){
   Set(closet.all,false);Set(closet.worn,false);foreach(var slot in closet.slots)Set(slot,false);
  }
  if(Button(R(x+width-143,461,143,35),hide?"取消全部隐藏":"一键隐藏装备",true))Set(closet.all,!hide);
  Text(R(x,499,width,26),hide?"已隐藏全部装备。再次点击恢复分项设置，点击部位也可单独显示。" :worn?"仅隐藏穿戴，保留武器。再次点击恢复分项设置。":"点击部位切换显示状态，设置会自动保存。",Soft,13);
  float cell=(width+9)/4;
  for(int j=0;j<closet.slots.Length;j++){
   var setting=closet.slots[j];
   bool hidden=OutfitPolicy.Hidden(hide,worn,j,setting.Value);
   if(Button(R(x+(j%4)*cell,532+(j/4)*39,cell-9,32),closet.names[j]+(hidden?"  ·  隐藏":"  ·  显示"),!hidden)){
    if(hide||worn){
     for(int i=0;i<closet.slots.Length;i++)Set(closet.slots[i],OutfitPolicy.Hidden(hide,worn,i,false));
     Set(closet.all,false);Set(closet.worn,false);
    }
    Set(setting,!hidden);
   }
  }
 }
 void Sidebar(float h){
  const float w=208;
  Box(R(0,0,w,h),Rail,12);
  Box(R(19,20,34,34),Mint,10,true);
  Text(R(19,20,34,34),"CB",Ink,15,TextAnchor.MiddleCenter,true);
  Text(R(64,16,139,28),"角色工坊",White,19,TextAnchor.MiddleLeft,true);
  Text(R(64,42,139,17),"CHARACTER BRIDGE",Soft,10);
  bool showSwitch=SelectedRole!=null&&SwitchRole!=null;
  float height=h-(closet==null?268:306)-(showSwitch?42:0);
  var viewport=R(9,74,w-14,height);
  ScrollBar(viewport,pages.Count*43+38,true);
  GUI.BeginGroup(viewport);
  try{
   float y=-navScroll+2;
   foreach(var name in pages){
    if(name!=Common&&name==pages[1]){
     Text(R(13,y,140,33),"角色专属",Soft,12);y+=34;
    }
    if(y+40>=0&&y<height){
     Rect r=R(2,y,w-29,38);
     bool chosen=!choosing&&page==name;
     if(chosen||Over(r))Box(r,chosen?Active:Hover,7);
     if(chosen)Box(R(r.x,y+9,3,20),Mint,2,true);
     Text(R(15,y,124,38),name,chosen?Mint:White,15,TextAnchor.MiddleLeft,chosen);
     if(name==active)Box(R(129,y+16,6,6),Mint,3,true);
     Text(R(139,y,29,38),counts.TryGetValue(name,out int n)?n.ToString():"0",chosen?Mint:Soft,12,TextAnchor.MiddleRight);
     if(Hit(r)){choosing=false;SelectPage(name);}
    }
    y+=43;
   }
  }finally{GUI.EndGroup();}
  if(showSwitch){
   var button=R(18,h-(closet==null?226:264),w-36,33);
   Box(button,CanSwitch?Mint:page==active?Active:Card,6,CanSwitch);
   Text(button,SwitchText??"检查中…",CanSwitch?Ink:page==active?Mint:Soft,14,TextAnchor.MiddleCenter,true);
   if(Over(button))help=SwitchHelp;
   if(CanSwitch&&Hit(button))SwitchRole(page);
  }
  if(closet!=null&&Button(R(18,h-222,w-36,31),choosing?"返回设置":"切换角色 / 显示装备",true)){
   CommitNumber();CancelInput();clearFocus=true;choosing=!choosing;
   if(choosing){outfitPage=0;closet.refresh?.Invoke();}
  }
  var pass=R(18,h-184,w-36,31);
  if(Button(pass,AllowBackground?"面板外操作   开":"面板外操作   关",AllowBackground))Set(background,!AllowBackground);
  if(Over(pass))help="开启后，可在菜单或库存中操作面板外的区域。战局移动和射击仍锁定。";
  Box(R(18,h-143,w-36,1),Track,0);
  Text(R(20,h-136,70,26),"面板缩放",White,13);
  if(Button(R(91,h-135,44,24),"重置"))Set(zoom,DefaultScale);
  Text(R(137,h-136,51,26),Format(Zoom,true),Mint,13,TextAnchor.MiddleRight);
  if(Hit(ZoomBar)){
   // Keep both the hit target and the visible thumb under the pointer while resizing.
   zoomMatrix=GUI.matrix;
   zoomDrag=true;
   DragZoom(ev.mousePosition.x);
  }
  if(!zoomDrag)Bar(ZoomBar,Mathf.InverseLerp(MinScale,1,Zoom));
  Text(R(20,h-74,112,26),"面板不透明度",White,13);
  Text(R(137,h-74,51,26),Format(alpha.Value,true),Mint,13,TextAnchor.MiddleRight);
  var bar=R(23,h-46,w-46,28);
  if(Hit(bar)||alphaDrag&&Moving){
   alphaDrag=true;Set(alpha,Mathf.Round(Mathf.Lerp(.28f,1,Mathf.InverseLerp(bar.x,bar.xMax,ev.mousePosition.x))*100)/100);
  }
  Bar(bar,Mathf.InverseLerp(.28f,1,alpha.Value));
 }
 float Header(float x,float w){
  var searchBox=R(x+w-365,21,153,34);
  var pin=R(x+w-206,21,57,34);
  if(Button(pin,"保留",keepSearch.Value))Set(keepSearch,!keepSearch.Value);
  if(Over(pin))help="切换角色或板块时保留搜索词。点击 × 或按 Esc 清空。";
  Text(R(x,14,w-530,45),page,White,22,TextAnchor.MiddleLeft,true);
  if(Button(R(x+w-519,21,65,34),"收起")){
   CancelInput();miniAnchor=anchor;mini=true;
  }
  if(Button(R(x+w-445,21,67,34),"居中"))Place(new Vector2(.5f,.5f));
  Box(searchBox,Card,7);
  GUI.SetNextControlName("CB.Studio.Search");
  var q=GUI.TextField(R(searchBox.x+6,21,searchBox.width-36,34),search,56,field);
  if(find){GUI.FocusControl("CB.Studio.Search");find=false;}
  searchFocused=GUI.GetNameOfFocusedControl()=="CB.Studio.Search";
  if(search.Length==0&&GUI.GetNameOfFocusedControl()!="CB.Studio.Search")
   Text(R(searchBox.x+10,21,138,34),"搜索    Ctrl+F",Soft,14);
  if(search.Length!=0&&Button(R(searchBox.xMax-29,25,25,26),"×"))q="";
  if(q!=search){search=q;Results();}
  if(Button(R(x+w-141,21,91,34),"只看已改",onlyChanged)){onlyChanged=!onlyChanged;Results();}
  if(Button(R(x+w-38,21,38,34),"×"))Close();
  float tw=(w-6*(groups.Count-1))/groups.Count;
  for(int i=0;i<groups.Count;i++){
   string name=groups[i];
   var r=R(x+(tw+6)*i,69,tw,34);
   bool selected=group==name;
   if(Button(r,name,selected))ChooseTab(name);
   if(selected)Box(R(r.x+tw*.25f,r.yMax-2,tw*.5f,2),Mint,1,true);
   if(Over(r)&&name==All)help="查看当前页全部项目，包含所有进阶设置。";
  }
  if(group==All||group==StudioSection.Quick)return 115;
  float y=112,at=x;
  float limit=x+w-132;
  string pick=null;
  foreach(var sub in topics){
   string caption=sub==All?"概览":sub;
   float width=Mathf.Max(56,Mathf.Ceil(Measure(caption))+23);
   if(at+width>limit){at=x;y+=32;}
   var r=R(at,y,width,27);
   if(sub==topic||Over(r))Box(r,sub==topic?Track:Hover,6);
   Text(r,caption,sub==topic?White:Soft,14,TextAnchor.MiddleCenter,sub==topic);
   if(Hit(r))pick=sub;
   at+=width+5;
  }
  if(pick!=null){CommitNumber();CancelInput();topic=pick;advanced=false;Filter();}
  if(advancedCount>0){
   var r=R(x+w-122,111,122,29);
   if(Button(r,(advanced?"收起进阶":"进阶选项")+"  "+advancedCount,advanced)){
    CommitNumber();CancelInput();advanced=!advanced;Filter();
   }
   if(!advanced&&advancedChanged>0)Box(R(r.x+6,r.y+12,5,5),Amber,3,true);
   if(Over(r))help="展开或收起当前分类的精细调整。收起不会重置数值。";
  }
  return y+40;
 }
 void Rows(Rect viewport){
  float size=0;string last=null;
  foreach(var row in shown){
   if(group!=StudioSection.Quick&&last!=row.path){last=row.path;size+=31;}
   size+=IsTint(row.entry)?139:57;
  }
  ScrollBar(viewport,size,false);
  GUI.BeginGroup(viewport);
  try{
   float y=-scroll+slide*slide*12;
   if(shown.Count==0)Text(R(0,20,viewport.width,60),"没有符合条件的设置",Soft,15,TextAnchor.MiddleCenter);
   last=null;
   foreach(var row in shown){
    if(group!=StudioSection.Quick&&last!=row.path){
     last=row.path;
     if(y+31>=0&&y<viewport.height)Text(R(4,y,viewport.width,29),last,Mint,13,TextAnchor.MiddleLeft,true);
     y+=31;
    }
    float step=IsTint(row.entry)?139:57;
    if(y+step>0&&y<viewport.height)PaintRow(row,y,viewport.width-5);
    y+=step;
   }
  }finally{GUI.EndGroup();}
 }
 const float PanelHeight=StudioLayout.Height;
 static float ValidAnchor(float value)=>float.IsNaN(value)?.5f:Mathf.Clamp01(value);
 StudioLayout Layout(float width,float height)=>new StudioLayout(width,height,Zoom,mini?miniAnchor:anchor,18*(1-phase)*(1-phase)*(1-phase),mini);
 void Place(Vector2 value){
  if(mini){miniAnchor=value;return;}
  anchor=value;Set(anchorX,value.x);Set(anchorY,value.y);
 }
 static readonly Rect ZoomBar=R(23,PanelHeight-108,162,28);
 float Zoom=>float.IsNaN(zoom.Value)?DefaultScale:Mathf.Clamp(zoom.Value,MinScale,1);
 void DragZoom(float x){
  float ratio=Mathf.InverseLerp(ZoomBar.xMin,ZoomBar.xMax,x);
  Set(zoom,Mathf.Round(Mathf.Lerp(MinScale,1,ratio)*100)/100);
 }
 public void Draw(bool passPointer=false)=>DrawArea(Screen.width,Screen.height,passPointer);
 // Bounds are in IMGUI points. An embedded preview may use a different DPI.
 internal void DrawArea(float screenWidth,float screenHeight,bool passPointer=false){
  Init();ev=Event.current;
  var matrix=GUI.matrix;var prior=GUI.color;int depth=GUI.depth;
  var pointer=ev.mousePosition;
  if(ev.rawType==EventType.MouseUp&&ev.button==0)EndPointerDrag();
  if(passPointer&&(ev.isMouse||ev.type==EventType.ScrollWheel)){
   if(ev.type==EventType.MouseDown){CommitNumber();binding=null;searchFocused=false;GUI.FocusControl(null);}
   return;
  }
  if(zoomDrag&&Moving)DragZoom(zoomMatrix.inverse.MultiplyPoint3x4(pointer).x);
  const float w=StudioLayout.Width,h=PanelHeight;
  var layout=Layout(screenWidth,screenHeight);
  if(resize&&Moving){
   float value=Mathf.Clamp(startZoom+layout.ZoomDelta(pointer-resizeStart),MinScale,1);
   Set(zoom,Mathf.Round(value*100)/100);
   Place(Layout(screenWidth,screenHeight).Anchor(resizeOrigin));
  }else if(dragWindow&&Moving)Place(layout.Anchor(pointer-grab));
  layout=Layout(screenWidth,screenHeight);
  var position=layout.rect.position;
  float scale=layout.scale;
  if(clearFocus){GUI.FocusControl(null);clearFocus=false;}
  if(binding!=null)CaptureKey();
  if(!closing&&ev.type==EventType.KeyDown&&ev.control&&ev.keyCode==KeyCode.F){
   CommitNumber();mini=false;choosing=false;find=true;ev.Use();
  }
  if(ev.type==EventType.KeyDown&&ev.keyCode==KeyCode.Escape){
   if(editing!=null){editing=null;clearFocus=true;}
   else if(choosing)choosing=false;
   else if(search.Length>0){search="";Results();clearFocus=true;}
   else Close();
   ev.Use();
  }
  if(editing!=null){
   if(ev.type==EventType.KeyDown&&(ev.keyCode==KeyCode.Return||ev.keyCode==KeyCode.KeypadEnter)){
    CommitNumber();ev.Use();
   }else if(ev.type==EventType.ScrollWheel||MouseDown&&!numberArea.Contains(GUIUtility.GUIToScreenPoint(pointer)))CommitNumber();
  }
  if(MouseDown&&binding!=null)binding=null;
  var local=(pointer-position)/scale;
  if(!closing&&MouseDown&&R(0,0,mini?288:430,65).Contains(local)){
   if(ev.clickCount==2){mini=false;Place(new Vector2(.5f,.5f));Set(zoom,DefaultScale);dragWindow=false;}
   else{dragWindow=true;grab=pointer-position;}
   ev.Use();
  }
  if(!closing&&!mini&&MouseDown&&R(w-32,h-32,32,32).Contains(local)){
   resize=true;resizeStart=pointer;resizeOrigin=position;startZoom=Zoom;ev.Use();
  }
  float ease=1-Mathf.Pow(1-phase,3);
  opacity=alpha.Value;help=null;
  try{
   GUI.depth=-9000;
   GUI.matrix=Matrix4x4.TRS(new Vector3(position.x,position.y,0),Quaternion.identity,new Vector3(scale,scale,1));
   GUI.color=new Color(1,1,1,ease);
   if(mini){
    Box(R(0,0,StudioLayout.MiniWidth,StudioLayout.MiniHeight),Background,12);
    Text(R(18,11,117,44),"角色工坊",Mint,19,TextAnchor.MiddleLeft,true);
    Text(R(129,12,151,42),page,White,15);
    if(Button(R(293,16,62,34),AllowBackground?"可交互":"已锁定",AllowBackground))Set(background,!AllowBackground);
    if(Button(R(364,16,58,34),"展开"))mini=false;
    if(Button(R(431,16,35,34),"×"))Close();
    if(ev.isMouse||ev.isKey||ev.type==EventType.ScrollWheel)ev.Use();
    return;
   }
   Box(R(0,0,w,h),Background,13);
   Sidebar(h);
   float x=230,width=w-x-21;
   if(choosing)ShowCloset(x,width);
   else{
    float top=Header(x,width);
    Rows(R(x,top,width,h-top-59));
   }
   Box(R(x,h-56,width,1),Track,0);
   var corner=R(w-32,h-32,32,32);
   if(Over(corner)||resize)help="拖动右下角调整大小，双击标题栏恢复默认大小和位置。";
   else if(Over(R(0,0,430,65)))help="拖动标题栏移动窗口，双击恢复默认大小和位置。";
   for(int i=0;i<3;i++)Box(R(w-12-i*5,h-12,3,3),Over(corner)||resize?Mint:Soft,1,true);
   for(int i=0;i<2;i++)Box(R(w-12-i*5,h-17,3,3),Over(corner)||resize?Mint:Soft,1,true);
   Box(R(w-12,h-22,3,3),Over(corner)||resize?Mint:Soft,1,true);
   label.wordWrap=true;
   Text(R(x+2,h-54,width-28,52),help??tip,Soft,13);
   label.wordWrap=false;
   if(zoomDrag){
    GUI.matrix=zoomMatrix;
    Box(R(8,ZoomBar.y-4,250,36),Rail,8,true);
    Bar(ZoomBar,Mathf.InverseLerp(MinScale,1,Zoom));
    Text(R(197,ZoomBar.y,50,28),Format(Zoom,true),Mint,13,TextAnchor.MiddleRight);
   }
   if(ev.isMouse||ev.isKey||ev.type==EventType.ScrollWheel)ev.Use();
  }finally{GUI.matrix=matrix;GUI.color=prior;GUI.depth=depth;}
 }
}
}
