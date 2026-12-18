using UnityEngine;
using UnityEditor;
using System;
using System.IO;
using System.Text;
using System.Globalization;

// Each rectangle is independent. Camera framing and resolution may differ.
public sealed class EF30Compare:EditorWindow {
 Texture2D reference,rendered;
 Rect a=new Rect(.4f,.4f,.2f,.2f),b=new Rect(.4f,.4f,.2f,.2f);
 string fileA,fileB,result;
 [MenuItem("CharacterBridge/终末地 3.0/实机与成品对照")]
 static void Open()=>GetWindow<EF30Compare>("实机与成品对照");
 void OnDisable(){if(reference)DestroyImmediate(reference);if(rendered)DestroyImmediate(rendered);}
 static void Pick(string label,ref Texture2D tex,ref string file){
  if(!GUILayout.Button(label))return;
  string f=EditorUtility.OpenFilePanel(label,"","png");
  if(string.IsNullOrEmpty(f))return;
  var t=new Texture2D(2,2,TextureFormat.RGBA32,false,true){hideFlags=HideFlags.HideAndDontSave};
  try{if(!t.LoadImage(File.ReadAllBytes(f)))throw new InvalidDataException("无法读取 PNG");}
  catch{DestroyImmediate(t);throw;}
  if(tex)DestroyImmediate(tex);tex=t;file=Path.GetFileName(f);
 }
 static void Draw(Texture2D t,ref Rect area){
  if(!t)return;
  area=EditorGUILayout.RectField("左上角与宽高（0～1）",area);
  var r=GUILayoutUtility.GetAspectRect((float)t.width/t.height,GUILayout.MaxHeight(350));
  GUI.DrawTexture(r,t,ScaleMode.StretchToFill);
  var box=new Rect(r.x+area.x*r.width,r.y+area.y*r.height,area.width*r.width,area.height*r.height);
  if(Valid(area))EditorGUI.DrawRect(box,new Color(1,.82f,.22f,.24f));
 }
 static bool Valid(Rect r)=>r.x>=0&&r.y>=0&&r.width>0&&r.height>0&&r.xMax<=1&&r.yMax<=1;
 public static Vector4 Mean(Texture2D t,Rect r){
  if(!Valid(r))throw new ArgumentOutOfRangeException(nameof(r));
  int left=Mathf.FloorToInt(r.x*t.width),top=Mathf.FloorToInt(r.y*t.height);
  int w=Math.Max(1,Mathf.CeilToInt(r.xMax*t.width)-left),h=Math.Max(1,Mathf.CeilToInt(r.yMax*t.height)-top);
  double red=0,green=0,blue=0,sq=0;int n=0;
  for(int y=0;y<h;y++){
   var row=t.GetPixels(left,t.height-top-y-1,w,1);
   foreach(var c in row)if(c.a>.99f){
    red+=c.r;green+=c.g;blue+=c.b;double l=.2126*c.r+.7152*c.g+.0722*c.b;sq+=l*l;n++;
   }
  }
  if(n==0)throw new InvalidDataException("区域内没有不透明像素");
  double mean=(.2126*red+.7152*green+.0722*blue)/n;
  return new Vector4((float)(red/n),(float)(green/n),(float)(blue/n),(float)Math.Sqrt(Math.Max(0,sq/n-mean*mean)))*255;
 }
 void OnGUI(){
  EditorGUILayout.HelpBox("选两张 PNG，分别框定相同材质。按原始 RGB 计算，排除透明像素。曝光或角度不同时只能作为趋势参考。",MessageType.Info);
  EditorGUI.BeginChangeCheck();
  using(new EditorGUILayout.HorizontalScope()){
   using(new EditorGUILayout.VerticalScope(GUILayout.Width(position.width*.48f))){Pick("实机参考",ref reference,ref fileA);Draw(reference,ref a);}
   using(new EditorGUILayout.VerticalScope(GUILayout.Width(position.width*.48f))){Pick("成品回读",ref rendered,ref fileB);Draw(rendered,ref b);}
  }
  if(EditorGUI.EndChangeCheck())result=null;
  if(!reference||!rendered||!Valid(a)||!Valid(b))return;
  if(GUILayout.Button("测量色差与亮度变化")){
   Vector4 x=Mean(reference,a),y=Mean(rendered,b);
   result="图片\t范围\tRGB 与亮度标准差\n"+fileA+"\t"+a.ToString("F5")+"\t"+x.ToString("F2")+"\n"+fileB+"\t"+b.ToString("F5")+"\t"+y.ToString("F2")+"\n差值\t\t"+(y-x).ToString("F2");
  }
  if(!string.IsNullOrEmpty(result)){
   EditorGUILayout.HelpBox(result,MessageType.None);
   if(GUILayout.Button("保存 TSV")){
    var dst=EditorUtility.SaveFilePanel("保存报告","","对照","tsv");
    if(dst.Length>0)File.WriteAllText(dst,result,new UTF8Encoding(true));
   }
  }
 }
}
