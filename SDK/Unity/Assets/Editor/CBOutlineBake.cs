using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using System.Collections.Generic;
using System.IO;
using Part=CBStyleProfile.Part;

// Write only UV5. Directions are angle-weighted in bind space and stored
// relative to the skinned tangent frame. UV seams are joined within a slot.
public static class CBOutlineBake {
 public static CBArtInk.Zone ZoneFor(CBStyleProfile.Slot slot){
  if(slot.inkZone!=CBArtInk.Zone.Auto)return slot.inkZone;
  switch(slot.part){
   case Part.Eye:return CBArtInk.Zone.Protect;
   case Part.Face:return CBArtInk.Zone.Face;
   case Part.Skin:return CBArtInk.Zone.Skin;
   case Part.Metal:return CBArtInk.Zone.Metal;
   case Part.Hair:return CBArtInk.Zone.Hair;
   default:return CBArtInk.Classify(slot.name);
  }
 }
 public static bool Bake(Mesh mesh,string[] names,CBStyleProfile style,bool replaceGenerated=false){
  if(!mesh||!mesh.isReadable)throw new InvalidDataException("描线需要可读取的网格，请在模型导入设置中开启读写。");
  if(mesh.HasVertexAttribute(VertexAttribute.TexCoord5)&&!replaceGenerated)return false;
  if(names.Length!=mesh.subMeshCount||style&&style.slots.Length!=names.Length)
   throw new InvalidDataException("描线槽位与网格不一致，请重新扫描材质。");
  var brushes=new CBInkBake.Brush[names.Length];
  for(int slot=0;slot<names.Length;slot++){
   var item=style?style.slots[slot]:null;
   var part=item?.part??Part.Auto;
   if(part==Part.Auto)part=CBTextureMatch.Classify(names[slot]);
   float scale=part==Part.Eye?0:part==Part.Face?.36f:part==Part.Skin?.61f:part==Part.Hair?.94f:part==Part.Metal?1.09f:.86f;
   bool hair=part==Part.Hair;
   if(style&&style.style!=null&&(style.style.artInk||(style.style.ef42&&EF25Studio.Active(style.style)))){
    var zone=ZoneFor(item);
    hair=zone==CBArtInk.Zone.Hair;
    scale=zone==CBArtInk.Zone.Protect?0:1;
   }
   brushes[slot]=new CBInkBake.Brush{hair=hair,scale=scale*Mathf.Clamp(1+(item?.lineOffset??0),0,2),mask=item?.lineMap};
  }
  return CBInkBake.Bake(mesh,names,brushes,replaceGenerated);
 }
}
