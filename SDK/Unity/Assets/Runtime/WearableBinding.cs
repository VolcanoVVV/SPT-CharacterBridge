using System;
using System.Collections.Generic;
using UnityEngine;
using Object=UnityEngine.Object;
using Region=CharacterBridge.WearableFit.Region;

#if CB_IL2CPP
using MaterialBuffer = Il2CppSystem.Collections.Generic.List<UnityEngine.Material>;
#else
using MaterialBuffer = System.Collections.Generic.List<UnityEngine.Material>;
#endif
namespace CharacterBridge {
// Temporarily transfer a rigid, stowed visual as a unit. Its descendants
// (including LODs) inherit one root factor and keep authored local transforms.
public sealed class CarriedVisual : IDisposable {
 readonly Transform item,parent,driver,socket;
 readonly HeldVisuals hidden=new HeldVisuals();
 Camera owner;
 bool moved,scaled;
 Vector3 originalSize,appliedSize;
 Vector3 position,applied;
 Quaternion rotation,turned;
 public CarriedVisual(Transform root,Transform source,Transform target){
  item=root;parent=root?root.parent:null;driver=source;socket=target;
 }
 // Only the rendered root changes. The socket remains the pivot, and
 // first-person / gameplay transforms are left alone between cameras.
 public void Apply(Camera cam,bool hide)=>Apply(cam,hide,true,1,null);
 public void Apply(Camera cam,bool hide,bool follow,float factor,Transform held){
  if(!ReferenceEquals(owner,null)||!cam||!item||!parent||item.parent!=parent||!item.gameObject.activeInHierarchy||
     cam.transform.IsChildOf(item)||item==driver||driver&&driver.IsChildOf(item)||
     held&&(item==held||item.IsChildOf(held)||held.IsChildOf(item)))return;
  if(hide){
   owner=cam;hidden.Set(item.gameObject);return;
  }
  bool move=follow&&driver&&socket&&!socket.IsChildOf(item);
  bool resize=factor>=.5f&&factor<1;
  if(!move&&!resize)return;
  owner=cam;
  if(move){
   position=item.localPosition;rotation=item.localRotation;
   var point=socket.TransformPoint(driver.InverseTransformPoint(item.position));
   var q=socket.rotation*Quaternion.Inverse(driver.rotation)*item.rotation;
   item.SetPositionAndRotation(point,q);
   applied=item.localPosition;turned=item.localRotation;moved=true;
  }
  if(resize){
   originalSize=item.localScale;
   item.localScale=originalSize*factor;
   appliedSize=item.localScale;scaled=true;
  }
 }
 public void Restore(Camera cam=null){
  if(cam&&owner!=cam)return;
  owner=null;hidden.Restore();
  if(scaled&&item&&item.localScale.Equals(appliedSize))item.localScale=originalSize;
  scaled=false;
  if(!moved)return;
  moved=false;
  if(!item||item.parent!=parent)return;
  if(item.localPosition.Equals(applied))item.localPosition=position;
  if(item.localRotation.Equals(turned))item.localRotation=rotation;
 }
 public void Dispose()=>Restore();
}
// A binding is owned by the avatar, never by a shared mesh or pooled item.
public sealed class WearableBinding:IDisposable {
 readonly WearableFit fit;
 public readonly Renderer Renderer;
 public readonly Transform Hint;
 public readonly Region Zone;
 readonly Mesh mesh;
 readonly SkinnedMeshRenderer skin;
 readonly Transform[] original,replacement;
 struct Extra {
  public Transform source,parent,copy;
  public void Update(){
   if(!copy||!source||!parent)return;
   copy.localPosition=parent.InverseTransformPoint(source.position);
   copy.localRotation=Quaternion.Inverse(parent.rotation)*source.rotation;
  }
 }
 readonly List<Extra> extras=new List<Extra>();
 readonly Transform item,driver,proxy;
 Transform parent;
 Camera owner;
 Mesh fitted;
 public ClothCoverage Coverage {get;private set;}
 public MeshRenderer Display {get;private set;}
 readonly MaterialBuffer sharedSlots;
 readonly MeshFilter filter;
 readonly MaterialPropertyBlock properties;
 readonly LODGroup lod;
 readonly LOD[] levels;
 readonly int lodIndex=-1;
 bool originalHidden,ownsHidden;
 public bool HasSurface=>Bound&&Renderer&&Renderer.enabled&&Renderer.gameObject.activeInHierarchy&&!Renderer.forceRenderingOff;
 public bool Skinned=>replacement!=null;
 public bool Bound {get;private set;}
 public bool Valid=>Bound&&Renderer&&(!skin||skin.sharedMesh==(fitted?fitted:mesh))&&(Skinned||item&&driver&&proxy&&Display&&filter&&filter.sharedMesh==mesh&&item.parent==parent);
 public WearableBinding(WearableFit fit,Renderer renderer,Transform hint,Region zone){
  this.fit=fit;Renderer=renderer;Hint=hint;Zone=zone;
  if(!fit.Ready||!renderer||fit.Owns(renderer.transform))return;
  skin=renderer as SkinnedMeshRenderer;
  if(skin){
   mesh=skin.sharedMesh;
   if(!mesh)return;
   original=skin.bones;
   if(original.Length>0){
    if(original.Length!=mesh.bindposeCount)return;
    replacement=new Transform[original.Length];
    for(int i=0;i<original.Length;i++){
     if(!original[i]||fit.Owns(original[i])||!fit.AnchorFor(original[i]))return;
    }
    try{
     for(int i=0;i<original.Length;i++){
      var bone=original[i];var anchor=fit.AnchorFor(bone);
      // Preserve live motion on intermediary, twist and item-specific bones.
      var link=fit.Socket(anchor,zone);
      if(bone==anchor)replacement[i]=link;
      else{
       var t=new GameObject("CB Wearable Link").transform;
       t.SetParent(link,false);
       extras.Add(new Extra{copy=t,source=bone,parent=anchor});
       replacement[i]=t;
      }
     }
     // Keep the original root for LOD and culling. A scaled root can
     // cancel the proxy's nonuniform deformation on some render paths.
     fitted=OutfitGeometry.FitCloth(fit,mesh,original,zone,out var coverage);
     Coverage=coverage;
     if(fitted)skin.sharedMesh=fitted;
     Update();skin.bones=replacement;
     Bound=true;
    }catch{Dispose();throw;}
    return;
   }
  }else if(!(renderer is MeshRenderer))return;
  // A rigid renderer can share its Transform with gameplay components. Never
  // move that Transform or a descendant. Create a renderer-only visual instead.
  item=renderer.transform;parent=item.parent;
  if(!parent||fit.AnchorFor(item)==item||hint&&hint.IsChildOf(item))return;
  driver=fit.AnchorFor(parent)??fit.AnchorFor(hint);
  if(!driver||driver.IsChildOf(item))return;
  proxy=fit.Socket(driver,zone);
  filter=renderer.GetComponent<MeshFilter>();mesh=filter?filter.sharedMesh:null;
  if(!proxy||!mesh)return;
  lod=renderer.GetComponentInParent<LODGroup>();
  if(lod){
   levels=lod.GetLODs();
   for(int i=0;i<levels.Length;i++)if(Array.IndexOf(levels[i].renderers,renderer)>=0){lodIndex=i;break;}
  }
  var go=new GameObject(renderer.name){layer=item.gameObject.layer};
  go.transform.SetParent(proxy,false);
  go.AddComponent<MeshFilter>().sharedMesh=mesh;
  Display=go.AddComponent<MeshRenderer>();Display.enabled=false;
  properties=new MaterialPropertyBlock();
  sharedSlots=new MaterialBuffer();RefreshMaterials();
  Bound=true;
 }
 bool InLod(Camera cam){
  if(!lod||!lod.enabled||lodIndex<0)return true;
  var tr=lod.transform;var size=tr.lossyScale;
  float radius=lod.size*Mathf.Max(Mathf.Abs(size.x),Mathf.Max(Mathf.Abs(size.y),Mathf.Abs(size.z)))*.5f;
  float distance=Vector3.Distance(cam.transform.position,tr.TransformPoint(lod.localReferencePoint));
  float rel=radius*QualitySettings.lodBias/Mathf.Max(.001f,cam.orthographic?cam.orthographicSize:distance*Mathf.Tan(cam.fieldOfView*Mathf.Deg2Rad*.5f));
  for(int i=0;i<levels.Length;i++)if(rel>=levels[i].screenRelativeTransitionHeight)return i==lodIndex;
  return false;
 }
 public void RefreshMaterials(){
  if(!Display||!Renderer)return;
  Renderer.GetSharedMaterials(sharedSlots);
  Display.SetSharedMaterials(sharedSlots);
 }
 public void Update(){foreach(var e in extras)e.Update();}
 public bool Matches(Renderer r,Transform hint,Region zone){
  if(!Valid||r!=Renderer||hint!=Hint||zone!=Zone)return false;
  if(!Skinned)return true;
  foreach(var e in extras)if(!e.source||!e.parent||!e.source.IsChildOf(e.parent))return false;
  var now=skin.bones;
  if(now.Length!=replacement.Length)return false;
  for(int i=0;i<now.Length;i++)if(!replacement[i]||now[i]!=replacement[i])return false;
  return true;
 }
 public void Apply(Camera camera){
  if(Skinned||owner||!Valid||!camera||!Renderer.enabled||Renderer.forceRenderingOff||
    !item.gameObject.activeInHierarchy||(camera.cullingMask&(1<<item.gameObject.layer))==0||camera.transform.IsChildOf(item))return;
  if(!InLod(camera))return;
  if(Renderer.shadowCastingMode==UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly)return;
  var m=driver.worldToLocalMatrix*item.localToWorldMatrix;
  var size=m.lossyScale;
  if(!(size.sqrMagnitude>0&&size.sqrMagnitude<10000))return;
  var tr=Display.transform;
  tr.SetLocalPositionAndRotation(m.GetColumn(3),Quaternion.Inverse(driver.rotation)*item.rotation);
  tr.localScale=size;
  Display.gameObject.layer=item.gameObject.layer;
  Display.shadowCastingMode=Renderer.shadowCastingMode;Display.receiveShadows=Renderer.receiveShadows;
  Display.renderingLayerMask=Renderer.renderingLayerMask;
  Renderer.GetPropertyBlock(properties);Display.SetPropertyBlock(properties);
  if(Renderer.HasPropertyBlock())for(int k=0;k<sharedSlots.Count;k++){
   Renderer.GetPropertyBlock(properties,k);Display.SetPropertyBlock(properties,k);
  }
  owner=camera;
  if(!ownsHidden){originalHidden=Renderer.forceRenderingOff;ownsHidden=true;}
  Renderer.forceRenderingOff=true;Display.enabled=true;
 }
 public void After(Camera camera){if(camera==owner)Restore();}
 public void Restore(){
  if(ReferenceEquals(owner,null))return;
  owner=null;
  if(Display)Display.enabled=false;
  if(Renderer&&ownsHidden&&Renderer.forceRenderingOff)Renderer.forceRenderingOff=originalHidden;
  ownsHidden=false;
 }
 public void Dispose(){
  Restore();Bound=false;
  if(Display){OutfitGeometry.Free(Display.gameObject);Display=null;}
  if(fitted){
   if(skin&&skin.sharedMesh==fitted)skin.sharedMesh=mesh;
   OutfitGeometry.Free(fitted);fitted=null;
  }
  if(skin&&replacement!=null){
   var now=skin.bones;bool changed=false;
   for(int i=0;i<now.Length&&i<replacement.Length;i++)if(replacement[i]&&now[i]==replacement[i]){
    now[i]=original[i];changed=true;
   }
   if(changed)skin.bones=now;
  }
  foreach(var e in extras)if(e.copy){
   if(Application.isPlaying)Object.Destroy(e.copy.gameObject);else Object.DestroyImmediate(e.copy.gameObject);
  }
  extras.Clear();
 }
}
}
