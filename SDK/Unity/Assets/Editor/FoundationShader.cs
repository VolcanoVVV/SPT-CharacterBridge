using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEditor;
using CharacterBridge;

// A local authoring module produces a normal, standalone Toon + Portrait pair.
// No extra code, paths or executable callbacks are read from the deployed bundle.
public static class FoundationShader {
 [Serializable] public sealed class Choice {public int version=1;public string module;}
 public static string Recipe(string id)=>"Assets/Recipes/"+id+"/FoundationShader.json";
 public static bool Active(string id)=>File.Exists(Recipe(id));
 public static string PathFor(string id,string pass)=>"Assets/CBGenerated/Foundation/"+id+"/"+pass+".shader";
 static void Check(bool ok,string message){if(!ok)throw new InvalidDataException("CB501 "+message);}
 static void Name(string id){Check(Regex.IsMatch(id??"",@"\A[A-Za-z][A-Za-z0-9_]{1,47}\z"),"模块或角色编号无效");}
 public static string[] Installed(){
  if(!Directory.Exists("../ShaderModules"))return Array.Empty<string>();
  return Directory.GetDirectories("../ShaderModules").Where(x=>File.Exists(x+"/Toon.shader")&&File.Exists(x+"/Portrait.shader"))
   .Select(Path.GetFileName).OrderBy(x=>x,StringComparer.Ordinal).ToArray();
 }
 public static void Prepare(string id){
  Name(id);
  var choice=JsonUtility.FromJson<Choice>(File.ReadAllText(Recipe(id)));
  Check(choice!=null&&choice.version==1,"不支持的模块格式");Validate(id,choice.module);
 }
 public static void Validate(string id,string module){
  Name(id);Name(module);
  var choice=new Choice{module=module};
  Check(!Z30Compiler.Enabled(id)&&!CBStyleCompiler.Active(id),"外部模块与现有游戏配方冲突，请在独立副本中选择一种");
  Check(Installed().Contains(choice.module),"未找到成对的 Toon 和 Portrait 文件");
  string root="../ShaderModules/"+choice.module+"/";
  string output=Path.GetDirectoryName(PathFor(id,"Toon")).Replace('\\','/')+"/";
  Directory.CreateDirectory(output);
  string Expand(string body,string file,System.Collections.Generic.HashSet<string> stack){
   Check(stack.Count<16&&stack.Add(file),"循环引用或包含层级过深 "+file);
   try{
    return Regex.Replace(body,@"(?m)^[ \t]*#\s*include\s+""([^""]+)""[ \t]*\r?$",m=>{
     string value=m.Groups[1].Value;
     if(value.StartsWith("Assets/",StringComparison.Ordinal)){
      Check(!value.Contains("..")&&!value.Contains("\\")&&File.Exists(value),"无效共享文件 "+value);
      return m.Value;
     }
     Check(Regex.IsMatch(value,@"\A[\w.-]+\.cginc\z")&&!value.Contains(".."),"只允许同目录包含文件 "+value);
     if(File.Exists(root+value))return Expand(File.ReadAllText(root+value),value,stack);
     if(File.Exists("Assets/"+value))return "#include \"Assets/"+value+"\"";
     return m.Value; // Unity built-ins
    });
   }finally{stack.Remove(file);}
  }
  foreach(var pass in new[]{"Toon","Portrait"}){
   string file=pass+".shader";
   string text=Expand(File.ReadAllText(root+file),file,new System.Collections.Generic.HashSet<string>(StringComparer.OrdinalIgnoreCase));
   Check(text.Contains("Shader \"CharacterBridge/"+pass+"\""),"着色器模板名称应为 CharacterBridge/"+pass);
   text=text.Replace("Shader \"CharacterBridge/"+pass+"\"","Shader \"CharacterBridge/Role/"+id+"/"+pass+"\"");
   Check(!text.Contains("\"CBFoundation\"")&&text.Contains("\"RenderType\"="),"保留标签缺失或重复");
   text=text.Replace("\"RenderType\"=","\"CBFoundation\"=\""+choice.module+"\" \"RenderType\"=");
   if(EnvironmentCompiler.Enabled(root))text=EnvironmentCompiler.Bind(text,pass,root);
   string asset=PathFor(id,pass);
   if(!File.Exists(asset)||File.ReadAllText(asset)!=text)File.WriteAllText(asset,text);
   AssetDatabase.ImportAsset(asset,ImportAssetOptions.ForceSynchronousImport);
   var shader=AssetDatabase.LoadAssetAtPath<Shader>(asset);
   Check(shader&&shader.name=="CharacterBridge/Role/"+id+"/"+pass,"着色器名称不匹配");
   var m=new Material(shader);
   try{
    for(int i=0;i<m.passCount;i++)ShaderUtil.CompilePass(m,i,true);
    Check(m.passCount>0&&shader.isSupported&&!ShaderUtil.ShaderHasError(shader),"编译失败 "+pass);
    Check((m.GetTag("CBWeather",false,"")=="1")==EnvironmentCompiler.Enabled(root),"环境接口标记不匹配");
    Check(m.GetTag("CBFoundation",false)==choice.module,"模块标记不匹配");
    Check((m.GetTag("CBRest",false)=="Color32F")==CBRestStream.Enabled(id),"顶点布局与绑定坐标标记不一致");
    if(pass=="Portrait")Check(m.FindPass("VisiblePortrait")==0&&m.FindPass("CompositePortrait")==1&&m.HasProperty("_Fabric"),"缺少主绘制、合成通道或面料属性");
   }finally{UnityEngine.Object.DestroyImmediate(m);}
  }
 }
}
