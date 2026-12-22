using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Look=CBStyleProfile.Look;

// Stable on-disk game keys. Never dispatch by position, role id or texture name.
public static class CBGameShader {
 public enum Generation { [InspectorName("第一代 · 兼容")] Legacy=0, [InspectorName("第二代 · 游戏独立")] Second=1 }
 public static string Key(Look look){
  if(look==null||look.generation==Generation.Legacy)return null;
  if(look.generation!=Generation.Second)throw new InvalidDataException("不支持的渲染版本");
  return GameKey(look.name);
 }
 internal static bool Supports(string key)=>CBStyleProfile.Presets.Any(p=>GameKey(p.name)==key);
 static string GameKey(string name){
  switch(name){
   case "经典卡通/原神":return "Genshin";
   case "经典卡通/崩坏3":return "Honkai3";
   case "精细卡通/崩坏：星穹铁道":return "StarRail";
   case "风格化卡通/绝区零":return "Zenless";
   case "混合光照/鸣潮":return "WutheringWaves";
   case "混合光照/明日方舟：终末地":return "Endfield";
   case "混合光照/异环":return "Neverness";
   default:throw new InvalidDataException("未知或已停用的游戏预设 "+name);
  }
 }
 // Only used on new plans. Existing explicit assignments take precedence.
 public static CBStyleProfile.Part Suggest(string name){
  string n=System.Text.RegularExpressions.Regex.Replace((name??"").Trim().ToLowerInvariant(),@"^m[0-9]+[_ -]","");
  if(System.Text.RegularExpressions.Regex.IsMatch(n,@"^(颜|顏|顔|面|脸|臉|面部|脸部|臉部|face|face_skin|肌顔)\d*$"))return CBStyleProfile.Part.Face;
  if(System.Text.RegularExpressions.Regex.IsMatch(n,@"^(白目|目白|瞳|目|目光|目影|虹膜|眼白|眼球|sclera|eyewhite|iris|glint)\d*$"))return CBStyleProfile.Part.Eye;
  if(System.Text.RegularExpressions.Regex.IsMatch(n,@"^(发带|髮帶|口|舌|牙|齿|歯|眉|睫|眉睫影|口内|表情|鼻|痣|唇|眉毛|mouth|teeth|tongue)\d*$"))return CBStyleProfile.Part.Cloth;
  if(CBArtInk.Classify(name)==CBArtInk.Zone.Metal)return CBStyleProfile.Part.Metal;
  return CBTextureMatch.Classify(name);
 }
 public static void SuggestSlots(CBStyleProfile draft){
  foreach(var slot in draft.slots)if(slot.part==CBStyleProfile.Part.Auto)slot.part=Suggest(slot.name);
 }
 public static Look Set(Look look,Generation generation){
  var copy=look.Copy();
  copy.generation=generation;
  if(generation==Generation.Legacy){
   copy.faceShadow2=copy.nte3=false;
   copy.ef50=false;
   copy.rainModule=CBRenderModules.Rain.Recipe;
   copy.lightModule=CBRenderModules.Light.StyleV2;
  }
  if(generation==Generation.Second){
   if(Key(copy)=="Endfield"&&!copy.ef25)EF25Studio.Enable43(copy);
   if(Key(copy)=="StarRail")copy.artInk=true;
   // A new default is applied only on explicit migration or preset selection.
   if(copy.name=="混合光照/鸣潮" && copy.waveTone==CBStyleProfile.Presets.Single(v=>v.name==copy.name).waveTone)
    copy.waveTone=new Vector4(.28f,.16f,1,.8f);
  }
  return copy;
 }
 public static string Tag(Look v){
  var game=Key(v);
  if(game==null)return "";
  var original=CBStyleProfile.Presets.Single(x=>x.name==v.name);
  if(v.endfield!=original.endfield||v.technique!=original.technique)
   throw new InvalidDataException("二代着色模型和游戏不匹配，请恢复预设参数。");
  return "#define CB_GENERATION_TWO 1\n#define CB_GAME_"+game+" 1\n";
 }
 public static string ProfileBackup(string id)=>"Assets/Recipes/"+id+"/RenderStyle.Legacy.asset";
 public static void Snapshot(CBStyleProfile old,CBStyleProfile next){
  if(!old||Key(old.style)!=null||Key(next.style)==null)return;
  var path=ProfileBackup(next.role);
  if(File.Exists(path))return;
  var saved=UnityEngine.Object.Instantiate(old);
  saved.hideFlags=HideFlags.None;
  AssetDatabase.CreateAsset(saved,path);
  AssetDatabase.SaveAssetIfDirty(saved);
  if(!AssetDatabase.LoadAssetAtPath<CBStyleProfile>(path))throw new IOException("一代备份失败");
 }
 public static void Restore(CharacterRecipe recipe){
  var path=ProfileBackup(recipe.rig.id);
  var saved=AssetDatabase.LoadAssetAtPath<CBStyleProfile>(path);
  if(!saved||Key(saved.style)!=null)throw new InvalidDataException("缺少有效一代备份");
  CBStyleAssets.Publish(recipe,saved);
  if(!saved.enabledForBuild)CBStyleAssets.Disable(recipe);
 }
}
