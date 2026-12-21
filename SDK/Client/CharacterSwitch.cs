using System;
using System.Linq;
using HarmonyLib;
using System.Collections.Generic;
using System.Threading.Tasks;
using BepInEx.Bootstrap;
using Comfort.Common;
using EFT;
using EFT.Customization;
using EFT.InventoryLogic;
using EFT.UI;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using SPT.Common.Http;
using UnityEngine;
using Part=EFT.EBodyModelPart;

namespace com.volcano.characterbridge {
public sealed partial class Plugin {
 sealed class Outfit {
  public CustomizationHead head;
  public UpperBodySuit top;
  public LowerBodySuit bottom;
  public bool Matches(BodyCustomization current)=>current[Part.Head]==head.Id&&
   current[Part.Body]==top.Body&&current[Part.Hands]==top.Hands&&current[Part.Feet]==bottom.Feet;
 }
 string checkedPage,switchMessage;
 float nextCheck,messageUntil;
 bool switching;
 static IEftSession MenuSession()=>Singleton<ClientApplication<IEftSession>>.Instance?.GetClientBackEndSession();
 static bool InRaid()=>Singleton<GameWorld>.Instance!=null;
 static readonly System.Reflection.FieldInfo inventoryProfile=AccessTools.Field(typeof(InventoryScreen),"_profile");
 static readonly System.Reflection.FieldInfo pendingSuits=AccessTools.Field(typeof(InventoryScreen),"_equippedSuites");
 static bool HasPendingClothes(EFT.Profile profile){
  var inventory=UnityEngine.Object.FindObjectOfType<InventoryScreen>();
  if(!inventory||inventoryProfile.GetValue(inventory)!=profile)return false;
  var changes=(Dictionary<Part,CustomizationSuite>)pendingSuits.GetValue(inventory);
  return changes.Count!=0;
 }
 // Resolve actual unlocked templates by their SDK paths, including older author namespaces.
 string CheckOutfit(string label,IEftSession session,out Outfit outfit){
  outfit=null;
  if(InRaid())return "战局中不可切换";
  var profile=session?.Profile;
  var solver=Singleton<CustomizationSolver>.Instance;
  if(profile?.Customization==null||solver==null)return "等待角色加载";
  var pack=packs.FirstOrDefault(item=>item.p.art?.role?.label==label);
  if(pack==null)return "角色包未加载";
  var folder="volcano_"+pack.p.id.ToLowerInvariant()+"/";
  bool Matches(MongoID id,string name)=>string.Equals(solver.GetBundle(id)?.path,folder+name+".bundle",StringComparison.OrdinalIgnoreCase);
  var side=profile.Info.Side;
  var head=solver.GetAvailableHeads(side).SingleOrDefault(h=>h!=null&&Matches(h.Id,"head"));
  if(head==null)return "头部不可用";
  var suits=solver.GetAvailableSuites(side).ToList();
  var top=suits.OfType<UpperBodySuit>().SingleOrDefault(s=>Matches(s.Body,"top")&&Matches(s.Hands,"hands"));
  if(top==null)return "上装未解锁或缺失";
  var bottom=suits.OfType<LowerBodySuit>().SingleOrDefault(s=>Matches(s.Feet,"bottom"));
  if(bottom==null)return "下装未解锁或缺失";
  var target=new Outfit{head=head,top=top,bottom=bottom};
  if(target.Matches(profile.Customization))return "当前角色";
  if(profile.Customization[Part.Head]!=head.Id&&!Chainloader.PluginInfos.ContainsKey("com.HeadVoiceSelector.Core"))return "缺少 WTT 换头组件";
  if(HasPendingClothes(profile))return "请先关闭仓库保存换装";
  outfit=target;
  return "切换该角色";
 }
 void UpdateSwitchButton(){
  string page=panel.SelectedRole;
  if(page==null){checkedPage=null;return;}
  if(panel.SwitchText!=null&&page==checkedPage&&Time.unscaledTime<nextCheck)return;
  checkedPage=page;nextCheck=Time.unscaledTime+.6f;
  panel.CanSwitch=false;
  try{
   if(switching)panel.SwitchText="切换中…";
   else if(Time.unscaledTime<messageUntil)panel.SwitchText=switchMessage;
   else{
    panel.SwitchText=CheckOutfit(page,MenuSession(),out var target);
    panel.CanSwitch=target!=null;
    if(panel.SwitchText=="当前角色")panel.MarkActive(page);
   }
  }catch(Exception error){panel.SwitchText="无法识别外观";Note(error);nextCheck+=4;}
  panel.SwitchHelp=panel.CanSwitch?"切换为「"+page+"」的头部、上装、双手和下装。":panel.SwitchText;
 }
 static async Task SaveHead(MongoID head){
  var json=JsonConvert.SerializeObject(new {Data=head.ToString()});
  var response=await RequestHandler.PostJsonAsync("/WTT/WTTChangeHead",json);
  if(string.IsNullOrWhiteSpace(response))throw new InvalidOperationException("WTT 无响应");
  var reply=response.Trim();
  if(reply.StartsWith("{")){
   var body=JObject.Parse(reply);
   if((body.Value<int?>("err")??0)!=0||body.Value<bool?>("success")==false)throw new InvalidOperationException("WTT 换头失败");
  }else if(reply=="false"||reply.StartsWith("<")||reply.StartsWith("error",StringComparison.OrdinalIgnoreCase))throw new InvalidOperationException("WTT 响应异常");
 }
 static async Task SaveOutfit(IEftSession session,Outfit target){
  var profile=session.Profile;
  var current=profile.Customization;
  var oldHead=current[Part.Head];
  var oldBody=current[Part.Body];
  var oldHands=current[Part.Hands];
  var oldFeet=current[Part.Feet];
  bool changeHead=oldHead!=target.head.Id;
  try{
   if(changeHead)await SaveHead(target.head.Id);
   if(InRaid()||MenuSession()?.Profile!=profile||HasPendingClothes(profile))throw new InvalidOperationException("角色状态已改变");
   if(profile.Customization!=current||current[Part.Head]!=oldHead||current[Part.Body]!=oldBody||current[Part.Hands]!=oldHands||current[Part.Feet]!=oldFeet)
    throw new InvalidOperationException("外观已被其他操作修改");
   if(oldBody!=target.top.Body||oldHands!=target.top.Hands||oldFeet!=target.bottom.Feet){
    var suits=new[]{target.top.Id,target.bottom.Id}.Select(id=>new AvailableCustomization(id,ECustomizationType.Suite,ECustomizationSource.UnlockedInGame));
    var result=await session.ApplyCustomization(suits);
    if(result==null||result.Failed)throw new InvalidOperationException("服装保存失败");
   }
  }catch{
   if(changeHead&&MenuSession()?.Profile==profile&&profile.Customization[Part.Head]==oldHead)await SaveHead(oldHead);
   throw;
  }
  profile.Customization[Part.Head]=target.head.Id;
  target.top.SetClothingsToProfile(profile.Customization);
  target.bottom.SetClothingsToProfile(profile.Customization);
 }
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
  if(__0?.Customization==null||__instance.GetComponentInParent<TacticalClothingView>())return;
  self.previewRequests.Add(__instance,new PreviewRequest{visual=__0,inventory=__1,created=__2,
   update=__3,position=__4,animate=__5,loading=__result});
 }
 static void ForgetPreview(PlayerModelView __instance){
  if(owner&&__instance)owner.previewRequests.Remove(__instance);
 }
 async Task ReloadPreview(PlayerModelView view,PreviewRequest request,EFT.Profile profile){
  // Let a pending load finish. Cancelling it can cause the owning UI to close.
  if(request.loading!=null&&!request.loading.IsCompleted)await request.loading;
  if(!this||!isActiveAndEnabled||!view||!view.isActiveAndEnabled||InRaid()||MenuSession()?.Profile!=profile||
     !previewRequests.TryGetValue(view,out var latest)||latest!=request)return;
  var visual=new PlayerVisualRepresentation(request.visual.Info,profile.Customization,request.visual.Equipment);
  var window=view.GetComponentInParent<InventoryPlayerModelWithStatsWindow>();
  if(window&&ReferenceEquals(AccessTools.Field(typeof(InventoryPlayerModelWithStatsWindow),"_playerModelView")?.GetValue(window),view)){
   try{window.ShowClothingPanel(visual,request.inventory,false);}catch(Exception error){Note(error);}
  }
  Logger.LogInfo("刷新角色预览 "+view.name);
  await view.Show(visual,request.inventory,request.created,request.update,request.position,request.animate);
 }
 Task RefreshPreviews(EFT.Profile profile,BodyCustomization previous){
  var loads=new List<Task>();
  foreach(var view in UnityEngine.Object.FindObjectsOfType<PlayerModelView>()){
   if(!view.isActiveAndEnabled||!previewRequests.TryGetValue(view,out var request))continue;
   // A Scav or another player may have the same face or clothes. Match by identity.
   var customization=request.visual.Customization;
   if(!ReferenceEquals(customization,previous)&&!ReferenceEquals(customization,profile.Customization))continue;
   loads.Add(ReloadPreview(view,request,profile));
  }
  Logger.LogInfo("当前 PMC 预览数量 "+loads.Count);
  return Task.WhenAll(loads);
 }
 async void SwitchRole(string label){
  if(switching)return;
  switching=true;
  panel.CanSwitch=false;panel.SwitchText="切换中…";
  try{
   var session=MenuSession();
   CheckOutfit(label,session,out var target);
   if(target==null)return;
   var previous=session.Profile.Customization;
   await SaveOutfit(session,target);
   if(!this||InRaid()||MenuSession()?.Profile!=session.Profile)return;
   panel?.MarkActive(label);
   Logger.LogInfo("已切换角色 "+label);
   try{await RefreshPreviews(session.Profile,previous);}catch(Exception error){Note(error);switchMessage="已保存，请重开预览";messageUntil=Time.unscaledTime+4;}
  }catch(Exception error){
   Note(error);switchMessage="切换失败，请核对外观";messageUntil=Time.unscaledTime+4;
  }finally{switching=false;checkedPage=null;}
 }
}
}
