using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using BepInEx;
using HarmonyLib;
using EFT.InputSystem;
namespace com.volcano.characterbridge {
public sealed partial class Plugin {
 WheelPainter painter;
 WheelState wheel;
 Pack selectedPack;
 bool pressing,ownsCursor,blockedClick;
 float downAt;
 int lastTick=-1,blockFrame=-1;
 KeyCode heldKey;
 string keyLabel;
 Vector2 startPoint;
 bool moved;
 IMECompositionMode priorIME;
 bool ime;
 void SetSearchIME(bool active){
  if(ime==active)return;
  if(active){priorIME=Input.imeCompositionMode;Input.imeCompositionMode=IMECompositionMode.On;}
  else Input.imeCompositionMode=priorIME;
  ime=active;
 }
 bool oldVisible;
 CursorLockMode oldLock;
 readonly List<ECommand> movementEnds=new List<ECommand>();
 float[] axes;
 Pack LocalPack(out bool fromPreview){
  Pack preview=null,world=null;
  bool visible=false;
  foreach(var pair in layers){
   var rig=pair.Key;
   if(rig.Preview){
    // A pooled icon or a closing view must not override a visible preview.
    if(!visible||rig.Showing)preview=pair.Value.pack;
    visible|=rig.Showing;
   }else if(pair.Value.actor&&pair.Value.actor.IsYourPlayer&&pair.Value.actor==Local)
    world=pair.Value.pack;
  }
  var local=Local;
  bool panel=!local||local.IsInventoryOpened;
  fromPreview=preview!=null&&(world==null||panel);
  if(fromPreview&&visible)return preview;
  if(!panel&&world!=null){fromPreview=false;return world;}
  var host=HostPack(panel);
  if(host!=null){fromPreview=wheelIsHostPreview;return host;}
  return fromPreview?preview:world??(packs.Count==1?packs[0]:null);
 }
 bool wheelPreview;
 string wheelFile;
 string AccountPath(){
  var app=Comfort.Common.Singleton<EFT.ClientApplication<EFT.IEftSession>>.Instance;
  var profile=app?.GetClientBackEndSession()?.Profile;
  return AccountWheelStore.PathFor(BepInEx.Paths.ConfigPath,profile?.AccountId);
 }
 // Save to the account captured when opening, even during logout or shutdown.
 bool SaveLayout(){
  if(wheel==null||!wheel.dirty)return true;
  try{
   AccountWheelStore.Write(wheelFile,wheel.layout);
   wheel.dirty=false;return true;
  }catch(Exception e){Note(e);return false;}
 }
 bool SelectPack(Pack p){
  try{
   string file=AccountPath();
   if(file==null){Once("Wheel waiting for local account");return false;}
   if(file==wheelFile&&p==selectedPack&&wheel!=null&&wheel.all==p.moves)return true;
   if(!SaveLayout())return false;
   var layout=AccountWheelStore.Open(file,p.moves);
   if(actionPreview!=null&&previewCatalog!=p.moves)DropPreviewCache();
   wheel=new WheelState(p.moves,layout,p.p.id);
   selectedPack=p;wheelFile=file;
   return true;
  }catch(Exception e){Note(e);return false;}
 }
 void HookWheel(){
  try{
   hooks.Patch(AccessTools.DeclaredMethod(typeof(EFT.InputSystem.InputManager),"DispatchInput"),
    prefix:new HarmonyMethod(typeof(Plugin),nameof(CaptureWheel)),postfix:new HarmonyMethod(typeof(Plugin),nameof(WheelCursor)));
   inputReady=true;
   hooks.Patch(AccessTools.DeclaredMethod(typeof(StandaloneInputModule),"Process"),prefix:new HarmonyMethod(typeof(Plugin),nameof(AllowUI)));
   hooks.Patch(AccessTools.DeclaredMethod(typeof(EventSystem),nameof(EventSystem.IsPointerOverGameObject),new[]{typeof(int)}),
    postfix:new HarmonyMethod(typeof(Plugin),nameof(PanelHover)));
   Logger.LogInfo("Wheel input ready");
  }catch(Exception e){Note(e);}
 }
 bool Block(){
  if(PanelBlocks)return true;
  if(ConfigShown||!enabledSetting.Value||!Application.isFocused)return false;
  if(pressing||blockFrame==Time.frameCount||blockedClick)return true;
  if(JoinPressed())return true;
  if(!Input.GetKeyDown(danceKey.Value.MainKey)||!danceKey.Value.IsDown())return false;
  var obj=EventSystem.current?EventSystem.current.currentSelectedGameObject:null;
  if(obj&&(obj.GetComponent("TMP_InputField")||obj.GetComponent("InputField")))return false;
  var pack=LocalPack(out wheelPreview);
  if(ActionBus.Active&&(pack==null||pack.moves.Length==0))pack=selectedPack;
  if(pack==null||(!ActionBus.Active&&pack.moves.Length==0))return false;
  if(!SelectPack(pack))return false;
  pressing=true;heldKey=danceKey.Value.MainKey;keyLabel=heldKey.ToString();
  downAt=Time.unscaledTime;return true;
 }
 static bool AllowUI(){
  if(!owner)return true;
  if(owner.panelCursor){
   if(owner.PanelOwnsPointer())return false;
   // A search or key binding must not also type into a selected game field.
   if(owner.panel.Typing&&Input.anyKey&&!Input.GetMouseButton(0)&&!Input.GetMouseButton(1)&&!Input.GetMouseButton(2))return false;
   return true;
  }
  return !owner.Block();
 }
 static void CaptureWheel(ref List<ECommand> __0,ref float[] __1){
  var p=owner;if(!p)return;
  try{if(!p.Block()&&!p.DanceCapture(__0,__1))return;}
  catch(Exception e){p.EndDance();p.Note(e);return;}
  DanceInput.KeepMovementEnds(__0,p.movementEnds);
  if(!ReferenceEquals(__0,p.movementEnds))__0?.Clear();
  __0=p.movementEnds;
  if(__1!=null){
   if(p.axes==null||p.axes.Length!=__1.Length)p.axes=new float[__1.Length];
   else Array.Clear(p.axes,0,p.axes.Length);
   __1=p.axes;
  }
 }
 static void WheelCursor(ref ECursorResult ____shouldLockCursor){
  if(owner&&(owner.ownsCursor||owner.PanelBlocks))____shouldLockCursor=ECursorResult.ShowCursor;
 }
 void ReleaseWheel(bool cancel){
  bool wasOpen=wheel!=null&&wheel.open;
  pressing=false;
  if(ownsCursor){
   ownsCursor=false;Cursor.lockState=oldLock;Cursor.visible=oldVisible;
  }
  SetSearchIME(false);
  if(!wasOpen)return;
  HideActionPreview();ClearBackground();
  blockFrame=Time.frameCount;blockedClick=Input.GetMouseButton(0)||Input.GetMouseButton(1);
  int id=wheel.Close(Time.unscaledTime,cancel,ActionBus.Current);SaveLayout();
  if(!cancel)Logger.LogInfo($"Wheel commit role={selectedPack?.p.id} id={id} preview={wheelPreview} edit={wheel.edit} slot={wheel.hot}");
  if(id==WheelState.Stop)EndDance(true);else if(id>0)ChooseAction(id);
 }
 void WheelTick(){
  if(lastTick==Time.frameCount)return;lastTick=Time.frameCount;
  if(blockedClick&&!Input.GetMouseButton(0)&&!Input.GetMouseButton(1)){blockedClick=false;blockFrame=Time.frameCount;}
  if(PanelBlocks)return;
  if(!enabledSetting.Value||!Application.isFocused){ReleaseWheel(true);if(actionPreview!=null)DropPreviewCache();blockedClick=false;return;}
  if(actionPreview!=null&&(!wheel.open||!wheel.edit)&&Time.unscaledTime>=expirePreview)DropPreviewCache();
  Block();if(!pressing)return;
  float t=Time.unscaledTime;
  if(Input.GetKeyDown(KeyCode.Escape)){ReleaseWheel(true);return;}
  bool up=!Input.GetKey(heldKey);
  if(!wheel.open){
   if(up){pressing=false;blockFrame=Time.frameCount;return;}
   if(t-downAt<.18f&&!Input.GetKeyDown(KeyCode.R))return;
   if(painter==null)painter=new WheelPainter();
   oldLock=Cursor.lockState;oldVisible=Cursor.visible;ownsCursor=true;
   wheel.Show(t);startPoint=Input.mousePosition;moved=false;
  }
  Cursor.lockState=CursorLockMode.None;Cursor.visible=true;
  if(Input.GetKeyDown(KeyCode.R)&&!wheel.searching){if(wheel.pinned){ReleaseWheel(true);return;}wheel.ToggleEdit(t);moved=true;if(!wheel.edit){HideActionPreview();ClearBackground();}}
  wheel.Size(Screen.width,Screen.height);
  Vector2 point=Input.mousePosition;
  moved|=(point-startPoint).sqrMagnitude>9;
  point.y=Screen.height-point.y;
  float scroll=Input.mouseScrollDelta.y;
  if(Mathf.Abs(scroll)>.001f)wheel.Turn(scroll<0?1:-1,t);
  wheel.Point(moved?point:wheel.center,t,Input.GetMouseButtonDown(0),Input.GetMouseButton(0),Input.GetMouseButtonUp(0),Input.GetMouseButtonDown(1));
  SetSearchIME(wheel.searching);
  if(wheel.ShouldClose(up)||(Input.GetMouseButtonDown(0)&&wheel.CanStop(ActionBus.Current)))ReleaseWheel(false);
  else UpdateActionPreview(t);
 }
 void OnApplicationFocus(bool focused){
  focusGuard=true;
  if(!focused){
   foreach(var layer in layers.Values)StopSpeech(layer);
   CancelBenchmark("窗口失焦");ReleaseWheel(true);blockedClick=false;
   studioPointer.Reset();panel?.CancelInput();
  }
 }
 void OnGUI(){
  if(DrawPanel())return;
  DiagnosticOverlay();
  Hint();
  if(painter==null||wheel==null)return;
  if(backdropFrame!=Time.frameCount)painter.Backdrop=null;
  painter.Draw(wheel,Time.unscaledTime,ActionBus.Current,keyLabel);
  if(wheel.open&&Event.current.isMouse)Event.current.Use();
 }
}
}
