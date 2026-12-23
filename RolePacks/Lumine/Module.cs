using System.Collections.Generic;
using BepInEx;
using CharacterBridge;
using EFT;
using EFT.InventoryLogic;
using HarmonyLib;
using UnityEngine;

namespace LocalRoles {
 [BepInPlugin("local.characterbridge.lumine","萤 · 元素战争","1.1.0")]
 [BepInDependency("com.volcano.characterbridge","0.9.0")]
 [BepInProcess("EscapeFromTarkov.exe")]
 public sealed class LumineEntry : BepInEx.Unity.IL2CPP.BasePlugin {
  readonly LumineModule role=new LumineModule();
  static LumineModule current;
  Harmony hooks;
  Camera.CameraCallback before;
  public override void Load(){
   RoleModule.Register("Lumine",role);
   hooks=new Harmony("local.characterbridge.lumine.slots");
   try{
    // Release before EFT returns the model to the pool, including asynchronous replacements.
    hooks.Patch(AccessTools.DeclaredMethod(typeof(PlayerBody.SlotView),"DestroyCurrentModel"),
      prefix:new HarmonyMethod(typeof(LumineEntry),nameof(Undressing)));
    hooks.Patch(AccessTools.DeclaredMethod(typeof(PlayerBody.SlotView),"CreateAndParent",new[]{typeof(PlayerBody),typeof(GameObject)}),
      postfix:new HarmonyMethod(typeof(LumineEntry),nameof(Dressed)));
    current=role;
    role.Active=true;
    before=new System.Action<Camera>(CheckVisibility);
    Camera.onPreCull+=before;
   }catch(System.Exception error){
    Detach();
    Log.LogError("萤的装备外观未启用，保留塔科夫装备。"+error);
   }
  }
  static void Undressing(PlayerBody.SlotView __instance)=>current?.Undress(__instance);
  static void Dressed(PlayerBody.SlotView __instance)=>current?.Dressed(__instance);
  void CheckVisibility(Camera camera)=>role.CheckVisibility();
  void Detach(){
   if(before!=null)Camera.onPreCull-=before;
   before=null;
   current=null;role.Suspend();
   hooks?.UnpatchSelf();hooks=null;
  }
  public override bool Unload(){Detach();RoleModule.Unregister("Lumine",role);return true;}
 }

