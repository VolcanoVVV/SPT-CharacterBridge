using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using UnityEngine;
using EFT;
using EFT.InventoryLogic;
using Group=CharacterBridge.GearPass.Group;
namespace CharacterBridge {
public sealed partial class Portrait {
 // Snapshot from the same surface and camera, after PrepareCamera recorded the lights.
 internal GearPass.Frame EquipmentLight(Camera cam,SkinnedMeshRenderer skin,bool preview){
  var rig=lighting;
  if(preview){
   var setup=rig??fallbackStudio;
   return new GearPass.Frame{direction=setup.StudioAxis(cam),color=Color.white,
    energy=Mathf.Clamp(.72f*setup.studioGain+setup.fill+.65f*setup.key,.15f,1.55f)};
  }
  if(skin&&tracked.TryGetValue(skin,out var t)&&t.scene!=null&&t.scene.gearFrame==Time.frameCount&&t.scene.gearCamera==cam)
   return t.scene.gearLight;
  // A first-person hand can be visible before the host portrait is ready.
  var sun=skin?shadows.Sun(skin.gameObject.layer):RenderSettings.sun;
  var sky=RenderSettings.ambientSkyColor;
  var dir=sun?-sun.transform.forward:Vector3.up;
  float day=LightingRig.Day(zenith,sun?sun.intensity:0,dir.y,sky.grayscale);
  return new GearPass.Frame{direction=dir,color=Color.Lerp(new Color(.73f,.8f,1),Color.white,day),
   energy=Mathf.Clamp01(.04f+.43f*day+.25f*sky.grayscale)*
    (rig!=null&&rig.sceneResponse?LightingRig.GearVisibility(sky.grayscale+(sun?sun.intensity*sun.color.maxColorComponent:0)):1)};
 }
 static readonly LightingRig fallbackStudio=new LightingRig();
}

#if CB_IL2CPP
internal sealed partial class WorkshopRuntime {
 GearPass paint;
 bool paintFailed,reportedGear;
 internal ConfigEntry<T> General<T>(string section,string key,T value,string help)=>Config.Bind(section,key,value,help);
 internal ConfigEntry<T> General<T>(string section,string key,T value,ConfigDescription desc)=>Config.Bind(section,key,value,desc);
#else
public sealed partial class Plugin {
 GearPass gear;
 bool gearFailed,reportedGear;
 float gearRetry;
#endif
 readonly GearPass.Options gearOpt=new GearPass.Options();
 ConfigEntry<string> gearMode,gearStyle;
 ConfigEntry<bool> gearFP,gearTP,gearWear,gearGuns,gearDye,gearLogs;
 ConfigEntry<float> gearDistance,gearBudget,gearLight,gearFill,gearSpec,gearRim,gearInk,gearWidth,gearEnv,gearDetail,gearMix,gearTint;
 static readonly string[] styleKeys={"","Neutral","WutheringWaves","StarRail","Genshin","Zenless","Endfield","Honkai3","Neverness"};
 static readonly string[] styleLabels={"跟随角色","通用","鸣潮","崩坏星穹铁道","原神","绝区零","终末地","崩坏3","异环"};
#if CB_IL2CPP
 void SetupShading(){
#else
 void SetupGear(){
#endif
  const string sec="装备渲染";
  ConfigEntry<float> Knob(string key,float value,float max,string help,float min=0)=>General(sec,key,value,new ConfigDescription(help,new AcceptableValueRange<float>(min,max)));
  gearMode=General(sec,"渲染模式",GearPass.Semi,new ConfigDescription("仅作用于已替换角色的可见装备。原版关闭全部附加绘制。夜视、热成像、特殊材质始终保留原版。",
   new AcceptableValueList<string>(GearPass.Original,GearPass.Fill,GearPass.Semi,GearPass.Toon)));
  gearStyle=General(sec,"游戏风格",styleLabels[0],new ConfigDescription("跟随二代角色的游戏标签。没有标签时使用通用风格。",new AcceptableValueList<string>(styleLabels)));
  gearFP=General(sec,"第一人称武器",true,"仅处理本机角色当前持有的武器。关闭可保留第一人称原始观感。");
  gearTP=General(sec,"第三人称与预览",true,"主菜单、装备页、战局外部视角和其他已替换的角色。");
  gearWear=General(sec,"穿戴装备",true,"胸挂、护甲、头盔、背包等。眼镜和面罩的透明材质沿用原版。");
  gearGuns=General(sec,"手持与背负武器",true,"包含枪体、枪托、弹匣和附件外壳，不重绘瞄准镜片或发光效果。");
  gearMix=Knob("效果混合",1,1,"零关闭附加绘制。完整 NPR 仍保留部分原生光照。");
  gearLight=Knob("装备亮度",1,1.8f,"只调节附加渲染的明度。",.35f);
  gearFill=Knob("暗部补光",1,2,"提高深色材料的暗部细节，受环境能量限制。");
  gearEnv=Knob("环境色影响",.74f,1,"场景主光和局部灯色的影响。亮度始终跟随场景。");
  gearDetail=Knob("材质细节",1,1.4f,"贴图饱和度与法线起伏。");
  gearSpec=Knob("金属高光",1,2,"主要控制金属，轻微影响布料与枪托。");
  gearRim=Knob("轮廓光",.85f,2,"受光边缘提亮。");
  gearWidth=Knob("描边宽度",1,3,"近景沿表面掠射角收边，零关闭。");
  gearInk=Knob("描边强度",.67f,1,"不向模型外扩张。");
  gearDye=General(sec,"自动配色",false,"提取角色头发和服装描边色调，缺失时使用风格色。仅对两种 NPR 模式生效。");
  gearTint=Knob("配色融合",.45f,1,"自动配色开启后的强度，不修改物品贴图。");
  gearDistance=Knob("最远距离",22,45,"只对战局第三人称生效，末段逐步淡出。",5);
  gearBudget=Knob("每相机绘制上限",96,192,"每个可见材质槽最多额外一次绘制，优先本机持枪和近身装备。",8);
  gearLogs=General(sec,"装备渲染诊断",false,"每隔数秒记录当前相机、模式、绘制与缓存情况。");
 }
 void GearOptions(){
  var o=gearOpt;
  o.mode=gearMode.Value;o.style=styleKeys[Math.Max(0,Array.IndexOf(styleLabels,gearStyle.Value))];o.budget=Mathf.RoundToInt(gearBudget.Value);
  o.brightness=gearLight.Value;o.fill=gearFill.Value;o.environment=gearEnv.Value;o.mix=gearMix.Value;
  o.spec=gearSpec.Value;o.texture=gearDetail.Value;o.width=gearWidth.Value;o.ink=gearInk.Value;o.rim=gearRim.Value;
  o.autoColor=gearDye.Value;o.dye=gearTint.Value;
 }
#if !CB_IL2CPP
 // Cache inventory ownership, never scan a camera's world renderers.
 sealed class GearInventory {
  public PlayerBody owner;
  public Transform hand;
  public float next;
  public Wardrobe last;
  public bool external;
  readonly List<(Renderer r,Group group,Transform origin)> worn=new List<(Renderer,Group,Transform)>();
  readonly List<Renderer> temp=new List<Renderer>(32),held=new List<Renderer>(32);
  readonly HashSet<Renderer> seen=new HashSet<Renderer>();
  void Add(Renderer r,Group group,Transform root){
   if(!r||!(r is MeshRenderer||r is SkinnedMeshRenderer)||!seen.Add(r))return;
   worn.Add((r,group,root));
  }
  void Include(Transform t,Group group){
   if(!t)return;
   t.GetComponentsInChildren<Renderer>(true,temp);
   foreach(var r in temp)Add(r,group,t);
  }
  public void Clear(){
   owner=null;hand=null;last=null;next=0;held.Clear();worn.Clear();seen.Clear();temp.Clear();
  }
  public void Gather(PlayerBody body,Transform weapon,Wardrobe wear,bool outside,float interval){
   if(body==owner&&weapon==hand&&last==wear&&external==outside&&Time.unscaledTime<next)return;
   Clear();owner=body;hand=weapon;last=wear;external=outside;next=Time.unscaledTime+interval;
   if(hand)hand.GetComponentsInChildren<Renderer>(true,held);
   if(!external)return;
   var slots=body?body.SlotViews:null;
   if(slots!=null)for(int i=0;i<slots.Count;i++){
    var v=slots.GetByIndex(i);if(v==null)continue;
    Group kind;
    switch(v.EquipmentSlot){
     case EquipmentSlot.Headwear:case EquipmentSlot.Earpiece:kind=Group.Helmet;break;
     case EquipmentSlot.FirstPrimaryWeapon:case EquipmentSlot.SecondPrimaryWeapon:case EquipmentSlot.Holster:case EquipmentSlot.Scabbard:kind=Group.Weapon;break;
     case EquipmentSlot.TacticalVest:case EquipmentSlot.ArmorVest:case EquipmentSlot.Backpack:case EquipmentSlot.ArmBand:
     case EquipmentSlot.FaceCover:case EquipmentSlot.Pockets:kind=Group.Wear;break;
     default:continue;
    }
    if(v.Model)Include(v.Model.transform,kind);
    if(v.Dresses!=null)foreach(var dress in v.Dresses)if(dress)Include(dress.transform,kind);
    if(v.Renderers!=null)foreach(var r in v.Renderers)Add(r,kind,null);
   }
   if(wear!=null)foreach(var kv in wear.bound){
    var area=kv.Value.Zone;
    if(area==WearableFit.Region.Eyes)continue;
    Add(kv.Key,area==WearableFit.Region.Helmet||area==WearableFit.Region.Headset?Group.Helmet:Group.Wear,null);
   }
   temp.Clear();seen.Clear();
  }
  public void Submit(GearPass pass,bool guns,bool cloth,SkinnedMeshRenderer actor){
   if(guns&&hand&&hand.gameObject.activeInHierarchy)foreach(var r in held){
    if(pass.Full)return;
    if(r&&r!=actor&&r.transform.IsChildOf(hand))pass.Draw(r,Group.Weapon);
   }
   foreach(var item in worn){
    if(pass.Full)return;
    if(item.group==Group.Weapon?!guns:!cloth)continue;
    var r=item.r;
    if(!r||r==actor||!ReferenceEquals(item.origin,null)&&(!item.origin||!r.transform.IsChildOf(item.origin)))continue;
    if(last!=null&&last.bound.TryGetValue(r,out var b)&&b.Display&&b.Display.enabled)r=b.Display;
    pass.Draw(r,item.group);
   }
  }
 }
 readonly GearInventory fpGear=new GearInventory();
 float nextGearReport;
 static bool Sensor(Camera cam){
  return cam.TryGetComponent<ThermalVision>(out var heat)&&heat.isActiveAndEnabled&&heat.On||
    cam.TryGetComponent<BSG.CameraEffects.NightVision>(out var night)&&night.isActiveAndEnabled&&night.On;
 }
 void GearView(Camera cam){
  if(gearFailed||Time.unscaledTime<gearRetry||gearMode.Value==GearPass.Original||gearMix.Value<=0||
     !gearFP.Value&&!gearTP.Value||!gearGuns.Value&&!gearWear.Value||layers.Count==0&&armSkins.Count==0||Sensor(cam))return;
  if(gear==null){
   try{gear=new GearPass();}
   catch(Exception e){gearFailed=true;Logger.LogWarning("Gear 1.0 unavailable, preserving original rendering. "+e.Message);return;}
  }
  GearOptions();
  gear.Begin(cam,gearOpt.budget);
  bool first=false;
  if(gearFP.Value&&gearGuns.Value&&cam.cameraType==CameraType.Game&&armSkins.Count!=0){
   var a=Local;
   var hands=a?a.HandsController:null;
   if(a&&a.FirstPersonPointOfView&&hands!=null&&!(hands is Player.EmptyHandsController)&&hands.ControllerGameObject&&
      (!(hands is Player.FirearmController firearm)||firearm.Item!=null&&!firearm.Item.IsStationaryWeapon)){
    var root=hands.ControllerGameObject.transform;
    foreach(var item in armSkins){
     var skin=item.Key;var pack=item.Value.pack;
     if(!skin||!skin.enabled||!skin.gameObject.activeInHierarchy||!item.Value.fit.Valid||pack.fx==null||
      (cam.cullingMask&(1<<skin.gameObject.layer))==0||cam.transform.IsChildOf(root))continue;
     fpGear.Gather(a.PlayerBody,root,null,false,.45f);
     gear.Subject(gearOpt,pack.GearLook,pack.fx.EquipmentLight(cam,skin,false),1,false);
     fpGear.Submit(gear,true,false,skin);first=true;break;
    }
   }
  }
  if(!first&&!ReferenceEquals(fpGear.hand,null)&&Time.unscaledTime>=fpGear.next)fpGear.Clear();
  if(gearTP.Value){
   // Owner/preview first. Distance culling precedes any model traversal.
   for(int order=0;order<2&&!gear.Full;order++)foreach(var kv in layers){
    var rig=kv.Key;var layer=kv.Value;
    if(!rig.Showing||!rig.Skin||!rig.Skin.enabled||rig.Skin.forceRenderingOff||!rig.Skin.gameObject.activeInHierarchy||
       layer.pack.fx==null||(cam.cullingMask&(1<<rig.Skin.gameObject.layer))==0||!rig.Preview&&cam.cameraType==CameraType.Preview||
       rig.Skin.shadowCastingMode==UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly)continue;
    bool local=rig.Preview||layer.actor&&layer.actor.IsYourPlayer;
    if(local!=(order==0))continue;
    if(!ExternalView(rig,layer)&&!(stage?.Showing(layer.actor)==true))continue;
    float distance=rig.Preview?0:Vector3.Distance(cam.transform.position,rig.Anchor.position);
    float max=gearDistance.Value;
    if(distance>=max||!gear.InView(rig.Skin))continue;
    var group=layer.gearItems;
    var body=layer.wear?.body;
    if(!body)body=group.owner&&Time.unscaledTime<group.next?group.owner:Wearer(rig,layer);
    var weapon=CurrentVisual(rig,layer);
    if(!rig.Preview&&layer.actor&&layer.actor.HandsController is Player.FirearmController gun&&(gun.Item==null||gun.Item.IsStationaryWeapon))weapon=null;
    if(weapon&&(rig.Anchor==weapon||rig.Anchor.IsChildOf(weapon)||cam.transform.IsChildOf(weapon)))weapon=null;
    group.Gather(body,weapon,layer.wear,true,distance<8?.68f:1.45f);
    gear.Subject(gearOpt,layer.pack.GearLook,layer.pack.fx.EquipmentLight(cam,rig.Skin,rig.Preview),
      Mathf.InverseLerp(max,max*.72f,distance),distance>Mathf.Min(10,max*.58f));
    group.Submit(gear,gearGuns.Value,gearWear.Value,rig.Skin);
    if(gear.Full)break;
   }
  }
  gear.Commit();
  if(gear.Draws>0&&(!reportedGear||gearLogs.Value&&Time.unscaledTime>=nextGearReport)){
   reportedGear=true;nextGearReport=Time.unscaledTime+4;
   Logger.LogInfo($"Gear 1.0 / {cam.name} / {gearOpt.mode} / first={first} draw={gear.Draws}/{gearOpt.budget} native={gear.Skipped} cache={gear.Cached} hits={gear.Hits}");
  }
 }
 void GearFault(Exception ex){
  gearRetry=Time.unscaledTime+5;
  try{gear?.Recover();}catch{gearFailed=true;}
  Note(ex);
 }
 void ClearGear(){
  fpGear.Clear();foreach(var l in layers.Values)l.gearItems.Clear();
  gear?.Dispose();gear=null;
 }
#endif
}
}
