using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BepInEx;
using BepInEx.Configuration;
using UnityEngine;
using HarmonyLib;

namespace CharacterBridge {
[BepInPlugin("com.volcano.characterbridge","Volcano-CharacterBridge",BridgeRelease.Version)]
[BepInDependency("com.SPT.custom","4.1.6")]
[BepInProcess("EscapeFromTarkov.exe")]
[DefaultExecutionOrder(16000)]
public sealed partial class Plugin : BaseUnityPlugin {
 AssetBundle sharedRenderer;
 sealed class Pack {
  GearPass.Look? gearLook;
  public GearPass.Look GearLook=>gearLook??(gearLook=GearPass.Look.From(templates)).Value;
  public uint bundleCrc;
  public RoleBindings bindings;
  public Mesh preparedMesh;public bool meshPrepared;
  public Mesh mesh;public int loadedBooks=-1;public Emote[] builtIn;public Dictionary<string,ClipData> baseClips;
  public readonly Emote[] byId=new Emote[255];
  Emote[] list;
  public Emote[] moves {
   get=>list;
   set{list=value;Array.Clear(byId,0,byId.Length);foreach(var move in value)if(move.id>0&&move.id<byId.Length)byId[move.id]=move;}
  }
  public bool receivesWeather;public float wet; public Dictionary<string,ClipData> clips;public Portrait fx;public Material[] templates;public Profile p;public GameObject model;public Shader portrait;public Matcher match;public AssetBundle bundle;}
 readonly List<Pack> packs=new List<Pack>();
 readonly List<Rig> rigs=new List<Rig>();
 readonly HashSet<string> notices=new HashSet<string>();
 ConfigEntry<bool> enabledSetting,portrait2;
 readonly Portrait.Batch portraitBatch=new Portrait.Batch();
 bool batchFault;
 int loggedBatch;

