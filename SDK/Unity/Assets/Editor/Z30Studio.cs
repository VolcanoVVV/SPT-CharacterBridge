using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

// Serialized draft survives assembly reloads. Only an explicit save enables 3.0.
internal sealed class Z30Studio : EditorWindow {
 [SerializeField] string role="";
 [SerializeField] Z30Recipe draft;
 [SerializeField] Vector2 scroll;
 string message="";
 [Serializable] sealed class Source {public Surface[] materials=Array.Empty<Surface>();}
 [Serializable] sealed class Surface {public string name="";}
 [MenuItem("CharacterBridge/绝区零/3.0 材质工作室")]
 static void Open()=>GetWindow<Z30Studio>("Zenless 3.0");
 static string[] Names(string id){
  if(string.IsNullOrEmpty(id)||!System.Text.RegularExpressions.Regex.IsMatch(id,"^[A-Za-z0-9]+$"))
   throw new InvalidDataException("请填写角色编号");
  var src=JsonUtility.FromJson<Source>(File.ReadAllText("../Input/"+id+"/source.json"));
  return src.materials.Select(m=>m.name).ToArray();
 }
 static string Map(string label,string name){
  EditorGUILayout.BeginHorizontal();
  name=EditorGUILayout.TextField(label,name);
  EditorGUILayout.EndHorizontal();
  return name;
 }
 static Vector4 Sliders(Vector4 v,string[] labels){
  for(int i=0;i<4;i++)v[i]=EditorGUILayout.Slider(labels[i],v[i],0,2);
  return v;
 }
 void Run(Action action){
  try{action();}
  catch(Exception ex){message=ex.Message;Debug.LogException(ex);}
 }
 void Save(){
  var names=Names(role);draft.Validate(names);
  if(role!=draft.role)throw new InvalidDataException("请重新载入当前角色");
  string file=Z30Compiler.Recipe(role);
  if(File.Exists(file)&&!EditorUtility.DisplayDialog("绝区零 3.0","替换 "+file+" 及备份上一稿？","保存","取消"))return;
  Directory.CreateDirectory(Path.GetDirectoryName(file));
  if(File.Exists(file)){
   Directory.CreateDirectory("../ZenlessBackups");
   File.Copy(file,"../ZenlessBackups/"+role+"-"+DateTime.UtcNow.Ticks+".json");
  }
  File.WriteAllText(file,JsonUtility.ToJson(draft,true));
  AssetDatabase.Refresh();
  message="已写入 "+file+"，执行 Repack 和 Verify 后生效。";
 }
 void Export(){
  var dir="Assets/Output/"+role;
  var dst="../ZenlessReview/"+role+"-"+DateTime.UtcNow.Ticks;
  var files=AssetDatabase.GetDependencies(dir+"/Avatar.prefab",true)
   .Where(path=>path.StartsWith(dir+"/Z30_",StringComparison.Ordinal)&&path.EndsWith(".asset",StringComparison.Ordinal)).ToArray();
  if(files.Length==0)throw new InvalidDataException("先执行 Repack 生成控制图");
  Directory.CreateDirectory(dst);
  foreach(string path in files){
   var tex=AssetDatabase.LoadAssetAtPath<Texture2D>(path);
   if(tex&&tex.isReadable)File.WriteAllBytes(Path.Combine(dst,tex.name+".png"),tex.EncodeToPNG());
  }
  message="只读导出至 "+dst+"。槽号从 0 开始。";
 }
 void OnGUI(){
  role=EditorGUILayout.TextField("角色编号",role);
  if(GUILayout.Button("载入配方或按 PMX 槽建立草稿"))Run(()=>{
   var names=Names(role);
   draft=Z30Compiler.Enabled(role)?Z30Recipe.Load(role):
    new Z30Recipe{role=role,slots=names.Select(x=>new Z30Recipe.Slot{name=x}).ToArray()};
   message="已载入 "+names.Length+" 槽";
  });
  if(!string.IsNullOrEmpty(message))EditorGUILayout.HelpBox(message,MessageType.Info);
  if(draft==null||string.IsNullOrEmpty(role)||role!=draft.role)return;
  if(draft.slots==null||draft.slots.Any(x=>x==null)){EditorGUILayout.HelpBox("配方缺少材质槽。",MessageType.Error);return;}
  bool face4=Z30Compiler.FaceEnabled(role);
  if(face4)EditorGUILayout.HelpBox("4.0 使用这套基础材质。要停用 3.0，请先在 4.0 面部遮罩窗口回退。",MessageType.Info);
  if(GUILayout.Button(face4?"保存 4.0 的基础材质":"保存启用 3.0"))Run(Save);
  if(GUILayout.Button("导出最近一次生成的控制图"))Run(Export);
  if(!face4&&Z30Compiler.Enabled(role)&&GUILayout.Button("停用 3.0 并保留配方"))Run(()=>{
   Names(role);
   if(!EditorUtility.DisplayDialog("绝区零 3.0","保留当前文件为禁用副本，下次重打包切回项目的原渲染器？","停用","取消"))return;
   var file=Z30Compiler.Recipe(role);
   var disabled=file+"."+DateTime.UtcNow.Ticks+".disabled";
   var error=AssetDatabase.MoveAsset(file,disabled);
   if(!string.IsNullOrEmpty(error))throw new IOException(error);
   message="已保留 "+disabled+"。执行 Repack 和 Verify 后生效。";
  });
  scroll=EditorGUILayout.BeginScrollView(scroll);
  EditorGUILayout.HelpBox("仅填写配方同目录的 PNG 文件名。留空使用生成图或 PMX 原图。保存前逐槽确认，区域 0 肤色、1 布料、2 皮革、3 金属、4 发丝与缎光。",MessageType.Info);
  draft.mix=Sliders(draft.mix,new[]{"主光","头发","反射","调色"});
  draft.look=Sliders(draft.look,new[]{"发影","轮廓光","局部高亮","虹膜"});
  draft.facePair=Map("脸影 RG",draft.facePair);
  draft.iris=Map("眼睛 LUT 256×1",draft.iris);
  draft.caps=Map("五区反光 64×320",draft.caps);
  draft.grade=Map("调色 256×16",draft.grade);
  foreach(var slot in draft.slots){
   EditorGUILayout.BeginVertical(EditorStyles.helpBox);
   EditorGUILayout.LabelField(slot.name,EditorStyles.boldLabel);
   EditorGUI.BeginChangeCheck();
   slot.d=Map("D 颜色",slot.d);
   slot.n=Map("N 法线与明暗偏置",slot.n);
   if(!string.IsNullOrEmpty(slot.n))slot.normalStrength=EditorGUILayout.Slider("法线",slot.normalStrength,0,2);
   slot.m=Map("M 区域、金属、高光",slot.m);
   if(string.IsNullOrEmpty(slot.m)){
    slot.region=EditorGUILayout.IntSlider("区域 (-1 自动)",slot.region,-1,4);
    slot.metal=EditorGUILayout.FloatField("金属 (-1 自动)",slot.metal);
    slot.gloss=EditorGUILayout.FloatField("光泽 (-1 自动)",slot.gloss);
   }else{slot.region=-1;slot.metal=slot.gloss=-1;}
   slot.auxMode=EditorGUILayout.Popup("A 布局",slot.auxMode,new[]{"无","反射弯曲 / 粗糙 / 遮罩","透射 / 次金属 / 遮罩"});
   slot.a=slot.auxMode==0?"":Map("A 辅助",slot.a);
   if(EditorGUI.EndChangeCheck())slot.checkedSlot=false;
   slot.checkedSlot=EditorGUILayout.Toggle("已核对槽位与通道",slot.checkedSlot);
   EditorGUILayout.EndVertical();
  }
  EditorGUILayout.EndScrollView();
 }
}
