// Copy this file and Client/GearVisibility.cs into an isolated Unity Assets/Editor/.
using System;
using System.Collections.Generic;
using com.volcano.characterbridge;
using UnityEngine;
using Object=UnityEngine.Object;

public static class GearVisibilityTests {
 static void Check(bool ok){if(!ok)throw new InvalidOperationException("Gear visibility");}
 public static void Run(){
  var root=new GameObject("Fixture");
  GameObject Child(string name,Transform parent=null){
   var go=new GameObject(name);
   go.transform.SetParent(parent?parent:root.transform);
   return go;
  }
  try{
   var view=Child("Local").AddComponent<Camera>();
   var other=Child("Other").AddComponent<Camera>();
   var weapon=Child("Held");
   var optic=Child("Optic",weapon.transform).AddComponent<MeshRenderer>();
   var kit=Child("Armor").AddComponent<SkinnedMeshRenderer>();
   var hidden=Child("Other mod").AddComponent<MeshRenderer>();
   hidden.forceRenderingOff=true;
   var candidates=new HashSet<Renderer>{kit,hidden,optic};
   var visibility=new GearVisibility();
   visibility.Hide(view,candidates,weapon.transform);
   Check(kit.forceRenderingOff&&hidden.forceRenderingOff&&!optic.forceRenderingOff);
   visibility.Restore(other);
   Check(kit.forceRenderingOff);
   visibility.Restore(view);
   Check(!kit.forceRenderingOff&&hidden.forceRenderingOff&&!optic.forceRenderingOff);
   visibility.Hide(view,candidates,weapon.transform);
   Object.DestroyImmediate(kit.gameObject);
   visibility.Restore();
   Check(hidden.forceRenderingOff&&!optic.forceRenderingOff);
   Debug.Log("GEAR VISIBILITY PASS");
  }finally{Object.DestroyImmediate(root);}
 }
}