 readonly Dictionary<Rig,SecondaryMotion> motion=new Dictionary<Rig,SecondaryMotion>();
 bool scaledHook;
 readonly Dictionary<int,(int width,int height,bool external)> cameras=new Dictionary<int,(int,int,bool)>();
 readonly Dictionary<int,(int width,int height,int outputW,int outputH)> scaledCameras=new Dictionary<int,(int,int,int,int)>();
 static Plugin owner;
 Harmony hooks;
 float next;
 void Awake(){
  try{
   if(ConfigMigration.CopyIfMissing(Config.ConfigFilePath))Config.Reload();
  }catch(Exception ex){Logger.LogWarning("Cannot migrate the old configuration: "+ex.Message);}
  PortraitLog("Volcano-CharacterBridge "+BridgeRelease.Version+" startup");
  API.Workshop.Report=message=>Logger.LogWarning(message);
  SetupPanel();SetupBodies();
  SetupLayers();
  compatibleDances=General("动作","原版与兼容骨架",true,"允许本地玩家与角色预览使用动作库。支持标准人体骨架和兼容的独立蒙皮，停止时恢复原绑定。");
  SetupColorAndLighting();SetupGear();LoadEyes();
  SetupDiagnostics();SetupLightPanel();SetupCompatibility();SetupFoundation();
  portrait2=General("优化","Portrait 2.0",true,"相同合成方式的角色共用颜色缓冲区，兼容的预览镜片复用角色纹理。保留原始分辨率和材质。关闭恢复独立合成。");
  portrait2.SettingChanged+=(_,__)=>batchFault=false;
  SetupActionPreview();
  smoothEyewear=General("渲染","平滑眼镜镜片",true,"仅在角色预览中将眼镜的点阵透明改为连续透明。原版角色也适用，关闭后恢复原材质。");
  enabledSetting=General("General","Enabled",true,"完整套装匹配时启用角色替换，关闭后恢复原模型。");
  PortraitLog("enabled="+enabledSetting.Value);
  enabledSetting.SettingChanged+=(_,__)=>PortraitLog("enabled="+enabledSetting.Value);
 }
 void OnEnable(){
  WaterSSR.WaterForSSRv3.OnAdd+=waterSource.Invalidate;
  WaterSSR.WaterForSSRv3.OnRemove+=waterSource.Invalidate;
  refreshStyle?.Invoke();
  owner=this;Camera.onPreRender+=RememberView;Camera.onPreCull+=BeforeCamera;Camera.onPostRender+=AfterCamera;
  hooks=new Harmony("com.volcano.characterbridge.preview");
  HookDiscovery();HookBodies();
  try{HookOutfits();}catch(Exception ex){Note(ex);}
  try{HookWheel();}catch(Exception ex){Note(ex);}
  try{
   HookPreviewLenses();
  }catch(Exception ex){Note(ex);}
  try{
   hooks.Patch(AccessTools.DeclaredMethod(typeof(EFT.PlayerBody),"OnSlotViewChanged"),postfix:new HarmonyMethod(typeof(Plugin),nameof(EquipmentChanged)));
   hooks.Patch(AccessTools.DeclaredMethod(typeof(EFT.PlayerBody.SlotView),"DestroyCurrentModel"),prefix:new HarmonyMethod(typeof(Plugin),nameof(BeforeUndress)));
   PortraitLog("body hooks ready");
  }catch(Exception ex){Note(ex);}
  try{
   var create=AccessTools.DeclaredMethod(typeof(EFT.UI.PlayerModelLoader),"CreateWeapon",
    new[]{typeof(float),typeof(bool),typeof(EFT.InventoryLogic.Item),typeof(int)});
   hooks.Patch(create,postfix:new HarmonyMethod(typeof(Plugin),nameof(PreviewWeaponCreated)));
  }catch(Exception ex){Note(ex);}
  HookCameraOutput();
 }
 void Once(string message){if(notices.Add(message))Logger.LogInfo(message);}
 void Configure(Pack pack)=>pack.fx?.Configure(pack.p.art.gain,1f);
 bool Track(Pack pack,SkinnedMeshRenderer skin,bool host){
  try{
   if(pack.fx==null){pack.fx=new Portrait(pack.p,pack.portrait);pack.fx.SetCompositeContract(pack.bundleCrc);Configure(pack);pack.bindings.Sync(pack.templates,pack.fx,true);}
   pack.fx.Track(skin,host?pack.templates:null);
   if(host)Once("Portrait host "+skin.sharedMesh.name);
   return true;
  }catch(Exception ex){Note(ex);return false;}
 }
 void PreparePortraits(Camera cam,int w,int h,bool main,Portrait.Batch batch){
  var vision=CameraVision(cam);
  batch?.Reset();
  if(batch!=null)batch.LocalComposite=UseLocal;
  foreach(var pack in packs){
   if(pack.fx==null||pack.fx.Targets==0)continue;
   try{
    pack.fx.ShadowQuality=shadowQuality.Value=="原有"?0:shadowQuality.Value=="超清"?2:1;
    pack.fx.FaceFocus=faceFocus.Value;
    pack.fx.DistanceLod=distanceLod.Value;
    pack.fx.SetShadows(selfShadow.Value,shadowSoftness.Value);
    if(!pack.fx.PrepareCamera(cam,w,h,batch,vision))continue;
    if(vision!=Portrait.Vision.Visible)continue;
    if(main&&w>0)waitingFrame=Time.frameCount;
    int id=cam.GetInstanceID();
    var size=(w>0?w:cam.scaledPixelWidth,h>0?h:cam.scaledPixelHeight,w>0&&h>0);
    if(cameras.TryGetValue(id,out var old)&&old==size)continue;
    cameras[id]=size;
    scaledCameras.Remove(id);
    Logger.LogInfo($"Portrait active {pack.p.id} / {cam.name} / {cam.actualRenderingPath} / capture={(w>0?w:cam.scaledPixelWidth)}x{(h>0?h:cam.scaledPixelHeight)} hdr={cam.allowHDR} targetAA={(cam.targetTexture?cam.targetTexture.antiAliasing:1)} captureAA={pack.fx.LastSamples} rect={cam.rect}");
   }catch(Exception ex){pack.fx.Detach(cam);if(batch!=null)throw;Note(ex);}
  }
  if(batch!=null&&batch.Groups<batch.Active){
   int layout=(batch.Active<<16)|batch.Groups;
   if(layout!=loggedBatch){
    loggedBatch=layout;
    Once($"Portrait 2.0 / {cam.name} / packs={batch.Active} composites={batch.Groups}");
   }
  }
 }
 void BeforeCamera(Camera cam){
  if(!cam||enabledSetting==null||!enabledSetting.Value)return;
  bool previewCamera=cam.cameraType==CameraType.Preview&&cam.targetTexture;
  if(cam.cameraType!=CameraType.Game&&!previewCamera)return;
  RestoreAssembly();
  try{DiscoverViews(cam);}catch(Exception ex){Note(ex);}
  try{
   if(!previewCamera){OrbitCamera(cam);Background(cam);}
   // A camera controller can change POV after our LateUpdate.
   foreach(var rig in rigs)rig.SyncVisibility();
   GuardAssembly(cam);
   bool main=false;int w=0,h=0;
   if(!previewCamera)SampleArms(cam);
   AimAtView(cam);
   try{DrawWearables(cam);}catch(Exception e){RestoreWearables();Note(e);}
   if(!previewCamera)CameraInput(cam,out main,out w,out h);
   try{DrawHeldItems(cam);}catch(Exception error){Note(error);}
   long prepareStarted=ObserveFrames?System.Diagnostics.Stopwatch.GetTimestamp():0;
   if(UsePortrait2){
    try{PreparePortraits(cam,w,h,main,portraitBatch);}
    catch(Exception ex){
     // A failed append can leave a partial command stream. Rebuild from scratch.
     batchFault=true;
     Logger.LogWarning("Portrait 2.0 disabled after a capture error. Restoring independent targets.");
     foreach(var pack in packs)pack.fx?.Detach(cam);
     Note(ex);
     PreparePortraits(cam,w,h,main,null);
    }
   }else PreparePortraits(cam,w,h,main,null);
   try{GearView(cam);}catch(Exception ex){GearFault(ex);}
   if(prepareStarted!=0)ObserveCamera(cam,w,h,prepareStarted);
   if(main)ReportFrame(cam,w,h);
  }catch(Exception ex){RestoreLift();RestoreAssembly();Note(ex);}
 }
 void Note(Exception e){if(notices.Add(e.Message)){Logger.LogWarning(e);PortraitLog("warning "+e.GetType().Name+" "+e.Message);}}
 void Lighting(Rig r,Pack pack){
  var preview=Rig.IsPreview(r.Anchor)||Rig.IsPreview(r.Drivers[0].transform);
  if(preview!=r.Preview){
   if(layers.TryGetValue(r,out var prior)){prior.target.Reset();prior.ownerView=null;prior.ownerImage=null;prior.lensProbe=0;}
   r.SetPreview(preview);pack.fx?.SetPreview(r.Skin,preview);
   Logger.LogInfo($"Lighting {r.P.id} / {r.Anchor.GetInstanceID()} / preview={r.Preview} / layer={LayerMask.LayerToName(r.Drivers[0].gameObject.layer)}");
  }
 }
 void LateUpdate(){
  TrackLoadingFrames();
  RestoreAssembly();
  TickPanel();
  TickOutfits();
  foreach(var pack in packs){pack.bindings.SaveFit();pack.bindings.SaveHands();}
  DiagnosticTick();LightPanelTick();CompatibilityTick();FoundationTick();
  RecoverPreviewLenses();
  try{gear?.Recover();}catch(Exception ex){GearFault(ex);}
  RestoreView();
  try{ActionBus.Step(enabledSetting.Value);WheelTick();DanceTick();StepHost();}catch(Exception error){ReleaseWheel(true);EndDance();Note(error);}
  try{EnvironmentStep();}catch(Exception e){Portrait.WeatherSample=default;Note(e);}
  if(enabledSetting==null||!enabledSetting.Value){Restore();return;}
  try{CheckManifest();SyncControls();}catch(Exception ex){Note(ex);}
  UpdateArms();
  foreach(var pack in packs){pack.bindings.Sync(pack.templates,pack.fx);pack.fx?.Tick();}
  bool scan=Time.unscaledTime>=next;
  for(int i=rigs.Count-1;i>=0;i--){
   var r=rigs[i];
   try{if(r.Valid(scan)){
    if(scan){
     // SetSkin can precede player ownership and preview hierarchy setup.
     if(!r.Preview&&layers.TryGetValue(r,out var pendingActor)&&!pendingActor.actor)
      pendingActor.actor=FindActor(r);
    }
    if(!TickBody(r,scan)){DropRig(i);scan=true;continue;}
    if(layers.TryGetValue(r,out var last)){
     last.talk?.pose.Restore();
     last.eyes?.Restore();
     last.gaze.recoil?.Restore();
     last.performance?.Restore();
    }
    r.SyncVisibility();
    bool first=!r.Preview&&last!=null&&last.actor&&last.actor.IsYourPlayer&&last.actor.PlayerBody&&
     last.actor.PlayerBody.PointOfView.Value==EFT.EPointOfView.FirstPerson&&Alive(last.actor);
    var lower=r.UpdateLower(first);
    if(lower&&last!=null){
     last.pack.fx?.UpdateInstanceMesh(lower);
     Once($"First person lower {r.P.id} dual={!r.Showing&&first}");
    }
    if(!r.Showing){
     if(last!=null&&last.extensionAction!=0)API.Foundation.Advance(r.ExtensionActor,ref last.extensionAction,0,0);
     r.ClearContacts();
     StopSpeech(last);
     last?.eyes?.ReleaseFilm();last?.events.Dispose();
     last?.gaze.recoil?.Reset();
     if(motion.TryGetValue(r,out var parked))parked.ReducedPose(true,false);
     if(layers.TryGetValue(r,out var invisible))invisible.target.Reset();
     if(layers.TryGetValue(r,out var idle)&&idle.wear!=null)ClearWear(idle);
     if(layers.TryGetValue(r,out var hidden)&&!hidden.sleeping){
      hidden.walk=default;hidden.remoteHeld.Restore();hidden.sleeping=true;
      hidden.view.Physics(0.016f,0,0,false);
     }
     continue;
    }
    UpdateBodyPose(r);
    try{
     Frame(r);
     if(layers.TryGetValue(r,out var dressed)){
      bool close=dressed.detail.Tier==CharacterDetail.Level.Full&&(r.Preview||!cull.Value||r.Skin.isVisible);
      if((!cull.Value||r.Skin.isVisible)&&dressed.detail.Tier!=CharacterDetail.Level.Far)
       dressed.talk?.Step(this,dressed.actor,Time.deltaTime);
      else StopSpeech(dressed);
      if(r.Preview||!cull.Value||r.Skin.isVisible)ApplyEyes(r,dressed,close);
      dressed.gaze.recoil?.Step(CharacterDetail.PresentationDelta(r.Preview,r.Preview?Time.unscaledDeltaTime:Time.deltaTime),close?blinkRecoil.Value:0);
      try{HoldView(r,dressed,true);}catch(Exception ex){dressed.gaze.Restore();Note(ex);}
      UpdateWearables(r,dressed);
     }
    }catch(Exception ex){ReleaseLayer(r);motion.Remove(r);Note(ex);}
    continue;
   }}catch(Exception e){Note(e);}
   DropRig(i);
   scan=true;
  }
  if(scan)next=Time.unscaledTime+1.5f;
  try{DiscoverViews(null,scan);}catch(Exception ex){Note(ex);}
  rebuilding.Clear();
  try{PartyTick();}catch(Exception error){ClearParty();Note(error);}
  // Run after host pose updates but before camera-dependent render preparation.
  try{StageDanceView();}catch(Exception error){EndDance();Note(error);}
 }
 void Bind(List<SkinnedMeshRenderer> all){
  // Track host pieces even when hidden by the rig. Prepare only draws active visible ones.
  foreach(var s in all){
   if(!s||!s.sharedMesh)continue;
   var name=s.sharedMesh.name;
   foreach(var pack in packs)
    if(name==pack.p.firstPerson||Array.IndexOf(pack.p.selectors,name)>=0){
     if(name==pack.p.firstPerson)try{TrackArms(pack,s);}catch(Exception error){Note(error);}
     Track(pack,s,true);
    }
  }
  foreach(var pack in packs)foreach(var parts in pack.match.Groups(all,EquippedHidden)){
   // Suspended rigs expose their drivers to the matcher; keep one clone per actor.
   if(rigs.Exists(existing=>existing.Drivers.SequenceEqual(parts)))continue;
   Rig r=null;
   try{
    if(!pack.meshPrepared&&fitWearables.Value){
     try{OutfitGeometry.PrepareAvatar(pack.p,pack.model,pack.mesh);}
     catch(Exception ex){Note(ex);}
    }
    r=new Rig(pack.p,pack.model,parts,InitialSize(pack,parts[0]));
    r.RetainHidden=EquippedHidden;
    int old=rigs.FindIndex(other=>other.Anchor==r.Anchor);
    if(old>=0){
     if(rigs[old].Showing){r.Dispose();continue;}
     DropRig(old);
    }
    if(!pack.meshPrepared){
     pack.meshPrepared=true;
     try{pack.preparedMesh=RoleModule.Find(pack.p.id)?.PrepareMesh(pack.mesh);}
     catch(Exception ex){Note(ex);}
     try{
      var source=pack.preparedMesh?pack.preparedMesh:pack.mesh;
      var prepared=UpperContactProfile.Prepare(pack.p,r.Skin,source);
      if(prepared){
       if(pack.preparedMesh)Destroy(pack.preparedMesh);
       pack.preparedMesh=prepared;
      }
     }catch(Exception ex){Note(ex);}
     try{
      var sleeve=SleeveRoom.Prepare(pack.p,r.Skin,pack.preparedMesh?pack.preparedMesh:pack.mesh);
      if(sleeve){
       if(pack.preparedMesh)Destroy(pack.preparedMesh);
       pack.preparedMesh=sleeve;
      }
     }catch(Exception ex){Note(ex);}
     try{
      var source=pack.preparedMesh?pack.preparedMesh:pack.mesh;
      var shape=ResponseMesh.Prepare(pack.p,r.Skin,source,source!=pack.mesh);
      if(shape)pack.preparedMesh=shape;
     }catch(Exception ex){Note(ex);}
    }
    if(pack.preparedMesh)r.Skin.sharedMesh=pack.preparedMesh;
    Lighting(r,pack);
    // Commit visibility only after the presentation surface is initialized.
    if(!Track(pack,r.Skin,false)){r.Dispose();continue;}
    pack.fx.SetPreview(r.Skin,r.Preview);
    r.Show();rigs.Add(r);
    try{Attach(r,pack);TickBody(r,true);UpdateBodyPose(r);}catch(Exception ex){Note(ex);}
    if(r.P.secondary?.Length>0||r.P.upperContact?.Valid(r.Skin.sharedMesh)==true||
       r.Skin.sharedMesh.GetBlendShapeIndex(ResponseMesh.Left+"+")>=0||r.Skin.sharedMesh.GetBlendShapeIndex(ResponseMesh.Right+"+")>=0){
     try{
      var action=new SecondaryMotion(r,r.Model.GetInstanceID()^Environment.TickCount);
      motion.Add(r,action);
      Once($"Motion {r.P.id} / {action.Count} nodes / blink keys {r.P.blinkKeys?.Length??0}");
     }catch(Exception ex){Note(ex);}
    }
    Logger.LogInfo($"Bound {pack.p.id} / {r.Anchor.GetInstanceID()} / preview={r.Preview} / scale={r.P.scale:F3} / rootLift={r.P.rootLift:F3} / armRatio={r.ArmRatio:F3} / handRatio={r.HandHeightRatio:F3} / endpoint error {r.MaxContactError:F3} m");
   }catch(Exception e){
    int slot=r==null?-1:rigs.IndexOf(r);
    if(slot>=0)DropRig(slot);else r?.Dispose();
    Note(e);
   }
  }
 }
 void Restore(){
  ClearGear();StopBodies();ClearParty();RestoreArms();

  foreach(var pack in packs){pack.fx?.Dispose();pack.fx=null;}
  portraitBatch.Reset();
  raidCamera=null;
  motion.Clear();ResetDiscovery();cameras.Clear();scaledCameras.Clear();
  foreach(var r in rigs){ReleaseLayer(r);r.Dispose();}rigs.Clear();
 }
 void OnDisable(){
  StopRenderedView();
  DetachOutfit();
  Portrait.WeatherSample=default;weatherAt=previousWeather=0;
  Portrait.SetLighting(null);
  foreach(var pack in packs){pack.bindings.SaveFit(true);pack.bindings.SaveHands(true);}
  if(handLines)Destroy(handLines);
  ReleasePanel();
  StopDiagnostics();
  WaterSSR.WaterForSSRv3.OnAdd-=waterSource.Invalidate;
  WaterSSR.WaterForSSRv3.OnRemove-=waterSource.Invalidate;
  waterSource.Invalidate();
  Camera.onPreRender-=RememberView;lastView=null;Camera.onPreCull-=BeforeCamera;Camera.onPostRender-=AfterCamera;
  RestoreView();EndDance();inputReady=false;wheelPress=default;blockedClick=false;
  DisposePreviewLenses();DisposeActionPreview();DisposeBackground();ReleaseWheel(true);SaveLayout();painter?.Dispose();painter=null;
  if(owner==this)owner=null;
  ActionBus.Step(false);ActionBus.Reset();Restore();next=0;scaledHook=false;
  hooks?.UnpatchSelf();hooks=null;
 }
 void OnDestroy(){ReleaseControls();API.Workshop.Clear();Portrait.ObserveLight=null;Portrait.CompareV2=false;lightSample=default;Restore();UnloadEyes();ReleaseColorAndLighting();foreach(var p in packs){if(p.preparedMesh)Destroy(p.preparedMesh);if(p.bundle)p.bundle.Unload(false);}packs.Clear();foreach(var book in books.Values)book.bundle.Unload(false);books.Clear();if(sharedRenderer)sharedRenderer.Unload(false);sharedRenderer=null;}
}
}
