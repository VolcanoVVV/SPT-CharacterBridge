using System;
using System.IO;
using UnityEngine;
using UnityEditor;
using Slot=CBStyleProfile.Slot;
using Look=CBStyleProfile.Look;
using Layout=CBStyleProfile.Layout;

public static class EF50Studio {
 public enum Layer { [UnityEngine.InspectorName("自动")] Auto, [UnityEngine.InspectorName("布料")] Cloth, [UnityEngine.InspectorName("金属")] Metal, [UnityEngine.InspectorName("丝绸")] Silk, [UnityEngine.InspectorName("涂层")] Coat, [UnityEngine.InspectorName("绒毛")] Fur, [UnityEngine.InspectorName("液体")] Liquid, [UnityEngine.InspectorName("自发光")] Emission }
 public const string Properties=@"
  _EF50Mix (""明暗、发丝、表面、色彩"",Vector)=(1,1,1,1)
  [HideInInspector] _EF50Input (""分离法线、方向 SDF、遮罩、面部高光"",Vector)=(0,0,0,0)
  [HideInInspector] _EF50Flags (""外层、漫反射带、高光带、跳过"",Vector)=(0,0,0,0)
  [NoScaleOffset] _EF50Mask (""面部控制 RGBA"",2D)=""black""{}
  [NoScaleOffset] _EF50Highlight (""局部高光"",2D)=""black""{}
";
 public static void Inspect(Look v){
  if(!v.ef43)return;
  v.ef50=EditorGUILayout.Toggle("5.0 独立材质与光照",v.ef50);
  if(!v.ef50)return;
  string[] names={"主光塑形","发丝反射","材质反射","亮部压缩"};
  for(int i=0;i<4;i++)v.ef50Mix[i]=EditorGUILayout.Slider(names[i],v.ef50Mix[i],0,1);
 }
 public static void InspectSlot(Slot s){
  var region=CBEndfield.Classify(s);
  if(region==CBEndfield.Region.Hair)
   s.ef50Split=EditorGUILayout.Toggle("HN 双法线 RG / BA",s.ef50Split);
  if(region==CBEndfield.Region.Face){
   s.ef50Sdf=EditorGUILayout.Toggle("方向脸影 RG + B 法线",s.ef50Sdf);
   s.ef50Mask=(Texture2D)EditorGUILayout.ObjectField("脸部控制图（线性）",s.ef50Mask,typeof(Texture2D),false);
   s.ef50Highlight=(Texture2D)EditorGUILayout.ObjectField("面部高光（线性）",s.ef50Highlight,typeof(Texture2D),false);
  }
  if(region==CBEndfield.Region.Cloth||region==CBEndfield.Region.Metal||region==CBEndfield.Region.Fur)
   s.ef50Layer=(Layer)EditorGUILayout.EnumPopup("表面外层",s.ef50Layer);
  else s.ef50Layer=Layer.Auto;
 }
 static void Linear(Texture2D t,string name){
  if(t&&t.isDataSRGB)throw new InvalidDataException(name+" 必须使用线性纹理 "+t.name);
 }
 public static void Assign(Material m,Look v,Slot slot){
  if(!v.ef50)return;
  if(!m.HasProperty("_EF50Input")||m.GetTag("CBEndfieldShader",false)!="5.0")
   throw new InvalidDataException("请先重建 5.0 着色器");
  for(int j=0;j<4;j++)if(!(v.ef50Mix[j]>=0&&v.ef50Mix[j]<=1))throw new InvalidDataException("5.0 参数越界");
  var kind=m.GetVector("_EFRegion").x;
  if(slot.ef50Layer!=Layer.Auto&&kind!=6&&kind!=7&&kind!=8)
   throw new InvalidDataException("材质外层仅供 Cloth、Metal 和 Fur 使用 "+slot.name);
  if(slot.ef50Split){
   var tex=m.GetTexture("_NormalXY") as Texture2D;
   if(kind!=3||!tex||m.GetFloat("_Strength")<=0||!UnityEngine.Experimental.Rendering.GraphicsFormatUtility.HasAlphaChannel(tex.graphicsFormat))
    throw new InvalidDataException("双法线需要 Hair 槽与保留 Alpha 的 RGBA 法线图 "+slot.name);
   Linear(tex,"HN");
  }
  if(slot.ef50Sdf&&(kind!=1||slot.layout!=Layout.FaceSDF||!m.GetTexture("_CBPacked")))
   throw new InvalidDataException("方向脸影需要 Face 槽和已确认的 FaceSDF 图 "+slot.name);
  if(slot.ef50Sdf)Linear(m.GetTexture("_CBPacked") as Texture2D,"FaceSDF");
  if((slot.ef50Mask||slot.ef50Highlight)&&kind!=1)throw new InvalidDataException("脸部贴图绑定在非脸部槽 "+slot.name);
  if(!Enum.IsDefined(typeof(Layer),slot.ef50Layer))throw new InvalidDataException(slot.name+" 外层类型错误");
  Linear(slot.ef50Mask,"Mask");Linear(slot.ef50Highlight,"Highlight");
  m.SetVector("_EF50Mix",v.ef50Mix);
  m.SetTexture("_EF50Mask",slot.ef50Mask);
  m.SetTexture("_EF50Highlight",slot.ef50Highlight);
  m.SetVector("_EF50Input",new Vector4(slot.ef50Split?1:0,slot.ef50Sdf?1:0,slot.ef50Mask?1:0,slot.ef50Highlight?1:0));
  m.SetVector("_EF50Flags",new Vector4((int)slot.ef50Layer,m.GetTexture("_EF40RD")?1:0,m.GetTexture("_EF40RS")?1:0,slot.efSkip?1:0));
 }
}
