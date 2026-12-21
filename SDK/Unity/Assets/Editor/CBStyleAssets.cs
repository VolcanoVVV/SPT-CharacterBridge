using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Object=UnityEngine.Object;

public static class CBStyleAssets {
 public static Material[] Materials(GameObject model){
  if(!model)return Array.Empty<Material>();
  return model.GetComponentsInChildren<Renderer>(true)
   .Where(r=>r is SkinnedMeshRenderer||r is MeshRenderer).SelectMany(r=>r.sharedMaterials).Where(m=>m).Distinct().ToArray();
 }
 public static GameObject Avatar(CharacterRecipe r)=>AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Output/"+r.rig.id+"/Avatar.prefab");
 public static Material[] RecipeMats(CharacterRecipe r){
  var go=Avatar(r);
  if(!go)throw new InvalidOperationException("先构建该角色一次，再使用配方模式。");
  var materials=go.GetComponentInChildren<SkinnedMeshRenderer>(true).sharedMaterials;
  if(materials.Length!=r.surfaces.Length)throw new InvalidDataException("请先重新构建对应的角色配方。");
  return materials;
 }
 public static CBStyleProfile Scan(CharacterRecipe r,GameObject model,DefaultAsset folder){
  var materials=r?RecipeMats(r):Materials(model);
  if(materials.Length==0)throw new InvalidOperationException("模型中没有带材质的网格。");
  var names=r?r.surfaces.Select(f=>f.slot).ToArray():materials.Select(m=>m.name).ToArray();
  var p=ScriptableObject.CreateInstance<CBStyleProfile>();
  p.role=r?r.rig.id:"";
  p.folder=folder;
  p.style=CBStyleProfile.Presets[0].Copy();
  p.slots=CBTextureMatch.Scan(names,materials,CBTextureMatch.Find(folder),!r);
  return p;
 }
 public static void Publish(CharacterRecipe r,CBStyleProfile draft){
  if(!r||draft.role!=r.rig.id)throw new InvalidDataException("角色不一致");
  if(draft.style.endfield&&CBGameShader.Key(draft.style)!="Endfield")
   throw new InvalidDataException("请切换至二代终末地 4.3 或 5.0 再发布。");
  CBStyleCompiler.Validate(draft,r.surfaces.Select(f=>f.slot).ToArray());
  var path=CBStyleCompiler.ProfilePath(draft.role);
  var existing=AssetDatabase.LoadAssetAtPath<CBStyleProfile>(path);
  if(!existing&&File.Exists(path))throw new InvalidDataException("已存在同名文件 "+path);
  CBGameShader.Tag(draft.style);
  CBGameShader.Snapshot(existing,draft);
  if(existing){
   Undo.RecordObject(existing,"更改渲染风格");
   EditorUtility.CopySerialized(draft,existing);
  }else{
   existing=Object.Instantiate(draft);existing.hideFlags=HideFlags.None;
   AssetDatabase.CreateAsset(existing,path);
  }
  existing.hideFlags=HideFlags.None;existing.name="RenderStyle";
  existing.enabledForBuild=true;EditorUtility.SetDirty(existing);
  AssetDatabase.SaveAssetIfDirty(existing);
 }
 public static void Disable(CharacterRecipe r){
  var existing=AssetDatabase.LoadAssetAtPath<CBStyleProfile>(CBStyleCompiler.ProfilePath(r.rig.id));
  if(!existing)return;
  Undo.RecordObject(existing,"恢复原有渲染");
  existing.enabledForBuild=false;
  EditorUtility.SetDirty(existing);AssetDatabase.SaveAssetIfDirty(existing);
 }
 public static Texture2D Preview(CharacterRecipe r,CBStyleProfile draft,float yaw,bool face,bool wet){
  CBStyleCompiler.Prepare("Preview",true,draft.style);
  return ToonPreview.Render(r,yaw,face?1:0,wet?100:0,studio:draft);
 }
 public static string Generate(CharacterRecipe recipe,GameObject source,CBStyleProfile draft){
  var materials=recipe?RecipeMats(recipe):Materials(source);
  string[] names=recipe?recipe.surfaces.Select(s=>s.slot).ToArray():materials.Select(m=>m.name).ToArray();
  CBStyleCompiler.Validate(draft,names);
  CBStyleCompiler.Prepare("Preview",true,draft.style);
  var toon=CBStyleCompiler.LoadDraft("Toon",draft.style);
  string label=recipe?recipe.rig.id:"Model";
  string dir=AssetDatabase.GUIDToAssetPath(AssetDatabase.CreateFolder("Assets/CBGenerated",label+" Materials"));
  if(string.IsNullOrEmpty(dir))throw new IOException("生成目录创建失败");
  var mapped=new Material[materials.Length];
  for(int i=0;i<mapped.Length;i++){
   var old=materials[i];
   var m=recipe?new Material(old):new Material(toon);
   m.shader=toon;
   if(!recipe){
    if(old.HasProperty("_BaseColor"))m.color=old.GetColor("_BaseColor");
    else if(old.HasProperty("_Color"))m.color=old.GetColor("_Color");
    m.SetFloat("_ViewMix",0);m.SetFloat("_Dark",1);
   }
   CBStyleCompiler.Apply(m,draft,i);
   string safe=System.Text.RegularExpressions.Regex.Replace(names[i],@"[^\p{L}0-9_-]","_");
   string filename=i.ToString("D3")+"_"+safe.Substring(0,Math.Min(48,safe.Length));
   AssetDatabase.CreateAsset(m,dir+"/"+filename+".mat");
   mapped[i]=m;
  }
  var copy=Object.Instantiate(recipe?Avatar(recipe):source);
  try{
   copy.SetActive(true);
   if(recipe){
    var skin=copy.GetComponentInChildren<SkinnedMeshRenderer>(true);
    CBStyleCompiler.FitWave(recipe.rig.id,skin,mapped);
    skin.sharedMaterials=mapped;
   }
   else foreach(var r in copy.GetComponentsInChildren<Renderer>(true)){
    if(!(r is SkinnedMeshRenderer||r is MeshRenderer))continue;
    r.sharedMaterials=r.sharedMaterials.Select(m=>m?mapped[Array.IndexOf(materials,m)]:null).ToArray();
   }
   if(!PrefabUtility.SaveAsPrefabAsset(copy,dir+"/Styled.prefab"))throw new IOException("无法保存预览预制体");
  }finally{Object.DestroyImmediate(copy);}
  var saved=Object.Instantiate(draft);saved.hideFlags=HideFlags.None;saved.enabledForBuild=false;
  AssetDatabase.CreateAsset(saved,dir+"/Preset.asset");
  AssetDatabase.SaveAssets();
  return dir;
 }
}
