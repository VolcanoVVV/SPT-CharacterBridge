using UnityEngine;
using WaterSSR;
using System.Collections.Generic;

namespace com.volcano.characterbridge {
internal sealed class WaterSource {
 readonly int water=LayerMask.GetMask("Water");
 readonly int ground=LayerMask.GetMask("HighPolyCollider","Terrain","LowPolyCollider","Default");
 readonly Dictionary<MeshFilter,WaterMesh> surfaces=new Dictionary<MeshFilter,WaterMesh>();
 WaterForSSRv3[] groups;
 public void Invalidate(WaterForSSRv3 group=null){groups=null;surfaces.Clear();}
 public float Sample(Vector3 sole){
  if(groups==null)groups=Object.FindObjectsByType<WaterForSSRv3>(FindObjectsSortMode.None);
  var plane=WaterProbe.Plane(sole,water);
  if(plane==WetFoot.Dry)foreach(var group in groups){
   if(!group||!group.isActiveAndEnabled||group.Targets==null)continue;
   foreach(var target in group.Targets){
    if(target==null||!target.Filter||!target.Renderer||!target.Renderer.enabled||
       !target.Filter.gameObject.activeInHierarchy||!WaterMesh.Near(target.Renderer.bounds,sole))continue;
    var mesh=target.Mesh;
    if(!mesh||!mesh.isReadable)continue;
    if(!surfaces.TryGetValue(target.Filter,out var surface)||!surface.Matches(mesh,target.TRS))
     surfaces[target.Filter]=surface=new WaterMesh(mesh,target.TRS);
    plane=Mathf.Max(plane,surface.Level(sole));
   }
  }
  if(plane!=WetFoot.Dry)return plane;
  // Check each foot independently. The player's shared step sound cannot locate a bank.
  if(Physics.Raycast(sole+Vector3.up*.16f,Vector3.down,out var hit,.23f,ground,QueryTriggerInteraction.Ignore)){
   var surface=hit.collider.GetComponent<BaseBallistic>();
   if(surface){
    var kind=surface.GetSurfaceSound(hit.point);
    if(kind==BaseBallistic.ESurfaceSound.Puddle)return Mathf.Max(plane,hit.point.y+.075f);
    if(kind==BaseBallistic.ESurfaceSound.Swamp)return Mathf.Max(plane,hit.point.y+.125f);
   }
  }
  return plane;
 }
}
}
