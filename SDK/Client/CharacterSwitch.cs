using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Comfort.Common;
using EFT;
using EFT.Customization;
using EFT.UI;
using EFT.UI.Screens;
using EFT.InventoryLogic;
using Newtonsoft.Json;
using SPT.Common.Http;
using Part=EFT.EBodyModelPart;
using HarmonyLib;
using UnityEngine;
using Controller=EFT.UI.InventoryScreen.InventoryScreenController;

namespace CharacterBridge {
public sealed partial class Plugin {
 readonly StudioPanel.Closet outfits=new StudioPanel.Closet();
 InventoryScreen inventory;
 Controller lobby;
 string requestedOutfit;
 EFT.Profile listedProfile;
 IEftSession listedSession;
 static IEftSession CurrentSession()=>Singleton<ClientApplication<IEftSession>>.Instance?.Session;
 // Both Show overloads ultimately use the visual representation. Keep the original
 // equipment, camera placement and creation callback for each live preview.
 sealed class PreviewRequest {
  public PlayerVisualRepresentation visual;
  public InventoryController inventory;
  public Action created;
  public float update;
  public Vector3? position;
  public bool animate;
  public Task loading;
 }
 readonly System.Runtime.CompilerServices.ConditionalWeakTable<PlayerModelView,PreviewRequest> previewRequests=new System.Runtime.CompilerServices.ConditionalWeakTable<PlayerModelView,PreviewRequest>();
 static void RememberPreview(PlayerModelView __instance,PlayerVisualRepresentation __0,InventoryController __1,
  Action __2,float __3,Vector3? __4,bool __5,Task __result){
  var self=owner;
  if(!self||!__instance)return;
  self.previewRequests.Remove(__instance);
  if(__0?.Customization==null||!ReferenceEquals(__0.Customization,CurrentSession()?.Profile?.Customization)||__instance.GetComponentInParent<TacticalClothingView>())return;
  self.previewRequests.Add(__instance,new PreviewRequest{visual=__0,inventory=__1,created=__2,
   update=__3,position=__4,animate=__5,loading=__result});
 }
 static void ForgetPreview(PlayerModelView __instance){
  if(owner&&__instance)owner.previewRequests.Remove(__instance);
 }
 async Task ReloadPreview(PlayerModelView view,PreviewRequest request,EFT.Profile profile){
  // Let a pending load finish. Cancelling it can cause the owning UI to close.
  if(request.loading!=null&&!request.loading.IsCompleted)await WaitForPreview(request.loading);
  if(!this||!isActiveAndEnabled||!view||!view.isActiveAndEnabled||OutfitBlock()!=null||CurrentSession()?.Profile!=profile||
     !previewRequests.TryGetValue(view,out var latest)||latest!=request)return;
  var visual=new PlayerVisualRepresentation(request.visual.Info,profile.Customization,request.visual.Equipment);
  var window=view.GetComponentInParent<InventoryPlayerModelWithStatsWindow>();
  if(window&&ReferenceEquals(AccessTools.Field(typeof(InventoryPlayerModelWithStatsWindow),"_playerModelView")?.GetValue(window),view)){
   try{window.ShowClothingPanel(visual,request.inventory,false);}catch(Exception error){Note(error);}
  }
  Logger.LogInfo("刷新角色预览 "+view.name);
  await WaitForPreview(view.Show(visual,request.inventory,request.created,request.update,request.position,request.animate));
 }
 Task RefreshPreviews(EFT.Profile profile,BodyCustomization previous){
  var loads=new List<Task>();
  foreach(var view in UnityEngine.Object.FindObjectsByType<PlayerModelView>(FindObjectsSortMode.None)){
   if(!view.isActiveAndEnabled||!previewRequests.TryGetValue(view,out var request))continue;
   // A Scav or another player may have the same face or clothes. Match by identity.
   var customization=request.visual.Customization;
   if(!ReferenceEquals(customization,previous)&&!ReferenceEquals(customization,profile.Customization))continue;
   loads.Add(ReloadPreview(view,request,profile));
  }
  Logger.LogInfo("当前 PMC 预览数量 "+loads.Count);
  return Task.WhenAll(loads);
 }
 async Task WaitForPreview(Task loading){
  if(!loading.IsCompleted&&await Task.WhenAny(loading,Task.Delay(12000))!=loading){
   _=ObserveOldLoad(loading);
   throw new TimeoutException("PMC preview");
  }
  await loading;
 }
 async Task ObserveOldLoad(Task load){
  try{await load;}catch(Exception e){if(this)Note(e);}
 }
 bool HasInventory=>inventory&&inventory.gameObject.activeInHierarchy&&lobby!=null;
 int menuGeneration;
 float nextOutfitList;
 string lastOutfitBlock;
 static readonly FieldInfo pendingSuits=AccessTools.Field(typeof(InventoryScreen),"_equippedSuites"),
  oldSuit=AccessTools.Field(typeof(InventoryScreen),"_oldCustomization"),
  tabsField=AccessTools.Field(typeof(InventoryScreen),"_tabs");
 // Resolve only names owned by Voice V1. Other packs continue through the game.
 static bool ResolveVoice(string __0,ref string __result){
  if(__0==null||!__0.StartsWith("cbv_",StringComparison.Ordinal)||!System.Text.RegularExpressions.Regex.IsMatch(__0,@"\Acbv_[a-z][a-z0-9]{1,29}_[a-z][a-z0-9]{0,19}\z"))return true;
  string key="voices/"+__0+"_voice.bundle";
  if(!SptContent.Index.TryGet(key,out _))return true;
  __result=key;
  return false;
 }
 void HookOutfits(){
  hooks.Patch(AccessTools.DeclaredMethod(typeof(InGameBundles),"TakePhrasePath",new[]{typeof(string)}),
   prefix:new HarmonyMethod(typeof(Plugin),nameof(ResolveVoice)));
  outfits.refresh=RefreshOutfits;
  outfits.voices=id=>{if(!outfits.busy)_=SelectVoice(id);};
  outfits.apply=id=>{if(!outfits.busy){requestedOutfit=id;outfits.busy=true;}};
  hooks.Patch(AccessTools.DeclaredMethod(typeof(InventoryScreen),"Show",new[]{typeof(Controller)}),
   postfix:new HarmonyMethod(typeof(Plugin),nameof(InventoryShown)));
  hooks.Patch(AccessTools.DeclaredMethod(typeof(InventoryScreen),"Close",Type.EmptyTypes),
   prefix:new HarmonyMethod(typeof(Plugin),nameof(InventoryClosing)));
 }
 static void InventoryShown(InventoryScreen __instance,Controller __0){
  if(!owner)return;
  owner.DetachOutfit();
  if(__0 is InventoryScreen.LobbyInventoryScreenController){
   owner.inventory=__instance;owner.lobby=__0;
  }
 }
 static void InventoryClosing(InventoryScreen __instance){
  if(owner&&owner.inventory==__instance)owner.DetachOutfit();
 }
 void DetachOutfit(){
  inventory=null;lobby=null;menuGeneration++;nextOutfitList=0;lastOutfitBlock="";
  if(requestedOutfit!=null){requestedOutfit=null;outfits.busy=false;}
 }
 string OutfitBlock(){
  var session=CurrentSession();
  var world=Singleton<GameWorld>.Instance;
  var screen=EftScreenManager.Instance?.CurrentBaseScreenController;
  if(session?.Profile==null||session.Profile.Side==EPlayerSide.Savage||
     (world&&!(world is HideoutGameWorld))||screen==null||screen.Closed||
     !OutfitCatalog.MenuScreen(screen.ScreenType)||screen is MenuScreen.RaidMainMenuScreenController)
   return "请在主菜单、仓库、商人、市场或藏身处切换角色";
  if(!HasInventory)return screen.ScreenType==EEftScreenType.Inventory?"正在打开仓库":null;
  if(lobby.InRaid||lobby.IsInventoryBlocked||lobby.Session!=session||session.Profile!=lobby.Profile)
   return "当前仓库不可更换角色";
  if(!(pendingSuits?.GetValue(inventory) is Dictionary<EBodyModelPart,CustomizationSuite> queue)||oldSuit==null||
     !(tabsField?.GetValue(inventory) is TabGroup tabs))return "当前界面不支持切换";
  if(queue.Count!=0)return "请先关闭并重开仓库，保存上次手动试穿";
  int index=tabs.SelectedTabIndex;
  if(index<0||index>=inventory._tabDictionary.Count)return "正在打开仓库";
  var tab=inventory._tabDictionary.ElementAt(index).Key;
  if(tab!=EInventoryTab.Overall&&tab!=EInventoryTab.Gear&&tab!=EInventoryTab.Achievements&&
     tab!=EInventoryTab.Health&&tab!=EInventoryTab.Skills&&tab!=EInventoryTab.Map&&tab!=EInventoryTab.Notes)
   return "请先切回角色总览或装备页，避免覆盖其他页面的修改";
  return null;
 }
 Dictionary<string,OutfitCatalog.CompleteSuit> FindSuits(EFT.Profile profile,Dictionary<string,string> issues=null){
  var solver=Singleton<CustomizationSolver>.Instance;
  if(solver==null)return new Dictionary<string,OutfitCatalog.CompleteSuit>();
  return OutfitCatalog.Resolve(packs.Select(p=>p.p.id),solver.ClothingTemplates,
    solver.GetAvailableHeads(profile.Side),solver.GetAvailableSuites(profile.Side),issues);
 }
 void RefreshOutfits(){
  if(outfits.busy)return;
  nextOutfitList=Time.unscaledTime+1;
  try{
   string block=lastOutfitBlock=OutfitBlock();
   if(voiceProfile!=CurrentSession()?.Profile||block!=null){voiceProfile=null;outfits.sounds.Clear();outfits.voiceMessage=block??"请刷新语音列表";}
   listedSession=CurrentSession();listedProfile=listedSession?.Profile;
   var issues=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
   var list=block==null?FindSuits(listedProfile,issues):null;
   outfits.rows.Clear();
   foreach(var pack in packs.OrderBy(p=>p.p.art.role?.label??p.p.id)){
    var p=pack.p;
    OutfitCatalog.CompleteSuit suit=null;
    list?.TryGetValue(p.id,out suit);
    outfits.rows.Add(new StudioPanel.Closet.Entry{id=p.id,label=p.art.role?.label??p.id,
     current=suit!=null&&suit.Matches(listedProfile.Customization),
     reason=block!=null?"暂不可切换":suit!=null?null:issues.TryGetValue(p.id,out var issue)?issue:"等待外观加载"});
   }
   outfits.message=block??"选择后自动保存并刷新预览";
  }catch(Exception e){outfits.rows.Clear();outfits.message="读取外观失败，请刷新列表";Note(e);}
 }
 string checkedPage,switchMessage;
 float nextCheck,messageUntil;
 StudioPanel.Closet.Entry UniqueRole(string label){
  var matches=outfits.rows.Where(row=>row.label==label).Take(2).ToArray();
  return matches.Length==1?matches[0]:null;
 }
 void UpdateSwitchButton(){
  string page=panel.SelectedRole;
  if(page==null){checkedPage=null;return;}
  if(panel.SwitchText!=null&&page==checkedPage&&Time.unscaledTime<nextCheck)return;
  checkedPage=page;nextCheck=Time.unscaledTime+.6f;
  panel.CanSwitch=false;
  if(outfits.busy)panel.SwitchText="切换中…";
  else if(Time.unscaledTime<messageUntil)panel.SwitchText=switchMessage;
  else{
   RefreshOutfits();
   var row=UniqueRole(page);
   panel.CanSwitch=row!=null&&!row.current&&row.reason==null;
   panel.SwitchText=row==null?"请从列表选择":row.reason??(row.current?"当前角色":"切换该角色");
   if(row!=null&&row.current)panel.MarkActive(page);
  }
  panel.SwitchHelp=panel.CanSwitch?"切换为「"+page+"」的头部、上装、双手和下装。":
   panel.SwitchText=="暂不可切换"?outfits.message:panel.SwitchText;
 }
 void SwitchRole(string label){
  if(outfits.busy||!panel.CanSwitch)return;
  var row=UniqueRole(label);
  if(row==null||row.reason!=null||row.current)return;
  panel.CanSwitch=false;panel.SwitchText="切换中…";
  outfits.apply(row.id);
 }
 static Task<string> Workshop(EFT.Profile profile,string action,string value)=>
  RequestHandler.PostJsonAsync("/characterbridge/v1/workshop",JsonConvert.SerializeObject(new {Action=action,Value=value,Profile=profile.Id.ToString()}));
 sealed class VoicePage {
  public string current {get;set;}
  public List<VoiceRow> voices {get;set;}
 }
 sealed class VoiceRow {
  public string id {get;set;}
  public string name {get;set;}
 }
 EFT.Profile voiceProfile;
 async Task SelectVoice(string id){
  if(outfits.busy)return;
  outfits.busy=true;
  try{
   var session=CurrentSession();
   var profile=session?.Profile;
   var block=OutfitBlock();
   if(id==null){outfits.sounds.Clear();voiceProfile=null;}
   if(block!=null||profile==null){outfits.voiceMessage=block??"请先进入主菜单";return;}
   var current=profile.Customization;
   bool Same()=>this&&isActiveAndEnabled&&session==CurrentSession()&&session.Profile==profile&&ReferenceEquals(profile.Customization,current);
   if(id==null){
    outfits.voiceMessage="正在读取可用语音…";
    var page=JsonConvert.DeserializeObject<VoicePage>(await Workshop(profile,"list",""));
    if(!Same()||page?.voices==null)throw new InvalidOperationException("无法取得语音列表");
    foreach(var voice in page.voices)
     outfits.sounds.Add(new StudioPanel.Closet.Entry{id=voice.id,label=voice.name,current=voice.id==page.current});
    voiceProfile=profile;
    outfits.voiceMessage="可用语音按当前 PMC 阵营筛选";
    return;
   }
   if(profile!=voiceProfile||!outfits.sounds.Any(v=>v.id==id&&!v.current)){outfits.voiceMessage="请刷新语音列表";return;}
   outfits.voiceMessage="正在保存语音…";
   var response=await Workshop(profile,"voice",id);
   if(response?.Trim()!="OK"||!Same())throw new InvalidOperationException("语音保存未确认");
   var selected=new MongoID(id);
   current[Part.Voice]=selected;
   if(HasInventory&&lobby.Profile==profile&&oldSuit.GetValue(inventory) is IDictionary<Part,MongoID> old)old[Part.Voice]=selected;
   foreach(var row in outfits.sounds)row.current=row.id==id;
   outfits.voiceMessage="已保存，新建角色实例后生效（可进下一局验证）";
  }catch(Exception e){
   outfits.sounds.Clear();voiceProfile=null;
   outfits.voiceMessage="语音请求未确认，请检查独立服务端并刷新";
   if(this)Note(e);
  }finally{outfits.busy=false;}
 }
 async Task SaveOutfit(string id,IEftSession session,OutfitCatalog.CompleteSuit set,int generation){
  var profile=session.Profile;
  var current=profile.Customization;
  var before=new BodyCustomization(current);
  bool SameProfile()=>CurrentSession()==session&&session.Profile==profile&&ReferenceEquals(profile.Customization,current);
  bool Unchanged()=>SameProfile()&&before.All(kv=>current.TryGetValue(kv.Key,out var item)&&item.Equals(kv.Value))&&before.Count==current.Count;
  if(generation!=menuGeneration||!Unchanged()||OutfitBlock()!=null)throw new InvalidOperationException("当前外观已改变");
  var response=await Workshop(profile,"outfit",id);
  if(response?.Trim()!="OK")throw new InvalidOperationException("独立服务端未确认换装");
  // A manual try-on can start while the request is in flight. ApplyOutfit
  // replays its pending suits over the newly saved baseline.
  bool pendingTryOn=HasInventory&&lobby.Profile==profile&&
   pendingSuits.GetValue(inventory) is Dictionary<Part,CustomizationSuite> pending&&pending.Count!=0;
  if(!SameProfile()||(!Unchanged()&&!set.Matches(current)&&!pendingTryOn))
   throw new InvalidOperationException("保存期间外观已改变，请重新加载");
 }
 void TickOutfits(){
  if(requestedOutfit!=null){
   string id=requestedOutfit;requestedOutfit=null;
   _=ApplyOutfit(id,menuGeneration);
  }else if(panelCursor&&panel!=null&&panel.choosing&&!outfits.busy&&Time.unscaledTime>=nextOutfitList){
   nextOutfitList=Time.unscaledTime+1;
   try{
    if(outfits.rows.Count!=packs.Count||outfits.rows.Count==0||
       listedSession!=CurrentSession()||listedProfile!=CurrentSession()?.Profile||lastOutfitBlock!=OutfitBlock())RefreshOutfits();
   }catch(Exception e){Note(e);}
  }
 }
 async Task ApplyOutfit(string id,int generation){
  bool committed=false;
  string message=null;
  try{
   string block=OutfitBlock();
   if(block!=null){message=block;return;}
   var session=CurrentSession();
   var profile=session?.Profile;
   if(profile==null||session!=listedSession||profile!=listedProfile){message="档案已变化，请重新选择";return;}
   if(!FindSuits(profile).TryGetValue(id,out var set)){message="整套外观不可用，请检查解锁状态";return;}
   var controller=HasInventory?lobby:null;
   var target=new BodyCustomization(profile.Customization);
   set.PutOn(target);
   if(!set.Matches(target)){message="套装数据不完整";return;}
   var previous=profile.Customization;
   if(!set.Matches(previous)){
    outfits.message="正在保存整套外观…";
    await SaveOutfit(id,session,set,generation);
    if(!this||CurrentSession()!=session||session.Profile!=profile||!ReferenceEquals(previous,profile.Customization)){
     message="档案已变更，请重新加载核对";return;
    }
    set.PutOn(previous);
   }
   committed=true;
   if(!this||!isActiveAndEnabled)return;
   next=0;stage?.Invalidate(null);
   if(HasInventory&&lobby.Profile==profile){
    var queue=(Dictionary<EBodyModelPart,CustomizationSuite>)pendingSuits.GetValue(inventory);
    oldSuit.SetValue(inventory,new Dictionary<EBodyModelPart,MongoID>(target));
    if(queue.Count!=0){
     foreach(var suit in queue.Values)suit.SetClothingsToProfile(profile.Customization);
     message="套装已保存，另有手动试穿待保存";return;
    }
   }
   if(controller!=lobby||menuGeneration!=generation||OutfitBlock()!=null){message="已保存，请返回角色总览";return;}
   var entry=outfits.rows.FirstOrDefault(row=>row.id==id);
   if(entry!=null)panel?.Chosen(entry.label);
   outfits.message="正在更新角色预览…";
   await RefreshPreviews(profile,previous);
   if(this)next=0;
   message="已更新整套外观";
  }catch(Exception e){
   message=committed?"已保存，可点击刷新预览重试":"保存未确认，请重开仓库核对";
   if(this)Note(e);
  }finally{
   outfits.busy=false;
   if(this&&isActiveAndEnabled){RefreshOutfits();checkedPage=null;
    if(generation==menuGeneration&&message!=null){
     outfits.message=message;switchMessage=message;messageUntil=Time.unscaledTime+3;
    }
   }
  }
 }
}
}
