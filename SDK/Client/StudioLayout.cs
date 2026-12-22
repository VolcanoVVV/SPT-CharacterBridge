using UnityEngine;

namespace CharacterBridge {
// Panel space is in IMGUI points, with its origin at the top left.
internal readonly struct StudioLayout {
 internal const float Width=983,Height=714,MiniWidth=480,MiniHeight=66;
 internal readonly float fit,scale;
 internal readonly Vector2 room;
 internal readonly Rect rect;
 internal StudioLayout(float width,float height,float zoom,Vector2 anchor,float rise=0,bool mini=false){
  fit=Mathf.Max(.001f,Mathf.Min(1.55f,Mathf.Min(width/1040f,height/770f)));
  scale=fit*zoom;
  var size=(mini?new Vector2(MiniWidth,MiniHeight):new Vector2(Width,Height))*scale;
  room=Vector2.Max(Vector2.zero,new Vector2(width,height)-size);
  rect=new Rect(Vector2.Scale(room,anchor)+Vector2.up*rise,size);
 }
 internal Vector2 Anchor(Vector2 origin)=>new Vector2(
  Mathf.InverseLerp(0,room.x,origin.x),Mathf.InverseLerp(0,room.y,origin.y));
 internal float ZoomDelta(Vector2 delta){
  var axis=new Vector2(Width,Height);
  return Vector2.Dot(delta,axis)/(fit*axis.sqrMagnitude);
 }
}

// Ownership is decided on press, including for background drags that cross
// the panel. Both input modules and raw mouse polling can query the same frame.
internal sealed class StudioPointer {
 int sampled=-1;
 bool captured,blocks;
 int held;
 internal bool TryRead(int frame,out bool result){result=blocks;return frame==sampled;}
 internal void Reset(){sampled=-1;captured=blocks=false;held=0;}
 internal static bool Modal(bool allow,bool activePlayer,bool inventory,bool mainMenu)
  =>!allow||(activePlayer&&!inventory&&!mainMenu);
 // Each mouse button has its own bit. A new press after a missed Up does not
 // inherit the old owner. A second button during a drag stays with that drag.
 internal bool Blocks(int frame,bool inside,int down,int pressed,int released,bool modal){
  if(sampled==frame)return blocks;
  sampled=frame;
  bool continuous=(held&(down|released)&~pressed)!=0;
  if(modal)captured=true;
  else if(!continuous)captured=inside;
  held=down&~released;
  return blocks=captured;
 }
}
}
