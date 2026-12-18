using System;
using System.Collections.Generic;
using BepInEx.Bootstrap;
using BepInEx.Configuration;
using EFT.InventoryLogic;
using EFT.UI;
using HarmonyLib;
using UnityEngine;

namespace com.volcano.characterbridge {
public sealed partial class Plugin {
 ConfigEntry<bool> smoothEyewear;
 LensPass lenses;
 readonly HashSet<Renderer> lensTargets=new HashSet<Renderer>();
 readonly List<Renderer> lensItems=new List<Renderer>();
 bool lensHooksReady,lensFailed,legacyLens,reportedLensReuse;
 int lensFrame;

 void HookPreviewLenses(){
  // Install cleanup before the first possible material swap.
  hooks.Patch(AccessTools.DeclaredMethod(typeof(CameraImage),"CleanUp",Type.EmptyTypes),
   prefix:new HarmonyMethod(typeof(Plugin),nameof(ClearLenses)));
  hooks.Patch(AccessTools.DeclaredMethod(typeof(CameraImage),"RestoreRenderSettings",new[]{typeof(Camera)}),
   postfix:new HarmonyMethod(typeof(Plugin),nameof(FinishLenses)));
  hooks.Patch(AccessTools.DeclaredMethod(typeof(CameraImage),"SetupPreCull",new[]{typeof(Camera)}),
   postfix:new HarmonyMethod(typeof(Plugin),nameof(PrepareLenses)));
  Camera.onPreRender+=SubmitPreviewLenses;
  lensHooksReady=true;
 }
 static void PrepareLenses(CameraImage __instance,Camera __0){
  var self=owner;
  if(!self||!self.lensHooksReady||!__0||__instance.targetCamera!=__0||self.lenses?.Busy==true)return;
  try{
   if(self.lenses?.Attached==true)self.lenses.Detach(__0);
   if(!__0.targetTexture||self.lensFailed||self.legacyLens||!self.enabledSetting.Value||!self.smoothEyewear.Value)return;
   self.StartLensView(__instance,__0);
  }catch(Exception ex){self.LensError(ex);}
 }
 void StartLensView(CameraImage image,Camera cam){
  var view=image.GetComponentInParent<PlayerModelView>()??cam.GetComponentInParent<PlayerModelView>();
  if(view is null)return;
  var body=view.PlayerBody;
  if(!body||body.SlotViews==null)return;
  void Include(GameObject root){
   root.GetComponentsInChildren(false,lensItems);
   foreach(var r in lensItems)if(r)lensTargets.Add(r);
  }
  try{
   for(int i=0;i<body.SlotViews.Count;i++){
    var slot=body.SlotViews.GetByIndex(i);
    if(slot==null||slot.EquipmentSlot!=EquipmentSlot.Eyewear)continue;
    if(slot.Renderers!=null)foreach(var r in slot.Renderers)if(r)lensTargets.Add(r);
    if(slot.Model)Include(slot.Model.transform.gameObject);
    if(slot.Dresses!=null)foreach(var dress in slot.Dresses)if(dress)Include(dress.gameObject);
   }
   // Rigid visual proxies are outside the inventory hierarchy. Include them
   // in the same preview pass, which filters hidden originals automatically.
   foreach(var layer in layers.Values){
    if(layer.wear==null||layer.wear.body!=body)continue;
    foreach(var b in layer.wear.bound.Values)
     if(b.Zone==WearableFit.Region.Eyes&&b.Display)lensTargets.Add(b.Display);
   }
   if(lensTargets.Count==0)return;
   if(lenses==null){
    // Check after BepInEx has loaded the full plugin list, independent of load order.
    if(Chainloader.PluginInfos.ContainsKey("volcano.previewlens")){
     legacyLens=true;
     Logger.LogWarning("Standalone Preview Lens detected. Remove it and restart to use the integrated lens control.");
     return;
    }
    lenses=LensPass.FromEmbedded();
   }
   lensFrame=Time.frameCount;
   lenses.Stage(cam,lensTargets);
   if(lenses.Count>0)Once("Continuous preview lenses / "+cam.name);
  }finally{lensTargets.Clear();lensItems.Clear();}
 }
 void SubmitPreviewLenses(Camera cam){
  if(lenses==null||!lenses.Busy||!cam)return;
  try{
   RenderTexture layer=null;
   int previousArea=0;
   if(UsePortrait2){
    foreach(var pack in packs){
     if(pack.fx==null||!pack.fx.HasView(cam))continue;
     if(layer){layer=null;break;}
     if(ObserveFrames)pack.fx.ReadWork(cam,out _,out previousArea);
     layer=pack.fx.LensTarget(cam);
     if(!layer)break;
    }
   }
   lenses.Submit(cam,layer);
   if(ObserveFrames&&lenses.Attached){
    if(layer)frameWork.Pixels+=(long)layer.width*layer.height-previousArea;
    ObserveLens(cam,layer);
   }
   if(layer&&lenses.Attached&&!reportedLensReuse){
    reportedLensReuse=true;
    Once($"Portrait 2.0 / shared preview lens / {cam.name} / {layer.width}x{layer.height}");
   }
  }catch(Exception ex){LensError(ex);}
 }
 static void FinishLenses(CameraImage __instance,Camera __0){
  var self=owner;
  if(!self||!__0||__instance.targetCamera!=__0||self.lenses==null)return;
  try{self.lenses.End(__0);}catch(Exception ex){self.LensError(ex);}
 }
 static void ClearLenses(CameraImage __instance){
  var self=owner;
  var cam=__instance.targetCamera;
  if(!self||!cam||self.lenses==null)return;
  try{self.lenses.End(cam);self.lenses.Detach(cam);}catch(Exception ex){self.LensError(ex);}
 }
 void RecoverPreviewLenses(){
  if(lenses==null)return;
  try{
   if(lenses.Busy&&lensFrame!=Time.frameCount)lenses.End();
   if(lenses.Attached&&(!smoothEyewear.Value||!enabledSetting.Value||Time.frameCount-lensFrame>2))lenses.Detach();
  }catch(Exception ex){LensError(ex);}
 }
 void LensError(Exception ex){
  // A missing shader or incompatible view must not disable other Bridge features.
  lensFailed=true;
  Note(ex);
  ReleaseLenses();
 }
 void ReleaseLenses(){
  var current=lenses;lenses=null;
  try{current?.Dispose();}catch(Exception ex){Note(ex);}
 }
 void DisposePreviewLenses(){
  Camera.onPreRender-=SubmitPreviewLenses;
  lensHooksReady=false;
  ReleaseLenses();
  lensFailed=legacyLens=false;
 }
}
}
