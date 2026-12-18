using System;
using System.Collections.Generic;
using UnityEngine;
namespace com.volcano.characterbridge {
// Slot -1 is a favorite. Different roles may use the same numeric idle ID.
[Serializable] public sealed class IdlePin {
 public string role,clip;
 public int slot;
}
[Serializable] public sealed class WheelLayout {
 public List<IdlePin> idles=new List<IdlePin>();
 public int page;
 public int[] favorites=Array.Empty<int>();
 public int[] slots=new int[64];
 public bool Valid=>page>=0&&page<8&&slots!=null&&slots.Length==64&&Array.TrueForAll(slots,n=>n>=0&&n<=254)&&
  (idles==null||idles.TrueForAll(x=>x!=null&&x.slot>=-1&&x.slot<64&&!string.IsNullOrEmpty(x.clip)&&x.role!=null));
 public static WheelLayout Initial(Emote[] items){
  var layout=new WheelLayout();
  var shared=Array.FindAll(items,x=>!x.IsIdle);
  for(int i=0;i<Math.Min(8,shared.Length);i++)layout.slots[shared.Length==2?i*2:i]=shared[i].id;
  return layout;
 }
}
public sealed class WheelState {
 public readonly WheelLayout layout;
 public readonly Emote[] all;
 public readonly Emote[] byId=new Emote[255];
 public readonly List<Emote> shown=new List<Emote>();
 public const int Stop=0;
 public bool centerHot;
 public bool CanStop(int active)=>active>0&&!edited&&!edit&&centerHot;
 public bool open,edit,dirty,edited,dragging,searching,onlyFavorites,exit,pinned;
 public int hot=-1,hover=-1,selected,first,assigned=-1,sort;
 public string query="";
 public Vector2 pointer,local;
 public float opened,closed=-100,editTime=-100,turnTime=-100,assignedTime=-100;
 public int turn;
 int pressed=-1;
 bool scrolling;
 int direct;
 public bool Manipulating=>pressed>=0||dragging||scrolling;
 public Emote PreviewMove=>open&&edit&&!Manipulating&&hover>=first&&hover<shown.Count&&
  !Heart(hover-first).Contains(local)&&shown[hover].data!=null?shown[hover]:null;
 Vector2 start;
 public float scale,panelScale;
 public Vector2 center;
 public Rect panel;
 public int Page=>layout.page;
 readonly string role;
 readonly Emote[] overrides=new Emote[64];
 public Emote Slot(int i){
  if(i<0)return null;
  int k=Page*8+i;
  if(overrides[k]!=null)return overrides[k];
  var shared=byId[layout.slots[k]];
  return shared!=null&&shared.IsIdle?null:shared;
 }
 public int AssignedSlot(int id){for(int i=0;i<8;i++)if(Slot(i)?.id==id)return i+1;return 0;}
 public WheelState(Emote[] catalog,WheelLayout layout):this(catalog,layout,""){}
 public WheelState(Emote[] catalog,WheelLayout layout,string role){
  all=catalog;this.layout=layout;this.role=role;
  foreach(var a in all)byId[a.id]=a;
  if(layout.favorites==null)layout.favorites=Array.Empty<int>();
  if(layout.idles==null)layout.idles=new List<IdlePin>();
  foreach(var pin in layout.idles)if(pin.role==role&&pin.slot>=0){
   foreach(var a in catalog)if(a.IsIdle&&a.clip==pin.clip){overrides[pin.slot]=a;break;}
  }
  Refresh();
 }
 public bool Star(int id){
  var a=byId[id];
  if(a==null||!a.IsIdle)return Array.IndexOf(layout.favorites,id)>=0;
  foreach(var pin in layout.idles)if(pin.slot==-1&&pin.role==role&&pin.clip==a.clip)return true;
  return false;
 }
 void Favorite(int id){
  var a=byId[id];
  if(a.IsIdle){
   if(layout.idles.RemoveAll(x=>x.slot==-1&&x.role==role&&x.clip==a.clip)==0)
    layout.idles.Add(new IdlePin{role=role,clip=a.clip,slot=-1});
  }else{
   var list=new List<int>(layout.favorites);if(!list.Remove(id))list.Add(id);
   layout.favorites=list.ToArray();
  }
  dirty=true;Refresh(false);
 }
 public void Search(string text){if(text==query)return;query=text??"";Refresh();}
 void Refresh(bool reset=true){
  shown.Clear();string q=query.Trim();
  foreach(var e in all)if((!onlyFavorites||Star(e.id))&&(q.Length==0||(e.IsIdle&&"IDLE".IndexOf(q,StringComparison.OrdinalIgnoreCase)>=0)||e.name.IndexOf(q,StringComparison.OrdinalIgnoreCase)>=0||
    (e.clip??"").IndexOf(q,StringComparison.OrdinalIgnoreCase)>=0||e.id.ToString()==q))shown.Add(e);
  if(sort==1)shown.Sort((a,b)=>StringComparer.CurrentCultureIgnoreCase.Compare(a.name,b.name));
  if(sort==2)shown.Sort((a,b)=>a.Seconds.CompareTo(b.Seconds));
  if(reset)first=0;
  first=Math.Min(first,MaxFirst);hover=pressed=-1;dragging=false;
 }
 public int Columns=>all.Length<=2?2:all.Length<=4?4:6;
 public int Rows=>Columns==2?1:Columns==4?2:4;
 public int MaxFirst=>Math.Max(0,((shown.Count+Columns-1)/Columns-Rows)*Columns);
 public float GridHeight=>Columns==2?352:Columns==4?416:528;
 public float Height=>GridHeight+288;
 public static readonly Rect SearchBox=new Rect(28,101,356,60), SortBox=new Rect(414,101,200,60), FilterBox=new Rect(629,101,113,60),
  Back=new Rect(155,23,54,54),Forward=new Rect(559,23,54,54);
 public Rect Up=>new Rect(710,185,44,44);
 public Rect Bottom=>new Rect(710,185+GridHeight-46,44,44);
 public Rect Rail=>new Rect(710,232,44,GridHeight-98);
 public Rect Quit=>new Rect(601,Height-74,140,50);
 public Rect Cell(int i){
  float dx=684f/Columns,dy=GridHeight/Rows;
  return new Rect(27+(i%Columns)*dx,185+(i/Columns)*dy,dx-12,dy-14);
 }
 public Rect Heart(int i){var a=Cell(i);return new Rect(a.xMax-41,a.y,41,41);}
 public Vector2 Pixel(Vector2 p)=>panel.position+p*panelScale;
 public Rect Row(int i){var c=Cell(i);return new Rect(Pixel(c.position),c.size*panelScale);}
 public void Size(float w,float h){
  scale=.5f*Mathf.Min(w/1190f,h/835f);
  panelScale=Mathf.Min(w/1640f,h/945f);
  center=new Vector2(edit?w*.5f-410*panelScale:Mathf.Min(w*.765f,w-385*scale),h*.5f);
  panel=new Rect(w*.5f+8*panelScale,center.y-Height*panelScale/2,770*panelScale,Height*panelScale);
 }
 public Vector2 Direction(float i){
  float a=i*Mathf.PI/4;return new Vector2(Mathf.Sin(a),-Mathf.Cos(a));
 }
 public void Show(float t){
  centerHot=true;open=true;pinned=edit=edited=dragging=searching=onlyFavorites=exit=scrolling=false;selected=sort=0;hot=hover=assigned=pressed=-1;
  direct=0;opened=t;query="";Refresh();turnTime=editTime=assignedTime=-100;
 }
 public bool ShouldClose(bool released){
  if(released&&edit&&searching)pinned=true;
  return exit||(released&&!pinned);
 }
 public void ToggleEdit(float t){edit=!edit;edited=true;editTime=t;selected=0;pressed=hover=hot=-1;dragging=searching=scrolling=false;}
 public void Turn(int change,float t){
  if(change==0)return;
  turn=change>0?1:-1;layout.page=(Page+8+turn)%8;turnTime=t;dirty=true;assigned=-1;
 }
 void Place(int id,float t){
  if(hot<0)return;
  int k=Page*8+hot;
  var a=byId[id];
  bool hadIdle=overrides[k]!=null;
  layout.idles.RemoveAll(x=>x.role==role&&x.slot==k);
  overrides[k]=a!=null&&a.IsIdle?a:null;
  if(overrides[k]!=null)layout.idles.Add(new IdlePin{role=role,clip=a.clip,slot=k});
  // Removing a private idle reveals the shared action underneath it.
  else if(id!=0||!hadIdle)layout.slots[k]=id;
  dirty=true;assigned=hot;assignedTime=t;selected=0;
 }
 public void Point(Vector2 p,float t,bool click=false,bool held=false,bool release=false,bool clear=false){
  pointer=p;var delta=(p-center)/scale;
  float r=delta.magnitude;
  centerHot=r<108;
  hot=r>=108&&r<=326?((Mathf.RoundToInt(Mathf.Atan2(delta.x,-delta.y)*4/Mathf.PI)+8)%8):-1;
  hover=-1;
  if(!edit)return;
  local=(p-panel.position)/panelScale;
  if(panel.Contains(p)){
   hot=-1;
   for(int i=0;i<Rows*Columns&&i+first<shown.Count;i++)if(Cell(i).Contains(local)){hover=i+first;break;}
  }
  if(clear&&hot>=0){Place(0,t);dragging=false;pressed=-1;}
  if(click){
   searching=SearchBox.Contains(local);
   if(hover>=0){
    var id=shown[hover].id;
    if(Heart(hover-first).Contains(local)){Favorite(id);return;}
    selected=id;pressed=hover;start=p;
   }else if(hot>=0&&selected!=0)Place(selected,t);
   else if(Back.Contains(local))Turn(-1,t);
   else if(Forward.Contains(local))Turn(1,t);
   else if(SortBox.Contains(local)){sort=(sort+1)%3;Refresh();}
   else if(FilterBox.Contains(local)){onlyFavorites=!onlyFavorites;Refresh();}
   else if(Up.Contains(local))first=Math.Max(0,first-Columns);
   else if(Bottom.Contains(local))first=Math.Min(MaxFirst,first+Columns);
   else if(Rail.Contains(local))scrolling=true;
   else if(Quit.Contains(local))exit=true;
  }
  if(scrolling)first=Columns*Mathf.RoundToInt((MaxFirst/Columns)*Mathf.InverseLerp(Rail.y,Rail.yMax,local.y));
  if(pressed>=0&&(held||release)&&(p-start).sqrMagnitude>Mathf.Pow(Mathf.Max(6,7*panelScale),2))dragging=true;
  if(release){
   if(pressed>=0&&selected!=0){
    if(hot>=0)Place(selected,t);
    else if(!dragging&&pressed==hover&&PreviewMoveAtRelease()){
     direct=selected;exit=true;
    }else selected=0;
   }
   dragging=scrolling=false;pressed=-1;
  }
 }
 bool PreviewMoveAtRelease()=>hover>=first&&hover<shown.Count&&shown[hover].id==selected&&!Heart(hover-first).Contains(local);
 public int Close(float t,bool cancel,int active=0){
  int n=cancel||!open?-1:direct>0?direct:edited?-1:CanStop(active)?Stop:(Slot(hot)?.id??-1);
  direct=0;pressed=-1;closed=t;open=dragging=searching=scrolling=false;return n;
 }
}
}
