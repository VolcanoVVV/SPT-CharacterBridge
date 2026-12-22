using System;
using System.Linq;
using UnityEngine;
using Object=UnityEngine.Object;

namespace CharacterBridge {
public sealed partial class Rig {
 // The host can expose only the lower piece in first person. Keep its renderer,
 // bounds, layer and shadow ownership. Feed its joints the display rig matrices.
 sealed class LowerPose:IDisposable {
  readonly SkinnedMeshRenderer skin;
  readonly Transform[] host,display;
  readonly int[] mapped;
  readonly Matrix4x4[] bind;
#if CB_IL2CPP
  readonly Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<Matrix4x4> matrices;
#else
  readonly Matrix4x4[] matrices;
#endif
  readonly Mesh original;
  Mesh copy;
  internal bool Ready=>copy;
  internal LowerPose(Rig rig,SkinnedMeshRenderer sm){
   skin=sm;original=sm.sharedMesh;host=sm.bones;matrices=original.bindposes;
   display=rig.Skin.bones;bind=rig.Skin.sharedMesh.bindposes;
   var joints=rig.P.joints.ToDictionary(x=>x.driver,x=>x.source);
   mapped=Array.ConvertAll(host,t=>t&&joints.TryGetValue(t.name,out var name)?
    Array.FindIndex(display,b=>b&&b.name==name):-1);
   if(host.Length!=matrices.Length||bind.Length!=display.Length||!original.isReadable)return;
   bool Missing(int i,float w)=>w>0&&mapped[i]<0;
   foreach(var w in original.boneWeights)
    if(Missing(w.boneIndex0,w.weight0)||Missing(w.boneIndex1,w.weight1)||
       Missing(w.boneIndex2,w.weight2)||Missing(w.boneIndex3,w.weight3))return;
   copy=Object.Instantiate(original);
   copy.name=original.name;copy.hideFlags=HideFlags.HideAndDontSave;
   try{
    if(!PartRest.Recover(copy,rig.Skin.sharedMesh,false)){Dispose();return;}
    copy.MarkDynamic();
   }catch{Dispose();throw;}
  }
  internal bool Apply(bool visible,ref Mesh input){
   if(!copy||!skin||skin.sharedMesh!=input)return false;
   if(visible){
    for(int i=0;i<mapped.Length;i++){
     int k=mapped[i];if(k<0)continue;
     if(!host[i]||!display[k])return Apply(false,ref input);
     matrices[i]=host[i].worldToLocalMatrix*display[k].localToWorldMatrix*bind[k];
    }
    copy.bindposes=matrices;
   }
   var next=visible?copy:original;
   if(input==next)return false;
   skin.sharedMesh=next;input=next;return true;
  }
  public void Dispose(){
   if(!copy)return;
   if(skin&&skin.sharedMesh==copy)skin.sharedMesh=original;
   if(Application.isPlaying)Object.Destroy(copy);else Object.DestroyImmediate(copy);
   copy=null;
  }
 }
 LowerPose lowerPose;
 int lowerSlot=-1;
 public SkinnedMeshRenderer UpdateLower(bool localFirstPerson){
  if(disposed)return null;
  if(localFirstPerson&&!Showing&&lowerSlot==-1)
   lowerSlot=Array.IndexOf(P.selectors,P.id+"_bottom");
  if(lowerSlot<0)return null;
  var sm=Drivers[lowerSlot];
  bool visible=localFirstPerson&&!Showing&&sm&&sm.enabled&&sm.gameObject.activeInHierarchy&&
   !sm.forceRenderingOff&&sm.shadowCastingMode!=UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly;
  if(visible){
   UpdatePose(0);
   if(lowerPose==null){
    try{lowerPose=new LowerPose(this,sm);}
    catch(Exception error){
     lowerSlot=-2;Debug.LogWarning("Lower body fallback: "+error.Message);return null;
    }
    if(!lowerPose.Ready){
     lowerSlot=-2;Debug.LogWarning("Lower body host fallback: "+P.id+" (unmatched topology or joints)");return null;
    }
   }
  }
  return lowerPose!=null&&lowerPose.Apply(visible,ref inputs[lowerSlot])?sm:null;
 }
}
}
