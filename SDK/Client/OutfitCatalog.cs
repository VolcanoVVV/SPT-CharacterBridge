using System;
using System.Collections.Generic;
using System.Linq;
using EFT;
using EFT.Customization;
using EFT.UI.Screens;

namespace com.volcano.characterbridge {
internal static class OutfitCatalog {
 // Explicit allowlist keeps matchmaking, results, profile creation and
 // raid overlays locked even while there is no live GameWorld.
 internal static bool MenuScreen(EEftScreenType screen){
  switch(screen){
   case EEftScreenType.MainMenu: case EEftScreenType.Inventory:
   case EEftScreenType.Traders: case EEftScreenType.Trader: case EEftScreenType.FleaMarket:
   case EEftScreenType.Handbook: case EEftScreenType.Settings: case EEftScreenType.Hideout:
   case EEftScreenType.WeaponModding: case EEftScreenType.EditBuild:
   case EEftScreenType.EquipmentBuilds: case EEftScreenType.NewsHub:
   case EEftScreenType.HideoutAreaItemsTransfer: case EEftScreenType.HideoutCircleOfCultists:
   case EEftScreenType.EventDialog: case EEftScreenType.TraderDialog:
    return true;
   default:return false;
  }
 }
 internal sealed class CompleteSuit {
  public CustomizationHead head;
  public UpperBodySuit upper;
  public LowerBodySuit lower;
  public bool Matches(BodyCustomization c){
   bool Is(EBodyModelPart part,MongoID value)=>c.TryGetValue(part,out var current)&&current.Equals(value);
   return Is(EBodyModelPart.Head,head.Id)&&Is(EBodyModelPart.Body,upper.Body)&&
      Is(EBodyModelPart.Hands,upper.Hands)&&Is(EBodyModelPart.Feet,lower.Feet);
  }
  public void PutOn(BodyCustomization c){
   c[EBodyModelPart.Head]=head.Id;
   upper.SetClothingsToProfile(c);lower.SetClothingsToProfile(c);
  }
 }
 // Resolve only complete, unambiguous sets from the active session. No
 // filesystem dependency and no guess based on translated display names.
 internal static Dictionary<string,CompleteSuit> Resolve(IEnumerable<string> source, CustomizationClothing[] templates,
    IEnumerable<CustomizationHead> availableHeads,IEnumerable<CustomizationSuite> availableSuits,Dictionary<string,string> issues=null){
  var result=new Dictionary<string,CompleteSuit>(StringComparer.OrdinalIgnoreCase);
  var clothes=templates.ToDictionary(c=>c.Id);
  string PathOf(MongoID id)=>clothes.TryGetValue(id,out var item)?item.Prefab.path:null;
  var heads=availableHeads.ToArray();
  var suits=availableSuits.ToArray();
  foreach(var id in source){
   string key="volcano_"+id+"/";
   bool PathIs(string path,string target)=>string.Equals(path?.Replace('\\','/'),key+target+".bundle",StringComparison.OrdinalIgnoreCase);
   var head=heads.Where(h=>PathIs(h.Prefab.path,"head")).GroupBy(h=>h.Id).ToArray();
   var upper=suits.OfType<UpperBodySuit>().Where(x=>PathIs(PathOf(x.Body),"top")&&PathIs(PathOf(x.Hands),"hands")).GroupBy(x=>x.Id).ToArray();
   var lower=suits.OfType<LowerBodySuit>().Where(x=>PathIs(PathOf(x.Feet),"bottom")).GroupBy(x=>x.Id).ToArray();
   string issue=head.Length>1||upper.Length>1||lower.Length>1?"同部位有多件候选":
    head.Length==0?"头部不可用":upper.Length==0?"上装或手套不可用":lower.Length==0?"下装不可用":null;
   if(issue!=null){
    if(issues!=null)issues[id]=issue;
   }else
    result[id]=new CompleteSuit{head=head[0].First(),upper=upper[0].First(),lower=lower[0].First()};
  }
  return result;
 }
}
}
