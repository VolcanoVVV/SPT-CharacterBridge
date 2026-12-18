using System;
using UnityEngine;
namespace com.volcano.characterbridge {
public class WheelPainter:IDisposable {
 readonly WheelArt art=new WheelArt();
 readonly float[] glow=new float[8];
 readonly string[] numbers={"01","02","03","04","05","06","07","08"};
 protected Font font;
 protected virtual Matrix4x4 Matrix {get=>GUI.matrix; set=>GUI.matrix=value;}
 GUIStyle label;
 float last;
 protected float alpha;
 static readonly Color white=new Color(.96f,.98f,1),gold=new Color(1,.76f,.29f),ice=new Color(.34f,.92f,1),quiet=new Color(.64f,.75f,.85f),ink=new Color(.029f,.061f,.111f,.971f);
 static Color Tint(Color c,float a){c.a*=a;return c;}
 static float Ease(float v)=>1-Mathf.Pow(1-Mathf.Clamp01(v),3);
 public WheelPainter(){
  font=Font.CreateDynamicFontFromOSFont(new[]{"Microsoft YaHei UI","Microsoft YaHei","SimHei","Arial"},36);
 }
 protected virtual void Pic(Texture tex,float x,float y,float w,float h,Color c){
  GUI.color=Tint(c,alpha);GUI.DrawTexture(new Rect(x-w*.5f,y-h*.5f,w,h),tex);
 }
 protected virtual void Text(string text,float x,float y,float w,float size,Color c,bool bold=true,TextAnchor align=TextAnchor.MiddleCenter){
  if(label==null)label=new GUIStyle(GUI.skin.label){alignment=TextAnchor.MiddleCenter,font=font,richText=false,wordWrap=false,clipping=TextClipping.Clip,padding=new RectOffset(),margin=new RectOffset()};
  GUI.color=Color.white;label.normal.textColor=Tint(c,alpha);label.fontSize=(int)size;label.alignment=align;label.fontStyle=bold?FontStyle.Bold:FontStyle.Normal;
  GUI.Label(new Rect(x-w*.5f,y-size,w,size*2),text,label);
 }
 public Func<Emote,Texture> Thumbnail;
 public Texture Preview;
 public Emote PreviewAction;
 Texture Icon(Emote emote){
  if(emote==null)return art.dot;
  var image=Thumbnail?.Invoke(emote);
  return image?image:emote.icon=="idle"?art.idle:art.dance;
 }
 static readonly Color lemon=new Color(1,.937f,.08f),pale=new Color(.74f,.89f,1),blue=new Color(.28f,.57f,.94f,.63f);
 void IdleBadge(float x,float y){
  Pic(art.card,x,y,43,19,ink);
  Text("IDLE",x,y,41,13,ice);
 }
 void Box(Rect r,Color c,Texture texture=null){Pic(texture?texture:art.card,r.center.x,r.center.y,r.width,r.height,c);}
 void Button(WheelState s,Rect r,string name,Color fg,int size=19){
  Box(r,r.Contains(s.local)?new Color(.36f,.72f,1):blue);
  Text(name,r.center.x,r.center.y,r.width,size,fg);
 }
 GUIStyle inputStyle;
 bool typing;
 void SearchInput(WheelState s){
  if(!s.open||!s.edit||!s.searching){
   if(typing&&GUI.GetNameOfFocusedControl()=="CB_Filter")GUI.FocusControl(null);
   typing=false;return;
  }
  var matrix=Matrix;var old=GUI.color;var depth=GUI.depth;
  try{
   Matrix=Matrix4x4.TRS(s.panel.position,Quaternion.identity,Vector3.one*s.panelScale);
   GUI.depth=-28001;GUI.color=Color.white;
   if(inputStyle==null){
    inputStyle=new GUIStyle(GUIStyle.none){font=font,fontSize=22,alignment=TextAnchor.MiddleLeft,clipping=TextClipping.Clip};
    inputStyle.normal.textColor=inputStyle.focused.textColor=inputStyle.active.textColor=inputStyle.hover.textColor=Color.white;
   }
   GUI.SetNextControlName("CB_Filter");
   s.Search(GUI.TextField(new Rect(83,106,288,50),s.query,42,inputStyle));
   if(!typing||GUI.GetNameOfFocusedControl()!="CB_Filter")GUI.FocusControl("CB_Filter");
   typing=true;
  }finally{Matrix=matrix;GUI.color=old;GUI.depth=depth;}
 }
 void Panel(WheelState s,float time){
  var before=Matrix;float old=alpha;
  float t=Ease((time-s.editTime)/.18f);alpha*=t;
  Matrix=Matrix4x4.TRS(s.panel.position,Quaternion.identity,Vector3.one*s.panelScale);
  Pic(art.panel,385,s.Height*.5f,770,s.Height,new Color(1,1,1,.957f));
  Button(s,WheelState.Back,"‹",white,42);Button(s,WheelState.Forward,"›",white,42);
  Text("动作仓库",344,50,204,32,white);
  for(int i=0;i<8;i++){
   Matrix=PanelMatrix(s)*Matrix4x4.TRS(new Vector3(464,50,0),Quaternion.Euler(0,0,45*i),Vector3.one);
   Pic(art.wedge,0,-27,31,22,s.Page==i?white:Tint(pale,.28f));
  }
  Matrix=PanelMatrix(s);Text((s.Page+1).ToString(),464,50,50,19,white);
  Box(WheelState.SearchBox,s.searching?new Color(.04f,.22f,.46f):blue);
  Pic(art.search,56,131,29,29,s.searching?ice:white);
  if(!s.searching)Text(s.query.Length==0?"搜索动作":s.query,227,131,288,21,s.query.Length==0?pale:white,false,TextAnchor.MiddleLeft);
  Button(s,WheelState.SortBox,"",white);
  Text("排序",467,131,68,17,pale);Text(s.sort==0?"默认顺序":s.sort==1?"名称":"时长",548,131,112,20,white);
  Box(WheelState.FilterBox,s.onlyFavorites?lemon:blue);
  Pic(art.heart,656,131,24,24,s.onlyFavorites?ink:white);
  Text("收藏",704,131,60,19,s.onlyFavorites?ink:white);
  int end=Math.Min(s.shown.Count,s.first+s.Rows*s.Columns);
  for(int j=s.first;j<end;j++){
   var a=s.shown[j];int i=j-s.first;Rect r=s.Cell(i);
   bool sel=s.selected==a.id,hover=s.hover==j,star=s.Star(a.id);
   int slot=s.AssignedSlot(a.id);
   bool big=s.Columns==2;
   float cx=r.center.x,cy=r.center.y;
   if(sel||hover){
    Pic(art.card,cx,cy,r.width+12,r.height+12,sel?ice:white);
    Pic(art.card,cx,cy,r.width+7,r.height+7,sel?lemon:ice);
   }
   Box(r,white,a.icon=="idle"?art.azure:art.aqua);
   float icon=Mathf.Min(r.height*(big?.69f:.56f),r.width*.76f);
   float y=cy-r.height*(big?.076f:.015f);
   if(a.IsIdle&&!big){icon*=.78f;y-=6;}
   var image=Icon(a);Pic(image,cx+2,y+5,icon,icon,Tint(ink,.19f));Pic(image,cx,y,icon,icon,white);
   Pic(art.disk,r.xMax-22,r.y+22,big?37:30,big?37:30,Tint(ink,star?.95f:.48f));
   Pic(art.heart,r.xMax-22,r.y+22,big?23:18,big?23:18,star?lemon:Tint(white,.9f));
   if(big){
    Text(a.name,cx,r.yMax-55,r.width-36,25,white);
    Text(a.Seconds.ToString("0.0")+" 秒   /   "+(a.sound?"带音轨":"循环"),cx,r.yMax-24,r.width-70,17,pale);
   }else Text(a.name,cx,r.yMax-19,r.width-6,s.Columns==6?15:18,white);
   if(slot>0){
    Pic(art.card,r.x+21,r.y+22,31,31,sel?lemon:Tint(ink,.63f));
    Text(slot.ToString(),r.x+21,r.y+22,28,19,sel?ink:white);
   }else Pic(art.dot,r.x+16,r.y+16,24,24,white);
   if(a.IsIdle)IdleBadge(cx,big?r.y+20:r.yMax-43);
   if(big&&sel){Pic(art.card,r.xMax-31,r.yMax-26,39,30,lemon);Text("✓",r.xMax-31,r.yMax-26,35,18,ink);}
  }
  if(end==0){
   Text(s.onlyFavorites?"暂无匹配的收藏":"未找到动作",357,185+s.GridHeight*.5f-17,623,25,white);
   Text("更换搜索词或调整收藏筛选",357,185+s.GridHeight*.5f+18,620,18,pale,false);
  }
  if(s.MaxFirst>0){
   Button(s,s.Up,"",white);Button(s,s.Bottom,"",white);
   Pic(art.up,s.Up.center.x,s.Up.center.y,27,27,white);
   Pic(art.down,s.Bottom.center.x,s.Bottom.center.y,27,27,white);
   var rail=s.Rail;
   Pic(art.card,rail.center.x,rail.center.y,8,rail.height,Tint(white,.23f));
   float thumb=rail.height*Mathf.Max(.12f,(float)(s.Columns*s.Rows)/s.shown.Count);
   Pic(art.card,rail.center.x,rail.y+thumb*.5f+(rail.height-thumb)*s.first/s.MaxFirst,10,thumb,white);
  }
  Pic(Texture2D.whiteTexture,385,s.Height-93,709,1,Tint(pale,.34f));
  string tip=s.selected>0?s.byId[s.selected].name+"   ·   拖至左侧格子":s.shown.Count+" 项   ·   左键播放   /   拖入左侧转盘";
  Text(tip,292,s.Height-51,520,20,white,true,TextAnchor.MiddleLeft);
  Button(s,s.Quit,"Esc   返回",white);
  Matrix=before;alpha=old;
 }
 static Matrix4x4 PanelMatrix(WheelState s)=>Matrix4x4.TRS(s.panel.position,Quaternion.identity,Vector3.one*s.panelScale);

