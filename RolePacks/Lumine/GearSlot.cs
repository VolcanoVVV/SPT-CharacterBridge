using System.Collections.Generic;
using EFT;
using EFT.InventoryLogic;
using UnityEngine;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes.Arrays;

namespace LocalRoles {
 // Each motion owns the two accessory bones and the renderer overrides for its own body.
 internal sealed class GearSlot {
  readonly Transform mount;
  readonly EquipmentSlot slot;
  PlayerBody.SlotView view;
  Il2CppReferenceArray<Renderer> renderers;
  GameObject model;
  Il2CppReferenceArray<EFT.Visual.Dress> dresses;
  readonly List<Renderer> targets=new List<Renderer>();
  readonly List<Renderer> changed=new List<Renderer>();
  public GearSlot(Transform mount,EquipmentSlot slot){
   this.mount=mount;this.slot=slot;
  }
  public static bool Target(PlayerBody.SlotView v)=>v!=null&&
   (v.EquipmentSlot==EquipmentSlot.Earpiece||v.EquipmentSlot==EquipmentSlot.Eyewear);
  void Include(Il2CppArrayBase<Renderer> group){
   if(group==null)return;
   foreach(var r in group)
    if(r&&(r.TryCast<MeshRenderer>()||r.TryCast<SkinnedMeshRenderer>())&&!targets.Contains(r))targets.Add(r);
  }
  void Capture(PlayerBody.SlotView next){
   view=next;model=next.Model;renderers=next.Renderers;dresses=next.Dresses;
   // EFT takes this snapshot with includeInactive=true, before parenting the equipment.
   Include(renderers);
   if(dresses!=null)foreach(var dress in dresses)if(dress)Include(dress.Renderers);
   if(targets.Count==0&&model)Include(model.GetComponentsInChildren<Renderer>(true));
  }
  public void Apply(PlayerBody.SlotView next,bool show){
   show=show&&mount;
   if(mount){
    var scale=show?Vector3.one:Vector3.zero;
    if(mount.localScale!=scale)mount.localScale=scale;
   }
   if(!show||!Target(next)||next.EquipmentSlot!=slot){Release();return;}
   if(view?.Pointer!=next.Pointer||model!=next.Model||renderers?.Pointer!=next.Renderers?.Pointer||
      dresses?.Pointer!=next.Dresses?.Pointer){
    Release();Capture(next);
   }
   // Bridge checks forceRenderingOff for fitted rigid proxies and smooth lenses.
   // Keep enabled, shadow settings, active state, colliders and inventory untouched.
   foreach(var r in targets){
    if(!r||r.forceRenderingOff)continue;
    if(!changed.Contains(r))changed.Add(r);
    r.forceRenderingOff=true;
   }
  }
  public void Detach(PlayerBody.SlotView source){
   if(view?.Pointer==source?.Pointer)Release();
  }
  void Release(){
   if(view==null)return;
   foreach(var r in changed)if(r)r.forceRenderingOff=false;
   changed.Clear();targets.Clear();
   view=null;model=null;renderers=null;dresses=null;
  }
 }
}
