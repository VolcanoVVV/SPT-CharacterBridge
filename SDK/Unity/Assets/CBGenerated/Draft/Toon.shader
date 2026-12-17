Shader "CharacterBridge/Studio/Toon" {
 Properties {
 [HideInInspector] _CBRigAxis ("Rig axis",Vector)=(0,0,0,0)
 [HideInInspector] _CBRigCurve ("Rig curve",Vector)=(0,0,0,0)
 [HideInInspector] _CBTestSky ("Sky",Vector)=(.042,.105,.201,0)
 [HideInInspector] _CBTestFloor ("Bounce",Vector)=(.042,.105,.201,0)
 [HideInInspector] _CBTestSun ("Sun",Vector)=(1,1,1,0)
 [HideInInspector] _CBLampTest ("Test",Vector)=(0,0,0,0)
 [HideInInspector] _CBLampColor ("Test color",Vector)=(0,0,0,0)

  _CBWaveTone ("鸣潮色调、冷光、曝光和暗面",Vector)=(0,1,.96,.8)
  _CBLightShape ("色带、阈值、连续性和包裹度",Vector)=(.1,0,.3,.25)
  _CBFinishShape ("光泽、指数、边缘光和发丝",Vector)=(.15,32,.05,.55)
  _CBChroma ("饱和度、对比度、曝光和自发光",Vector)=(1,1,1,1)
  _CBShadowColor ("阴影颜色与混合量",Vector)=(.8,.75,.84,.5)
  _CBPaintMode ("着色模型、眼睛",Vector)=(0,0,0,0)
  _CBMapOptions ("排列、自发光、色带和法线Y",Vector)=(0,0,0,-1)
  _CBPart ("脸部、头发、金属和皮肤",Vector)=(0,0,0,0)
  _CBPacked ("表面数据",2D)="white"{}
  _CBEmission ("自发光",2D)="black"{}
  _CBRamp ("横向明暗色带",2D)="white"{}

  _EFRegion ("终末地分区与通道",Vector)=(0,0,0,0)
  _EFGrade ("终末地调色",Vector)=(0,0,0,1)
  _EFLight ("终末地光照",Vector)=(1,.18,1,1)
  _EFSkin ("终末地肌肤",Vector)=(1,1,.85,0)
  _EFHair ("终末地发色",Vector)=(0,0,1,1)
  _EFLocks ("终末地发丝",Vector)=(1,0,1,1)
  _EFEye ("终末地虹膜",Vector)=(0,1,1,1)
  _EFPbr ("终末地材质",Vector)=(1,1,1,1)

  [HideInInspector] _CBStrokeStyle ("Art ink zone, opacity, light, folds",Vector)=(0,0,0,0)
  [HideInInspector] _CBStrokeTint ("Art ink color and width",Vector)=(1,1,1,1)
  [HideInInspector] _CBStrokeTune ("Art ink tuning",Vector)=(1,1,1,1)
  [HideInInspector] _CBFeatureRole ("Veil region",Float)=0
  [HideInInspector] _CBFeatureChannels ("Brow Lash White Iris",Vector)=(.75,.65,.25,.45)
  [HideInInspector] _CBFeatureOptions ("Glint View",Vector)=(.35,.8,0,0)
  [HideInInspector] _CBFeatureHair ("Density Retention Feather Strength",Vector)=(.6,.7,.15,1)
  [Header(Wave Portrait)]
  _CBWaveShape ("区域 强度 柔边 鼻高", Vector)=(0,1,.073,-.72)
  _CBWaveAnchor ("双眼中点与半眼距 单位米", Vector)=(0,0,0,0)
  _CBWaveLobes ("鼻光 颧光 发影 水光",Vector)=(1,1,.60,.85)
  _CBWaveKey ("演出光混合 方位角 仰角 明暗偏置",Vector)=(0,83,21,0)

  [HideInInspector] _CBPlay ("表演材质",Vector)=(0,0,0,0)
  [HideInInspector] _CBPulse ("流光与星点",Vector)=(0,0,0,0)
  [HideInInspector] _CBLight ("流光颜色",Vector)=(0,0,0,0)
  [HideInInspector] _CBTint ("形变乘色",Vector)=(1,1,1,1)
  [HideInInspector] _CBGloss ("形变反光",Vector)=(0,0,0,0)
  [HideInInspector] _CBEdge ("形变边线",Vector)=(1,1,1,1)
  [HideInInspector] _CBMmd ("PMX surface",Vector)=(0,1,.35,1)
  [HideInInspector] _CBMmdWeather ("PMX weather",Float)=0
  _CBLineColor ("Multiply contour RGB and width px", Vector)=(0,0,0,0)
  _CBEyeWindow ("Fringe eye window X Y Z radius", Vector)=(0,0,0,0)
  _CBVeilUV ("Sheer UV bounds", Vector)=(0,0,0,0)

  [HideInInspector] _HMode ("Hosiery profile",Float)=0
  [HideInInspector] _HStyle ("Hosiery Style",Vector)=(0,0,0,0)
  [HideInInspector] _HDye ("Hosiery Dye",Vector)=(0,0,0,0)
  [HideInInspector] _HCover ("Hosiery Cover",Vector)=(0,0,0,0)
  [HideInInspector] _HFinish ("Hosiery Finish",Vector)=(0,0,0,0)
  [HideInInspector] _HFiber ("Hosiery Fiber",Vector)=(0,0,0,0)
  [HideInInspector] _HKnit ("Hosiery Knit",Vector)=(0,0,0,0)
  [HideInInspector] _HDetail ("Hosiery Detail",Vector)=(0,0,0,0)
  [HideInInspector] _HTrim ("Hosiery Trim",Vector)=(0,0,0,0)
  [HideInInspector] _HPrint ("Hosiery Print",Vector)=(0,0,0,0)
  [HideInInspector] _HTiles ("Hosiery Tiles",Vector)=(0,0,0,0)
  [HideInInspector] _HPrintUV ("Hosiery PrintUV",Vector)=(0,0,0,0)
  [HideInInspector] _HRain ("Hosiery Rain",Vector)=(0,0,0,0)
  [HideInInspector] _HWater ("Hosiery Water",Vector)=(0,0,0,0)
  [HideInInspector] _HLeg ("Hosiery Leg",Vector)=(0,0,0,0)
  [HideInInspector] _HThigh ("Hosiery Thigh",Vector)=(0,0,0,0)
  [HideInInspector] _HLevels ("Hosiery Levels",Vector)=(0,0,0,0)
  [HideInInspector] _HUnder ("Hosiery Under",Vector)=(0,0,0,0)
  [HideInInspector] _HMaskUV ("Hosiery MaskUV",Vector)=(0,0,0,0)
  [HideInInspector] _HLace ("Hosiery Lace",2D)="white"{}
  [HideInInspector] _HPattern ("Hosiery Pattern",2D)="white"{}
  [HideInInspector] _HFoot ("Hosiery Foot",2D)="white"{}
  [HideInInspector] _HTop ("Hosiery Top",2D)="white"{}
  [HideInInspector] _CBRainZWrite ("写入深度",Float)=1
  [HideInInspector] _CBRainCull ("剔除模式",Float)=0
  [HideInInspector] _CBRainDst ("目标混合系数",Float)=0
  _CBLayerMask ("第一暗面、第二暗面和边缘光", 2D)="white"{}
  _CBShadeA ("第一暗面",Vector)=(.82,.76,.85,1)
  _CBShadeB ("第二暗面",Vector)=(.68,.66,.79,1)
  _CBSteps ("暗面阈值",Vector)=(.5,.12,.22,.13)
  _CBRimColor ("边缘光色调",Vector)=(.78,.83,1,1)
  _CBLine ("边缘光响应",Vector)=(3.5,.5,.65,0)
  _CBEnable ("阴影、边缘光和遮罩",Vector)=(0,0,0,0)
  _CBEye ("眼球光学、纵深、光泽和纤维",Vector)=(0,1,1,1)
  _CBWater ("凝珠、流痕、尺寸和速度", Vector)=(1,1,1,1)
  _CBSilk ("丝绸混合、方向、织纹和拉伸",Vector)=(0,.7,.32,0)
  _CBRainCap ("雨滴冲击、法线、寿命和侧面",Vector)=(0,1,.65,.46)
  _CBKind ("皮肤、涂层、丝袜和分区", Vector)=(0,0,0,0)
  _CBZones ("材质分区", 2D)="black"{}
  _CBPlanes ("实时水位与时间",Vector)=(-10000,-10000,-1,0)
  _CBLeft ("负X残留水位",Vector)=(0,0,0,0)
  _CBRight ("正X残留水位",Vector)=(0,0,0,0)
  [Header(Hybrid surface)]
  _SurfaceMix ("物理材质混合",Range(0,1))=0
  _SurfaceAtlas ("编号、遮蔽、曲率和天空可见度",2D)="white"{}
  _SurfaceTable ("表面响应",2D)="black"{}
  _SurfaceORM ("遮蔽、粗糙度和金属度",2D)="white"{}
  _SurfaceDetail ("微表面法线（RG）",2D)="gray"{}
  _SurfaceOptions ("指定编号、ORM、细节和平铺",Vector)=(-1,0,0,56)
  _RunoffLength ("长水痕",Range(0,2))=0
  [Toggle] _SurfaceDebug ("材质编号预览",Float)=0
  [Header(Rain and wet surface)]
  [Enum(Auto,0,Fabric,1,Leather,2,Metal,3,Plastic,4,Skin,5,Glass,6)] _RainMaterial ("雨水材质",Float)=0
  _RainAmount ("雨量下限",Range(0,1))=0
  _Wetness ("湿润度",Range(0,1))=1
  _SurfaceExposure ("表面暴露程度",Range(0,1))=1
  _RainExposureMap ("天空可见度R与凹陷遮蔽G",2D)="white"{}
  _DropletDensity ("水珠密度",Range(0,2))=1
  _DropletSize ("水珠尺寸",Range(.4,1.5))=1
  _DropletSizeVariation ("水珠大小差异",Range(0,1))=.72
  _DropletNormalStrength ("水珠法线强度",Range(0,2))=1
  _DropletSpecular ("水珠高光",Range(0,2))=1
  _SmallDroplets ("小水珠半径（毫米）、密度、高光和种子",Vector)=(.62,.92,.75,7)
  _MediumDroplets ("中水珠半径（毫米）、密度、高光和种子",Vector)=(1.36,.74,1,37)
  _LargeDroplets ("大水珠半径（毫米）、密度、高光和种子",Vector)=(2.68,.46,1.16,73)
  _WetnessRoughness ("湿润粗糙度",Range(.08,.8))=.32
  _StreakAmount ("水痕数量",Range(0,2))=1
  _FlowSpeed ("流速",Range(0,2))=1
  _FlowDirection ("流动方向（世界坐标）",Vector)=(0,-1,0,0)
  _GlassOpacity ("玻璃不透明度",Range(0,1))=.18
  _Metallic ("金属度",Range(0,1))=1
  _Roughness ("金属粗糙度",Range(.04,1))=.34
  _MetalMap ("金属度R与粗糙度G",2D)="white"{}
  [Header(Toon)]
  _WetZone ("湿润遮罩",2D)="white"{}
  _RainTint ("淋雨暗化",Range(0,0.6))=.155
  _RainSpec ("淋雨高光",Range(0,1))=.19
  _RainRim ("淋雨边缘光",Range(0,1))=.06
  _Glint ("高光集中度",Range(6,96))=38
  _FilmSpec ("涂层高光",Range(0,1))=.52
  _FiberContour ("织物边缘透光",Range(0,1))=.18
  _FiberPower ("织物反射指数",Range(1,22))=7
  _FiberShine ("织物光泽",Range(0,2))=1
  _ToneEdge ("边缘权重",Range(0,1.7))=1
  _ToneInk ("线条权重",Range(0,2))=1
  _Band ("阴影柔和度",Range(.03,.6))=.245
  _WetResponse ("湿润响应",Range(0,1))=.8
  _Wet ("湿润度", Range(0,1))=0
  _Latex ("表面涂层",Range(0,1))=0
  _GlossZone ("涂层遮罩",2D)="white"{}
  _Weave ("丝袜强度",Range(0,1.5))=1
  _FabricMask ("丝袜遮罩", 2D)="black"{}
  _MainTex ("亮面贴图", 2D)="white"{}
  _Shade ("暗面贴图", 2D)="white"{}
  _NormalXY ("法线XY", 2D)="gray"{}
  _Ink ("内线贴图", 2D)="black"{}
  _View ("显示色彩变换",2D)="white"{}
  _Face ("面部柔和度",Range(0,1))=0
  _Guide ("法线引导",Range(0,1))=0
  _Dark ("暗部加深",Float)=1
  _Strength ("法线强度",Float)=1
  _Brightness ("卡通亮度",Float)=0.5
  _ViewMix ("色彩变换混合",Range(0,1))=1
  _SkyPos ("正向环境光",Vector)=(.5,1,.5,0)
  _SkyNeg ("负向环境光",Vector)=(.5,.1,.5,0)
  _Color ("基础色调", Color)=(1,1,1,1)
 }
 SubShader {
  Tags {"RenderType"="Opaque" "Queue"="Geometry"}
  Cull Off
  ZWrite On
  ZTest LEqual
  Blend Off
  ColorMask RGBA
  CGINCLUDE
  #define CB_STUDIO_RENDER 1
#define CB_DIRECTED_PAINT 1
#define CB_GI_PAINT 1
#define CB_NTE_PAINT 1
#define CB_EF_STYLE 1
#include "Assets/Palette.cginc"
  half _WetResponse,_Wet,_RainTint,_RainSpec,_RainRim;
  sampler2D _WetZone,_FabricMask;
  half _Weave,_FiberShine;
  float _CBPortraitGlass;
  #include "Assets/ActorShadows.cginc"
  #include "Assets/WaterFilm.cginc"
  #include "Assets/SilkFiber.cginc"
  #include "Assets/Hosiery.cginc"
  half3 CBBaseRain(VOut i,half3 n,half3 palette,float tone,out float opacity){
   float3 view=normalize(lerp(UnityWorldSpaceViewDir(i.wp),UNITY_MATRIX_V[2].xyz,unity_OrthoParams.w));
   CBRegion region=CBResolve(i);
   opacity=1;
   if(_SurfaceDebug>.5 && region.mix>0)return CBIDColor(region.id);
   if(region.mix>0)palette=CBHybrid(palette,i,n,view,0,region);
   else palette=CBSubstrate(palette,i,n,view,0,opacity);
   CBMoisture water=CBMoisten(i,0,region);
   UNITY_BRANCH if(_HMode>0 && i.uv.z==0)
    palette=CBHosiery(palette,i,n,view,tone,0,tex2D(_FabricMask,i.uv.xy).r*_Weave,water);
   UNITY_BRANCH if(water.liquid>.0001)
    palette=CBFilm(palette,i,n,view,water,0,opacity);
   return palette;
  }
  ENDCG
  Pass {
   Name "OpaqueForward"
   Cull [_CBRainCull]
   ZWrite [_CBRainZWrite]
   Blend One [_CBRainDst]
   Tags {"LightMode"="ForwardBase"}
   CGPROGRAM
   #pragma target 3.0
   #pragma vertex vertLook
   #pragma fragment forwardLook
   #pragma multi_compile_fog
   #pragma multi_compile_fwdbase
   half4 forwardLook(VOut i):SV_Target{
    if(_RainMaterial==6 && _CBPortraitGlass>.5)discard;
    CBVeilDepth(i);
    float tone;half3 n;half3 palette=surfaceLook(i,n,tone);
    float opacity;
    palette=CBWaveFace(i,palette,_WorldSpaceLightPos0.xyz-i.wp*_WorldSpaceLightPos0.w,0);
    palette=CBBaseRain(i,n,palette,tone,opacity);
    half light=dot(toPaint(max(0,_LightColor0.rgb)),half3(.24,.65,.11));
    half amount=(1.0+.032*smoothstep(.84,1.24,room()+light*.68))*(1-exp2(-4.6*(room()+light*.68)));
    half4 c=half4(fromPaint(palette*amount),1);
    UNITY_APPLY_FOG(i.fogCoord,c);
    return c*CBMmdOpacity(i.uv.xy,normalize(i.normal),normalize(lerp(UnityWorldSpaceViewDir(i.wp),UNITY_MATRIX_V[2].xyz,unity_OrthoParams.w)),opacity);
   }
   ENDCG
  }
  Pass {
   Name "OpaqueDeferred"
   Cull [_CBRainCull]
   Tags {"LightMode"="Deferred"}
   CGPROGRAM
   #pragma target 3.0
   #pragma exclude_renderers nomrt
   #pragma vertex vertLook
   #pragma fragment deferredLook
   #pragma multi_compile_prepassfinal
   void deferredLook(VOut i,out half4 diff:SV_Target0,out half4 spec:SV_Target1,out half4 norm:SV_Target2,out half4 lit:SV_Target3){
    if(_RainMaterial==6)discard;
    CBVeilDepth(i);
    float tone;half3 n;half3 palette=surfaceLook(i,n,tone);
    float opacity;
    palette=CBWaveFace(i,palette,_WorldSpaceLightPos0.xyz-i.wp*_WorldSpaceLightPos0.w,0);
    palette=CBBaseRain(i,n,palette,tone,opacity);
    // Preserve a small direct component, with most color from the ambient probe.
    half3 soft=normalize(n+half3(0,.15,.001));
    diff=half4(fromPaint(palette)*lerp(.20,.075,_Face),1);
    spec=half4(0,0,0,0);
    norm=half4(soft*.5+.5,1);
    half3 indirect=fromPaint(palette*(.93*(1-exp2(-8.0*room()))));
    #ifndef UNITY_HDR_ON
     indirect=exp2(-indirect);
    #endif
    lit=half4(indirect,1);
   }
   ENDCG
  }
  Pass {
   Name "ShadowCaster"
   Tags {"LightMode"="ShadowCaster"}
   ZWrite On
   CGPROGRAM
   #pragma vertex vs
   #pragma fragment ps
   #pragma multi_compile_shadowcaster
   #include "UnityCG.cginc"
   struct data { V2F_SHADOW_CASTER; float2 uv:TEXCOORD1; };
   data vs(appdata_base v) { data o; o.uv=v.texcoord.xy; TRANSFER_SHADOW_CASTER_NORMALOFFSET(o) return o; }
   float4 ps(data i):SV_Target { if(_RainMaterial==6)discard; if(_CBMmd.x>=3)discard; CBMmdClip(i.uv); SHADOW_CASTER_FRAGMENT(i) }
   ENDCG
  }
 }
 SubShader {
  Tags {"RenderType"="Opaque" "Queue"="Geometry"}
  Pass {
   Cull Off
   CGPROGRAM
   #pragma vertex vs
   #pragma fragment ps
   #include "UnityCG.cginc"
   struct pixel { float4 pos:SV_POSITION; float2 uv:TEXCOORD0; };


   pixel vs(appdata_base v) {pixel o; o.pos=UnityObjectToClipPos(v.vertex); o.uv=v.texcoord; return o;}
   half4 ps(pixel i):SV_Target {return half4(tex2D(_MainTex,i.uv).rgb*_Color.rgb,1);}
   ENDCG
  }
 }
 Fallback Off
 CustomEditor "RainMaterialInspector"
}