 public Texture Backdrop;
 public void Draw(WheelState s,float time,int active,string key){
  if(s!=null&&Event.current.type!=EventType.Repaint)SearchInput(s);
  if(s==null||(!s.open&&time-s.closed>=.15f)||Event.current.type!=EventType.Repaint)return;
  var oldMat=GUI.matrix;var oldColor=GUI.color;int oldDepth=GUI.depth;
  try{
   GUI.depth=-28000;
   Paint(s,time,active,key,Screen.width,Screen.height);
   SearchInput(s);
  }finally{GUI.matrix=oldMat;GUI.color=oldColor;GUI.depth=oldDepth;}
 }
 protected void Paint(WheelState s,float time,int active,string key,float width,float height){
   Matrix=Matrix4x4.identity;
   float dt=Mathf.Clamp(time-last,0,.08f);last=time;
   alpha=s.open?Ease((time-s.opened)/.155f):1-Ease((time-s.closed)/.15f);
   if(s.edit&&Backdrop)Pic(Backdrop,width*.5f,height*.5f,width,height,Tint(white,.62f*Ease((time-s.editTime)/.17f)));
   Pic(Texture2D.whiteTexture,width*.5f,height*.5f,width,height,new Color(.008f,.023f,.065f,s.edit?.18f:.24f));
   var accent=s.edit?lemon:ice;
   var pos=s.center;
   var basis=Matrix4x4.TRS(pos,Quaternion.identity,Vector3.one*s.scale);
   Matrix=basis;
   if(s.edit&&s.open&&Preview&&PreviewAction!=null&&s.PreviewMove==PreviewAction){
    Pic(art.panel,0,0,706,812,new Color(1,1,1,.97f));
    Text("动作预览",0,-353,600,31,ice);
    Pic(Preview,0,-19,590,590,Color.white);
    Text(PreviewAction.name,0,303,650,32,white);
    Text("左键播放   /   拖动分配到转盘",0,354,640,21,pale,false);
    Panel(s,time);
    return;
   }
   Pic(art.card,0,-368,207,88,Tint(ink,.69f));
   Text("动作转盘",0,-372,490,34,white);
   Text(s.edit?"E D I T":"E M O T E S",0,-337,330,15,accent);
   float opening=.82f+.18f*alpha;
   float slide=s.turn*(1-Ease((time-s.turnTime)/.21f));
   Pic(art.soft,0,0,800,800,new Color(.01f,.055f,.11f,.86f));
   Pic(art.ring,0,0,630*opening,630*opening,Tint(accent,.33f));
   for(int i=0;i<8;i++){
    var action=s.Slot(i);bool selected=s.hot==i;bool playing=action!=null&&active==action.id;
    glow[i]=Mathf.MoveTowards(glow[i],selected?1:0,dt*12);
    float pop=s.assigned==i?1-Ease((time-s.assignedTime)/.4f):0;
    float v=glow[i];float angle=45*i+slide*17+(1-alpha)*-12;
    float z=opening*(1+pop*.04f);
    float offset=9*v+pop*7;
    var rot=Quaternion.Euler(0,0,angle);
    Matrix=basis*Matrix4x4.TRS(Vector3.zero,rot,Vector3.one*z);
    Color face=action==null?new Color(.076f,.149f,.239f,.92f):new Color(.065f,.265f,.40f,.975f);
    Pic(art.wedge,0,-209-offset,238,212,Color.Lerp(face,s.edit?lemon:ice,v));
    Pic(art.arc,0,-209-offset,238,212,playing?gold:action!=null?ice:Tint(quiet,.6f));
    Vector3 p=rot*new Vector3(0,(-209-offset)*z,0);
    Matrix=basis*Matrix4x4.Translate(p);
    var fg=Color.Lerp(action!=null?white:quiet,ink,v);
    Pic(Icon(action),0,action==null?0:-8,action==null?34:85,action==null?34:85,fg);
    if(action!=null)Text(action.name,0,47,156,22,fg);
    Text(numbers[i],0,-64,75,17,Color.Lerp(action==null?Tint(quiet,.64f):ice,ink,v));
    if(playing)Pic(art.disk,23,-64,8,8,gold);
    if(action!=null&&action.IsIdle)IdleBadge(48,-39);
   }
   Matrix=basis;
   bool stop=s.CanStop(active);
   Pic(art.disk,0,0,218,218,stop?new Color(.26f,.095f,.09f,.98f):ink);
   Pic(art.ring,0,0,214,214,stop?gold:accent);
   var focus=s.Slot(s.hot);
   string title=focus?.name??(s.hot>=0?"空位":s.edit?"编辑中":"选择动作");
   Text("转盘  "+numbers[s.Page]+" / 08",0,-43,180,19,accent);
   Text(stop?"停止动作":title,0,0,195,stop?31:27,stop?gold:white);
   string hint=s.edit?s.selected>0?"拖入目标格":"右侧选择动作":s.edited?"松开退出":focus==null?"松开取消":focus.id==active?"松开停止":"松开播放";
   Text(stop?"松开 "+key+" 或点击":hint,0,42,180,20,stop?white:quiet,false);
   for(int i=0;i<8;i++)Pic(art.card,(i-3.5f)*29,346,i==s.Page?27:15,6,i==s.Page?accent:Tint(quiet,.5f));
   Pic(art.card,0,386,548,51,Tint(ink,.76f));
   Text(s.edit?(s.pinned?"滚轮换页   /   右键清空   /   Esc 保存":"滚轮换页   /   右键清空   /   松开 "+key+" 保存"):active>0&&!s.edited?"中心停止   /   滚轮换页   /   R 动作仓库   /   Esc 返回":key+" 按住   /   滚轮换页   /   R 动作仓库   /   Esc 退出",0,387,690,22,white);
   if(s.edit)Panel(s,time);
   if(s.dragging&&s.selected>0){
    var mv=(s.pointer-pos)/s.scale;Pic(art.disk,mv.x+16,mv.y-12,64,64,gold);Pic(Icon(s.byId[s.selected]),mv.x+16,mv.y-12,53,53,ink);
   }
 }
 public void Dispose(){art.Dispose();if(font){if(Application.isPlaying)UnityEngine.Object.Destroy(font);else UnityEngine.Object.DestroyImmediate(font);}}
}
}