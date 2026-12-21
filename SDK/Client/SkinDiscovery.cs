using System;
using System.Collections.Generic;
using EFT;
using EFT.UI;
using HarmonyLib;
using UnityEngine;
using Object=UnityEngine.Object;

namespace com.volcano.characterbridge {
public sealed partial class Plugin {
 readonly SkinRoster roster=new SkinRoster();
 readonly HashSet<Component> pending=new HashSet<Component>();
 readonly List<Component> views=new List<Component>();
 readonly List<SkinnedMeshRenderer> children=new List<SkinnedMeshRenderer>();
 // Some loaders publish the PlayerBody first and populate BodySkins later.
 // Keep watching the small slot collection, including when initially empty.
 sealed class BodyState {
  public PlayerBody body;
  public readonly List<Component> parts=new List<Component>();
  public bool Changed(){
   var slots=body.BodySkins;
   if(slots==null)return parts.Count!=0;
   if(slots.Count!=parts.Count)return true;
   int i=0;
   foreach(var part in slots.Values)if(part!=parts[i++])return true;
   return false;
  }
 }
 readonly List<BodyState> bodies=new List<BodyState>();
 readonly Dictionary<SkinnedMeshRenderer,PlayerBody> skinOwners=new Dictionary<SkinnedMeshRenderer,PlayerBody>();
 readonly List<SkinnedMeshRenderer> expiredOwners=new List<SkinnedMeshRenderer>();
 readonly HashSet<Camera> seenPreviews=new HashSet<Camera>();
 readonly Dictionary<SkinnedMeshRenderer,PlayerModelView> assembling=new Dictionary<SkinnedMeshRenderer,PlayerModelView>();
 readonly List<SkinnedMeshRenderer> temporaryOff=new List<SkinnedMeshRenderer>();
 Camera assemblyCamera;
 Action<List<SkinnedMeshRenderer>> reconcile;
 bool seedRoster=true,discovering;
 int assetProbe=-1;

