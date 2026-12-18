using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEditor;
using com.volcano.characterbridge;
using Part=CBStyleProfile.Part;
using Look=CBStyleProfile.Look;
using Slot=CBStyleProfile.Slot;

// Authoring only. The same channel definitions drive Studio and the optional embedded controls.
public static class CBEndfield {
 public enum Region { [InspectorName("按部位")] Auto, [InspectorName("脸")] Face, [InspectorName("身体")] Skin, [InspectorName("发束")] Hair, [InspectorName("虹膜")] Iris, [InspectorName("眼白及五官")] Detail, [InspectorName("织物")] Cloth, [InspectorName("金属")] Metal, [InspectorName("绒毛")] Fur, [InspectorName("独立眼部高光")] Glint }
 public static Region Classify(Slot slot){
  if(slot.endfieldRegion!=Region.Auto)return slot.endfieldRegion;
  var part=slot.part==Part.Auto?CBTextureMatch.Classify(slot.name):slot.part;
  var name=Regex.Replace((slot.name??"").ToLowerInvariant(),@"^m\d+[_ -]","");
  if(slot.inkZone==CBArtInk.Zone.Fur)return Region.Fur;
  if(Regex.IsMatch(name,"^目hl$|^glint$|眼高光|^eyehighlight$|^catchlight$"))return Region.Glint;
  if(part==Part.Eye){
   if(slot.separateSclera||Regex.IsMatch(name,"眉|白|影|睫|光|hl|glint|lash|brow|white|shine"))return Region.Detail;
   return Regex.IsMatch(name,"iris|pupil|瞳|虹膜|^目$|^eye$")?Region.Iris:Region.Detail;
  }
  if(part==Part.Face)return Regex.IsMatch(name,"口内|牙|舌|teeth|mouth")?Region.Detail:Region.Face;
  if(part==Part.Hair)return Region.Hair;
  if(part==Part.Skin)return Region.Skin;
  if(part==Part.Metal)return Region.Metal;
  return Region.Cloth;
 }
 public const string Properties=@"
  _EFRegion (""终末地分区与通道"",Vector)=(0,0,0,0)
  _EFGrade (""终末地调色"",Vector)=(0,0,0,1)
  _EFLight (""终末地光照"",Vector)=(1,.18,1,1)
  _EFSkin (""终末地肌肤"",Vector)=(1,1,.85,0)
  _EFHair (""终末地发色"",Vector)=(0,0,1,1)
  _EFLocks (""终末地发丝"",Vector)=(1,0,1,1)
  _EFEye (""终末地虹膜"",Vector)=(0,1,1,1)
  _EFPbr (""终末地材质"",Vector)=(1,1,1,1)
";
 public static void Apply(Material mat,Look v,Slot slot){
  if(!mat.HasProperty("_EFGrade")){
   if(v.endfield)throw new InvalidDataException("请先重建终末地着色器");
   return;
  }
  var k=Classify(slot);
  mat.SetVector("_EFRegion",new Vector4((int)k,slot.packed?(int)slot.layout:0,mat.GetFloat("_Strength")>0?1:0,slot.emission?1:0));
  mat.SetVector("_EFGrade",v.endfield?v.efGrade:Vector4.zero);
  mat.SetVector("_EFLight",v.efLight);mat.SetVector("_EFSkin",v.efSkin);
  mat.SetVector("_EFHair",v.efHair);mat.SetVector("_EFLocks",v.efLocks);
  mat.SetVector("_EFEye",v.efEye);mat.SetVector("_EFPbr",v.efPbr);
 }
 sealed class Spec {
  public string prop,label;
  public string[] ids,names;
  public float[] min,max;
  public Spec(string prop,string label,string ids,string names,float[] min,float[] max){
   this.prop="_EF"+prop;this.label=label;this.ids=ids.Split(' ');this.names=names.Split(' ');this.min=min;this.max=max;
  }
 }
 static readonly Spec[] specs={
  new Spec("Grade","终末地调色","Mix Exposure Warmth Saturation","风格混合 曝光EV 暖冷偏移 饱和度",new float[]{0,-4,-3,0},new float[]{1,3,4,4}),
  new Spec("Light","终末地光照","Shadow Soft Rim Fill","阴影浓度 明暗柔度 轮廓光 环境补光",new float[]{0,.005f,0,0},new float[]{3,1,8,2}),
  new Spec("Skin","终末地肌肤","Peach Shade Smooth Boundary","肤色暖度 肤色暗面 柔光混合 脸部明暗偏移",new float[]{-4,0,0,-1},new float[]{5,4,1,1}),
  new Spec("Hair","终末地发色","HairEV Gold Sheen Width","发束曝光EV 发色暖度 发束反光 高光带宽",new float[]{-4,-4,0,.05f},new float[]{3,5,8,6}),
  new Spec("Locks","终末地发丝","Fiber Shift Line Root","发丝起伏 高光偏移 发束内线 发根压暗",new float[]{0,-1,0,0},new float[]{8,1,5,6}),
  new Spec("Eye","终末地虹膜","IrisEV Pigment Glint Bounce","虹膜曝光EV 虹膜饱和 眼部亮点 虹膜反光",new float[]{-4,0,0,0},new float[]{3,5,8,8}),
  new Spec("Pbr","终末地材质","Satin Metal Glow Relief","布料反光 金属反光 自发光 法线强度",new float[]{0,0,0,0},new float[]{8,8,12,6})
 };
 static void Draw(int index,ref Vector4 value){
  var s=specs[index];
  EditorGUILayout.LabelField(s.label,EditorStyles.miniBoldLabel);
  for(int i=0;i<4;i++)value[i]=EditorGUILayout.Slider(s.names[i],value[i],s.min[i],s.max[i]);
 }
 public static void Inspector(Look v){
  if(CBGameShader.Key(v)==null)v.endfield=EditorGUILayout.Toggle("终末地材质响应",v.endfield);
  if(!v.endfield)return;
  v.efControls=EditorGUILayout.Toggle("随角色打包调节项",v.efControls);
  EditorGUILayout.HelpBox("脸部可选 SDF，头发可选 Hair P。缺图时使用法线和底色。曝光以 EV 调整，极值适合观察通道作用。",MessageType.Info);
  Draw(0,ref v.efGrade);Draw(1,ref v.efLight);Draw(2,ref v.efSkin);Draw(3,ref v.efHair);
  Draw(4,ref v.efLocks);Draw(5,ref v.efEye);Draw(6,ref v.efPbr);
 }
 static bool Affected(int group,int channel,Material m,bool detail){
  var k=(Region)Mathf.RoundToInt(m.GetVector("_EFRegion").x);
  switch(group){
   case 1:return channel==1?detail&&k==Region.Skin||k==Region.Face||k==Region.Cloth||k==Region.Metal||k==Region.Hair||k==Region.Fur:true;
   case 2:return k==Region.Face||(channel!=3&&k==Region.Skin);
   case 3:case 4:return k==Region.Hair||k==Region.Fur;
   case 5:return k==Region.Iris||(channel==2&&k==Region.Glint);
   case 6:return channel==2?m.GetVector("_EFRegion").w>.5f:channel==3?m.GetVector("_EFRegion").z>.5f:k==Region.Cloth||k==Region.Metal;
   default:return true;
  }
 }
 public static string Settings(string id,string source,string folder,Material[] mats){
  var p=CBStyleCompiler.Active(id);
  if(!p||!p.style.endfield||!p.style.efControls)return source;
  string raw=File.ReadAllText(source);
  var previous=RoleSettings.Parse(raw);
  int capacity=p.style.ef42?RoleControl.MaxControls:48;
  var extra=new List<RoleControl>();
  for(int g=0;g<specs.Length;g++)for(int j=0;j<4;j++){
   var s=specs[g];
   var slots=Enumerable.Range(0,mats.Length).Where(k=>Affected(g,j,mats[k],p.style.ef31)).ToArray();
   for(int i=0;i<slots.Length;i+=32){
    string suffix=i==0?"":"_"+(1+i/32);
    float value=mats[slots[i]].GetVector(s.prop)[j];
    extra.Add(new RoleControl{id="ef"+s.ids[j]+suffix,name=s.names[j]+suffix,group=s.label,
      description=s.names[j]+"，预设 "+value.ToString("0.###",System.Globalization.CultureInfo.InvariantCulture)+"。极值用于测试。"+(g==1&&j==3?"仅在场景联动时可见。":""),
      target="vector",property=s.prop,channel="xyzw"[j].ToString(),slot=slots[i],also=slots.Skip(i+1).Take(31).ToArray(),
      min=s.min[j],max=!p.style.ef31&&g==1&&j==1?Mathf.Max(.95f,value):s.max[j],value=value,percent=false});
   }
  }
  if(EF25Studio.Active(p.style)){
   var more=EF25Studio.Controls(mats.Select(m=>Mathf.RoundToInt(m.GetVector("_EF25Layout").x)).ToArray(),int.MaxValue);
   foreach(var item in more){
    if(previous.controls.Any(c=>c.id==item.id))continue;
    if(item.id.StartsWith("ef25Hair")&&!p.style.efSilk||item.id.StartsWith("ef25Grade")&&!p.style.efColor)continue;
    if(previous.controls.Length+extra.Count>=capacity){
     Debug.LogWarning("角色设置已达上限，未加入 "+item.id);
     continue;
    }
    item.value=mats[item.slot].GetVector(item.property)["xyzw".IndexOf(item.channel)];
    extra.Add(item);
   }
  }
  if(EF25Studio.Active(p.style)&&p.style.ef26){
   var targets=Enumerable.Range(0,mats.Length).Where(i=>{
    var t=mats[i].GetVector("_EF25Layout");
    return t.y!=9&&(t.x==3||t.x==6||t.x==7||t.x==8);
   }).ToArray();
   string[] ids={"Density","Reflection","Rim","Shape"};
   string[] labels={"深色密度","材质反射","轮廓光","明暗塑形"};
   foreach(int j in Enumerable.Range(0,4)){
    for(int first=0;first<targets.Length;first+=32){
     string suffix=first==0?"":"_"+(1+first/32);
     string key="ef26"+ids[j]+suffix;
     if(previous.controls.Any(c=>string.Equals(c.id,key,StringComparison.OrdinalIgnoreCase)))continue;
     if(extra.Count+previous.controls.Length>=capacity){
      Debug.LogWarning("角色设置已达上限，未加入 "+key);
      continue;
     }
     extra.Add(new RoleControl{id=key,name=labels[j]+suffix,group="终末地质感26",target="vector",
      property="_EF26Light",channel="xyzw"[j].ToString(),slot=targets[first],also=targets.Skip(first+1).Take(31).ToArray(),
      value=mats[targets[first]].GetVector("_EF26Light")[j],min=0,max=1.5f,percent=true,
      description="调整发丝、绒毛与衣料材质，不改变地图光照。"});
    }
   }
  }
  if(EF25Studio.Active(p.style)&&p.style.ef43){
   var slots43=Enumerable.Range(0,mats.Length).Where(i=>mats[i].HasProperty("_EF43Hair")&&mats[i].GetVector("_EF25Layout").x==3&&mats[i].GetVector("_EF41Source").w>.5f).ToArray();
   string[] ids43={"Silver","Soft","Tip","Span"};
   string[] names43={"银发提亮","发丝柔光","发梢透明","渐隐长度"};
   string[] tips43={"只提亮浅色低饱和发束，保留环境与发根阴影。","柔化条带状反光，保留发丝方向。","末端附加透光量，零沿用原透眉。需前发延迟层。","发梢从末端向根部渐隐的范围，与透明强度配合。"};
   for(int first=0;first<slots43.Length;first+=32){
    string tail43=first==0?"":"_"+(first/32+1);
    if(previous.controls.Length+extra.Count+4>capacity){Debug.LogWarning("控件容量不足，保留原有参数和 SDK 发束值");break;}
    for(int j=0;j<4;j++){
     string name43="ef43"+ids43[j]+tail43;
     if(previous.controls.Any(c=>string.Equals(c.id,name43,StringComparison.OrdinalIgnoreCase)))continue;
     extra.Add(new RoleControl{id=name43,name=names43[j]+tail43,description=tips43[j],group="终末地发束43",target="vector",property="_EF43Hair",
      channel="xyzw"[j].ToString(),slot=slots43[first],also=slots43.Skip(first+1).Take(31).ToArray(),value=p.style.ef43Hair[j],min=0,max=1,percent=true});
    }
   }
  }
  if(extra.Count==0)return source;
  if(previous.controls.Length+extra.Count>capacity)throw new InvalidDataException("终末地调节项合并后超过上限，请减少自定项或关闭材质工作室的随包调节项。");
  var at=Regex.Match(raw,"\\\"controls\\\"\\s*:\\s*\\[");
  var fields=string.Join(",",extra.Select(x=>JsonUtility.ToJson(x)));
  if(at.Success)raw=raw.Insert(at.Index+at.Length,fields+(previous.controls.Length>0?",":""));
  else if(Regex.IsMatch(raw,"\\\"controls\\\"\\s*:"))throw new InvalidDataException("角色 controls 应为数组");
  else raw=raw.Insert(raw.IndexOf('{')+1,"\"controls\":["+fields+"],");
  if(RoleSettings.Parse(raw).controls.Length!=previous.controls.Length+extra.Count)throw new InvalidDataException("终末地调节项合并失败");
  string file=folder+"/EndfieldSettings.json";
  File.WriteAllText(file,raw);AssetDatabase.ImportAsset(file,ImportAssetOptions.ForceSynchronousImport);
  Debug.Log("EF12 embedded controls="+extra.Count+" total="+(previous.controls.Length+extra.Count));
  return file;
 }
}
