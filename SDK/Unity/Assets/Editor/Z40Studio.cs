using CharacterBridge;
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using UnityEditor;

// Paint only data. Never modify a shared shader or the artist's original PNG.
internal sealed class Z40Studio:EditorWindow {
 const int N=256;
 [SerializeField] Z40Recipe data;
 [SerializeField] string id;
 Texture2D preview;
 Color[] original;
 int channel;
 float radius=.19f,amount=.16f;
 Vector2 scroll;
 [MenuItem("CharacterBridge/绝区零/4.0 面部遮罩")]
 static void Open()=>GetWindow<Z40Studio>("脸影 4.0");
 void OnDisable(){if(preview)DestroyImmediate(preview);}
 void Load(string key){
  var path=Z30Compiler.FaceRecipe(key);
  var cfg=File.Exists(path)?Z40Recipe.Load(key):new Z40Recipe{role=key};
  var skin=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Output/"+key+"/Avatar.prefab");
  if(!skin)throw new InvalidDataException("先导出 Avatar");
  var sm=skin.GetComponentInChildren<SkinnedMeshRenderer>(true);
  var kinds=new int[sm.sharedMesh.subMeshCount];
  foreach(var layer in PmxPerformance.Parse(File.ReadAllText("../Input/"+key+"/Performance.json")).surfaces)kinds[layer.slot]=layer.kind;
  original=Z30Bake.Chart(sm.sharedMesh,kinds,sm.sharedMaterials[0].GetVector("_CBWaveAnchor"));
  data=cfg;id=key;RefreshChart();
 }
 void RefreshChart(){
  if(original==null)return;
  var pixels=(Color[])original.Clone();
  data.Bake(pixels,N);
  if(!preview){preview=new Texture2D(N,N,TextureFormat.RGBA32,false,true);preview.hideFlags=HideFlags.HideAndDontSave;}
  for(int i=0;i<pixels.Length;i++)pixels[i]=Color.Lerp(Color.black,Color.white,pixels[i][channel]);
  preview.SetPixels(pixels);preview.Apply();
 }
 void OnGUI(){
  scroll=EditorGUILayout.BeginScrollView(scroll);
  try{
   if(!Directory.Exists("Assets/Recipes")){GUILayout.Label("请导入独立 PMX 配方");return;}
   foreach(var key in Directory.GetDirectories("Assets/Recipes").Select(Path.GetFileName).Where(k=>File.Exists(Z30Compiler.Recipe(k)))){
    if(GUILayout.Button("载入 "+key)&& (original==null||EditorUtility.DisplayDialog("重载","未保存的遮罩编辑将丢失","继续","取消")))Load(key);
   }
   if(original==null)return;
   GUILayout.Label(id+"  ·  双眼中心为原点，坐标单位为半眼距");
   EditorGUI.BeginChangeCheck();
   channel=GUILayout.Toolbar(channel,new[]{"左光 R","右光 G","发影 B","眼下 A"});
   void S(string label,ref float value,float lo,float hi)=>value=EditorGUILayout.Slider(label,value,lo,hi);
   S("眼下中心 X",ref data.cheekX,.4f,1.6f);S("眼下中心 Y",ref data.cheekY,-.9f,.1f);
   S("三角半宽",ref data.width,.18f,.95f);S("三角高度",ref data.depth,.15f,1.3f);S("侧面宽度",ref data.temple,1,2.6f);
   if(EditorGUI.EndChangeCheck()||!preview)RefreshChart();
   float side=Mathf.Clamp(position.width-36,150,420);
   var rect=GUILayoutUtility.GetRect(side,side,GUILayout.ExpandWidth(false));
   GUI.DrawTexture(rect,preview);
   var ev=Event.current;
   if((ev.type==EventType.MouseDown||ev.type==EventType.MouseDrag)&&ev.button==0&&rect.Contains(ev.mousePosition)&&data.strokes.Length<512){
    Vector2 uv=(ev.mousePosition-rect.center)*(7/side);uv.y=-uv.y;
    var strokes=new List<Z40Recipe.Stroke>(data.strokes);
    strokes.Add(new Z40Recipe.Stroke{center=uv,radius=radius,channel=channel,amount=ev.shift?-amount:amount});
    data.strokes=strokes.ToArray();RefreshChart();ev.Use();
   }
   GUILayout.Label("左键增加，Shift 减少  "+data.strokes.Length+"/512");
   S("笔刷半径",ref radius,.025f,.8f);S("强度",ref amount,.01f,1);
   if(GUILayout.Button("撤销最后一笔")&&data.strokes.Length>0){Array.Resize(ref data.strokes,data.strokes.Length-1);RefreshChart();}
   S("边缘柔和度",ref data.feather,.008f,.14f);S("阴影",ref data.shade,0,1);
   S("俯仰",ref data.pitch,0,.18f);S("曝光",ref data.exposure,.75f,1.3f);
   S("眼下",ref data.cheek,0,1);S("鼻尖",ref data.nose,0,1);S("刘海",ref data.fringe,0,1);S("轮廓光",ref data.rim,0,1);
   EditorGUILayout.HelpBox("若 Zenless30 配有 facePair，模型 UV 的 RG 优先。保存后请 Repack 并 Verify。",MessageType.Info);
   if(GUILayout.Button("保存 "+id+" 的 Zenless40.json")){
    data.Validate(id);
    string path=Z30Compiler.FaceRecipe(id);
    if(File.Exists(path)&&(File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)throw new IOException(path);
    if(File.Exists(path)){
     Directory.CreateDirectory("../ZenlessBackups");
     File.Copy(path,"../ZenlessBackups/"+id+"-40-"+DateTime.UtcNow.Ticks+".json");
    }
    File.WriteAllText(path,JsonUtility.ToJson(data,true));AssetDatabase.ImportAsset(path);
   }
   if(Z30Compiler.FaceEnabled(id)&&GUILayout.Button("保留配方并回退至 3.0")&&
      EditorUtility.DisplayDialog("停用 4.0","保留已保存的遮罩，下次重打使用 3.0。未保存的修改不会保留。","停用","取消")){
    var path=Z30Compiler.FaceRecipe(id);
    string error=AssetDatabase.MoveAsset(path,path+"."+DateTime.UtcNow.Ticks+".disabled");
    if(!string.IsNullOrEmpty(error))throw new IOException(error);
    original=null;
   }
  }finally{EditorGUILayout.EndScrollView();}
 }
}