 public sealed class LumineModule : RoleModule {
  readonly GearOptions options=new GearOptions();
  readonly List<GearMotion> motions=new List<GearMotion>();
  internal bool Active;
  public override string LocalParameters=>@"{""version"":1,""controls"":[
   {""id"":""originalHeadset"",""group"":""装备外观"",""name"":""耳机 0塔科夫 1萤 2常显"",""description"":""0 使用塔科夫耳机。1 戴上耳机时显示萤的耳机和麦克风，摘下时隐藏。2 始终显示萤的耳机和麦克风。只替换耳机槽外观，保留头盔配件与听觉效果。"",""min"":0,""max"":2,""value"":1},
   {""id"":""originalGoggles"",""group"":""装备外观"",""name"":""护目镜 0塔科夫 1萤 2常显"",""description"":""0 使用塔科夫眼镜。1 戴上眼镜时显示萤的护目镜，摘下时隐藏。2 始终显示萤的护目镜。只替换护目槽外观，保留头盔面罩和夜视仪。"",""min"":0,""max"":2,""value"":1}]}";
  public override void SetParameter(string key,float value)=>options.Set(key,value);
  public override RoleMotion CreateMotion(Rig rig,Dictionary<string,Transform> map){
   if(!map.TryGetValue(LumineMounts.Names[0],out var headset)||
      !map.TryGetValue(LumineMounts.Names[1],out var goggles)||
      !map.TryGetValue("head",out var head)||!headset||!goggles||!head||headset.parent!=head||goggles.parent!=head)return null;
   var motion=new GearMotion(this,options,rig,headset,goggles);
   motions.Add(motion);
   return motion;
  }
  internal void Forget(GearMotion motion)=>motions.Remove(motion);
  internal void Undress(PlayerBody.SlotView view){
   if(!GearSlot.Target(view))return;
   foreach(var motion in motions)motion.Undress(view);
  }
  internal void Dressed(PlayerBody.SlotView view){
   if(!GearSlot.Target(view))return;
   foreach(var motion in motions)motion.Dressed(view);
  }
  internal void CheckVisibility(){
   foreach(var motion in motions)if(!motion.Visible)motion.Clear();
  }
  internal void Suspend(){
   Active=false;
   foreach(var motion in motions)motion.Clear();
  }
 }

 internal sealed class GearMotion : RoleMotion {
  readonly LumineModule module;
  readonly GearOptions options;
  readonly Rig rig;
  readonly GearSlot headset,goggles;
  PlayerBody owner;
  float retry;
  public GearMotion(LumineModule module,GearOptions options,Rig rig,Transform ear,Transform eyes){
   this.module=module;this.options=options;this.rig=rig;
   headset=new GearSlot(ear,EquipmentSlot.Earpiece);
   goggles=new GearSlot(eyes,EquipmentSlot.Eyewear);
   BeforePose();
  }
  public bool Visible=>rig.Showing&&rig.Anchor&&rig.Skin&&rig.Skin.enabled&&rig.Skin.gameObject.activeInHierarchy;
  void Resolve(){
   owner=rig.Anchor.GetComponentInParent<PlayerBody>();
   if(!owner&&rig.Drivers.Length>0&&rig.Drivers[0])owner=rig.Drivers[0].GetComponentInParent<PlayerBody>();
   if(!owner){
    var actor=rig.Anchor.GetComponentInParent<EFT.Player>();
    if(!actor&&rig.Drivers.Length>0&&rig.Drivers[0])actor=rig.Drivers[0].GetComponentInParent<EFT.Player>();
    if(actor)owner=actor.PlayerBody;
   }
   if(!owner){
    var preview=rig.Anchor.GetComponentInParent<EFT.UI.PlayerModelView>();
    if(preview is not null)owner=preview.PlayerBody;
   }
   retry=Time.unscaledTime+.25f;
  }
  public override void BeforePose(){
   // SyncVisibility calls UpdatePose before marking a newly visible rig as Showing.
   if(!module.Active||!rig.Anchor){Clear();return;}
   if(!owner&&Time.unscaledTime>=retry)Resolve();
   PlayerBody.SlotView ear=null,eyes=null;
   var slots=owner?owner.SlotViews:null;
   if(slots!=null)for(int i=0;i<slots.Count;i++){
    var v=slots.GetByIndex(i);
    if(v==null)continue;
    if(v.EquipmentSlot==EquipmentSlot.Earpiece)ear=v;
    else if(v.EquipmentSlot==EquipmentSlot.Eyewear)eyes=v;
   }
   var equipment=owner?owner.Equipment:null;
   bool Worn(EquipmentSlot slot,PlayerBody.SlotView view){
    var source=equipment?.GetSlot(slot)??view?._slot;
    return source!=null?source.ContainedItem!=null:view!=null&&view.Model;
   }
   headset.Apply(ear,options.Headset(Worn(EquipmentSlot.Earpiece,ear)));
   goggles.Apply(eyes,options.Goggles(Worn(EquipmentSlot.Eyewear,eyes)));
  }
  public void Undress(PlayerBody.SlotView view){
   headset.Detach(view);goggles.Detach(view);
  }
  public void Dressed(PlayerBody.SlotView view){
   if(owner&&owner==view._playerBody&&Visible)BeforePose();
  }
  public void Clear(){
   headset.Apply(null,false);goggles.Apply(null,false);owner=null;retry=0;
  }
  public override void Restore(){Clear();module.Forget(this);}
 }
}
