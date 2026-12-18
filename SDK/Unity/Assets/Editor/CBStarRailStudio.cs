using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;
using Part=CBStyleProfile.Part;

// Explicit opt-in only. Once created the artist's RenderStyle asset owns all edits.
public static class CBStarRailStudio {
 public static Vector4 Ink(CBArtInk.Zone zone){
  switch(zone){
   case CBArtInk.Zone.Face:return new Vector4(.44f,.23f,.23f,2.70f);
   case CBArtInk.Zone.Skin:return new Vector4(.50f,.27f,.28f,1.87f);
   case CBArtInk.Zone.Hair:return new Vector4(.32f,.295f,.397f,2.21f);
   case CBArtInk.Zone.Cloth:return new Vector4(.30f,.22f,.29f,1.71f);
   case CBArtInk.Zone.Metal:return new Vector4(.39f,.28f,.22f,1.53f);
   case CBArtInk.Zone.Trim:return new Vector4(.17f,.18f,.28f,1.68f);
   default:return CBArtInk.Tint(zone);
  }
 }
 [Serializable] sealed class Selection {public string renderPreset="";}
 [Serializable] sealed class Source {public Surface[] materials=Array.Empty<Surface>();}
 [Serializable] sealed class Surface {public string name="";}
 public static void Ensure(){
  if(!File.Exists("../Mapping.json") || JsonUtility.FromJson<Selection>(File.ReadAllText("../Mapping.json")).renderPreset!="StarRail")return;
  string id=Path.GetFileNameWithoutExtension(Directory.GetFiles("../Profiles","*.json").Single());
  if(!Regex.IsMatch(id,"^[a-zA-Z][a-zA-Z0-9]{1,29}$"))throw new InvalidDataException("Invalid profile ID");
  var path=CBStyleCompiler.ProfilePath(id);
  if(File.Exists(path))return;
  var src=JsonUtility.FromJson<Source>(File.ReadAllText("../Input/"+id+"/source.json"));
  var p=ScriptableObject.CreateInstance<CBStyleProfile>();
  p.role=id;p.enabledForBuild=true;
  var style=CBStyleProfile.Presets.Single(x=>x.name=="精细卡通/崩坏：星穹铁道");
  p.style=CBGameShader.Set(style,CBGameShader.Generation.Second);
  p.style.sceneLight=true;
  p.slots=src.materials.Select(m=>Slot(m.name)).ToArray();
  Directory.CreateDirectory(Path.GetDirectoryName(path));AssetDatabase.Refresh();
  AssetDatabase.CreateAsset(p,path);AssetDatabase.SaveAssets();
  Debug.Log("STAR RAIL slots "+string.Join(" ",p.slots.Select(x=>x.name+"="+x.part)));
 }
 static CBStyleProfile.Slot Slot(string name){
  string n=Regex.Replace(name,@"^M[0-9]+_","").ToLowerInvariant();
  var part=CBGameShader.Suggest(name);
  if(Regex.IsMatch(n,@"^(皮肤|肌|肌肤|skin)[0-9]*$"))part=Part.Skin;
  else if(Regex.IsMatch(n,@"^(頭髪|头发|髪|hair|前髪|後髪)[0-9]*$"))part=Part.Hair;
  else if(Regex.IsMatch(n,@"(饰铁|金属|metal|怀表|耳机|耳饰|拉链|硬币|徽章|胸针)"))part=Part.Metal;
  else if(Regex.IsMatch(n,@"^(虹膜|眼白|目影|目光|眼睛|瞳|iris|sclera|眉毛|まゆ|睫毛|eye|口腔|牙齿|舌头|表情)[0-9]*$"))part=Part.Eye;
  else if(Regex.IsMatch(n,@"^(衣服|衣饰|外套|鞋子|领子|肩带|袖子|背带|手套|手环|腿环|臂带|腰带|裤子|裙带|胸饰|脖饰)"))part=Part.Cloth;
  if(part==Part.Auto)part=Part.Cloth;
  return new CBStyleProfile.Slot{name=name,part=part,separateSclera=n=="眼白"||n=="sclera"};
 }
}
