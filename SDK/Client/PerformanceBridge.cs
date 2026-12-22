using System.Collections.Generic;
using EFT;
using EFT.InputSystem;
using UnityEngine;

[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("CharacterBridge.Dance")]
namespace CharacterBridge {
// Only the client owns the EFT hooks and render order. An absent provider is a no-op.
internal interface IPerformance {
 bool Active {get;}
 bool Observing {get;}
 bool OwnsCursor {get;}
 bool HideCarried {get;}
 bool Gaze(bool preview);
 bool Showing(Player actor);
 bool Block();
 bool Capture(List<ECommand> commands,float[] axes);
 void CancelInput();
 void Focus(bool focused);
 void Draw();
 void Tick();
 void Late();
 void Suspend();
 void Attach(Plugin.RolePose layer);
 PoseSample Sample(Plugin.RolePose layer,float yaw);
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
public sealed partial class Plugin {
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
  public readonly VisualTarget target=new VisualTarget();
 }
 internal IPerformance stage;
 internal IReadOnlyList<CharacterModel> Models=>packs;
 internal readonly List<RolePose> targets=new List<RolePose>();
 internal bool Enabled=>enabledSetting.Value;
 internal bool ScaledHook=>scaledHook;
 internal void ResetPOV(){previousActor=null;pov.Reset();}
 internal void Rescan()=>next=0;
 void RememberView(Camera cam)=>stage?.RememberView(cam);
}
}
