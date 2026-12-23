using System.Collections.Generic;
using EFT;
using EFT.InputSystem;
using UnityEngine;

[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("CharacterBridge.Dance")]
namespace CharacterBridge {
// Only the client owns the EFT hooks and render order. An absent provider is a no-op.
internal interface IPerformance {
 bool Active {get;}
 bool Sampling {get;}
 bool Observing {get;}
 bool OwnsCursor {get;}
 bool HideCarried {get;}
 bool Gaze(bool preview);
 bool Showing(Player actor);
 bool Capture(List<ECommand> commands,float[] axes);
 void CancelInput();
 void Focus(bool focused);
 void Draw();
 void Tick();
 void Late();
 void Suspend();
 void Attach(WorkshopRuntime.RolePose layer);
 void Forget(WorkshopRuntime.CharacterModel source);
 PoseSample Sample(WorkshopRuntime.RolePose layer,float yaw);
 void Preview(EFT.UI.PlayerModelView view);
 void Invalidate(PlayerBody body);
 void Observe(Camera cam,EFT.UI.PlayerModelView parent,int rank);
 void RememberView(Camera cam);
 void OrbitCamera(Camera cam);
 void Background(Camera cam,RenderTexture resolved);
 void AfterCamera(Camera cam);
 void RestoreOrbit();
}
internal struct PoseSample {
 public uint run;
 public int id,bones;
 public float elapsed;
 public float? heading;
}
internal sealed partial class WorkshopRuntime {
 internal class CharacterModel {
  public Profile p;
  public GameObject model;
  public Mesh mesh;
  public Dictionary<string,ClipData> clips;
 }
 internal class RolePose {
  public Rig rig;
  public CharacterModel source;
  public Player actor;
  public PlayerBody wearBody;
  public Presentation view;
  public MenuPlayerPoser poser;
  public EFT.UI.PlayerModelView ownerView;
  public WorkshopRuntime host;
  public readonly VisualTarget target=new VisualTarget();
 }
 internal RolePose BindPose(Rig rig,Presentation animation,CharacterModel source,Player actor){
  var owner=rig.Preview?Previews.FindView(rig.Drivers[0]):null;
  var layer=new RolePose{host=this,rig=rig,view=animation,source=source,actor=actor,
   ownerView=owner,poser=owner?owner.ModelPlayerPoser:null,wearBody=actor?actor.PlayerBody:owner?owner.PlayerBody:null};
  targets.Add(layer);
  stage.Attach(layer);
  return layer;
 }
 internal bool Dancing(Rig rig){
  if(stage==null)return false;
  foreach(var layer in targets)if(layer.rig==rig)return layer.view.BodyAction;
  return false;
 }
 internal CharacterModel RegisterActions(Profile p,AssetBundle bundle,RigAssets assets){
  if(stage==null)return null;
  try{
   var clips=OverviewMotion.ReadClips(p,bundle,assets,true);
   var pack=new CharacterModel{p=p,model=assets.Prefab,mesh=assets.Avatar.sharedMesh,clips=clips};
   Models.Add(pack);
   return pack;
  }catch(System.Exception e){Note(e);return null;}
 }
 internal void ReleaseActions(CharacterModel pack){
  if(pack!=null&&Models.Remove(pack))stage?.Forget(pack);
 }
 internal void RegisterPerformance(IPerformance provider,System.Action<WorkshopRuntime> bind){
  if(provider==null||stage!=null)throw new System.InvalidOperationException("Invalid performance registration");
  bool save=Config.SaveOnConfigSet;
  try{
   Config.SaveOnConfigSet=false;
   bind(this);
  }finally{Config.SaveOnConfigSet=save;}
  stage=provider;
 }
 internal IPerformance stage;
 internal readonly List<RolePose> targets=new();
 internal readonly List<CharacterModel> Models=new();
 internal bool PanelBlocks=>Blocks;
 internal bool ConfigShown=>externalWindow.Visible;
 internal bool inputReady=>input!=null;
 internal void Note(System.Exception e)=>log("Dance: "+e);
 internal bool Enabled=>performanceEnabled;
 bool performanceEnabled;
 OverviewRuntime overview;
 internal float ViewRatio(Player actor)=>overview?.ViewRatio(actor)??1;
 internal void TickPerformance(OverviewRuntime runtime){
  if(stage==null)return;
  overview=runtime;
  if(input==null&&!inputFault)try{Attach();}catch(System.Exception e){Fault(e);}
  if(input==null)return;
  performanceEnabled=true;
  stage.RestoreOrbit();
  stage.Tick();
 }
}
}
