using System.Collections.Generic;
using UnityEngine;

namespace CharacterBridge {
// A transient camera override. Never claim the pre-hidden state of another
// component. A missed post-render callback must not outlive its frame.
internal sealed class GearVisibility {
 readonly List<Renderer> owned=new List<Renderer>();
 Camera source;
 int frame;
 internal static bool Held(Transform t,Transform hand)=>hand&&(t.IsChildOf(hand)||hand.IsChildOf(t));
 public void Hide(Camera camera,HashSet<Renderer> candidates,Transform hand){
  if(owned.Count>0&&frame!=Time.frameCount)Restore();
  if(owned.Count>0||candidates.Count==0)return;
  source=camera;frame=Time.frameCount;
  foreach(var r in candidates){
   if(!r||r.forceRenderingOff||Held(r.transform,hand))continue;
   owned.Add(r);r.forceRenderingOff=true;
  }
 }
 public void Restore(Camera camera=null){
  if(owned.Count==0){source=null;return;}
  if(camera&&camera!=source)return;
  foreach(var r in owned)if(r)r.forceRenderingOff=false;
  owned.Clear();source=null;
 }
}
}
