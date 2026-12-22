using System;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

// Material authoring only. Preserve the runtime's existing _RainMaterial=6 glass routing ABI.
[Serializable]
public sealed class PmxSurface {
 public string mode;
 public bool doubleSided,textureAlpha;
 public float opacity,cutoff;
 public int zenEye;
 enum Kind { [UnityEngine.InspectorName("传统")] Legacy,[UnityEngine.InspectorName("不透明")] Opaque,[UnityEngine.InspectorName("镂空")] Cutout,[UnityEngine.InspectorName("半透明")] Transparent,[UnityEngine.InspectorName("透明塑料")] TransparentPlastic,[UnityEngine.InspectorName("玻璃")] Glass,[UnityEngine.InspectorName("薄纱")] SheerFabric }
 public static void RestorePreview(Material source,Material copy){
  if(!source.HasProperty("_CBMmd")||!source.HasProperty("_CBRainCull"))return;
  var bits=source.GetVector("_CBMmd");
  if(bits.x<1||bits.x>6)return;
  new PmxSurface{mode=((Kind)(int)bits.x).ToString(),opacity=bits.y,cutoff=bits.z,
    textureAlpha=bits.w>.5f,doubleSided=source.GetFloat("_CBRainCull")==0}.Apply(copy);
 }
 public void Apply(Material mat){
  if(string.IsNullOrEmpty(mode)||mode=="Legacy")return;
  if(!Enum.TryParse(mode,out Kind kind)||!Enum.IsDefined(typeof(Kind),kind))
   throw new InvalidDataException("未知的 PMX 材质模式 "+mode);
  if(!mat.HasProperty("_CBMmd"))throw new InvalidDataException("请先更新角色专属着色器，再使用 PMX 材质 "+mat.name);
  if(zenEye>0&&mat.HasProperty("_CBZenEye"))mat.SetFloat("_CBZenEye",zenEye);
  bool blend=(int)kind>=3;
  bool cut=kind==Kind.Cutout;
  mat.SetVector("_CBMmd",new Vector4((int)kind,opacity,cutoff,textureAlpha?1:0));
  mat.SetFloat("_CBRainCull",doubleSided?(float)CullMode.Off:(float)CullMode.Back);
  mat.SetFloat("_CBRainZWrite",blend?0:1);
  mat.SetFloat("_CBRainDst",blend?(float)BlendMode.OneMinusSrcAlpha:0);
  mat.renderQueue=blend?(int)RenderQueue.Transparent:cut?(int)RenderQueue.AlphaTest:-1;
  mat.SetOverrideTag("RenderType",blend?"Transparent":cut?"TransparentCutout":"Opaque");
  if(mat.HasProperty("_RainMaterial")){
   float rain=mat.GetFloat("_RainMaterial");
   if(rain==0&&kind==Kind.TransparentPlastic)rain=4;
   if(rain==0&&kind==Kind.SheerFabric)rain=1;
   if(rain==0&&kind==Kind.Glass)rain=6;
   mat.SetFloat("_CBMmdWeather",rain);
   mat.SetFloat("_RainMaterial",blend?6:rain==6?0:rain);
  }
  EditorUtility.SetDirty(mat);
 }
}
