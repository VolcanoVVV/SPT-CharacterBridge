using System;
using System.IO;
using UnityEditor;
using UnityEngine;
using W=HosieryPreset.Weight;
using S=HosieryPreset.Finish;
using K=HosieryPreset.Stitch;
using G=HosieryPreset.Cut;
using B=HosieryPreset.Blend;

public static class HosieryLibrary {
 public const string Folder="Assets/Hosiery";
 public static HosieryPreset Load(string name)=>AssetDatabase.LoadAssetAtPath<HosieryPreset>(Folder+"/"+name+".asset");

 [MenuItem("CharacterBridge/丝袜材质/补齐缺失预设")]
 public static void Create(){
  if(!AssetDatabase.IsValidFolder(Folder))AssetDatabase.CreateFolder("Assets","Hosiery");
  // Each row is a standalone asset. Never overwrite artist edits on regeneration.
  void Add(string name,W weight,S finish,int denier,string rgb,float density,float through,
           float rough,float spec,float sheen,float width,int fiber,float micro,float wet,
           K knit=K.PlainKnit,float pitch=320,G cut=G.Pantyhose,B blend=B.Standard,
           bool seam=false,bool heel=false,float yarn=.16f){
   string path=Folder+"/"+name+".asset";
   if(File.Exists(path))return;
   var h=ScriptableObject.CreateInstance<HosieryPreset>();
   h.hosieryType=weight;h.surface=finish;h.denier=denier;
   if(!ColorUtility.TryParseHtmlString("#"+rgb,out h.baseColor))throw new Exception(name);
   h.fabricDensity=density;h.skinTransmission=through;
   h.roughness=rough;h.smoothness=1-rough*.92f;
   h.specularIntensity=spec;h.sheenIntensity=sheen;h.highlightWidth=width;
   h.fiberScale=fiber;h.microNormalStrength=micro;
   h.fiberDensity=Mathf.Lerp(.92f,1.18f,density-.75f);
   h.fiberDirection=finish==S.Glossy?12:finish==S.Metallic?32:0;
   h.knit=knit;h.knitScale=pitch;h.meshYarnWidth=yarn;
   h.knitNormalStrength=knit==K.PlainKnit?.38f:.82f;
   h.garment=cut;h.functional=blend;
   h.backSeam=seam;h.cubanHeel=heel;h.reinforcedToe=heel;
   h.wetnessResponse=wet;h.dropletDensity=1.28f-.61f*rough;
   h.dropletSize=.74f-.29f*rough;h.flowSpeed=.53f-.4f*rough;
   h.wetSpecular=.46f-.32f*rough;
   AssetDatabase.CreateAsset(h,path);
  }
  Add("Ultra Sheer Nude 8D",W.UltraSheer,S.NaturalSheen,8,"D89978",.78f,.997f,.62f,.16f,.14f,.5f,1190,.22f,.62f,pitch:498);
  Add("Sheer Black 15D",W.Sheer,S.NaturalSheen,15,"19131D",.95f,.98f,.57f,.17f,.16f,.48f,935,.26f,.77f,pitch:396);
  Add("Natural Sheen 20D",W.Sheer,S.NaturalSheen,20,"493034",1,.97f,.47f,.23f,.21f,.54f,890,.25f,.8f,pitch:380);
  Add("Glossy Nylon 20D",W.Sheer,S.Glossy,20,"191520",1.05f,.95f,.29f,.43f,.17f,.42f,980,.18f,.93f,pitch:398);
  Add("Matte Black 40D",W.SemiSheer,S.Matte,40,"14121A",1,.94f,.91f,.11f,.092f,.57f,725,.43f,.71f,pitch:305);
  Add("Semi-Opaque Black 50D",W.SemiOpaque,S.NaturalSheen,50,"15131A",1.04f,.92f,.69f,.14f,.12f,.46f,738,.38f,.78f,pitch:277);
  Add("Matte Microfiber 60D",W.SemiOpaque,S.Microfiber,60,"201E28",1.12f,.9f,.83f,.105f,.14f,.62f,1100,.28f,.67f,pitch:397);
  Add("Opaque Black 100D",W.Opaque,S.Matte,100,"17151F",1.3f,0,.79f,.15f,.115f,.52f,650,.42f,.84f,pitch:243);
  Add("High Shine Black",W.SemiOpaque,S.HighShine,55,"100D18",1.12f,.86f,.23f,.53f,.21f,.34f,984,.16f,.95f,pitch:356);
  Add("Fine Fishnet",W.Opaque,S.NaturalSheen,90,"211620",1,0,.51f,.23f,.16f,.47f,740,.34f,.91f,K.FineFishnet,86,yarn:.18f);
  Add("Large Fishnet",W.Opaque,S.Matte,130,"1A121D",1.3f,0,.69f,.21f,.18f,.44f,640,.39f,.97f,K.LargeFishnet,54,yarn:.124f);
  Add("Floral Lace",W.Opaque,S.NaturalSheen,85,"32182C",1.04f,0,.48f,.25f,.24f,.39f,832,.4f,.86f,K.Lace,25,G.HoldUp);
  Add("Ribbed Knit",W.UltraOpaque,S.Matte,145,"403748",1.3f,0,.86f,.17f,.19f,.52f,595,.46f,.92f,K.Ribbed,86,G.OverKnee,B.CottonBlend);
  Add("Back Seam Stockings",W.Sheer,S.NaturalSheen,18,"221821",1,.98f,.48f,.19f,.14f,.49f,886,.31f,.75f,cut:G.Stockings,seam:true);
  Add("Cuban Heel Stockings",W.SemiSheer,S.Glossy,27,"241525",1,.96f,.35f,.28f,.18f,.44f,860,.25f,.8f,cut:G.Stockings,seam:true,heel:true);
  Add("Metallic Lurex",W.SemiOpaque,S.Metallic,52,"846447",1,.91f,.34f,.54f,.25f,.43f,436,.34f,.88f,pitch:236);
  Add("Thermal Fleece",W.FleeceLined,S.Matte,230,"443949",1.62f,0,.97f,.08f,.235f,.69f,540,.63f,1,K.CableKnit,42,blend:B.FleeceLined);
  Add("Compression Stockings",W.SemiSheer,S.Microfiber,32,"AA7461",1.05f,.89f,.68f,.14f,.15f,.51f,840,.31f,.69f,cut:G.KneeHigh,blend:B.Compression);
  Add("Thermal Wool",W.Thermal,S.Matte,180,"61495A",1.48f,0,.93f,.1f,.21f,.68f,478,.56f,.98f,K.Jacquard,37,blend:B.WoolBlend);
  Add("Wet Look",W.Opaque,S.WetLook,95,"211E32",1.24f,0,.18f,.36f,.12f,.32f,920,.14f,.88f);
  Add("Glitter",W.SemiOpaque,S.Glitter,55,"4B3856",1,.94f,.39f,.48f,.18f,.46f,347,.31f,.76f);
  Add("Pointelle",W.UltraOpaque,S.Matte,126,"54434C",1.32f,0,.82f,.14f,.16f,.57f,577,.4f,.88f,K.Pointelle,91,G.ThighHigh,B.CottonBlend);
  Add("Whale Net",W.Opaque,S.NaturalSheen,160,"241323",1.32f,0,.57f,.2f,.14f,.39f,684,.39f,.77f,K.WhaleNet,56,yarn:.094f);
  AssetDatabase.SaveAssets();
 }
}
