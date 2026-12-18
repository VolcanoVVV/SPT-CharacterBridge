using UnityEngine;

namespace com.volcano.characterbridge {
// A magazine may remain a child of the firearm while its slot is animated
// towards the rig. Only follow that single attached child in a confirmed phase.
public sealed class MagazineVisual {
 readonly RenderOffset view=new RenderOffset();
 Transform root,slot;
 float retry;
 static Transform Find(Transform t,int depth){
  if(depth==0)return null;
  for(int i=0;i<t.childCount;i++){
   var child=t.GetChild(i);
   if(!child.gameObject.activeInHierarchy)continue;
   if(child.name=="mod_magazine")return child;
   var hit=Find(child,depth-1);
   if(hit)return hit;
  }
  return null;
 }
 public void Apply(Camera cam,Transform weapon,Rig rig){
  if(!weapon||!cam||rig.CurrentHold!=HoldMotion.Reload)return;
  if(root!=weapon||(!slot&&Time.unscaledTime>=retry)||slot&&(!slot.IsChildOf(weapon)||!slot.gameObject.activeInHierarchy)){
   root=weapon;slot=Find(root,12);retry=Time.unscaledTime+.1f;
  }
  if(!slot||slot.childCount!=1)return;
  var mag=slot.GetChild(0);
  if(!mag.gameObject.activeInHierarchy||cam.transform.IsChildOf(mag)||rig.Anchor.IsChildOf(mag))return;
  var correction=rig.RenderedMagazineOffset(weapon);
  // Fail closed for an unrelated accessory or an already detached magazine.
  float distance=(mag.position+correction-rig.SupportWrist).magnitude;
  float weight=1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.14f,.23f,distance));
  if(weight>0)view.Apply(cam,mag,correction*weight);
 }
 public void After(Camera cam)=>view.After(cam);
 public void Restore(){view.Restore();root=slot=null;}
}
}
