using System;
using UnityEditor;
using UnityEngine;

// Per-slot calibration stays with the mesh when swatches are changed.
[Serializable]
public sealed class HosieryFit {
 public enum Coordinates { [UnityEngine.InspectorName("原始UV0")] UV0, [UnityEngine.InspectorName("静止姿势圆柱投影")] BindPoseCylinder }
 public Coordinates coordinates;
 [Tooltip("静止姿势下踝、膝和大腿中心。X 取绝对值，Z 保留正负，高度以鞋底为起点，单位为米。")]
 public Vector2 ankle=new Vector2(.144f,-.063f),knee=new Vector2(.113f,-.01f),thigh=new Vector2(.087f,-.014f);
 public Vector3 heights=new Vector3(.16f,.56f,.84f);
 [Range(.1f,.8f)] public float circumference=.32f;
 [Tooltip("仅在原皮肤贴图已包含深色丝袜时开启。")]
 public bool tintedUnderlay;
 public Color underlay=new Color(.96f,.795f,.74f);
 public Texture2D heelToeMask,topBandMask;
 public Vector4 maskUV=new Vector4(1,1,0,0);
 public static HosieryFit BindCylinder()=>new HosieryFit{coordinates=Coordinates.BindPoseCylinder,tintedUnderlay=true};
 public void Apply(Material m){
  if(heights.x<=0 || heights.y<=heights.x || heights.z<=heights.y)throw new ArgumentException("踝、膝、大腿高度须为正数，并依次升高。");
  m.SetVector("_HLeg",new Vector4(ankle.x,ankle.y,knee.x,knee.y));
  m.SetVector("_HThigh",new Vector4(thigh.x,thigh.y,circumference,(int)coordinates));
  m.SetVector("_HLevels",heights);
  m.SetVector("_HUnder",new Vector4(underlay.r,underlay.g,underlay.b,tintedUnderlay?1:0));
  m.SetVector("_HMaskUV",maskUV);
  HosieryPreset.Mask(m,"_HFoot",heelToeMask);
  HosieryPreset.Mask(m,"_HTop",topBandMask);
 }
}

[CreateAssetMenu(menuName="CharacterBridge/丝袜预设")]
public sealed class HosieryPreset:ScriptableObject {
 public enum Weight { [UnityEngine.InspectorName("极薄")] UltraSheer, [UnityEngine.InspectorName("轻薄")] Sheer, [UnityEngine.InspectorName("半透")] SemiSheer, [UnityEngine.InspectorName("微透")] SemiOpaque, [UnityEngine.InspectorName("不透明")] Opaque, [UnityEngine.InspectorName("加厚")] UltraOpaque, [UnityEngine.InspectorName("保暖")] Thermal, [UnityEngine.InspectorName("加绒")] FleeceLined }
 public enum Finish { [UnityEngine.InspectorName("哑光")] Matte, [UnityEngine.InspectorName("自然光泽")] NaturalSheen, [UnityEngine.InspectorName("亮面")] Glossy, [UnityEngine.InspectorName("高亮")] HighShine, [UnityEngine.InspectorName("湿润")] WetLook, [UnityEngine.InspectorName("超细纤维")] Microfiber, [UnityEngine.InspectorName("金属光泽")] Metallic, [UnityEngine.InspectorName("闪粉")] Glitter }
 public enum Stitch { [UnityEngine.InspectorName("平针")] PlainKnit, [UnityEngine.InspectorName("细网")] FineFishnet, [UnityEngine.InspectorName("大网")] LargeFishnet, [UnityEngine.InspectorName("超大网")] WhaleNet, [UnityEngine.InspectorName("蕾丝")] Lace, [UnityEngine.InspectorName("镂空")] Pointelle, [UnityEngine.InspectorName("罗纹")] Ribbed, [UnityEngine.InspectorName("绞花")] CableKnit, [UnityEngine.InspectorName("提花")] Jacquard }
 public enum Print { [UnityEngine.InspectorName("无")] None, [UnityEngine.InspectorName("波点")] PolkaDot, [UnityEngine.InspectorName("条纹")] Striped, [UnityEngine.InspectorName("花卉")] Floral, [UnityEngine.InspectorName("几何")] Geometric, [UnityEngine.InspectorName("刺青印花")] TattooPrinted, [UnityEngine.InspectorName("渐变")] Gradient }
 public enum Cut { [UnityEngine.InspectorName("连裤袜")] Pantyhose, [UnityEngine.InspectorName("长袜")] Stockings, [UnityEngine.InspectorName("大腿袜")] ThighHigh, [UnityEngine.InspectorName("防滑长袜")] HoldUp, [UnityEngine.InspectorName("及膝袜")] KneeHigh, [UnityEngine.InspectorName("过膝袜")] OverKnee, [UnityEngine.InspectorName("九分袜")] Footless, [UnityEngine.InspectorName("踩脚袜")] Stirrup, [UnityEngine.InspectorName("可开口袜")] Convertible, [UnityEngine.InspectorName("露趾袜")] OpenToe, [UnityEngine.InspectorName("塑形袜")] ControlTop, [UnityEngine.InspectorName("无缝袜")] Seamless, [UnityEngine.InspectorName("吊带袜")] SuspenderTights }
 public enum Blend { [UnityEngine.InspectorName("标准")] Standard, [UnityEngine.InspectorName("压力袜")] Compression, [UnityEngine.InspectorName("医用弹力袜")] MedicalStockings, [UnityEngine.InspectorName("运动紧身")] SportsTights, [UnityEngine.InspectorName("羊毛混纺")] WoolBlend, [UnityEngine.InspectorName("棉混纺")] CottonBlend, [UnityEngine.InspectorName("保暖针织")] ThermalKnit, [UnityEngine.InspectorName("加绒")] FleeceLined }
 public Weight hosieryType=Weight.Sheer;
 public Finish surface=Finish.NaturalSheen;
 public Stitch knit;
 public Cut garment;
 public Blend functional;
 [Range(1,300)] public float denier=20;
 public Color baseColor=new Color(.063f,.052f,.08f);
 [Range(0,1)] public float opacity=1,skinTransmission=.95f;
 [Range(.1f,2)] public float fabricDensity=1;
 [Header("表面反射")]
 [Range(0,1)] public float roughness=.48f,smoothness=.48f,specularIntensity=.16f,sheenIntensity=.13f;
 [Range(.05f,.9f)] public float highlightWidth=.36f;
 [Range(0,1)] public float microNormalStrength=.32f;
 [Header("纤维与针织（每米周期数、角度）")]
 [Range(100,2200)] public float fiberScale=800;
 [Range(.1f,2)] public float fiberDensity=1;
 [Range(-180,180)] public float fiberDirection;
 [Range(0,1)] public float knitNormalStrength=.53f;
 [Range(5,600)] public float knitScale=280;
 [Range(.25f,2)] public float meshHoleSize=1;
 [Range(.02f,.46f)] public float meshYarnWidth=.13f;
 public Texture2D laceMask;
 [Range(10,300)] public float ribScale=86;
 [Header("装饰")]
 public Print pattern;
 public Texture2D patternMask;
 public Color patternColor=new Color(.21f,.12f,.17f);
 [Range(1,120)] public float patternScale=24;
 [Range(0,1)] public float patternContrast=.75f;
 public Vector4 patternUV=new Vector4(1,1,0,0);
 public bool backSeam,cubanHeel,reinforcedToe,convertibleOpen;
 [Range(.0004f,.01f)] public float seamWidth=.0025f;
 [Range(.005f,.12f)] public float bandWidth=.04f;
 [Header("拉伸和雨水")]
 [Range(0,1)] public float stretchAmount=.48f,wetness=0,wetnessResponse=.85f;
 [Range(0,2)] public float dropletDensity=1;
 [Range(.16f,1)] public float dropletSize=.58f;
 [Range(0,1)] public float wetSpecular=.32f,flowSpeed=.36f;

