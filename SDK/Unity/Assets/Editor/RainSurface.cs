using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEditor;

[Serializable]
public sealed class RainSurface {
 public enum Profile { [UnityEngine.InspectorName("自动")] Auto, [UnityEngine.InspectorName("布料")] Fabric, [UnityEngine.InspectorName("皮革")] Leather, [UnityEngine.InspectorName("金属")] Metal, [UnityEngine.InspectorName("塑料")] Plastic, [UnityEngine.InspectorName("皮肤")] Skin, [UnityEngine.InspectorName("玻璃")] Glass }
 public Profile material;
 [InspectorName("独立雨水预设（仅 Actor）")] public ActorWater.Finish actorFinish;
 [InspectorName("禁用水滴纹理折射")] public bool disableRainRefraction;
 public void ApplyActor(Material m,string slot)=>ActorWater.Apply(m,slot,actorFinish,disableRainRefraction);
 [Range(0,1)] public float rainAmount, wetness=1, surfaceExposure=1;
 [Range(0,2)] public float dropletDensity=1, dropletNormalStrength=1, dropletSpecular=1;
 [Range(.4f,1.5f)] public float dropletSize=1;
 [Range(0,1)] public float dropletSizeVariation=.72f;
 [Range(.08f,.8f)] public float wetnessRoughness=.32f;
 [Range(0,2)] public float streakAmount=1, flowSpeed=1;
 public Vector3 flowDirection=Vector3.down;
 public Texture2D exposureMap;
 [Range(0,1)] public float glassOpacity=.18f;
 [Range(0,1)] public float metallic=1;
 [Range(.04f,1)] public float roughness=.34f;
 public Texture2D metalMap;
 [Serializable]
 public class Band {
  [Range(.05f,5)] public float radiusMM;
  [Range(0,1)] public float density;
  [Range(0,2)] public float specular;
  [Range(0,100)] public float seed;
  public Band(float radius,float coverage,float shine,float offset){
   radiusMM=radius;density=coverage;specular=shine;seed=offset;
  }
  public Vector4 Values=>new Vector4(radiusMM,density,specular,seed);
 }
 public Band small=new Band(.62f,.92f,.75f,7);
 public Band medium=new Band(1.36f,.74f,1,37);
 public Band large=new Band(2.68f,.46f,1.16f,73);
 public void Apply(Material m){
  if(!m.HasProperty("_RainAmount"))return;
  m.SetFloat("_RainMaterial",(float)material);
  m.SetFloat("_RainAmount",rainAmount);
  m.SetFloat("_Wetness",wetness);
  m.SetFloat("_SurfaceExposure",surfaceExposure);
  m.SetTexture("_RainExposureMap",exposureMap);
  m.SetFloat("_DropletDensity",dropletDensity);
  m.SetFloat("_DropletSize",dropletSize);
  m.SetFloat("_DropletSizeVariation",dropletSizeVariation);
  m.SetFloat("_DropletNormalStrength",dropletNormalStrength);
  m.SetFloat("_DropletSpecular",dropletSpecular);
  m.SetFloat("_WetnessRoughness",wetnessRoughness);
  m.SetFloat("_StreakAmount",streakAmount);
  m.SetFloat("_FlowSpeed",flowSpeed);
  m.SetVector("_FlowDirection",flowDirection);
  m.SetVector("_SmallDroplets",small.Values);
  m.SetVector("_MediumDroplets",medium.Values);
  m.SetVector("_LargeDroplets",large.Values);
  m.SetFloat("_GlassOpacity",glassOpacity);
  m.SetFloat("_Metallic",metallic);
  m.SetFloat("_Roughness",roughness);
  m.SetTexture("_MetalMap",metalMap);
  ConfigurePass(m);
 }
 public static void ConfigurePass(Material m){
  if(!m.HasProperty("_CBRainZWrite"))return;
  bool glass=m.GetFloat("_RainMaterial")== (float)Profile.Glass;
  m.SetFloat("_CBRainZWrite",glass?0:1);
  m.SetFloat("_CBRainDst",glass?(float)BlendMode.OneMinusSrcAlpha:0);
  m.SetFloat("_CBRainCull",glass?(float)CullMode.Back:0);
  m.renderQueue=glass?(int)RenderQueue.Transparent:-1;
  m.SetOverrideTag("RenderType",glass?"Transparent":"Opaque");
 }
}

public sealed class RainMaterialInspector:ShaderGUI {
 public override void OnGUI(MaterialEditor editor,MaterialProperty[] properties){
  var profile=FindProperty("_RainMaterial",properties);
  float old=profile.floatValue;
  bool mixed=profile.hasMixedValue;
  base.OnGUI(editor,properties);
  if(old!=profile.floatValue||mixed!=profile.hasMixedValue)
   foreach(Material m in editor.targets)RainSurface.ConfigurePass(m);
 }
}