 void HookDiscovery(){
  // Each native notification is optional. One unavailable method must not
  // prevent registration of the remaining assembly and pooling notifications.
  void Post(Type type,string method,string callback,Type[] signature=null){
   try{
    var target=AccessTools.DeclaredMethod(type,method,signature);
    if(target==null)throw new MissingMethodException(type.FullName,method);
    hooks.Patch(target,postfix:new HarmonyMethod(typeof(Plugin),callback));
   }catch(Exception ex){Note(ex);}
  }
  Post(typeof(Diz.Skinning.Skin),"ApplySkin",nameof(AppliedSkin),Type.EmptyTypes);
  Post(typeof(PlayerBody),"SetSkin",nameof(BodyReady));
  Post(typeof(PlayerBody),"UpdatePlayerRenders",nameof(BodyReady));
  Post(typeof(PlayerModelView),"OnLoadingCompleted",nameof(PreviewLoaded),Type.EmptyTypes);
  Post(typeof(CameraImage),"RecreateTexture",nameof(LoadingImageReady),Type.EmptyTypes);
  Post(typeof(PlayerModelView),"Show",nameof(RememberPreview),new[]{typeof(PlayerVisualRepresentation),
   typeof(EFT.InventoryLogic.InventoryController),typeof(Action),typeof(float),typeof(Vector3?),typeof(bool)});
  Post(typeof(PlayerModelView),"Close",nameof(ForgetPreview),Type.EmptyTypes);
  Post(typeof(CameraImage),"OnEnable",nameof(PreviewActivated),Type.EmptyTypes);
  Post(typeof(CameraImage),"InitCamera",nameof(PreviewActivated),new[]{typeof(Camera)});
 }
 static Plugin Listening(){
  var self=owner;
  return self&&self.enabledSetting!=null&&self.enabledSetting.Value?self:null;
 }
 static void AppliedSkin(Diz.Skinning.Skin __instance){
  var self=Listening();
  if(!self||!__instance)return;
  try{
   var skin=__instance.SkinnedMeshRenderer;
   if(skin)self.roster.Observe(skin,true);
  }catch(Exception ex){self.Note(ex);}
 }
 static void BodyReady(PlayerBody __instance){
  var self=Listening();
  if(self&&__instance)self.pending.Add(__instance);
 }
 static void PreviewLoaded(PlayerModelView __instance){
  var self=Listening();
  if(!self||!__instance)return;
  self.latestPreview=__instance;
  self.pending.Add(__instance);
 }
 Camera loadingCamera;
 int loadingFrames,loadingStalls;
 float loadingWorst,loadingElapsed;
 bool LoadingActive=>loadingCamera&&loadingCamera.isActiveAndEnabled&&loadingCamera.targetTexture;
 void TrackLoadingFrames(){
  if(LoadingActive){
   float dt=Time.unscaledDeltaTime;
   loadingFrames++;loadingElapsed+=dt;
   if(dt>.12f)loadingStalls++;
   loadingWorst=Mathf.Max(loadingWorst,dt);
   return;
  }
  if(loadingFrames>0){
   PortraitLog($"loading timings frames={loadingFrames} avgMs={1000*loadingElapsed/loadingFrames:F1} worstMs={1000*loadingWorst:F1} above120ms={loadingStalls}");
   loadingFrames=loadingStalls=0;
   loadingWorst=loadingElapsed=0;
  }
 }
 static void LoadingImageReady(CameraImage __instance){
  var self=Listening();
  if(!self||!__instance||!__instance.isActiveAndEnabled)return;
  var cam=__instance.targetCamera;
  if(!cam||!cam.enabled)return;
  var target=cam.targetTexture;
  if(!target||target.name!="CameraImage _renderTexture"||target==RenderTexture.active||
     !CharacterDetail.LoadingTarget(cam.name,target.width,target.height))return;
  // EFT allocates a fresh 2x UI target here. Keep its identity, depth,
  // format and AA so CameraImage owns the exact same object until CleanUp.
  int w=target.width,h=target.height;
  var rect=__instance.transform as RectTransform;
  if(!rect||2*(int)rect.rect.width!=w||2*(int)rect.rect.height!=h)return;
  bool created=target.IsCreated();
  try{
   cam.targetTexture=null;
   if(created)target.Release();
   target.width=w/2;target.height=h/2;
   if(created&&!target.Create())throw new InvalidOperationException("Loading preview target");
   self.loadingCamera=cam;
   self.PortraitLog($"loading preview {cam.name} {w}x{h} -> {target.width}x{target.height}");
  }catch(Exception ex){
   if(target.IsCreated())target.Release();
   target.width=w;target.height=h;
   if(created)target.Create();
   self.Note(ex);
  }finally{cam.targetTexture=target;}
 }
 static void PreviewActivated(CameraImage __instance){
  var self=Listening();
  if(!self||!__instance)return;
  try{
   var view=__instance.GetComponentInParent<PlayerModelView>(true);
   if(!view&&__instance.targetCamera)view=__instance.targetCamera.GetComponentInParent<PlayerModelView>(true);
   if(view)self.pending.Add(view);
  }catch(Exception ex){self.Note(ex);}
 }
 void CollectBody(PlayerBody body){
  if(!body)return;
  BodyState state=null;
  foreach(var b in bodies)if(b.body==body){state=b;break;}
  if(state==null){state=new BodyState{body=body};bodies.Add(state);}
  // Ownership lasts only for this set of equipped slots.
  expiredOwners.Clear();
  foreach(var pair in skinOwners)if(pair.Value==body)expiredOwners.Add(pair.Key);
  foreach(var item in expiredOwners)skinOwners.Remove(item);
  expiredOwners.Clear();roster.Invalidate();
  state.parts.Clear();
  if(body.BodySkins==null)return;
  foreach(var part in body.BodySkins.Values){
   state.parts.Add(part);
   if(!part)continue;
   foreach(var renderer in part.GetRenderers())
    if(renderer is SkinnedMeshRenderer skin&&roster.Observe(skin,true,true))skinOwners[skin]=body;
  }
 }
 // Hide only unclaimed Bridge pieces while the original UI reports that
 // assembly is in progress. Never take ownership of a pre-hidden renderer.
 void GuardAssembly(Camera cam){
  if(assembling.Count==0)return;
  assemblyCamera=cam;
  expiredOwners.Clear();
  foreach(var entry in assembling){
   var skin=entry.Key;var view=entry.Value;
   if(!skin||!view||view.LoadingComplete||!skin.transform.IsChildOf(view.transform)){
    expiredOwners.Add(skin);continue;
   }
   if(!skin.enabled||skin.forceRenderingOff||!skin.gameObject.activeInHierarchy||
      (cam.cullingMask&(1<<skin.gameObject.layer))==0||!roster.IsBody(skin))continue;
   temporaryOff.Add(skin);skin.forceRenderingOff=true;
  }
  foreach(var skin in expiredOwners)assembling.Remove(skin);
  expiredOwners.Clear();
 }
 void RestoreAssembly(){
  foreach(var skin in temporaryOff)if(skin)skin.forceRenderingOff=false;
  temporaryOff.Clear();assemblyCamera=null;
 }
 void CollectTree(Component component){
  component.GetComponentsInChildren(true,children);
  foreach(var skin in children)roster.Observe(skin,true);
  children.Clear();
 }
 void DiscoverViews(Camera camera=null,bool scan=false){
  if(discovering)return;
  discovering=true;
  try{
   // An empty SPT index during startup used to postpone the first load by
   // two seconds. Probe once per frame while a preview is actually waiting.
   if(assetProbe!=Time.frameCount&&(pending.Count>0||camera&&camera.targetTexture&&packs.Count==0)){
    assetProbe=Time.frameCount;manifestCheck=0;
    try{CheckManifest();}catch(Exception ex){Note(ex);}
   }
   if(packs.Count==0){pending.RemoveWhere(c=>!c);return;}
   if(scan)seenPreviews.RemoveWhere(c=>!c);
   bool newTarget=camera&&camera.targetTexture&&seenPreviews.Add(camera);
   // A bound loading portrait still receives all native notifications.
   // Avoid repeatedly enumerating newly streamed map meshes in this interval.
   bool loading=LoadingActive&&rigs.Exists(r=>r.Preview&&r.Showing);
   if(seedRoster||(!loading&&(scan||newTarget))||(newTarget&&camera==loadingCamera)){
    var mode=seedRoster?FindObjectsInactive.Include:FindObjectsInactive.Exclude;
    foreach(var s in Object.FindObjectsByType<SkinnedMeshRenderer>(mode,FindObjectsSortMode.None))roster.Observe(s);
    seedRoster=false;
    if(scan)roster.Invalidate();
   }
   if(newTarget){
    var parent=camera.GetComponentInParent<PlayerModelView>(true);
    if(parent)pending.Add(parent);
   }
   for(int i=bodies.Count-1;i>=0;i--){
    var b=bodies[i];
    if(!b.body){bodies.RemoveAt(i);continue;}
    if(b.body.gameObject.activeInHierarchy&&b.Changed())pending.Add(b.body);
   }
   if(pending.Count>0){
    views.Clear();views.AddRange(pending);pending.Clear();
    foreach(var view in views){
     if(!view)continue;
     try{
      if(view is PlayerBody body)CollectBody(body);
      else{
       CollectTree(view);
       if(view is PlayerModelView preview&&preview.LoadingComplete)CollectBody(preview.PlayerBody);
      }
     }catch(Exception ex){Note(ex);}
    }
    views.Clear();
   }
   roster.Refresh(reconcile??=Reconcile);
  }finally{discovering=false;}
 }
 void Reconcile(List<SkinnedMeshRenderer> active){
  expiredOwners.Clear();
  foreach(var pair in skinOwners)if(!pair.Key||!pair.Value)expiredOwners.Add(pair.Key);
  foreach(var key in expiredOwners)skinOwners.Remove(key);
  expiredOwners.Clear();
  // A pooled renderer can retain its mesh and acquire a new skeleton.
  // Release the old driver's visibility before grouping replacements.
  for(int i=rigs.Count-1;i>=0;i--){
   var r=rigs[i];
   if(!r.Valid(true)){DropRig(i);continue;}
   foreach(var pack in packs)if(pack.p==r.P){Lighting(r,pack);break;}
   r.SyncVisibility();
  }
  Bind(active);
  assembling.Clear();
  foreach(var skin in active){
   if(!skin||skin.forceRenderingOff||!roster.IsBody(skin))continue;
   var preview=skin.GetComponentInParent<PlayerModelView>(true);
   if(preview&&!preview.LoadingComplete)assembling[skin]=preview;
  }
  foreach(var pair in layers){
   if(!skinOwners.TryGetValue(pair.Key.Drivers[0],out var body)||!body)continue;
   pair.Value.wearBody=body;
   if(pair.Value.wear!=null)pair.Value.wear.next=0;
  }
 }
 void DropRig(int i){
  var r=rigs[i];
  ReleaseLayer(r);motion.Remove(r);r.Dispose();rigs.RemoveAt(i);
  roster.Invalidate();
 }
 void ResetDiscovery(){
  loadingCamera=null;RestoreAssembly();assembling.Clear();seenPreviews.Clear();
  roster.Clear();pending.Clear();views.Clear();children.Clear();bodies.Clear();
  skinOwners.Clear();expiredOwners.Clear();seedRoster=true;assetProbe=-1;
 }
}
}