 internal static void Mask(Material m,string key,Texture2D t){
  if(t && AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(t)) is TextureImporter imp && imp.sRGBTexture)
   throw new ArgumentException("丝袜遮罩需要关闭 sRGB，请检查 "+t.name);
  m.SetTexture(key,t);
 }
 public void Apply(Material m,HosieryFit fit){
  fit.Apply(m);
  m.SetFloat("_HMode",1+(int)hosieryType);
  void Pack(string key,float a,float b,float c,float d)=>m.SetVector(key,new Vector4(a,b,c,d));
  Pack("_HStyle",(int)surface,(int)knit,(int)garment,(int)functional);
  Pack("_HDye",baseColor.r,baseColor.g,baseColor.b,opacity);
  Pack("_HCover",denier,skinTransmission,fabricDensity,stretchAmount);
  Pack("_HFinish",roughness,smoothness,specularIntensity,sheenIntensity);
  Pack("_HFiber",fiberScale,fiberDensity,fiberDirection*Mathf.Deg2Rad,microNormalStrength);
  Pack("_HKnit",knitScale,knitNormalStrength,meshHoleSize,meshYarnWidth);
  Pack("_HDetail",ribScale,highlightWidth,bandWidth,convertibleOpen?1:0);
  Pack("_HTrim",backSeam?seamWidth:0,cubanHeel?1:0,reinforcedToe?1:0,(int)pattern);
  Pack("_HPrint",patternColor.r,patternColor.g,patternColor.b,patternContrast);
  Pack("_HTiles",patternScale,patternMask?1:0,fit.heelToeMask?1:0,fit.topBandMask?1:0);
  m.SetVector("_HPrintUV",patternUV);
  Mask(m,"_HLace",laceMask);
  Mask(m,"_HPattern",patternMask);
  Pack("_HRain",wetness,wetnessResponse,dropletDensity,dropletSize);
  Pack("_HWater",wetSpecular,flowSpeed,0,0);
 }
}

[CustomEditor(typeof(HosieryPreset))]
public sealed class HosieryInspector:Editor {
 public override void OnInspectorGUI(){
  serializedObject.Update();
  var h=(HosieryPreset)target;
  if(GUILayout.Button("在当前角色上试穿 · 保留原配方"))ToonPreview.TryOn(h);
  var p=serializedObject.GetIterator();
  bool enter=true;
  while(p.NextVisible(enter)){
   enter=false;
   switch(p.name){
    case "m_Script":continue;
    case "meshHoleSize":case "meshYarnWidth":if((int)h.knit<1||(int)h.knit>3)continue;break;
    case "laceMask":if(h.knit!=HosieryPreset.Stitch.Lace)continue;break;
    case "patternMask":case "patternUV":case "patternScale":if(h.pattern==HosieryPreset.Print.None)continue;break;
    case "skinTransmission":if((int)h.hosieryType>=4)continue;break;
    case "ribScale":if(h.knit!=HosieryPreset.Stitch.Ribbed)continue;break;
    case "seamWidth":if(!h.backSeam)continue;break;
    case "convertibleOpen":if(h.garment!=HosieryPreset.Cut.Convertible)continue;break;
   }
   CBLabels.Draw(p);
  }
  serializedObject.ApplyModifiedProperties();
  if(h.pattern==HosieryPreset.Print.TattooPrinted&&!h.patternMask)
   EditorGUILayout.HelpBox("请指定印花遮罩。使用线性 R 通道。",MessageType.Warning);
 }
}
