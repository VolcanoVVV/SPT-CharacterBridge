using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;
using Part=CBStyleProfile.Part;

public static class CBHonkai3Studio {
 [Serializable] sealed class Selection {public string renderPreset="";}
 [Serializable] sealed class Source {public Surface[] materials=Array.Empty<Surface>();}
 [Serializable] sealed class Surface {public string name="";}
 // Only initialize a new project. Repacking must retain hand-authored slot overrides.
 public static void Ensure(){
  if(!File.Exists("../Mapping.json") || JsonUtility.FromJson<Selection>(File.ReadAllText("../Mapping.json")).renderPreset!="Honkai3")return;
  string id=Path.GetFileNameWithoutExtension(Directory.GetFiles("../Profiles","*.json").Single());
  if(!Regex.IsMatch(id,"^[a-zA-Z][a-zA-Z0-9]{1,29}$"))throw new InvalidDataException("Invalid profile ID");
  var path=CBStyleCompiler.ProfilePath(id);
  if(File.Exists(path))return;
  var src=JsonUtility.FromJson<Source>(File.ReadAllText("../Input/"+id+"/source.json"));
  var p=ScriptableObject.CreateInstance<CBStyleProfile>();
  p.role=id;p.enabledForBuild=true;
  var style=CBStyleProfile.Presets.Single(x=>x.name=="经典卡通/崩坏3");
  p.style=CBGameShader.Set(style,CBGameShader.Generation.Second);
  p.style.sceneLight=true;p.style.artInk=true;
  p.slots=src.materials.Select(m=>Slot(m.name)).ToArray();
  Directory.CreateDirectory(Path.GetDirectoryName(path));AssetDatabase.Refresh();
  AssetDatabase.CreateAsset(p,path);AssetDatabase.SaveAssets();
  Debug.Log("HI3 slots "+string.Join(" ",p.slots.Select(x=>x.name+"="+x.part)));
 }
 static CBStyleProfile.Slot Slot(string name){
  string n=Regex.Replace(Regex.Replace(name,@"^M[0-9]+_","").ToLowerInvariant(),@"[0-9]+$","");
  var part=CBGameShader.Suggest(name);
  if(Regex.IsMatch(n,@"^(脸|臉|顔|face)$"))part=Part.Face;
  else if(Regex.IsMatch(n,@"^(皮肤|肌|肌肤|skin)$"))part=Part.Skin;
  else if(Regex.IsMatch(n,@"^(頭髪|头发|髪|hair|前髪|後髪)$"))part=Part.Hair;
  else if(Regex.IsMatch(n,@"^(虹膜|眼白|目影|目光|眼睛|瞳|iris|sclera|眉毛|まゆ|睫毛|eye|口腔|牙齿|舌头|表情)$"))part=Part.Eye;
  else if(Regex.IsMatch(n,@"(齿轮|金属|metal|手甲|链条|徽章|胸针|铠甲|armor)"))part=Part.Metal;
  else if(Regex.IsMatch(n,@"(饰|布|帽子|围巾|衣服|袜子|鞋子|袖子|手套|裙子|裤子|腰带|腿环|手环)"))part=Part.Cloth;
  if(part==Part.Auto)part=Part.Cloth;
  return new CBStyleProfile.Slot{name=name,part=part,separateSclera=n=="眼白"||n=="sclera"};
 }
}
