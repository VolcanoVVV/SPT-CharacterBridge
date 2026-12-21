using System;
using System.Reflection;
using BepInEx.Bootstrap;
using BepInEx.Configuration;
using UnityEngine;

namespace com.volcano.characterbridge {
public sealed partial class Plugin {
 ConfigEntry<KeyboardShortcut> studioKey;
 ConfigEntry<float> studioAlpha,studioScale;
 StudioPanel panel;
 bool requestPanel,panelCursor,priorVisible;
 readonly StudioPointer studioPointer=new StudioPointer();
 // The menu event system can still handle drags outside the workbench.
 // Gameplay commands and axes stay blocked by CaptureWheel throughout.
 bool PanelOwnsPointer(){
  if(!panelCursor||panel==null||!Application.isFocused)return true;
  if(studioPointer.TryRead(Time.frameCount,out bool taken))return taken;
  var actor=Local;
  bool modal=!panel.AllowBackground||actor&&Alive(actor)&&!actor.IsInventoryOpened;
  Vector2 mouse=Input.mousePosition;mouse.y=Screen.height-mouse.y;
  bool inside=modal||panel.Capturing||panel.Contains(mouse);
  return studioPointer.Blocks(Time.frameCount,inside,
   Input.GetMouseButton(0)||Input.GetMouseButton(1)||Input.GetMouseButton(2),
   Input.GetMouseButtonDown(0)||Input.GetMouseButtonDown(1)||Input.GetMouseButtonDown(2),
   Input.GetMouseButtonUp(0)||Input.GetMouseButtonUp(1)||Input.GetMouseButtonUp(2));
 }
 // Raw-input menu rotators commonly consult EventSystem before starting a drag.
 static void PanelHover(int __0,ref bool __result){
  if(!__result&&__0==-1&&owner&&owner.panelCursor&&owner.PanelOwnsPointer())__result=true;
 }
 CursorLockMode priorLock;
 Func<bool> configShown;
 Action<bool> setConfigShown;
 int panelFrame=-1;
 bool PanelBlocks=>panelCursor||requestPanel||panelFrame==Time.frameCount;
 bool ConfigShown=>configShown?.Invoke()??false;

 void SetupPanel(){
  StudioPanel.BindStudio(Config,()=>requestPanel=true,out studioAlpha,out studioScale,out studioKey);
 }
 void Start(){
  try{FindConfigWindow();}catch(Exception ex){Note(ex);}
 }
 void FindConfigWindow(){
  if(!Chainloader.PluginInfos.TryGetValue("com.bepis.bepinex.configurationmanager",out var plugin)||!plugin.Instance)return;
  var prop=plugin.Instance.GetType().GetProperty("DisplayingWindow",BindingFlags.Public|BindingFlags.Instance);
  if(prop?.GetGetMethod()==null||prop.GetSetMethod()==null)return;
  configShown=(Func<bool>)Delegate.CreateDelegate(typeof(Func<bool>),plugin.Instance,prop.GetGetMethod());
  setConfigShown=(Action<bool>)Delegate.CreateDelegate(typeof(Action<bool>),plugin.Instance,prop.GetSetMethod());
 }
 string FocusRole(){
  string preview=null;
  foreach(var item in layers){
   if(!item.Key.Showing)continue;
   if(!item.Key.Preview&&item.Value.actor&&item.Value.actor.IsYourPlayer)return item.Key.P.art?.role?.label;
   if(item.Key.Preview)preview=item.Key.P.art?.role?.label;
  }
  return preview;
 }
 void TickPanel(){
  try{
   if(!panelCursor&&!requestPanel&&!studioKey.Value.IsDown())return;
   if(!Application.isFocused)return;
   if(requestPanel||studioKey.Value.IsDown()&&!(panel?.Editing??false)){
    if(!requestPanel&&!panelCursor&&TextEntry())return;
    requestPanel=false;
    if(panelCursor)panel.Close();
    else{
     ReleaseWheel(true);blockedClick=false;
     if(configShown==null)FindConfigWindow();
     if(ConfigShown)setConfigShown(false);
     priorVisible=Cursor.visible;priorLock=Cursor.lockState;panelCursor=true;
     panel??=new StudioPanel(Config,studioAlpha,studioScale,studioKey);
     panel.SwitchRole=SwitchRole;checkedPage=null;
     panel.closet=outfits;studioPointer.Reset();panel.Open(FocusRole());SetSearchIME(true);
    }
   }
   if(!panelCursor)return;
   if(ConfigShown){ClosePanel();return;}
   UpdateSwitchButton();
   panel.Step(Time.unscaledDeltaTime);
   if(!panel.Visible){ClosePanel();return;}
   Cursor.lockState=CursorLockMode.None;Cursor.visible=true;
  }catch(Exception ex){ClosePanel();Note(ex);}
 }
 void ClosePanel(){
  requestPanel=false;
  if(panelCursor){
   studioPointer.Reset();panelCursor=false;panelFrame=Time.frameCount;
   SetSearchIME(false);
   if(!ConfigShown){Cursor.lockState=priorLock;Cursor.visible=priorVisible;}
   blockedClick=Input.GetMouseButton(0)||Input.GetMouseButton(1);
  }
  panel?.Hide();
 }
 void ReleasePanel(){
  ClosePanel();panel?.Dispose();panel=null;
  configShown=null;setConfigShown=null;
 }
 bool DrawPanel(){
  if(!panelCursor||panel==null)return false;
  try{panel.Draw(!PanelOwnsPointer());}
  catch(ExitGUIException){throw;}
  catch(Exception ex){ClosePanel();Note(ex);}
  return true;
 }
}
}
