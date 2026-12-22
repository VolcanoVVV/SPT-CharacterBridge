using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using EFT;
using EFT.InventoryLogic;
using UnityEngine;
using Mount=CharacterBridge.PreviewWeapons.Mount;
using Key=CharacterBridge.PreviewWeapons.Key;
using Region=CharacterBridge.WearableFit.Region;

namespace CharacterBridge {
public sealed partial class Plugin {
 ConfigEntry<bool> hideCarried,fitWearables,looseWearables,layerWearables;
 ConfigEntry<float> wearWidth,wearHeight,wearDepth,surfaceFit;
 // One bit per UI entry, independent of the numerical values of EFT slots.
 static int PartBit(EquipmentSlot slot){
  switch(slot){
   case EquipmentSlot.Headwear:return 1;
   case EquipmentSlot.Earpiece:return 2;
   case EquipmentSlot.FaceCover:return 4;
   case EquipmentSlot.Eyewear:return 8;
   case EquipmentSlot.ArmorVest:return 16;
   case EquipmentSlot.TacticalVest:return 32;
   case EquipmentSlot.Backpack:return 64;
   case EquipmentSlot.ArmBand:return 128;
   case EquipmentSlot.Pockets:case EquipmentSlot.Dogtag:return 256;
   case EquipmentSlot.FirstPrimaryWeapon:return 512;
   case EquipmentSlot.SecondPrimaryWeapon:return 1024;
   case EquipmentSlot.Holster:case EquipmentSlot.Scabbard:return 2048;
   default:return 0;
  }
 }
 int PartMask(){
  if(outfits.all.Value)return (1<<outfits.slots.Length)-1;
  if(outfits.worn.Value)return OutfitPolicy.Worn;
  int bits=0;
  for(int i=0;i<outfits.slots.Length;i++)if(outfits.slots[i].Value)bits|=1<<i;
  return bits;
 }
 void SetupWearables(){
  const string display="装备显示";
  outfits.names=new[]{"头盔","耳机","面罩","眼镜","护甲","胸挂","背包","臂带","口袋与狗牌","背负主武器","背负副武器","手枪与刀鞘"};
  outfits.all=General(display,"一键隐藏装备",false,"本地角色预览和自己的第三人称隐藏穿戴与收纳装备。关闭恢复分项选择。");
  outfits.slots=new ConfigEntry<bool>[outfits.names.Length];
  for(int j=0;j<outfits.names.Length;j++)outfits.slots[j]=General(display,"隐藏"+outfits.names[j],false,"仅隐藏装备模型，不改变物品、属性和第一人称。");
  const string section="装备适配";
  outfits.worn=General(section,"装备幻化",false,"在角色预览和自己角色的第三人称视角隐藏穿戴装备，保留武器显示。仅影响本机外观。");
  hideCarried=General(section,"跳舞时隐藏枪械装备",false,"仅在身体动作播放及淡出时隐藏两个背负槽和腰侧收纳槽。关闭时随展示骨架移动，保留背包、护甲和动作自带道具。");
  fitWearables=General(section,"自动适配穿戴装备",true,"在角色预览及第三人称下让可穿戴装备跟随展示骨架。关闭恢复原绑定。");
  looseWearables=General(section,"识别独立腰腿挂件",true,"额外识别直接挂在骨盆和腿骨附近的小型独立网格。若与其他外观模组冲突，可单独关闭。");
  surfaceFit=General(section,"躯干轮廓修正",1f,new ConfigDescription("根据角色静止网格微调躯干宽度、厚度和前后位置。0 仅使用骨架，1 使用完整修正。",new AcceptableValueRange<float>(0,1)));
  layerWearables=General(section,"胸挂叠穿留量",false,"检测到可见胸甲时为胸挂预留空间，间距可在角色页调整。装备已有叠穿外观时建议关闭。");
  ConfigEntry<float> Axis(string name)=>General(section,name,1f,new ConfigDescription("在双骨架估算值上乘以此系数。1 使用自动值。",new AcceptableValueRange<float>(.75f,1.35f)));
  wearWidth=Axis("左右宽度");wearHeight=Axis("上下高度");wearDepth=Axis("前后厚度");
 }
 static void BeforeUndress(PlayerBody.SlotView __instance){
  var self=owner;
  if(!self||__instance==null||!__instance._playerBody||__instance.Model==null&&__instance.Dresses==null)return;
  try{
   foreach(var layer in self.layers.Values)
    {if(layer.gearItems.owner==__instance._playerBody)layer.gearItems.Clear();if(layer.wear?.body==__instance._playerBody)ClearWear(layer);}
  }catch(Exception ex){self.Note(ex);}
 }
 static void EquipmentChanged(PlayerBody __instance){
  var self=owner;
  if(!self||!__instance)return;
  if(self.poseBody==__instance)self.hostChanged=true;
  foreach(var layer in self.layers.Values){if(layer.wear?.body==__instance)layer.wear.next=0;if(layer.gearItems.owner==__instance)layer.gearItems.next=0;}
 }
 static Key PreviewKey(Item item){
  if(item==null)return default;
  var source=item.CurrentAddress?.Container?.ID switch {
   nameof(EquipmentSlot.FirstPrimaryWeapon)=>Mount.Sling,
   nameof(EquipmentSlot.SecondPrimaryWeapon)=>Mount.Back,
   nameof(EquipmentSlot.Holster)=>Mount.Holster,
   _=>Mount.None
  };
  return new Key(item.Id,item.TemplateId.ToString(),source,item is Weapon&&!(item is Pistol));
 }
 static readonly System.Reflection.FieldInfo previewHandField=HarmonyLib.AccessTools.Field(typeof(PlayerBody),"_itemInHands");
 sealed class Wardrobe:IDisposable {
  public PlayerBody body;
  public float next;
  public readonly WearableFit fit;
  public readonly Dictionary<Renderer,WearableBinding> bound=new Dictionary<Renderer,WearableBinding>();
  readonly Dictionary<Renderer,(Transform bone,Region region)> wanted=new Dictionary<Renderer,(Transform,Region)>();
  readonly List<Renderer> items=new List<Renderer>(),stale=new List<Renderer>();
  readonly HashSet<Transform> excluded=new HashSet<Transform>();
  readonly List<WearableMount> custom=new List<WearableMount>();
  readonly List<EFT.Visual.Dress> dresses=new List<EFT.Visual.Dress>();
  readonly Rig rig;
  public readonly float strength;
  WearShape shape;
  WearableBinding cover;
  public float ArmRoom {get;private set;}
  public float Damp {get;private set;}
  public Wardrobe(Rig rig,Vector3 adjustment,float strength,FitValues settings,int detail){
   this.rig=rig;this.strength=strength;fit=new WearableFit(rig,adjustment,strength,settings,detail);
  }
  static bool Wearable(EquipmentSlot slot){
   switch(slot){
    case EquipmentSlot.Backpack:case EquipmentSlot.TacticalVest:case EquipmentSlot.ArmorVest:
    case EquipmentSlot.Eyewear:case EquipmentSlot.FaceCover:case EquipmentSlot.Headwear:
    case EquipmentSlot.Earpiece:case EquipmentSlot.ArmBand:case EquipmentSlot.Pockets:
    case EquipmentSlot.Dogtag:return true;
    default:return !Enum.IsDefined(typeof(EquipmentSlot),slot);
   }
  }
  void Include(Renderer r,Transform hint,Region region){
   if(!r||r.isPartOfStaticBatch||(!(r is SkinnedMeshRenderer)&&!(r is MeshRenderer))||r==rig.Skin||Array.IndexOf(rig.Drivers,r)>=0||fit.Owns(r.transform))return;
   if(r is SkinnedMeshRenderer s&&s.sharedMesh&&s.sharedMesh.name==rig.P.firstPerson)return;
   if(!wanted.ContainsKey(r))wanted.Add(r,(hint,region));
  }
  void IncludeRoot(Transform root,Transform hint,Region region){
   if(!root||root==rig.Anchor||rig.Anchor.IsChildOf(root)||fit.AnchorFor(root)==root)return;
   root.GetComponentsInChildren<Renderer>(true,items);
   foreach(var r in items)Include(r,hint,region);
  }
  bool Excluded(Transform t){
   for(;t&&t!=rig.Anchor;t=t.parent)if(excluded.Contains(t))return true;
   return false;
  }
  static bool Visible(Renderer r)=>r&&r.enabled&&!r.forceRenderingOff&&r.gameObject.activeInHierarchy;
  bool VisibleUnder(Transform root){
   root.GetComponentsInChildren<Renderer>(false,items);
   foreach(var r in items)if(Visible(r))return true;
   return false;
  }
  bool HasArmor(PlayerBody owner){
   var slots=owner.SlotViews;
   for(int i=0;i<slots.Count;i++){
    var v=slots.GetByIndex(i);
    if(v==null||v.EquipmentSlot!=EquipmentSlot.ArmorVest)continue;
    if(v.Renderers!=null)foreach(var r in v.Renderers)if(Visible(r))return true;
    if(v.Model&&VisibleUnder(v.Model.transform))return true;
    if(v.Dresses!=null)foreach(var d in v.Dresses)if(d&&VisibleUnder(d.transform))return true;
   }
   return false;
  }
  public readonly List<CarriedVisual> carried=new List<CarriedVisual>();
  public CarriedVisual sideSlot;
  public int previewState=-1;
  public readonly Dictionary<CarriedVisual,(Mount mount,Key model)> mounts=new Dictionary<CarriedVisual,(Mount,Key)>();
  public PreviewWeapons.Loadout loadout;
  public int detached,seen,extras;
  readonly List<WeaponPrefab> previewRoots=new List<WeaponPrefab>();
  void InspectExtras(Transform held){
   if(!held||!loadout.complete||loadout.Primaries!=1||!held.TryGetComponent<WeaponPrefab>(out var hand)||!hand._weaponObject)return;
   rig.Anchor.GetComponentsInChildren<WeaponPrefab>(false,previewRoots);
   foreach(var candidate in previewRoots){
    if(!candidate)continue;
    var item=candidate.transform;
    if(roots.Contains(item)||Excluded(item)||fit.Owns(item)||
       !PreviewWeapons.ExtraRoot(rig.Anchor,held,item,hand._weaponObject,candidate._weaponObject))continue;
    // Hide only while a matching primary is in hand. Do not scale or move
    // an unowned transform, even when the hand is stowed.
    if(item.GetComponentInParent<PlayerBody>() is PlayerBody other&&other!=body)continue;
    var visual=new CarriedVisual(item,null,null);
    carried.Add(visual);mounts.Add(visual,(Mount.Extra,default));roots.Add(item);excluded.Add(item);extras++;
   }
   previewRoots.Clear();
  }
  public Key bodyHand;
  void ReadLoadout(PlayerBody owner){
   var equipment=owner.Equipment;
   var a=equipment?.GetSlot(EquipmentSlot.FirstPrimaryWeapon);
   var b=equipment?.GetSlot(EquipmentSlot.SecondPrimaryWeapon);
   var h=equipment?.GetSlot(EquipmentSlot.Holster);
   loadout=new PreviewWeapons.Loadout{sling=PreviewKey(a?.ContainedItem),back=PreviewKey(b?.ContainedItem),
    holster=PreviewKey(h?.ContainedItem),complete=a!=null&&b!=null};
   // Live preview replacements can bypass PlayerModelLoader.CreateWeapon.
   if(previewHandField?.GetValue(owner) is Diz.Binding.BindableState<Item> current)
    bodyHand=PreviewKey(current.Value);
  }
  public bool dancing,ordinary,scaling,looseMode,stackMode;
  public Transform heldRoot;
  readonly HashSet<Transform> roots=new HashSet<Transform>();
  void ResetCarried(){
   foreach(var visual in carried)visual.Dispose();
   carried.Clear();mounts.Clear();roots.Clear();sideSlot=null;
   loadout=default;bodyHand=default;seen=detached=extras=0;
  }
  void Carry(PlayerBody.SlotView view,Transform held,bool dance,bool follow){
   var slot=view.EquipmentSlot;
   if(slot!=EquipmentSlot.FirstPrimaryWeapon&&slot!=EquipmentSlot.SecondPrimaryWeapon&&slot!=EquipmentSlot.Holster)return;
   if(!dance&&slot==EquipmentSlot.Holster&&!rig.Preview)return;
   var mount=slot==EquipmentSlot.Holster?Mount.Holster:slot==EquipmentSlot.FirstPrimaryWeapon?Mount.Sling:Mount.Back;
   AddCarry(view.Model.transform,view._bone,mount,held,follow,rig.Preview?PreviewKey(view._item??view._slot?.ContainedItem):default);
  }
  // SlotView can be between bindings while a pooled model remains on a
  // primary bone. Only inspect direct weapon roots on this body's four mounts.
  void Inspect(Transform bone,Mount mount,Transform held,bool follow){
   if(!bone||!bone.IsChildOf(rig.Anchor))return;
   for(int i=0;i<bone.childCount;i++){
    var item=bone.GetChild(i);
    if(!item.gameObject.activeInHierarchy||roots.Contains(item)||excluded.Contains(item)||!item.TryGetComponent<WeaponPrefab>(out _))continue;
    if((mask&PartBit(mount==Mount.Sling?EquipmentSlot.FirstPrimaryWeapon:EquipmentSlot.SecondPrimaryWeapon))!=0){
     SkipRoot(item,held);continue;
    }
    int count=carried.Count;
    AddCarry(item,bone,mount,held,follow,default);
    if(carried.Count!=count){excluded.Add(item);detached++;}
   }
  }
  void AddCarry(Transform item,Transform bone,Mount mount,Transform held,bool follow,Key model){
   if(item==rig.Anchor||rig.Anchor.IsChildOf(item)||fit.Owns(item)||fit.AnchorFor(item)==item||
      held&&(item==held||held.IsChildOf(item)||item.IsChildOf(held))||!roots.Add(item))return;
   var driver=fit.AnchorFor(item.parent)??fit.AnchorFor(bone);
   var region=mount==Mount.Holster?Region.Auto:Region.Torso;
   var visual=new CarriedVisual(item,driver,follow?fit.Socket(driver,region):null);
   carried.Add(visual);
   if(rig.Preview){mounts.Add(visual,(mount,model));seen|=1<<(int)mount;}
   if(mount==Mount.Holster)sideSlot=visual;
  }
  public int mask;
  public bool hide=>OutfitPolicy.AllWorn(mask);
  readonly HashSet<Renderer> skipped=new HashSet<Renderer>();
  public readonly GearVisibility visibility=new GearVisibility();
  void Skip(Renderer r,Transform hand){
   if(!r||r==rig.Skin||Array.IndexOf(rig.Drivers,r)>=0||r.isPartOfStaticBatch||
      !(r is MeshRenderer||r is SkinnedMeshRenderer)||fit.Owns(r.transform))return;
   if(r is SkinnedMeshRenderer skin&&skin.sharedMesh&&skin.sharedMesh.name==rig.P.firstPerson)return;
   if(GearVisibility.Held(r.transform,hand))return;
   skipped.Add(r);
  }
  void SkipRoot(Transform root,Transform hand){
   if(!root||root==rig.Anchor||rig.Anchor.IsChildOf(root)||fit.AnchorFor(root)==root)return;
   excluded.Add(root);
   root.GetComponentsInChildren<Renderer>(true,items);
   foreach(var r in items)Skip(r,hand);
  }
  public void Suppress(Camera camera,Transform hand)=>visibility.Hide(camera,skipped,hand);
  public void Scan(PlayerBody owner,bool loose,bool layers,bool dress,bool dance,bool resize,Transform held,int mask=0){
   visibility.Restore();skipped.Clear();this.mask=mask;
   looseMode=loose;stackMode=layers;
   ResetCarried();ordinary=dress;dancing=dance;scaling=resize;heldRoot=held;
   body=owner;wanted.Clear();excluded.Clear();
   // Explicit third-party mounts can override an equipment slot hint.
   bool collect=dress||hide;
   custom.Clear();if(collect)rig.Anchor.GetComponentsInChildren<WearableMount>(true,custom);
   foreach(var m in custom)if(m)IncludeRoot(m.transform,m.driver,m.region);
   if(owner&&owner.SlotViews!=null){
    bool outer=dress&&!hide&&layers&&(mask&PartBit(EquipmentSlot.ArmorVest))==0&&HasArmor(owner);
    var slots=owner.SlotViews;
    for(int i=0;i<slots.Count;i++){
     var view=slots.GetByIndex(i);
     if(view==null)continue;
     if((mask&PartBit(view.EquipmentSlot))!=0){
      if(view.Renderers!=null)foreach(var r in view.Renderers)Skip(r,held);
      if(view.Model)SkipRoot(view.Model.transform,held);
      if(view.Dresses!=null)foreach(var d in view.Dresses)if(d)SkipRoot(d.transform,held);
      continue;
     }
     if(!Wearable(view.EquipmentSlot)){
      if(view.Model){excluded.Add(view.Model.transform);if(dance||resize||dress||rig.Preview)Carry(view,held,dance,dance||dress);}
      continue;
     }
     if(!collect)continue;
     var region=view.EquipmentSlot switch {
      EquipmentSlot.Eyewear=>Region.Eyes,EquipmentSlot.Headwear=>Region.Helmet,
      EquipmentSlot.Earpiece=>Region.Headset,EquipmentSlot.FaceCover=>Region.Mask,
      EquipmentSlot.ArmorVest=>Region.Armor,
      EquipmentSlot.TacticalVest=>outer?Region.OuterTorso:Region.Vest,
      _=>Region.Auto
     };
     var hint=view._bone;
     if(view.Renderers!=null)foreach(var r in view.Renderers)Include(r,hint,region);
     if(view.Model)IncludeRoot(view.Model.transform,hint,region);
     if(view.Dresses!=null)foreach(var d in view.Dresses)if(d)IncludeRoot(d.transform,hint,region);
    }
   }
   if(rig.Preview&&owner){
    ReadLoadout(owner);
    var bones=owner.PlayerBones;
    if(bones){
     Inspect(bones.HolsterPrimary,Mount.Sling,held,dance||dress);
     Inspect(bones.HolsterPrimaryAlternative,Mount.Sling,held,dance||dress);
     Inspect(bones.HolsterSecondary,Mount.Back,held,dance||dress);
     Inspect(bones.HolsterSecondaryAlternative,Mount.Back,held,dance||dress);
    }
    InspectExtras(held);
   }
   // Dress components parented directly under the skeleton can exist without
   // an inventory slot. Never sweep arbitrary actor renderers or UI props.
   dresses.Clear();if(collect)rig.Anchor.GetComponentsInChildren<EFT.Visual.Dress>(true,dresses);
   foreach(var d in dresses)if(d&&!Excluded(d.transform))IncludeRoot(d.transform,null,Region.Auto);
   if(collect&&loose&&fit.Ready){
    rig.Anchor.GetComponentsInChildren<Renderer>(true,items);
    foreach(var r in items){
     if(!r||wanted.ContainsKey(r)||Excluded(r.transform))continue;
     var a=fit.LooseAnchor(r);
     if(a)Include(r,a,Region.Auto);
    }
   }
   if(hide){
    foreach(var r in wanted.Keys)if(r&&!Excluded(r.transform))Skip(r,held);
    wanted.Clear();return;
   }
   // Each rigid renderer now has its own visual proxy. Original children
   // no longer inherit any scaling from their original parent.
   foreach(var r in skipped)wanted.Remove(r);
   stale.Clear();
   foreach(var e in bound){
    if(!wanted.TryGetValue(e.Key,out var request)||!e.Value.Matches(e.Key,request.bone,request.region)){
     e.Value.Dispose();stale.Add(e.Key);
    }
   }
   foreach(var r in stale)bound.Remove(r);
   foreach(var e in wanted){
    if(bound.TryGetValue(e.Key,out var existing)){existing.RefreshMaterials();continue;}
    var binding=new WearableBinding(fit,e.Key,e.Value.bone,e.Value.region);
    if(binding.Bound)bound.Add(e.Key,binding);else binding.Dispose();
   }
  }
  public void SetSurface(){
   bool armor=false,vest=false;WearableBinding mask=null;
   foreach(var b in bound.Values){
    if(!b.HasSurface||!WearableFit.Garment(b.Zone))continue;
    if(b.Zone==Region.Armor)armor=true;else vest=true;
    if(b.Coverage!=null&&(mask==null||b.Zone==Region.Armor))mask=b;
   }
   float wear=armor?(vest?1:.9f):vest?.65f:0;
   float span=fit.Profile.halfSpan;
   float width=fit.Profile.Sample(fit.Profile.width,.7f);
   ArmRoom=wear*Mathf.Clamp(.031f+width-span,.024f,.068f);
   Damp=wear*fit.Settings["damping"];
   if(wear<=0||cover!=mask){
    shape?.Dispose();shape=null;cover=mask;
   }
   if(wear<=0||!fit.Detailed)rig.GearJob=null;
   if(wear>0&&fit.Detailed){
    if(shape==null){
     if(!WearShape.Prepare(rig,fit))return;
     shape=new WearShape(rig,fit,mask?.Coverage);
    }
    shape.Set(wear*fit.Settings["compress"]);
   }
  }
  public void Dispose(){
   visibility.Restore();skipped.Clear();
   rig.GearJob=null;shape?.Dispose();shape=null;
   foreach(var b in bound.Values)b.Dispose();
   ResetCarried();bound.Clear();fit.Dispose();
  }
 }
 static PlayerBody Wearer(Rig r,Layer layer){
  if(!r.Preview&&layer.actor&&layer.actor.PlayerBody)return layer.actor.PlayerBody;
  if(layer.wearBody)return layer.wearBody;
  var b=r.Anchor.GetComponentInParent<PlayerBody>();
  if(!b)b=r.Drivers[0].GetComponentInParent<PlayerBody>();
  if(!b){
   var view=r.Anchor.GetComponentInParent<EFT.UI.PlayerModelView>();
   if(view is not null)b=view.PlayerBody;
  }
  return b;
 }
 static void ClearWear(Layer layer){
  if(layer.view!=null)layer.view.GearDamping=0;
  var w=layer.wear;layer.wear=null;w?.Dispose();
 }
 void UpdateWearables(Rig rig,Layer layer){
  bool dance=layer.view!=null&&layer.view.BodyAction;
  bool dress=fitWearables.Value;
  bool visible=ExternalView(rig,layer)||((observing||returning)&&layer.actor&&layer.actor==dancer);
  bool resize=gunScale.Value>0&&rig.ArmRatio<1&&rig.P.ik>0;
  int mask=(rig.Preview||layer.actor&&layer.actor.IsYourPlayer)?PartMask():0;
  if(!visible||(!rig.Preview&&!dress&&!dance&&!resize&&mask==0)){
   if(layer.wear!=null)ClearWear(layer);
   return;
  }
  if(Time.unscaledTime<layer.retryWear)return;
  try{
   var adjustment=new Vector3(wearWidth.Value,wearHeight.Value,wearDepth.Value);
   var w=layer.wear;
   w?.visibility.Restore();
   var settings=layer.pack.bindings.equipment;
   int detail=rig.Preview?0:(int)layer.detail.Tier;
   if(w==null||w.hide!=OutfitPolicy.AllWorn(mask)||w.fit.Adjustment!=adjustment||w.strength!=surfaceFit.Value||(w.fit.Revision!=settings.Revision&&Time.unscaledTime>=settings.RebuildAt)||w.fit.Detail!=detail){
    ClearWear(layer);layer.wear=w=new Wardrobe(rig,adjustment,surfaceFit.Value,settings,detail);
   }
   if(!rig.Preview&&!w.fit.Ready&&!dance&&!resize&&mask==0){ClearWear(layer);return;}
   var held=(rig.Preview||mask!=0||resize||dance||dress)?CurrentVisual(rig,layer):null;
   var wearer=layer.wearBody;
   if(!rig.Preview&&layer.actor)wearer=layer.actor.PlayerBody;
   if(!wearer)wearer=w.body&&Time.unscaledTime<w.next?w.body:Wearer(rig,layer);
   if(w.mask!=mask||w.stackMode!=layerWearables.Value||w.looseMode!=looseWearables.Value||dance!=w.dancing||resize!=w.scaling||held!=w.heldRoot||wearer!=w.body||
      (dress&&w.fit.Ready)!=w.ordinary||Time.unscaledTime>=w.next){
    w.next=Time.unscaledTime+(detail==0?.85f:detail==1?1.7f:3.4f);
    bool entering=dance&&!w.dancing;
    if(w.mask!=mask)layer.gearItems.next=0;
    w.Scan(wearer,looseWearables.Value,layerWearables.Value,dress&&w.fit.Ready,dance,resize,held,mask);
    if(entering)Logger.LogInfo($"Body action visuals {rig.P.id} stowed={w.carried.Count} hide={hideCarried.Value}");
    if(w.bound.Count!=layer.lastWear){
     layer.lastWear=w.bound.Count;
     Logger.LogInfo($"Wearables {rig.P.id} slots={(w.body!=null)} bound={w.bound.Count} torso={w.fit.Torso:F3} outline={w.fit.Surface:F3} shift={w.fit.Forward:F3} head={w.fit.Head} waist={w.fit.Waist} anchors={w.fit.Profile.Eyes} baked={rig.P.equipment!=null} detail={w.fit.Detail}");
    }
   }
   if(w.hide)return;
   foreach(var binding in w.bound.Values)binding.Update();
   w.SetSurface();
   if(layer.view!=null)layer.view.GearDamping=w.Damp;
  }catch(Exception e){layer.retryWear=Time.unscaledTime+3;ClearWear(layer);Note(e);}
 }
 void DrawWearables(Camera cam){
  foreach(var pair in layers){
   var w=pair.Value.wear;
   if(w==null||!pair.Key.Showing)continue;
   var rig=pair.Key;
   if(cam.cameraType==CameraType.Preview&&!rig.Preview)continue;
   if(w.mask!=0&&rig.Skin&&(cam.cullingMask&(1<<rig.Skin.gameObject.layer))!=0&&
      rig.Skin.shadowCastingMode!=UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly&&
      (rig.Preview||pair.Value.actor&&pair.Value.actor.IsYourPlayer&&ExternalView(rig,pair.Value)))
    w.Suppress(cam,CurrentVisual(rig,pair.Value));
   if((rig.Preview||w.carried.Count!=0)&&rig.Skin&&rig.Skin.shadowCastingMode!=UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly&&
      (cam.cullingMask&(1<<rig.Skin.gameObject.layer))!=0&&
      (ExternalView(rig,pair.Value)||((observing||returning)&&pair.Value.actor&&pair.Value.actor==dancer))){
    var held=CurrentVisual(rig,pair.Value);
    float scale=ArmSize.DisplayFactor(rig.ArmRatio,gunScale.Value,rig.P.ik);
    var hand=rig.Preview?previewWeapons.InHand(held):default;
    var match=PreviewWeapons.Match.None;
    bool active=rig.Preview&&held&&held.gameObject.activeInHierarchy&&held==w.heldRoot;
    if(active&&!hand.Known)hand=w.bodyHand;
    var selected=active?w.loadout.Resolve(hand,!hand.Known&&PreviewWeaponType(pair.Value)==EFT.UI.PlayerModelLoader.TWO_HANDED_FIREARM,out match):Mount.None;
    bool stowed=rig.Preview&&pair.Value.previewDance&&ActionBus.Active;
    int duplicateCount=0;
    foreach(var visual in w.carried){
     w.mounts.TryGetValue(visual,out var slot);
     bool duplicate=active&&w.loadout.Hide(slot.mount,slot.model,hand,selected,stowed);
     if(slot.mount==Mount.Extra&&!duplicate)continue;
     if(duplicate)duplicateCount++;
     bool hide=duplicate||w.dancing&&hideCarried.Value;
     visual.Apply(cam,hide,w.dancing||w.ordinary&&visual!=w.sideSlot,visual==w.sideSlot?1:scale,held);
    }
    if(rig.Preview){
     int state=(hand.Known?1:0)|(stowed?2:0)|(w.carried.Count<<2)|(duplicateCount<<6)|(w.seen<<10)|
      ((int)match<<14)|((int)selected<<17)|(w.loadout.Primaries<<19)|(w.detached<<21)|(active?1<<27:0)|(w.extras<<28);
     if(state!=w.previewState){
      w.previewState=state;
      PortraitLog($"preview equipment role={rig.P.id} heldKnown={hand.Known} active={active} primary={w.loadout.Primaries} selected={selected} via={match} sling={(w.seen&2)!=0} back={(w.seen&4)!=0} holster={(w.seen&8)!=0} detached={w.detached} extras={w.extras} slots={w.carried.Count} duplicates={duplicateCount} stowed={stowed} factor={scale:F3}");
     }
    }
   }
   foreach(var binding in w.bound.Values)if(!binding.Skinned)binding.Apply(cam);
  }
 }
 void RestoreWearables(Camera cam=null){
  foreach(var layer in layers.Values)if(layer.wear!=null){
   layer.wear.visibility.Restore(cam);
   foreach(var visual in layer.wear.carried)visual.Restore(cam);
   foreach(var binding in layer.wear.bound.Values)if(!binding.Skinned){
    if(cam)binding.After(cam);else binding.Restore();
   }
   }
 }
}
}
