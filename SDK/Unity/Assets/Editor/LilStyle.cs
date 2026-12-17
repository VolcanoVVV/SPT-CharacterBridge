using System;
using UnityEditor;
using UnityEngine;
[Serializable] public sealed class LilStyle {
 public bool useShadow,useRim;
 [Range(0,1)] public float strength=.35f,border=.5f,blur=.12f,secondBorder=.22f,secondBlur=.13f;
 public Color first=new Color(.82f,.76f,.85f,1),second=new Color(.68f,.66f,.79f,1);
 [Range(.01f,50)] public float rimPower=3.5f;
 [Range(0,1)] public float rimBorder=.5f,rimBlur=.65f,rimStrength=.2f;
 [ColorUsage(true,true)] public Color rimColor=new Color(.78f,.83f,1,1);
 public void Apply(Material m,Texture2D mask){
  m.SetVector("_CBEnable",new Vector4(useShadow?strength:0,useRim?rimStrength:0,mask?1:0,0));
  m.SetTexture("_CBLayerMask",mask);
  m.SetVector("_CBSteps",new Vector4(border,blur,secondBorder,secondBlur));
  m.SetVector("_CBLine",new Vector4(rimPower,rimBorder,rimBlur,0));
  m.SetVector("_CBShadeA",first);m.SetVector("_CBShadeB",second);m.SetVector("_CBRimColor",rimColor);
 }
 public static LilStyle Import(Material src){
  if(!src)throw new ArgumentException("请选择 lilToon 材质");
  var serialized=new SerializedObject(src);
  SerializedProperty Saved(string kind,string key){
   var list=serialized.FindProperty("m_SavedProperties."+kind);
   if(list!=null)for(int i=0;i<list.arraySize;i++){
    var p=list.GetArrayElementAtIndex(i);
    if(p.FindPropertyRelative("first").stringValue==key)return p.FindPropertyRelative("second");
   }
   return null;
  }
  if(!(src.shader&&src.shader.name.IndexOf("liltoon",StringComparison.OrdinalIgnoreCase)>=0)&&
     (Saved("m_Floats","_Shadow2ndBorder")==null||Saved("m_Floats","_RimFresnelPower")==null))
    throw new ArgumentException("材质没有可识别的 lilToon 字段");
  float F(string k,float d){
   var p=Saved("m_Floats",k);if(p!=null)return p.floatValue;
   var i=Saved("m_Ints",k);if(i!=null)return i.intValue;
   return src.HasProperty(k)?src.GetFloat(k):d;
  }
  Color C(string k,Color d){
   var p=Saved("m_Colors",k);if(p!=null)return p.colorValue;
   return src.HasProperty(k)?src.GetColor(k):d;
  }
  var l=new LilStyle();
  l.useShadow=F("_UseShadow",0)>.5f;l.useRim=F("_UseRim",0)>.5f;
  l.strength=Mathf.Clamp01(F("_ShadowStrength",1));l.first=C("_ShadowColor",l.first);
  l.second=C("_Shadow2ndColor",l.second);l.border=Mathf.Clamp01(F("_ShadowBorder",.5f));
  l.blur=Mathf.Clamp01(F("_ShadowBlur",.1f));l.secondBorder=Mathf.Clamp01(F("_Shadow2ndBorder",.15f));
  l.secondBlur=Mathf.Clamp01(F("_Shadow2ndBlur",.1f));l.rimColor=C("_RimColor",l.rimColor);
  l.rimPower=Mathf.Clamp(F("_RimFresnelPower",3.5f),.01f,50);
  l.rimBorder=Mathf.Clamp01(F("_RimBorder",.5f));l.rimBlur=Mathf.Clamp01(F("_RimBlur",.65f));
  return l;
 }
}