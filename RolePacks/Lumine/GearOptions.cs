namespace LocalRoles {
 internal sealed class GearOptions {
  int headset=1,goggles=1;
  public void Set(string id,float value){
   if(float.IsNaN(value)||float.IsInfinity(value))return;
   int mode=value<.5f?0:value<1.5f?1:2;
   if(id=="originalHeadset")headset=mode;
   if(id=="originalGoggles")goggles=mode;
  }
  static bool Show(int mode,bool worn)=>mode==2||mode==1&&worn;
  public bool Headset(bool worn)=>Show(headset,worn);
  public bool Goggles(bool worn)=>Show(goggles,worn);
 }
}
