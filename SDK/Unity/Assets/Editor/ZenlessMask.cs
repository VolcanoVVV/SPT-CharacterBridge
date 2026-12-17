using System;
using System.IO;
using UnityEditor;
using UnityEngine;

// Process linear data on disk; do not change any source texture import settings.
internal sealed class ZenlessMask : EditorWindow {
 Texture2D spread,reflection,coat;
 [MenuItem("CharacterBridge/绝区零/合成材质遮罩")]
 static void Open(){ GetWindow<ZenlessMask>("绝区零材质遮罩"); }
 static Texture2D Row(string label,Texture2D value){
  return (Texture2D)EditorGUILayout.ObjectField(label,value,typeof(Texture2D),false);
 }
 void OnGUI(){
  EditorGUILayout.HelpBox("选择同尺寸灰度 PNG，使用各图的红通道。留空按白色处理。输出保存在角色的 Recipes 目录中，在 Zenless.json 对应区域填写 mask 文件名。",MessageType.Info);
  spread=Row("R 反光宽度",spread);
  reflection=Row("G 反光强度",reflection);
  coat=Row("B 清漆与金属闪光",coat);
  if(!GUILayout.Button("另存线性遮罩 PNG"))return;
  try{
   var result=Combine(AssetDatabase.GetAssetPath(spread),AssetDatabase.GetAssetPath(reflection),AssetDatabase.GetAssetPath(coat));
   string dst=EditorUtility.SaveFilePanelInProject("保存遮罩","ZenlessMask","png","选择角色配方目录");
   if(string.IsNullOrEmpty(dst))return;
   if(File.Exists(dst))throw new IOException("请选择新文件名，保留原有贴图。");
   File.WriteAllBytes(dst,result);
   AssetDatabase.ImportAsset(dst);
   var importer=(TextureImporter)AssetImporter.GetAtPath(dst);
   importer.sRGBTexture=false;importer.textureCompression=TextureImporterCompression.Uncompressed;
   importer.SaveAndReimport();
  }catch(Exception e){EditorUtility.DisplayDialog("合成失败",e.Message,"确定");}
 }
 internal static byte[] Combine(string r,string g,string b){
  var tex=new Texture2D(2,2,TextureFormat.RGBA32,false,true);
  try{
   int w=0,h=0;
   Color32[] data=null;
   var names=new[]{r,g,b};
   for(int c=0;c<3;c++){
    var file=names[c];if(string.IsNullOrEmpty(file))continue;
    if(!file.EndsWith(".png",StringComparison.OrdinalIgnoreCase)||!tex.LoadImage(File.ReadAllBytes(file)))throw new InvalidDataException("需要 PNG 灰度图");
    if(tex.width>4096||tex.height>4096)throw new InvalidDataException("最大尺寸 4096");
    if(data==null){
     w=tex.width;h=tex.height;
     data=new Color32[w*h];Array.Fill(data,new Color32(255,255,255,255));
    }
    if(w!=tex.width||h!=tex.height)throw new InvalidDataException("遮罩尺寸不一致");
    var channel=tex.GetPixels32();
    for(int j=0;j<data.Length;j++)data[j][c]=channel[j].r;
   }
   if(data==null)throw new InvalidDataException("至少选择一张遮罩");
   tex.Reinitialize(w,h,TextureFormat.RGBA32,false);
   tex.SetPixels32(data);tex.Apply(false);
   return tex.EncodeToPNG();
  }finally{DestroyImmediate(tex);}
 }
}

