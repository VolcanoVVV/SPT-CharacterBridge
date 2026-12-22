using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using BepInEx;
using HarmonyLib;
using EFT.InputSystem;
namespace CharacterBridge {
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
   Logger.LogInfo("Wheel input ready / hold recovery 1");
  }catch(Exception e){Note(e);}
 }
 WheelPress wheelPress;
 static bool WheelTyping(){
  var obj=EventSystem.current?EventSystem.current.currentSelectedGameObject:null;
  if(!obj||!obj.activeInHierarchy)return false;
  var tmp=obj.GetComponent<TMPro.TMP_InputField>();
  if(tmp&&tmp.isActiveAndEnabled&&tmp.isFocused)return true;
  var input=obj.GetComponent<UnityEngine.UI.InputField>();
  return input&&input.isActiveAndEnabled&&input.isFocused;
 }
 static bool WheelModifier(KeyCode key){
  bool Extra(KeyCode k)=>key!=k&&Input.GetKey(k);
  return Extra(KeyCode.LeftShift)||Extra(KeyCode.RightShift)||Extra(KeyCode.LeftControl)||Extra(KeyCode.RightControl)
    ||Extra(KeyCode.LeftAlt)||Extra(KeyCode.RightAlt)||Extra(KeyCode.LeftWindows)||Extra(KeyCode.RightWindows)
    ||Extra(KeyCode.LeftCommand)||Extra(KeyCode.RightCommand)||Extra(KeyCode.AltGr);
 }
 bool Block(){
  var shortcut=danceKey.Value;
  var key=shortcut.MainKey;
  bool held=key!=KeyCode.None&&Input.GetKey(key);
  int frame=Time.frameCount;
  bool fresh=wheelPress.Sample((int)key,held,held&&Input.GetKeyDown(key),frame);
  if(PanelBlocks||ConfigShown||!enabledSetting.Value||!Application.isFocused){
   if(fresh&&Application.isFocused&&!PanelBlocks&&!WheelTyping())Logger.LogInfo("Wheel ignored: settings or disabled");
   wheelPress.Consume();
   return PanelBlocks;
  }
  if(pressing)return true;
  bool suppressed=blockFrame==frame||blockedClick;
  if(!suppressed&&JoinPressed()){wheelPress.Consume();return true;}
  if(fresh){
   // IsDown rejects unrelated stance and movement keys, including on the
   // frame after interrupt. Preserve exact matching for configured chords.
   bool chord=System.Linq.Enumerable.Any(shortcut.Modifiers);
   bool typing=WheelTyping();
   if(!WheelPress.Allowed(chord,chord&&shortcut.IsPressed(),!chord&&WheelModifier(key),typing)){
    if(!typing)Logger.LogInfo("Wheel ignored: shortcut modifiers");
    return suppressed;
   }
   wheelPress.Begin(Time.unscaledTime);
  }
  if(suppressed)return true;
  if(!wheelPress.Pending)return false;
  if(!wheelPress.CanWait(Time.unscaledTime)||(!fresh&&WheelTyping())){
   wheelPress.Consume();Logger.LogInfo("Wheel cancelled: context unavailable");return false;
  }
  var pack=LocalPack(out wheelPreview);
  if(ActionBus.Active&&(pack==null||pack.moves.Length==0))pack=selectedPack;
  if(pack==null||(!ActionBus.Active&&pack.moves.Length==0)){
   if(fresh)Logger.LogInfo($"Wheel waiting for local rig returning={returning} preview={wheelPreview} layers={layers.Count}");
   return false;
  }
  wheelPress.Consume();
  if(!SelectPack(pack)){Logger.LogInfo("Wheel ignored: catalog unavailable");return false;}
  Logger.LogInfo($"Wheel hold role={pack.p.id} preview={wheelPreview} returning={returning}");
  pressing=true;heldKey=key;keyLabel=heldKey.ToString();
  downAt=wheelPress.Began;return true;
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
  wheelPress.Consume();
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
  if(PanelBlocks||ConfigShown||!enabledSetting.Value||!Application.isFocused){
   var code=danceKey.Value.MainKey;
   wheelPress.Quarantine((int)code,code!=KeyCode.None&&Input.GetKey(code),Time.frameCount);
   if(PanelBlocks)return;
   ReleaseWheel(true);if(actionPreview!=null)DropPreviewCache();blockedClick=false;return;
  }
  if(actionPreview!=null&&(!wheel.open||!wheel.edit)&&Time.unscaledTime>=expirePreview)DropPreviewCache();
  Block();if(!pressing)return;
  float t=Time.unscaledTime;
  if(Input.GetKeyDown(KeyCode.Escape)){ReleaseWheel(true);return;}
  bool up=!Input.GetKey(heldKey);
  if(!wheel.open){
   if(up){pressing=false;blockFrame=Time.frameCount;return;}
   if(!WheelPress.Show(t-downAt,Input.GetKeyDown(KeyCode.R)))return;
   if(painter==null)painter=new WheelPainter();
   oldLock=Cursor.lockState;oldVisible=Cursor.visible;ownsCursor=true;
   wheel.Show(t);startPoint=Input.mousePosition;moved=false;
   Logger.LogInfo($"Wheel opened role={selectedPack?.p.id} preview={wheelPreview} returning={returning}");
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
  DiagnosticOverlay();LightPanelGUI();CompatibilityGUI();FoundationGUI();
  Hint();
  if(painter==null||wheel==null)return;
  if(backdropFrame!=Time.frameCount)painter.Backdrop=null;
  painter.Draw(wheel,Time.unscaledTime,ActionBus.Current,keyLabel);
  if(wheel.open&&Event.current.isMouse)Event.current.Use();
 }
}
}
