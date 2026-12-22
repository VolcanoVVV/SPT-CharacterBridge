using EFT;
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using HarmonyLib;
using EFT.InputSystem;
namespace CharacterBridge {
public sealed partial class Plugin {
 IMECompositionMode priorIME;
 bool ime;
 internal void SetSearchIME(bool active){
  if(ime==active)return;
  if(active){priorIME=Input.imeCompositionMode;Input.imeCompositionMode=IMECompositionMode.On;}
  else Input.imeCompositionMode=priorIME;
  ime=active;
 }
 readonly List<ECommand> movementEnds=new List<ECommand>();
 float[] axes;
 internal bool inputReady;
 bool blockedClick;
 // Wheel/camera ownership can begin between a movement press and its release.
 // Forward release edges even while swallowing gameplay starts and movement axes.
 internal static void KeepMovementEnds(List<ECommand> source,List<ECommand> target){
  int count=0;
  if(source!=null)for(int i=0;i<source.Count;i++){
   var command=source[i];
   if(command!=ECommand.VaultingEnd&&command!=ECommand.EndSprinting)continue;
   if(count<target.Count)target[count]=command;
   else target.Add(command);
   count++;
  }
  if(target.Count>count)target.RemoveRange(count,target.Count-count);
 }
 internal static Player Local=>Comfort.Common.Singleton<GameWorld>.Instance?.MainPlayer;
 internal static bool Alive(Player p)=>p&&p.HealthController!=null&&p.HealthController.IsAlive;
 // IsVaultingPressed records a key press. It can outlive the animation.
 // Gate playback only on actual movement/interaction state.
 internal static string BusyReason(Player p){
  if(p.IsInventoryOpened)return "inventory";
  if(p.HandsController?.IsAiming==true)return "aim";
  if(p.IsSprintEnabled)return "sprint";
  if(p.MovementContext!=null&&p.MovementContext.PlayerAnimatorGetIsVaulting())return "vault";
  return null;
 }
 internal static bool Busy(Player p)=>BusyReason(p)!=null;
 internal static bool TextEntry(){
  var obj=EventSystem.current?EventSystem.current.currentSelectedGameObject:null;
  return obj&&(obj.GetComponent("TMP_InputField")||obj.GetComponent("InputField"));
 }
 void HookInput(){
  try{
   hooks.Patch(AccessTools.DeclaredMethod(typeof(EFT.InputSystem.InputManager),"DispatchInput"),
    prefix:new HarmonyMethod(typeof(Plugin),nameof(CaptureInput)),postfix:new HarmonyMethod(typeof(Plugin),nameof(ClientCursor)));
   inputReady=true;
   hooks.Patch(AccessTools.DeclaredMethod(typeof(StandaloneInputModule),"Process"),prefix:new HarmonyMethod(typeof(Plugin),nameof(AllowUI)));
   hooks.Patch(AccessTools.DeclaredMethod(typeof(EventSystem),nameof(EventSystem.IsPointerOverGameObject),new[]{typeof(int)}),
    postfix:new HarmonyMethod(typeof(Plugin),nameof(PanelHover)));
   Logger.LogInfo("Client input ready");
  }catch(Exception e){Note(e);}
 }
 static bool AllowUI(){
  if(!owner)return true;
  if(owner.panelCursor){
   if(owner.PanelOwnsPointer())return false;
   // A search or key binding must not also type into a selected game field.
   if(owner.panel.Typing&&Input.anyKey&&!Input.GetMouseButton(0)&&!Input.GetMouseButton(1)&&!Input.GetMouseButton(2))return false;
   return true;
  }
  return !owner.PanelBlocks&&owner.stage?.Block()!=true;
 }
 static void CaptureInput(ref List<ECommand> __0,ref float[] __1){
  var p=owner;if(!p)return;
  try{if(!p.PanelBlocks&&p.stage?.Capture(__0,__1)!=true)return;}
  catch(Exception e){p.stage?.CancelInput();p.Note(e);return;}
  KeepMovementEnds(__0,p.movementEnds);
  if(!ReferenceEquals(__0,p.movementEnds))__0?.Clear();
  __0=p.movementEnds;
  if(__1!=null){
   if(p.axes==null||p.axes.Length!=__1.Length)p.axes=new float[__1.Length];
   else Array.Clear(p.axes,0,p.axes.Length);
   __1=p.axes;
  }
 }
 static void ClientCursor(ref ECursorResult ____shouldLockCursor){
  if(owner&&(owner.stage?.OwnsCursor==true||owner.PanelBlocks))____shouldLockCursor=ECursorResult.ShowCursor;
 }
 void OnApplicationFocus(bool focused){
  stage?.Focus(focused);
  if(!focused){
   foreach(var layer in layers.Values)StopSpeech(layer);
   CancelBenchmark("窗口失焦");blockedClick=false;
   studioPointer.Reset();panel?.CancelInput();
  }
 }
 void OnGUI(){
  if(DrawPanel())return;
  DiagnosticOverlay();LightPanelGUI();CompatibilityGUI();FoundationGUI();
  stage?.Draw();
 }
 void AfterCamera(Camera cam){
  try{gear?.End(cam);}catch(System.Exception ex){GearFault(ex);}
  try{DrawContacts(cam);}catch(System.Exception e){Note(e);}
  if(cam==assemblyCamera)RestoreAssembly();
  RestoreWearables(cam);
  stage?.AfterCamera(cam);pov.After(cam);if(cam==liftedCamera)RestoreLift();
  foreach(var layer in layers.Values){layer.magazine.After(cam);layer.itemOffset.After(cam);layer.leftOffset.After(cam);layer.gaze.After(cam);}
 }
}
}
