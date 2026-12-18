using UnityEditor;
using UnityEngine;
using System;
using System.IO;
using System.Linq;
using com.volcano.characterbridge;

public static class RoleControlEditor {
 const string menu="CharacterBridge/F12/";
 static string Selected(){
  var recipe=Selection.activeObject as CharacterRecipe;
  if(!recipe)throw new InvalidOperationException("先选中该角色的 Recipe.asset。");
  var id=Path.GetFileName(Path.GetDirectoryName(AssetDatabase.GetAssetPath(recipe)));
  if(AssetDatabase.GetAssetPath(recipe)!="Assets/Recipes/"+id+"/Recipe.asset")throw new InvalidOperationException("请选择 Assets/Recipes 下的角色配方。");
  return id;
 }
 [MenuItem(menu+"打开或创建角色设置")]
 public static void Settings(){
  var id=Selected();var path=RoleSettings.PathFor(id);
  if(!File.Exists(path)){
   var r=new RoleSettings{version=1,label=id,controls=Array.Empty<RoleControl>()};
   // Avoid serializing empty optional structs into the initial document.
   if(!id.All(ch=>char.IsLetterOrDigit(ch)||ch=='_'||ch=='-'))throw new InvalidOperationException(id);
   File.WriteAllText(path,"{\n  \"version\": 1,\n  \"label\": \""+r.label+"\",\n  \"controls\": []\n}\n");
   AssetDatabase.ImportAsset(path,ImportAssetOptions.ForceSynchronousImport);
  }
  EditorUtility.RevealInFinder(path);
 }
 [MenuItem(menu+"校验当前角色")]
 public static void ValidateSelected()=>Validate(Selected());
 public static void Validate(string id){
  var path=RoleSettings.PathFor(id);
  var role=RoleSettings.Parse(File.ReadAllText(path));
  var prefab=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Output/"+id+"/Avatar.prefab");
  if(!prefab)throw new InvalidOperationException("请先构建角色网格。");
  var sm=prefab.GetComponentInChildren<SkinnedMeshRenderer>(true);
  role.ValidateSkin(sm);
  var own="Assets/Recipes/"+id+"/Private/Portrait.shader";
  RoleControl.ValidateShaders(role,sm.sharedMaterials,AssetDatabase.LoadAssetAtPath<Shader>(CBStyleCompiler.PortraitPath(File.Exists(own)?own:"Assets/Portrait.shader",sm.sharedMaterials[0])));
  Debug.Log($"PF F12 SDK PASS {id} controls={role.controls.Length} outline={role.outline!=null}");
 }
 public static void Check(){
  var empty=RoleSettings.Parse("{\"version\":1,\"label\":\"Test\",\"controls\":[]}");
  if(empty.controls.Length!=0)throw new InvalidDataException();
  foreach(var path in Directory.GetFiles("Assets/Recipes","RoleSettings.json",SearchOption.AllDirectories))
   Validate(Path.GetFileName(Path.GetDirectoryName(path)));
  var control="{\"id\":\"test\",\"name\":\"亮度\",\"target\":\"float\",\"property\":\"_Brightness\",\"group\":\"材质\",\"slot\":0,\"min\":0,\"max\":2,\"value\":1}";
  string Role(string items)=>"{\"version\":1,\"label\":\"Test\",\"controls\":["+items+"]}";
  var sample=RoleSettings.Parse(Role(control));
  var prefab=AssetDatabase.FindAssets("Avatar t:Prefab",new[]{"Assets/Output"}).Select(x=>AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(x))).FirstOrDefault(x=>x&&x.GetComponentInChildren<SkinnedMeshRenderer>(true));
  if(prefab)RoleControl.ValidateShaders(sample,prefab.GetComponentInChildren<SkinnedMeshRenderer>(true).sharedMaterials,AssetDatabase.LoadAssetAtPath<Shader>("Assets/Portrait.shader"));
  foreach(var invalid in new[]{control+","+control,control.Replace("_Brightness","bad"),control.Replace("float","exec"),control.Replace("\"value\":1","\"value\":3")}){
   try{RoleSettings.Parse(Role(invalid));}catch(InvalidDataException){continue;}
   throw new Exception("Accepted invalid control "+invalid);
  }
  Debug.Log("PF F12 SCHEMA PASS");
 }
}
