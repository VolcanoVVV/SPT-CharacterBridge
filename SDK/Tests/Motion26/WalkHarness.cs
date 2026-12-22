#if UNITY_EDITOR
using UnityEngine;
namespace CharacterBridge {
 public sealed class WalkHarness {
  WalkState state;
  public void Run(Rig rig,ActionGrounding ground,float dt){
   float x=0;
   for(int i=0;i<25;i++)rig.WalkWeight=state.Advance(new Vector3(x+=dt,0,0),dt,false,true);
   if(rig.WalkWeight!=1)throw new System.Exception("walk ramp");
   // A lost ground sample, pausing time, then a smooth handover to sprint.
   float tick(bool running,bool onFloor)=>state.Advance(new Vector3(x+=dt,0,0),dt,running,onFloor);
   if(tick(false,false)!=1||state.Advance(new Vector3(x,0,0),0,false,true)!=1)throw new System.Exception("ground dropout");
   float before=1;
   for(int j=0;j<20;j++){
    float now=tick(true,true);
    if(now>before||before-now>12.1f*dt)throw new System.Exception("sprint transition");
    before=now;
   }
   if(before!=0)throw new System.Exception("sprint");
   for(int j=0;j<20;j++)tick(false,true);
   for(int j=0;j<30;j++)before=state.Advance(new Vector3(x,dt*j,0),dt,false,true);
   if(before!=0)throw new System.Exception("idle or vertical motion");
   if(state.Advance(Vector3.one*100,dt,false,true)!=0)throw new System.Exception("teleport");
   if(CharacterDetail.PresentationDelta(true,.8f)>.051f||CharacterDetail.PresentationDelta(false,.8f)!=.8f||
    !CharacterDetail.LoadingTarget("Camera_timehascome0",5420,2464)||CharacterDetail.LoadingTarget("Camera_matchmaker",5420,2464))throw new System.Exception("preview");
  }
  public void Plant(Rig rig,ActionGrounding ground,float dt){
   ground.Plant(dt,1,null,true,false,rig.WalkWeight);
  }
 }
}
#endif
