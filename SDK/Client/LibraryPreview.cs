using System;
using System.IO;
using BepInEx.Configuration;
using UnityEngine;
namespace com.volcano.characterbridge {
public sealed partial class Plugin {
 ConfigEntry<bool> hoverPreview,actionCards;
 AssetBundle cardBundle;
 Shader cardShader;
 ActionPreview actionPreview;
 Emote[] previewCatalog;
 bool previewFailed;
 float expirePreview;
 void SetupActionPreview(){
  hoverPreview=General("动作仓库","悬停预览",true,"在动作卡片停留片刻，于左侧静音预览当前角色。最高 15 帧，拖动时立即恢复轮盘。");
  actionCards=General("动作仓库","白模缩略图",true,"按需生成当前角色在动作第 2 秒的白色剪影，短动作按播放循环取样。仅缓存最近使用的 64 张。");
 }
 void HideActionPreview(){
  actionPreview?.Hide();
  if(painter!=null){painter.Preview=null;painter.PreviewAction=null;}
  expirePreview=Time.unscaledTime+45;
 }
 void DropPreviewCache(){
  if(painter!=null)painter.Thumbnail=null;
  HideActionPreview();
  actionPreview?.Dispose();actionPreview=null;
 }
 void DisposeActionPreview(){
  DropPreviewCache();previewFailed=false;previewCatalog=null;cardShader=null;
  if(cardBundle)cardBundle.Unload(true);
  cardBundle=null;
 }
 void UpdateActionPreview(float time){
  if(!Editing||selectedPack==null||!selectedPack.model){if(painter.Preview)HideActionPreview();return;}
  bool cards=actionCards.Value,animate=hoverPreview.Value;
  if(!cards&&!animate){if(actionPreview!=null)DropPreviewCache();return;}
  if(previewCatalog!=wheel.all){
   DropPreviewCache();previewCatalog=wheel.all;previewFailed=false;
  }
  if(previewFailed)return;
  try{
   // Defer resource loading until editing has settled. Separate bundle IO, rig and draws.
   if(actionPreview==null){
    if(wheel.Manipulating||time-wheel.editTime<.22f||(!cards&&wheel.PreviewMove==null)||Time.unscaledDeltaTime>.05f)return;
    if(!cardShader){
     if(!cardBundle)cardBundle=AssetBundle.LoadFromFile(Path.Combine(Path.GetDirectoryName(Info.Location),"characterbridge-preview.bundle"));
     if(!cardBundle)throw new FileNotFoundException("characterbridge-preview.bundle");
     cardShader=cardBundle.LoadAsset<Shader>("assets/actioncard.shader");
     if(!cardShader)throw new InvalidDataException("Missing action card shader");
     return;
    }
    actionPreview=new ActionPreview(selectedPack.model,cardShader);
    return;
   }
   if(cards){if(painter.Thumbnail==null)painter.Thumbnail=actionPreview.Card;}
   else painter.Thumbnail=null;
   actionPreview.Step(wheel,time,animate,cards,Time.unscaledDeltaTime);
   painter.Preview=actionPreview.Live;
   painter.PreviewAction=actionPreview.Playing;
  }catch(Exception e){
   previewFailed=true;DropPreviewCache();
   Logger.LogWarning("Optional action previews disabled for this catalog: "+e.Message);
  }
 }
}
}
