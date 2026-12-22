namespace CharacterBridge {
// One physical press can be observed by DispatchInput, the UI module and LateUpdate.
// Never require all three to see the same GetKeyDown, or allow a cancelled press
// to reopen the wheel before release. Times are unscaled.
internal struct WheelPress {
 internal const float Delay=.18f;
 int key,frame;
 bool held,pending;
 float began;
 internal float Began=>began;
 internal bool Sample(int code,bool pressed,bool down,int now){
  if(code==0||!pressed){held=pending=false;return false;}
  if(held&&key==code&&(!down||frame==now))return false;
  key=code;frame=now;held=true;pending=false;
  return true;
 }
 internal void Quarantine(int code,bool pressed,int now){
  Sample(code,pressed,false,now);
  pending=false;
 }
 internal void Begin(float now){began=now;pending=true;}
 internal bool Pending=>pending;
 internal void Consume()=>pending=false;
 internal bool CanWait(float now)=>pending&&now-began<.45f;
 internal static bool Allowed(bool chord,bool matches,bool modifier,bool typing)
  =>!typing&&(chord?matches:!modifier);
 internal static bool Show(float elapsed,bool edit)=>edit||elapsed>=Delay;
}
}
