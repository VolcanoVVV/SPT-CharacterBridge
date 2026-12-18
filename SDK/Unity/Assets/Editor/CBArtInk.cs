using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEditor;
using com.volcano.characterbridge;

public static class CBArtInk {
 public enum Zone {
  [InspectorName("自动")] Auto,
  [InspectorName("脸缘")] Face,
  [InspectorName("肌肤")] Skin,
  [InspectorName("发束")] Hair,
  [InspectorName("布料")] Cloth,
  [InspectorName("缎带与饰边")] Trim,
  [InspectorName("金属")] Metal,
  [InspectorName("绒毛")] Fur,
  [InspectorName("保护区域")] Protect
 }
 public static Zone Classify(string slot,Zone hint=Zone.Auto){
  var name=Regex.Replace((slot??"").ToLowerInvariant(),@"^m\d+[_ -]","");
  if(Regex.IsMatch(name,"眉|睫|眼|口内|歯|舌|鼻|表情|eye|iris|lash|brow|nose|mouth|teeth|tongue|^(bai|mei|jie|zhou|kou|she|emo)[0-9]+"))return Zone.Protect;
  if(Regex.IsMatch(name,"绒|絨|毛皮|fur|fluff|plush"))return Zone.Fur;
  if(Regex.IsMatch(name,"链|鏈|金属|金屬|metal|chain|jewel|gem|buckle|steel|锁扣|项圈"))return Zone.Metal;
  if(Regex.IsMatch(name,"缎带|丝带|蝴蝶结|绑带|饰边|リボン|ribbon|trim|bowtie|strap"))return Zone.Trim;
  if(hint!=Zone.Auto)return hint;
  if(Regex.IsMatch(name,"hair|bang|fringe|髪|发|髮"))return Zone.Hair;
  if(Regex.IsMatch(name,"face|顔|脸|臉|面部"))return Zone.Face;
  if(Regex.IsMatch(name,"skin|肌|皮肤|素体"))return Zone.Skin;
  return Zone.Cloth;
 }
 // Width is in pixels at 1080 high. RGB is a gamma-space multiplier.
 public static Vector4 Tint(Zone zone){
  switch(zone){
   case Zone.Face:return new Vector4(.43f,.28f,.37f,1.18f);
   case Zone.Skin:return new Vector4(.55f,.36f,.48f,1.01f);
   case Zone.Hair:return new Vector4(.51f,.34f,.56f,1.44f);
   case Zone.Cloth:return new Vector4(.36f,.38f,.51f,1.22f);
   case Zone.Trim:return new Vector4(.17f,.18f,.28f,1.49f);
   case Zone.Metal:return new Vector4(.25f,.26f,.33f,1.23f);
   case Zone.Fur:return new Vector4(.76f,.79f,.90f,.32f);
   default:return Vector4.zero;
  }
 }
 public static Vector4 Style(Zone zone){
  switch(zone){
   case Zone.Face:return new Vector4(1,.93f,.32f,.70f);
   case Zone.Skin:return new Vector4(2,.82f,.86f,.53f);
   case Zone.Hair:return new Vector4(3,.96f,.94f,1);
   case Zone.Cloth:return new Vector4(4,.85f,.6f,.86f);
   case Zone.Trim:return new Vector4(5,.99f,.32f,1);
   case Zone.Metal:return new Vector4(6,.98f,.36f,.95f);
   case Zone.Fur:return new Vector4(7,.23f,.9f,.06f);
   default:return new Vector4(8,0,0,0);
  }
 }
 public static void Apply(Material mat,Zone zone,Vector4? overrideTint=null){
  if(!mat||!mat.HasProperty("_CBStrokeStyle")||!mat.HasProperty("_CBStrokeTint")||!mat.HasProperty("_CBStrokeTune"))
   throw new InvalidDataException("请更新角色独立渲染器，再启用分区描线");
  if((mat.HasProperty("_RainMaterial")&&mat.GetFloat("_RainMaterial")==6)||
     (mat.HasProperty("_CBMmd")&&mat.GetVector("_CBMmd").x>=3))zone=Zone.Protect;
  var tint=overrideTint??Tint(zone);
  if(!(tint.w>=0&&tint.w<=3&&tint.x>=0&&tint.x<=1&&tint.y>=0&&tint.y<=1&&tint.z>=0&&tint.z<=1))
   throw new InvalidDataException("请检查分区描线乘色与宽度 "+mat.name);
  mat.SetVector("_CBStrokeStyle",Style(zone));
  mat.SetVector("_CBStrokeTint",tint);
  mat.SetVector("_CBStrokeTune",Vector4.one);
  if(EditorUtility.IsPersistent(mat))EditorUtility.SetDirty(mat);
 }
 // Merge settings into a generated file. Keep the original recipe and all
 // optional fields, including the controls contributed by the veil compiler.
 public static string Settings(string id,string source,string folder,Material[] mats,Shader portrait){
  if(!mats.Any(m=>m.HasProperty("_CBStrokeStyle")&&m.GetVector("_CBStrokeStyle").x>.5f))return source;
  var probe=new Material(portrait);
  bool rail=false;
  try{
   rail=probe.GetTag("CBGameShader",false,"")=="StarRail";
   if(probe.FindPass("ArtInkGuide")<0||probe.FindPass("ArtInkTrace")<0||ShaderUtil.ShaderHasError(portrait))
    throw new InvalidDataException("分区描线缺少可用的引导或描线通道");
  }finally{UnityEngine.Object.DestroyImmediate(probe);}
  var raw=File.Exists(source)?File.ReadAllText(source):"{\"version\":1,\"label\":\""+id+"\"}";
  var role=RoleSettings.Parse(raw);
  if(role.outline!=null)throw new InvalidDataException("分区描线与旧版专用 outline 通道互斥，请只启用一项");
  var channels=new List<RoleControl>();
  var labels=new[]{"","脸缘","肌肤","发束","布料","缎带饰边","金属","绒毛"};
  for(int i=1;i<labels.Length;i++){
   var slots=Enumerable.Range(0,mats.Length).Where(j=>Mathf.RoundToInt(mats[j].GetVector("_CBStrokeStyle").x)==i).ToArray();
   for(int j=0;j<slots.Length;j+=32){
    var tag=j==0?"":"_"+(j/32+1);
    channels.Add(new RoleControl{id="artInk"+(Zone)i+tag,name=labels[i]+"线宽"+tag,group="分区描线",
     description=rail?"0% 关闭分区描线，100% 为基准线宽，500% 为五倍。":"按此区域的基准宽度缩放，0 关闭，1 使用角色配方",target="vector",property="_CBStrokeTune",
     channel="x",slot=slots[j],also=slots.Skip(j+1).Take(31).ToArray(),min=0,max=rail?5:2,value=1,percent=true});
   }
  }
  if(channels.Count==0)throw new InvalidDataException("分区描线没有可用的材质");
  var fields=string.Join(",",channels.Select(c=>JsonUtility.ToJson(c)));
  var at=Regex.Match(raw,"\"controls\"\\s*:\\s*\\[");
  if(at.Success)raw=raw.Insert(at.Index+at.Length,fields+(role.controls.Length>0?",":""));
  else if(Regex.IsMatch(raw,"\"controls\"\\s*:"))throw new InvalidDataException("角色 controls 应为数组");
  else raw=raw.Insert(raw.IndexOf('{')+1,"\"controls\":["+fields+"],");
  if(RoleSettings.Parse(raw).controls.Length!=role.controls.Length+channels.Count)
   throw new InvalidDataException("分区描线参数合并失败");
  var file=folder+"/ArtSettings.json";
  File.WriteAllText(file,raw);AssetDatabase.ImportAsset(file,ImportAssetOptions.ForceSynchronousImport);
  return file;
 }
}
