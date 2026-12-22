using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;

namespace CharacterBridge {
// StandaloneInputModule.Process is paused over the workbench, so pointerEnter
// can still reference a previous button on the first frame of a menu drag.
internal sealed class StudioHits {
 readonly List<RaycastResult> results=new List<RaycastResult>(16);
 bool probing;
 internal bool OnPress(EventSystem system,Vector2 point,bool cached){
  if(probing||!system||!system.isActiveAndEnabled)return cached;
  probing=true;
  try{
   // Keep a positive veto supplied by a different plugin. Only correct a
   // cached native hover, or a missed hit on a real button, at press time.
   var input=system.currentInputModule;
   if(cached&&(!input||!input.IsPointerOverGameObject(-1)))return true;
   var data=new PointerEventData(system){position=point,pointerId=-1,button=PointerEventData.InputButton.Left};
   system.RaycastAll(data,results);
   foreach(var hit in results)if(hit.gameObject)return true;
   return false;
  }finally{results.Clear();probing=false;}
 }
}
}
